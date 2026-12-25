using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Files;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Clearance;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The checklist follow-ups: deadline reminders (CLR-11), Excel deficiency import (CLR-06),
    /// the term-aware status page and its export (INT-06, SH-08), encrypted medical certificates
    /// (NFR-11) and the internship posted to the academic record (INT-04).
    /// </summary>
    [Collection(AppCollection.Name)]
    public class ClearanceAdditionsTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string AcademicHead = "academichead@stialaminos.local";
        private const string Cashier = "cashier@stialaminos.local";
        private const string Registrar = "registrar@stialaminos.local";
        private static readonly byte[] Pdf = "%PDF-1.4\n% medical\n%%EOF"u8.ToArray();

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private async Task SetPeriodAsync(Semester term, int closesInDays)
        {
            await using var scope = app.Scope(out var db);
            var period = await db.ClearancePeriods.FirstOrDefaultAsync(p => p.SemesterId == term.Id);
            if (period is null)
            {
                period = new ClearancePeriod { SemesterId = term.Id };
                db.ClearancePeriods.Add(period);
            }
            period.OpenDate = InstitutionClock.Today.AddDays(Math.Min(-5, closesInDays - 5));
            period.CloseDate = InstitutionClock.Today.AddDays(closesInDays);
            await db.SaveChangesAsync();
        }

        private async Task<int> SweepAsync()
        {
            await using var scope = app.Scope(out var db);
            var outbox = scope.ServiceProvider.GetRequiredService<EmailOutbox>();
            var notifier = scope.ServiceProvider.GetRequiredService<Notifier>();
            return await ClearanceReminders.SweepAsync(db, outbox, notifier, "https://sengen.test", InstitutionClock.Today, CancellationToken.None);
        }

        private async Task<int> EmailsWithKeyAsync(string key)
        {
            await using var scope = app.Scope(out var db);
            return await db.OutboxEmails.CountAsync(e => e.DedupeKey == key);
        }

        /// <summary>A student with an approved (open) clearance, waiting in the Cashier's queue.</summary>
        private async Task<(Guid ClearanceId, Guid CashierOfficeId)> OpenClearanceInQueueAsync(EnlistmentScenario s, Semester term)
        {
            var (_, email) = await s.StudentAsync(term);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            await JsonAsync(await student.PostAsync("/api/clearance/me/request", null));
            var mine = await JsonAsync(await student.GetAsync("/api/clearance/me"));
            var clearanceId = mine.GetProperty("clearance").GetProperty("id").GetGuid();
            await JsonAsync(await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { clearanceId }, action = "approve" }));
            mine = await JsonAsync(await student.GetAsync("/api/clearance/me"));
            var first = mine.GetProperty("clearance").GetProperty("items")[0];
            await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{first.GetProperty("id").GetGuid()}/request-signing", null));
            return (clearanceId, first.GetProperty("officeId").GetGuid());
        }

        /// <summary>
        /// CLR-30 quick notes: an office saves notes for each box, and what it wrote for several students is offered
        /// back without anyone saving it. A note written for one student only is never offered.
        /// </summary>
        [SqlFact]
        public async Task Quick_notes_are_kept_per_box_and_what_an_office_often_writes_is_offered()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var cashier = await app.SignedInAsync(Cashier, StaffPassword);
            var office = (await JsonAsync(await cashier.GetAsync("/api/clearance/staff/offices"))).GetProperty("offices").EnumerateArray()
                .First(o => o.GetProperty("kind").GetString() == "Cashier").GetProperty("id").GetGuid();
            var tag = Guid.NewGuid().ToString("N")[..8];
            Task<HttpResponseMessage> Save(string title, string message, string? use) =>
                cashier.PostAsJsonAsync("/api/clearance/staff/templates", new { officeId = office, title, message, use });

            await JsonAsync(await Save($"Receipt {tag}", "Bring the official receipt to the Cashier.", "ReturnProof"));
            await JsonAsync(await Save($"Old style {tag}", "A note saved the old way is a hold message.", null));
            Assert.Equal(HttpStatusCode.BadRequest, (await Save($"Receipt {tag}", "Same title for the same box.", "ReturnProof")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Save($"Odd {tag}", "Not a box the system has.", "Lunch")).StatusCode);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword); // not this office's signatory
            Assert.Equal(HttpStatusCode.Forbidden, (await registrar.GetAsync($"/api/clearance/staff/templates?officeId={office}")).StatusCode);

            // The same deficiency for two students is offered; one for a single student is not.
            var details = $"Unpaid laboratory fee {tag}.";
            var lone = $"Lost the library card {tag}.";
            foreach (var (text, students) in new[] { (details, 2), (lone, 1) })
            {
                for (var i = 0; i < students; i++)
                {
                    var (registration, _) = await s.StudentAsync(term);
                    await JsonAsync(await cashier.PostAsJsonAsync("/api/clearance/staff/deficiencies", new
                    {
                        officeId = office, studentRegistrationId = registration.Id, category = "Laboratory fee", details = text, howToSettle = "Pay at the Cashier."
                    }));
                }
            }

            var list = await JsonAsync(await cashier.GetAsync($"/api/clearance/staff/templates?officeId={office}"));
            var saved = list.GetProperty("templates").EnumerateArray().Where(n => n.GetProperty("title").GetString()!.EndsWith(tag)).ToList();
            Assert.Equal(["Hold", "ReturnProof"], saved.Select(n => n.GetProperty("use").GetString()).Order());
            var often = list.GetProperty("recent").EnumerateArray().ToList();
            var offered = Assert.Single(often, n => n.GetProperty("message").GetString() == details);
            Assert.Equal(("Deficiency", "Laboratory fee", "Pay at the Cashier.", 2),
                (offered.GetProperty("use").GetString(), offered.GetProperty("title").GetString(), offered.GetProperty("howToSettle").GetString(), offered.GetProperty("times").GetInt32()));
            Assert.DoesNotContain(often, n => n.GetProperty("message").GetString() == lone);

            // Once saved, it is no longer offered twice.
            await JsonAsync(await Save($"Lab fee {tag}", details, "Deficiency"));
            Assert.DoesNotContain((await JsonAsync(await cashier.GetAsync($"/api/clearance/staff/templates?officeId={office}"))).GetProperty("recent").EnumerateArray(),
                n => n.GetProperty("message").GetString() == details);
        }

        /// <summary>NFR-05: the student sees where each office is and when it signs, as the School Admin entered them.</summary>
        [SqlFact]
        public async Task An_offices_location_and_hours_show_on_the_students_clearance()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            await SetPeriodAsync(term, closesInDays: 30);
            var admin = await app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");
            var setup = await JsonAsync(await admin.GetAsync("/api/clearance/setup"));
            var cashier = setup.GetProperty("offices").EnumerateArray().First(o => o.GetProperty("kind").GetString() == "Cashier");
            var id = cashier.GetProperty("id").GetGuid();
            object Body(string? location, string? hours) => new
            {
                name = cashier.GetProperty("name").GetString(), kind = "Cashier", signOrder = cashier.GetProperty("signOrder").GetInt32(), isActive = true, location, officeHours = hours
            };
            try
            {
                Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/clearance/setup/offices/{id}", Body(new string('x', 121), null))).StatusCode);
                await JsonAsync(await admin.PutAsJsonAsync($"/api/clearance/setup/offices/{id}", Body("  Ground floor, window 2 ", "Mon–Fri, 8:00 AM–5:00 PM")));

                var (_, email) = await s.StudentAsync(term);
                var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
                await JsonAsync(await student.PostAsync("/api/clearance/me/request", null));
                var head = await app.SignedInAsync(AcademicHead, StaffPassword);
                var clearanceId = (await JsonAsync(await student.GetAsync("/api/clearance/me"))).GetProperty("clearance").GetProperty("id").GetGuid();
                await JsonAsync(await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { clearanceId }, action = "approve" }));
                var item = (await JsonAsync(await student.GetAsync("/api/clearance/me"))).GetProperty("clearance").GetProperty("items").EnumerateArray()
                    .Single(i => i.GetProperty("officeId").GetGuid() == id);
                Assert.Equal(("Ground floor, window 2", "Mon–Fri, 8:00 AM–5:00 PM"), (item.GetProperty("location").GetString(), item.GetProperty("officeHours").GetString()));
            }
            finally
            {
                await JsonAsync(await admin.PutAsJsonAsync($"/api/clearance/setup/offices/{id}", Body(" ", null))); // blank clears it
            }
            Assert.Equal(JsonValueKind.Null, (await JsonAsync(await admin.GetAsync("/api/clearance/setup"))).GetProperty("offices").EnumerateArray()
                .Single(o => o.GetProperty("id").GetGuid() == id).GetProperty("location").ValueKind);
        }

        [SqlFact]
        public async Task Closing_reminders_go_out_once_to_students_and_offices_then_the_School_Admin_gets_the_remaining_list()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            await SetPeriodAsync(term, closesInDays: 30);
            var (clearanceId, cashierOffice) = await OpenClearanceInQueueAsync(s, term);
            Guid cashierId, periodId;
            List<Guid> admins;
            await using (var scope = app.Scope(out var db))
            {
                cashierId = await db.Users.Where(u => u.Email == Cashier).Select(u => u.Id).SingleAsync();
                periodId = await db.ClearancePeriods.Where(p => p.SemesterId == term.Id).Select(p => p.Id).SingleAsync();
                admins = await db.Users.Where(u => u.IsActive && u.Role == UserRole.SchoolAdmin).Select(u => u.Id).ToListAsync();
            }
            var day = InstitutionClock.Today.ToString("yyyyMMdd");

            try
            {
                // Not near closing: nothing about this clearance.
                await SweepAsync();
                Assert.Equal(0, await EmailsWithKeyAsync($"clearance-closing:{clearanceId}:{day}"));

                // One day before closing: the student and the Cashier are reminded — once, however often it sweeps.
                await SetPeriodAsync(term, closesInDays: 1);
                await SweepAsync();
                await SweepAsync();
                Assert.Equal(1, await EmailsWithKeyAsync($"clearance-closing:{clearanceId}:{day}"));
                Assert.Equal(1, await EmailsWithKeyAsync($"clearance-office-closing:{cashierOffice}:{cashierId}:{day}"));

                // The day after closing: the School Admin gets the list, once.
                await SetPeriodAsync(term, closesInDays: -1);
                await SweepAsync();
                await SweepAsync();
                Assert.All(admins, id => Assert.Equal(1, EmailsWithKeyAsync($"clearance-remaining:{periodId}:{id}").GetAwaiter().GetResult()));
            }
            finally
            {
                await SetPeriodAsync(term, closesInDays: 30);
            }
        }

        [SqlFact]
        public async Task A_deficiency_due_tomorrow_reminds_the_student_once()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var (registration, _) = await s.StudentAsync(term);
            Guid deficiencyId;
            await using (var scope = app.Scope(out var db))
            {
                var office = await db.ClearanceOffices.FirstAsync(o => o.Kind == ClearanceOfficeKind.Registrar);
                var d = new Deficiency
                {
                    StudentRegistrationId = registration.Id, OfficeId = office.Id, SemesterId = term.Id,
                    Category = "Missing Form 138", Details = "Submit the original Form 138.", DueDate = InstitutionClock.Today.AddDays(1),
                    CreatedByUserId = await db.Users.Where(u => u.Email == Registrar).Select(u => u.Id).SingleAsync()
                };
                db.Deficiencies.Add(d);
                await db.SaveChangesAsync();
                deficiencyId = d.Id;
            }

            await SweepAsync();
            await SweepAsync();
            Assert.Equal(1, await EmailsWithKeyAsync($"deficiency-due:{deficiencyId}"));
        }

        private static ByteArrayContent Workbook(Action<IXLWorksheet> fill)
        {
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("Deficiencies");
            string[] head = ["Student No.", "Type", "Details", "Amount", "Due date", "How to settle"];
            for (var i = 0; i < head.Length; i++) sheet.Cell(1, i + 1).Value = head[i];
            fill(sheet);
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            var content = new ByteArrayContent(stream.ToArray());
            content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
            return content;
        }

        private static MultipartFormDataContent ImportForm(Guid officeId, ByteArrayContent file, bool preview) => new()
        {
            { new StringContent(officeId.ToString()), "officeId" },
            { new StringContent(preview ? "true" : "false"), "preview" },
            { file, "file", "deficiencies.xlsx" }
        };

        [SqlFact]
        public async Task An_office_imports_deficiencies_from_Excel_and_sees_each_rejected_row_with_its_reason()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var (a, _) = await s.StudentAsync(term);
            var (b, _) = await s.StudentAsync(term);
            var cashier = await app.SignedInAsync(Cashier, StaffPassword);
            var officeId = (await JsonAsync(await cashier.GetAsync("/api/clearance/staff/offices"))).GetProperty("offices")[0].GetProperty("id").GetGuid();

            ByteArrayContent File() => Workbook(sheet =>
            {
                sheet.Cell(2, 1).Value = a.StudentNumber; sheet.Cell(2, 2).Value = "Unpaid balance"; sheet.Cell(2, 3).Value = "Tuition balance";
                sheet.Cell(2, 4).Value = 1500.50; sheet.Cell(2, 5).Value = DateTime.Today.AddDays(7);
                sheet.Cell(3, 1).Value = b.StudentNumber; sheet.Cell(3, 2).Value = "Library fine"; sheet.Cell(3, 3).Value = "Overdue book";
                sheet.Cell(3, 4).Value = "₱ 120";
                sheet.Cell(4, 1).Value = "NO-SUCH-NUMBER"; sheet.Cell(4, 2).Value = "Unpaid balance"; sheet.Cell(4, 3).Value = "Tuition balance";
                sheet.Cell(5, 1).Value = a.StudentNumber; sheet.Cell(5, 2).Value = "Unpaid balance"; sheet.Cell(5, 3).Value = "Listed twice";
                sheet.Cell(6, 1).Value = b.StudentNumber; sheet.Cell(6, 2).Value = "Lab fee"; sheet.Cell(6, 3).Value = "Lab fee"; sheet.Cell(6, 4).Value = "abc";
            });

            // Preview: every check, nothing saved.
            var preview = await JsonAsync(await cashier.PostAsync("/api/clearance/staff/deficiencies/import", ImportForm(officeId, File(), preview: true)));
            Assert.True(preview.GetProperty("preview").GetBoolean());
            Assert.Equal(2, preview.GetProperty("accepted").GetInt32());
            var rejectedRows = preview.GetProperty("rejected").EnumerateArray().Select(r => r.GetProperty("row").GetInt32()).ToList();
            Assert.Equal([4, 5, 6], rejectedRows);
            await using (var scope = app.Scope(out var db))
            {
                Assert.False(await db.Deficiencies.AnyAsync(d => d.StudentRegistrationId == a.Id));
            }

            // Import: the two good rows are posted with their amounts and due date.
            var result = await JsonAsync(await cashier.PostAsync("/api/clearance/staff/deficiencies/import", ImportForm(officeId, File(), preview: false)));
            Assert.Equal(2, result.GetProperty("accepted").GetInt32());
            await using (var scope = app.Scope(out var db))
            {
                var posted = await db.Deficiencies.SingleAsync(d => d.StudentRegistrationId == a.Id);
                Assert.Equal(1500.50m, posted.Amount);
                Assert.Equal(InstitutionClock.Today.AddDays(7), posted.DueDate);
                Assert.Equal(120m, (await db.Deficiencies.SingleAsync(d => d.StudentRegistrationId == b.Id)).Amount);
            }

            // Importing the same file again posts nothing new: those deficiencies are already open.
            var again = await JsonAsync(await cashier.PostAsync("/api/clearance/staff/deficiencies/import", ImportForm(officeId, File(), preview: true)));
            Assert.Equal(0, again.GetProperty("accepted").GetInt32());

            // Another office's import is refused.
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await registrar.PostAsync("/api/clearance/staff/deficiencies/import", ImportForm(officeId, File(), preview: true))).StatusCode);
        }

        [SqlFact]
        public async Task The_status_page_can_show_an_earlier_term_and_exports_to_Excel()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var past = await s.PastTermAsync();
            await using (var scope = app.Scope(out var db))
            {
                db.ClearancePeriods.Add(new ClearancePeriod { SemesterId = past.Id, OpenDate = past.EndDate.AddDays(-20), CloseDate = past.EndDate });
                await db.SaveChangesAsync();
            }
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var active = await JsonAsync(await registrar.GetAsync("/api/clearance/staff/overview"));
            Assert.Equal(term.Id, active.GetProperty("semesterId").GetGuid());
            Assert.Contains(active.GetProperty("semesters").EnumerateArray(), x => x.GetProperty("id").GetGuid() == past.Id);

            var earlier = await JsonAsync(await registrar.GetAsync($"/api/clearance/staff/overview?semesterId={past.Id}"));
            Assert.Equal(past.Name, earlier.GetProperty("semester").GetString());
            Assert.False(earlier.GetProperty("isActiveTerm").GetBoolean());

            var export = await registrar.GetAsync($"/api/clearance/staff/overview/export?semesterId={term.Id}");
            Assert.Equal(HttpStatusCode.OK, export.StatusCode);
            using var book = new XLWorkbook(await export.Content.ReadAsStreamAsync());
            Assert.Equal("Student no.", book.Worksheet("Clearances").Cell(1, 1).GetString());
            Assert.Equal(term.Name, book.Worksheet("Summary").Cell(1, 2).GetString());
        }

        [SqlFact]
        public async Task A_medical_certificate_is_stored_encrypted_and_still_opens_for_the_student()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var subject = (await s.SubjectsAsync(term, 1))[0];
            await using (var scope = app.Scope(out var db))
            {
                (await db.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
                await db.SaveChangesAsync();
            }
            var section = await s.SectionAsync(subject, term);
            var (registration, email) = await s.StudentAsync(term);
            await s.RequestAsync(registration, section, SlotRequestStatus.Approved);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);

            await JsonAsync(await student.PutAsJsonAsync("/api/ojt/me/establishment", new
            {
                name = $"Clinic {Guid.NewGuid():N}"[..18], address = "Alaminos", headName = "Head", headTitle = "Director",
                contactNo = "0917", supervisorName = "Sup", supervisorContact = "", submit = false
            }));
            var form = new MultipartFormDataContent { { new StringContent("MedicalCertificate"), "type" } };
            var file = new ByteArrayContent(Pdf);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "medical.pdf");
            await JsonAsync(await student.PostAsync("/api/ojt/me/documents", form));

            var me = await JsonAsync(await student.GetAsync("/api/ojt/me"));
            var fileId = me.GetProperty("live").GetProperty("documents")[0].GetProperty("fileId").GetGuid();
            await using (var scope = app.Scope(out var db))
            {
                var stored = await db.StoredFiles.SingleAsync(f => f.Id == fileId);
                Assert.True(stored.IsSensitive);
                Assert.True(FileProtector.IsProtected(stored.Content));
                Assert.False(stored.Content.AsSpan().IndexOf("%PDF"u8) >= 0);
            }

            var download = await student.GetAsync($"/api/ojt/files/{fileId}");
            Assert.Equal(Pdf, await download.Content.ReadAsByteArrayAsync());
            await using (var scope = app.Scope(out var db))
            {
                Assert.True(await db.AuditEntries.AnyAsync(l => l.Action == AuditAction.SensitiveFileViewed && l.EntityId == fileId.ToString()));
            }
        }

        [SqlFact]
        public async Task The_school_MOA_wording_is_used_for_new_MOAs_and_kept_with_each_issued_one()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var (registration, email) = await s.StudentAsync(term);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            Guid placementId;
            await using (var scope = app.Scope(out var db))
            {
                var ojt = new StudentOjt { StudentRegistrationId = registration.Id, SemesterId = term.Id, RequiredHours = 320 };
                var placement = new OjtPlacement
                {
                    StudentOjt = ojt, PlacementNo = 1, EstablishmentStatus = EstablishmentReview.Confirmed,
                    HteHeadName = "Juan Dela Cruz", HteHeadTitle = "Manager",
                    HostEstablishment = new HostEstablishment { Name = $"Moa {Guid.NewGuid():N}"[..18], Address = "Lucap" }
                };
                db.OjtPlacements.Add(placement);
                await db.SaveChangesAsync();
                placementId = placement.Id;
            }

            const string wording = "## OUR SCHOOL'S AGREEMENT\n{School} and {HteName} agree to train {StudentName} for {RequiredHours} hours.\n1. First clause.";
            try
            {
                // A misspelt field is refused, with its name in the message.
                var bad = await head.PutAsJsonAsync("/api/ojt/admin/templates/moa", new { text = "Trainee: {StudentNmae}" });
                Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
                Assert.Contains("{StudentNmae}", await bad.Content.ReadAsStringAsync());

                // Preview works before saving; students cannot reach the template.
                var preview = await head.PostAsJsonAsync("/api/ojt/admin/templates/moa/preview", new { text = wording });
                Assert.Equal("application/pdf", preview.Content.Headers.ContentType?.MediaType);
                Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/ojt/admin/templates/moa")).StatusCode);

                await JsonAsync(await head.PutAsJsonAsync("/api/ojt/admin/templates/moa", new { text = wording }));
                var saved = await JsonAsync(await head.GetAsync("/api/ojt/admin/templates/moa"));
                Assert.False(saved.GetProperty("isDefault").GetBoolean());

                var generated = await head.PostAsync($"/api/ojt/admin/placements/{placementId}/moa/generate", null);
                Assert.Equal(HttpStatusCode.OK, generated.StatusCode);
                await using (var scope = app.Scope(out var db))
                {
                    Assert.Equal(wording, (await db.OjtPlacements.SingleAsync(p => p.Id == placementId)).MoaTemplateText);
                }

                // Editing the wording later leaves the issued MOA as it was; restoring brings back the built-in text.
                await JsonAsync(await head.PutAsJsonAsync("/api/ojt/admin/templates/moa", new { text = wording + "\n2. Second clause." }));
                await JsonAsync(await head.PutAsJsonAsync("/api/ojt/admin/templates/moa", new { text = "" }));
                await using (var scope = app.Scope(out var db))
                {
                    Assert.Equal(wording, (await db.OjtPlacements.SingleAsync(p => p.Id == placementId)).MoaTemplateText);
                    Assert.False(await db.OjtTemplates.AnyAsync());
                }
                Assert.Equal(HttpStatusCode.OK, (await head.GetAsync($"/api/ojt/admin/placements/{placementId}/moa/pdf")).StatusCode);
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                db.OjtTemplates.RemoveRange(db.OjtTemplates);
                await db.SaveChangesAsync();
            }
        }

        [SqlFact]
        public async Task The_Super_Admin_can_use_the_OJT_functions()
        {
            var super = await app.SignedInAsync("superadmin@stialaminos.local", SengenAppFactory.SuperAdminPassword);

            Assert.Equal(HttpStatusCode.OK, (await super.GetAsync("/api/ojt/admin/setup")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await super.GetAsync("/api/ojt/admin/students")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await super.GetAsync("/api/ojt/admin/templates/moa")).StatusCode);
            var badges = await JsonAsync(await super.GetAsync("/api/nav/badges"));
            Assert.True(badges.TryGetProperty("ojtReview", out _));
        }

        [SqlFact]
        public async Task Completing_the_OJT_records_the_internship_as_passed_without_overwriting_the_Registrar()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var subjects = await s.SubjectsAsync(term, 2);
            await using (var scope = app.Scope(out var db))
            {
                foreach (var subject in subjects) (await db.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
                await db.SaveChangesAsync();
            }
            var (registration, email) = await s.StudentAsync(term);
            foreach (var subject in subjects) await s.RequestAsync(registration, await s.SectionAsync(subject, term), SlotRequestStatus.Approved);
            // The Registrar already recorded the second subject: it must stay as recorded.
            await s.RecordAsync(registration, subjects[1], term, SubjectVerdict.Failed);

            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var ojtId = (await JsonAsync(await student.GetAsync("/api/ojt/me"))).GetProperty("ojt").GetProperty("id").GetGuid();
            await using (var scope = app.Scope(out var db))
            {
                var placement = new OjtPlacement
                {
                    StudentOjtId = ojtId, PlacementNo = 1, Status = PlacementStatus.Ready, StartDate = InstitutionClock.Today.AddDays(-3),
                    MoaStatus = MoaStatus.Signed, EstablishmentStatus = EstablishmentReview.Confirmed,
                    HostEstablishment = new HostEstablishment { Name = $"Rec {Guid.NewGuid():N}"[..18], Address = "Lucap" }
                };
                placement.DutyDays.Add(new DutyDay { WorkDate = InstitutionClock.Today.AddDays(-2), Status = DutyDayStatus.Approved, ApprovedMinutes = 120, Activities = "Work" });
                db.OjtPlacements.Add(placement);
                (await db.StudentOjts.SingleAsync(o => o.Id == ojtId)).RequiredHours = 2;
                await db.SaveChangesAsync();
            }

            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/students/{ojtId}/complete", new { finalGrade = "1.50" }));

            await using (var scope = app.Scope(out var db))
            {
                var records = await db.StudentSubjectRecords.Where(r => r.StudentRegistrationId == registration.Id).ToListAsync();
                var first = records.Single(r => r.SubjectId == subjects[0].Id);
                Assert.Equal(SubjectVerdict.Passed, first.Verdict);
                Assert.Contains("1.50", first.Remarks);
                Assert.Equal(SubjectVerdict.Failed, records.Single(r => r.SubjectId == subjects[1].Id).Verdict);
            }
        }
    }
}
