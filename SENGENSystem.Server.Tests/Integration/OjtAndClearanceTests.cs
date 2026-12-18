using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The OJT Monitoring and Student Clearance subsystems end to end, through the real endpoints:
    /// a student on OJT from agency details to a completed OJT, a clearance from request through
    /// every office to the certificate and its public check, and the access rules around both.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class OjtAndClearanceTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string AcademicHead = "academichead@stialaminos.local";
        private const string Cashier = "cashier@stialaminos.local";
        private const string AdmissionOfficer = "admissionofficer@stialaminos.local";
        private const string Registrar = "registrar@stialaminos.local";
        private const string SchoolAdmin = "admin@stialaminos.local";
        private const string SchoolAdminPassword = "Admin@Sengen2026";

        private static readonly byte[] Pdf = "%PDF-1.4\n% test proof\n%%EOF"u8.ToArray();

        private static string Day(int offset) => InstitutionClock.Today.AddDays(offset).ToString("yyyy-MM-dd");

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static async Task<JsonElement> GetJsonAsync(HttpClient client, string url) => await JsonAsync(await client.GetAsync(url));

        /// <summary>A confirmed ITP student enrolled (approved slot) in a fresh subject flagged as OJT.</summary>
        private async Task<(StudentRegistration Registration, HttpClient Client)> OjtStudentAsync(EnlistmentScenario s, Semester term)
        {
            var subject = (await s.SubjectsAsync(term, 1))[0];
            await using (var scope = app.Scope(out var db))
            {
                (await db.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
                await db.SaveChangesAsync();
            }
            var section = await s.SectionAsync(subject, term);
            var (registration, email) = await s.StudentAsync(term);
            await s.RequestAsync(registration, section, SlotRequestStatus.Approved);
            return (registration, await app.SignedInAsync(email, EnlistmentScenario.StudentPassword));
        }

        private static object Establishment(string name, string address, string head, bool submit = true) => new
        {
            name, address, headName = head, headTitle = "General Manager", contactNo = "0917 000 0000",
            supervisorName = "", supervisorContact = "", submit
        };

        /// <summary>Opens today's clearance window for the active term (written directly: the window is shared by every test).</summary>
        private async Task OpenClearancePeriodAsync(Semester term)
        {
            await using var scope = app.Scope(out var db);
            var period = await db.ClearancePeriods.FirstOrDefaultAsync(p => p.SemesterId == term.Id);
            if (period is null)
            {
                period = new ClearancePeriod { SemesterId = term.Id };
                db.ClearancePeriods.Add(period);
            }
            period.OpenDate = InstitutionClock.Today.AddDays(-1);
            period.CloseDate = InstitutionClock.Today.AddDays(30);
            await db.SaveChangesAsync();
        }

        // ------------------------------------------------------------------ OJT

        [SqlFact]
        public async Task Ojt_entry_is_shown_only_to_students_enrolled_in_an_OJT_subject()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var (_, onOjt) = await OjtStudentAsync(s, term);
            var (_, otherEmail) = await s.StudentAsync(term);
            var notOnOjt = await app.SignedInAsync(otherEmail, EnlistmentScenario.StudentPassword);

            Assert.Equal(1, (await GetJsonAsync(onOjt, "/api/nav/badges")).GetProperty("ojt").GetInt32());
            Assert.True((await GetJsonAsync(onOjt, "/api/ojt/me")).GetProperty("enrolled").GetBoolean());

            Assert.Equal(0, (await GetJsonAsync(notOnOjt, "/api/nav/badges")).GetProperty("ojt").GetInt32());
            Assert.False((await GetJsonAsync(notOnOjt, "/api/ojt/me")).GetProperty("enrolled").GetBoolean());
            Assert.Equal(HttpStatusCode.Forbidden, (await notOnOjt.PostAsync("/api/ojt/me/time-in", null)).StatusCode);

            // Staff are not students: the student side is closed to them, the admin side to students.
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            Assert.Equal(HttpStatusCode.Forbidden, (await head.GetAsync("/api/ojt/me")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await onOjt.GetAsync("/api/ojt/admin/setup")).StatusCode);
        }

        [SqlFact]
        public async Task A_student_on_OJT_goes_from_agency_details_through_the_MOA_and_DTR_to_completion()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var (registration, student) = await OjtStudentAsync(s, term);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var agency = $"Agency {Guid.NewGuid():N}"[..20];

            // Before the MOA is signed and the student marked ready, time in is refused.
            Assert.Equal(HttpStatusCode.OK, (await student.PutAsJsonAsync("/api/ojt/me/establishment", Establishment(agency, "Alaminos City", "Ana Cruz"))).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync("/api/ojt/me/time-in", null)).StatusCode);

            var me = await GetJsonAsync(student, "/api/ojt/me");
            var placementId = me.GetProperty("live").GetProperty("id").GetGuid();
            var ojtId = me.GetProperty("ojt").GetProperty("id").GetGuid();
            Assert.Equal("Submitted", me.GetProperty("live").GetProperty("establishmentStatus").GetString());

            // The Academic Head confirms, generates the MOA (a PDF), releases it and records the signing.
            await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/placements/{placementId}/establishment", new { action = "confirm" }));
            var moa = await head.PostAsync($"/api/ojt/admin/placements/{placementId}/moa/generate", null);
            Assert.Equal(HttpStatusCode.OK, moa.StatusCode);
            Assert.Equal("application/pdf", moa.Content.Headers.ContentType?.MediaType);
            await JsonAsync(await head.PostAsync($"/api/ojt/admin/placements/{placementId}/moa/released", null));
            await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/placements/{placementId}/moa/signed", new { signedOn = Day(-10) }));

            // Once the MOA is generated the student can no longer edit the details it was made from.
            Assert.Equal(HttpStatusCode.Conflict,
                (await student.PutAsJsonAsync("/api/ojt/me/establishment", Establishment(agency, "Alaminos City", "Someone Else"))).StatusCode);

            await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/placements/{placementId}/ready", new { startDate = Day(-7) }));

            // Server-clock time in/out: a second time in while one is open is refused.
            await JsonAsync(await student.PostAsync("/api/ojt/me/time-in", null));
            Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync("/api/ojt/me/time-in", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync("/api/ojt/me/time-out", null)).StatusCode); // under a minute
            await using (var scope = app.Scope(out var db))
            {
                var open = await db.DtrPunches.SingleAsync(p => p.DutyDay!.PlacementId == placementId && p.TimeOutUtc == null);
                open.TimeInUtc = DateTime.UtcNow.AddMinutes(-90);
                await db.SaveChangesAsync();
            }
            await JsonAsync(await student.PostAsync("/api/ojt/me/time-out", null));

            // A manual entry for an earlier day: 9 hours worked, counted at the 8-hour daily limit.
            await JsonAsync(await student.PostAsJsonAsync("/api/ojt/me/manual-time",
                new { date = Day(-2), timeIn = "08:00", timeOut = "17:00", reason = "Forgot to time in; coordinator can confirm." }));
            me = await GetJsonAsync(student, "/api/ojt/me");
            var day = me.GetProperty("days").EnumerateArray()
                .Single(d => d.GetProperty("day").GetProperty("workDate").GetString() == Day(-2)).GetProperty("day");
            var dayId = day.GetProperty("id").GetGuid();
            Assert.Equal(8, day.GetProperty("workedHours").GetDouble());
            Assert.True(day.GetProperty("hasManual").GetBoolean());

            // A day without its journal cannot be sent; with it, it can, and then it is locked.
            Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsync($"/api/ojt/me/days/{dayId}/submit", null)).StatusCode);
            await JsonAsync(await student.PutAsJsonAsync($"/api/ojt/me/days/{dayId}/journal",
                new { activities = "Set up the office network and labelled cables.", reflection = "Learned structured cabling." }));
            await JsonAsync(await student.PostAsync($"/api/ojt/me/days/{dayId}/submit", null));
            Assert.Equal(HttpStatusCode.Conflict, (await student.PutAsJsonAsync($"/api/ojt/me/days/{dayId}/journal",
                new { activities = "Changed after sending.", reflection = "" })).StatusCode);

            // Only approved hours count.
            var hours = (await GetJsonAsync(head, $"/api/ojt/admin/students/{ojtId}")).GetProperty("hours");
            Assert.Equal(0, hours.GetProperty("approvedHours").GetDouble());
            Assert.Equal(8, hours.GetProperty("pendingHours").GetDouble());
            await JsonAsync(await head.PostAsJsonAsync("/api/ojt/admin/days/review", new { dayIds = new[] { dayId }, action = "approve" }));
            var detail = await GetJsonAsync(head, $"/api/ojt/admin/students/{ojtId}");
            Assert.Equal(8, detail.GetProperty("hours").GetProperty("approvedHours").GetDouble());
            Assert.False(detail.GetProperty("canComplete").GetBoolean());

            // Completion is refused short of the requirement, then allowed once it is met.
            Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsJsonAsync($"/api/ojt/admin/students/{ojtId}/complete", new { finalGrade = "1.25" })).StatusCode);
            await using (var scope = app.Scope(out var db))
            {
                (await db.StudentOjts.SingleAsync(o => o.Id == ojtId)).RequiredHours = 8;
                await db.SaveChangesAsync();
            }
            await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/students/{ojtId}/complete", new { finalGrade = "1.25" }));

            me = await GetJsonAsync(student, "/api/ojt/me");
            Assert.Equal("Completed", me.GetProperty("ojt").GetProperty("status").GetString());
            Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync("/api/ojt/me/time-in", null)).StatusCode);

            // The journal compiles for the Academic Head, and the student's DTR prints for the month.
            var journal = await head.GetAsync($"/api/ojt/admin/students/{ojtId}/journal/pdf");
            Assert.Equal("application/pdf", journal.Content.Headers.ContentType?.MediaType);
            var dtr = await student.GetAsync($"/api/ojt/me/dtr/pdf?month={Day(-2)[..7]}");
            Assert.Equal("application/pdf", dtr.Content.Headers.ContentType?.MediaType);
            Assert.Equal(registration.Id, (await ScopeRegistrationIdAsync(ojtId)));

            // Every decision on the way is in the log with what the record held before and after (SH-05).
            var confirmed = Assert.Single(await AuditAsync(placementId), a => a.Action == AuditAction.OjtEstablishmentReviewed);
            Assert.Contains("Establishment status: submitted", confirmed.OldValue);
            Assert.Contains("Establishment status: confirmed", confirmed.NewValue);
            var ready = Assert.Single(await AuditAsync(placementId), a => a.Action == AuditAction.OjtMarkedReady);
            Assert.Contains("Status: preparing", ready.OldValue);
            Assert.Contains($"Start date: {Day(-7)}", ready.NewValue);
            var approved = Assert.Single(await AuditAsync(dayId), a => a.Action == AuditAction.OjtDutyDayReviewed);
            Assert.Equal("Status: submitted; Approved minutes: 0", approved.OldValue);
            Assert.Equal("Status: approved; Approved minutes: 480", approved.NewValue);
            var completed = Assert.Single(await AuditAsync(ojtId), a => a.Action == AuditAction.OjtCompleted);
            Assert.Contains("Status: in progress", completed.OldValue);
            Assert.Contains("Final grade: 1.25", completed.NewValue);

            // The student's own writing stays out of it.
            Assert.DoesNotContain(await AuditAsync(dayId), a => $"{a.OldValue}{a.NewValue}".Contains("office network"));
        }

        private async Task<List<AuditEntry>> AuditAsync(Guid recordId)
        {
            await using var scope = app.Scope(out var db);
            var id = recordId.ToString();
            return await db.AuditEntries.AsNoTracking().Where(a => a.EntityId == id).ToListAsync();
        }

        private async Task<Guid> ScopeRegistrationIdAsync(Guid ojtId)
        {
            await using var scope = app.Scope(out var db);
            return await db.StudentOjts.Where(o => o.Id == ojtId).Select(o => o.StudentRegistrationId).SingleAsync();
        }

        [SqlFact]
        public async Task One_students_agency_details_never_change_another_students_placement_at_the_same_agency()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var (_, first) = await OjtStudentAsync(s, term);
            var (_, second) = await OjtStudentAsync(s, term);
            var agency = $"Shared {Guid.NewGuid():N}"[..20];

            await JsonAsync(await first.PutAsJsonAsync("/api/ojt/me/establishment", Establishment(agency, "Poblacion", "Real Head")));
            await JsonAsync(await second.PutAsJsonAsync("/api/ojt/me/establishment", Establishment(agency, "Poblacion", "Someone Else")));

            var firstHead = (await GetJsonAsync(first, "/api/ojt/me")).GetProperty("live").GetProperty("establishment").GetProperty("headName").GetString();
            var secondHead = (await GetJsonAsync(second, "/api/ojt/me")).GetProperty("live").GetProperty("establishment").GetProperty("headName").GetString();
            Assert.Equal("Real Head", firstHead);
            Assert.Equal("Someone Else", secondHead);

            await using var scope = app.Scope(out var db);
            var shared = await db.HostEstablishments.SingleAsync(h => h.Name == agency);
            Assert.Equal("Real Head", shared.HeadName);
        }

        [SqlFact]
        public async Task A_student_cannot_open_another_students_OJT_file()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var (_, owner) = await OjtStudentAsync(s, term);
            var (_, other) = await OjtStudentAsync(s, term);
            await JsonAsync(await owner.PutAsJsonAsync("/api/ojt/me/establishment", Establishment($"Docs {Guid.NewGuid():N}"[..18], "Bolaney", "Head", submit: false)));

            var form = new MultipartFormDataContent { { new StringContent("MedicalCertificate"), "type" } };
            var file = new ByteArrayContent(Pdf);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "medical.pdf");
            await JsonAsync(await owner.PostAsync("/api/ojt/me/documents", form));

            var fileId = (await GetJsonAsync(owner, "/api/ojt/me")).GetProperty("live").GetProperty("documents")[0].GetProperty("fileId").GetGuid();
            Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/ojt/files/{fileId}")).StatusCode);
            Assert.Contains((await other.GetAsync($"/api/ojt/files/{fileId}")).StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            Assert.Equal(HttpStatusCode.OK, (await head.GetAsync($"/api/ojt/files/{fileId}")).StatusCode);
        }

        // ------------------------------------------------------------------ clearance

        private async Task<Guid> WaitingRequestIdAsync(Guid itemId)
        {
            await using var scope = app.Scope(out var db);
            return await db.SigningRequests.Where(r => r.ItemId == itemId && r.Status == SigningRequestStatus.Waiting)
                .Select(r => r.Id).SingleAsync();
        }

        private static JsonElement Item(JsonElement mine, int order) =>
            mine.GetProperty("clearance").GetProperty("items").EnumerateArray().Single(i => i.GetProperty("signOrder").GetInt32() == order);

        [SqlFact]
        public async Task A_clearance_goes_from_request_through_every_office_in_order_to_a_verifiable_certificate()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            await OpenClearancePeriodAsync(term);
            var (registration, email) = await s.StudentAsync(term);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var cashier = await app.SignedInAsync(Cashier, StaffPassword);

            // Request → approved by the Academic Head → the first office opens, the rest stay locked.
            await JsonAsync(await student.PostAsync("/api/clearance/me/request", null));
            Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync("/api/clearance/me/request", null)).StatusCode);
            var clearanceId = (await GetJsonAsync(student, "/api/clearance/me")).GetProperty("clearance").GetProperty("id").GetGuid();
            await JsonAsync(await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { clearanceId }, action = "approve" }));

            var mine = await GetJsonAsync(student, "/api/clearance/me");
            Assert.Equal("Open", mine.GetProperty("clearance").GetProperty("status").GetString());
            Assert.Equal("Ready", Item(mine, 1).GetProperty("status").GetString());
            Assert.Equal("Locked", Item(mine, 2).GetProperty("status").GetString());
            Assert.Equal(HttpStatusCode.Conflict,
                (await student.PostAsync($"/api/clearance/me/items/{Item(mine, 2).GetProperty("id").GetGuid()}/request-signing", null)).StatusCode);

            // Cashier: a hold with a note creates a deficiency and an email; signing is then blocked.
            var cashierItem = Item(mine, 1).GetProperty("id").GetGuid();
            await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{cashierItem}/request-signing", null));
            var requestId = await WaitingRequestIdAsync(cashierItem);
            await JsonAsync(await cashier.PostAsJsonAsync($"/api/clearance/staff/signing/{requestId}/hold",
                new { message = "Unpaid laboratory fee of PHP 500. Pay at the Cashier.", dueDate = Day(5) }));

            mine = await GetJsonAsync(student, "/api/clearance/me");
            Assert.Equal("OnHold", Item(mine, 1).GetProperty("status").GetString());
            Assert.Contains("laboratory fee", Item(mine, 1).GetProperty("hold").GetProperty("message").GetString());
            var deficiency = mine.GetProperty("deficiencies").EnumerateArray().Single(d => d.GetProperty("status").GetString() == "Open");
            await using (var scope = app.Scope(out var db))
            {
                Assert.True(await db.OutboxEmails.AnyAsync(e => e.DedupeKey == $"clearance-hold:{requestId}"));
            }

            await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{cashierItem}/request-signing", null));
            requestId = await WaitingRequestIdAsync(cashierItem);
            Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsync($"/api/clearance/staff/signing/{requestId}/sign", null)).StatusCode);

            // The student uploads proof; the Cashier accepts it; now the signature goes through.
            var form = new MultipartFormDataContent { { new StringContent("Official receipt 0042"), "note" } };
            var file = new ByteArrayContent(Pdf);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "receipt.pdf");
            await JsonAsync(await student.PostAsync($"/api/clearance/me/deficiencies/{deficiency.GetProperty("id").GetGuid()}/proof", form));
            await JsonAsync(await cashier.PostAsync($"/api/clearance/staff/deficiencies/{deficiency.GetProperty("id").GetGuid()}/accept", null));
            await JsonAsync(await cashier.PostAsync($"/api/clearance/staff/signing/{requestId}/sign", null));

            // Admission → Registrar → Academic Head sign in turn.
            foreach (var (order, account) in new[] { (2, AdmissionOfficer), (3, Registrar), (4, AcademicHead) })
            {
                var signer = await app.SignedInAsync(account, StaffPassword);
                var itemId = Item(await GetJsonAsync(student, "/api/clearance/me"), order).GetProperty("id").GetGuid();
                await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{itemId}/request-signing", null));
                await JsonAsync(await signer.PostAsync($"/api/clearance/staff/signing/{await WaitingRequestIdAsync(itemId)}/sign", null));
            }

            // The School Admin's final approval makes the student Fully Cleared and issues the certificate.
            var admin = await app.SignedInAsync(SchoolAdmin, SchoolAdminPassword);
            var finalItem = Item(await GetJsonAsync(student, "/api/clearance/me"), 5).GetProperty("id").GetGuid();
            await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{finalItem}/request-signing", null));
            var finalRequest = await WaitingRequestIdAsync(finalItem);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/clearance/staff/signing/{finalRequest}/fully-cleared", new { confirm = false })).StatusCode);
            await JsonAsync(await admin.PostAsJsonAsync($"/api/clearance/staff/signing/{finalRequest}/fully-cleared", new { confirm = true }));

            mine = await GetJsonAsync(student, "/api/clearance/me");
            Assert.Equal("FullyCleared", mine.GetProperty("clearance").GetProperty("status").GetString());
            var certificate = mine.GetProperty("certificate");
            var reference = certificate.GetProperty("referenceNo").GetString()!;
            var certificateId = certificate.GetProperty("id").GetGuid();

            var pdf = await student.GetAsync($"/api/clearance/certificates/{certificateId}/pdf");
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);

            // The public QR check needs no sign-in, and fails once the certificate is revoked.
            var anonymous = app.CreateClient();
            Assert.True((await GetJsonAsync(anonymous, $"/api/clearance/verify/{reference}")).GetProperty("valid").GetBoolean());
            await JsonAsync(await admin.PostAsJsonAsync($"/api/clearance/admin/certificates/{certificateId}/revoke", new { reason = "Issued in error during testing." }));
            Assert.False((await GetJsonAsync(anonymous, $"/api/clearance/verify/{reference}")).GetProperty("valid").GetBoolean());

            // Each signature and the revocation are logged with the status before and after (SH-05).
            var signed = Assert.Single(await AuditAsync(Item(mine, 1).GetProperty("id").GetGuid()), a => a.Action == AuditAction.ClearanceSigned);
            Assert.Contains("Status: waiting", signed.OldValue); // signed with "sign several", straight from the queue
            Assert.Contains("Status: signed", signed.NewValue);
            var revoked = Assert.Single(await AuditAsync(certificateId), a => a.Action == AuditAction.ClearanceCertificateRevoked);
            Assert.Contains("Issued in error during testing.", revoked.NewValue);

            // Someone else's certificate is not theirs to download.
            var (_, strangerEmail) = await s.StudentAsync(term);
            var stranger = await app.SignedInAsync(strangerEmail, EnlistmentScenario.StudentPassword);
            Assert.Contains((await stranger.GetAsync($"/api/clearance/certificates/{certificateId}/pdf")).StatusCode,
                new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
            Assert.NotEqual(Guid.Empty, registration.Id);
        }

        [SqlFact]
        public async Task An_unfinished_OJT_holds_the_Academic_Head_office_until_the_OJT_is_completed()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            await OpenClearancePeriodAsync(term);
            var (registration, student) = await OjtStudentAsync(s, term);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);

            await JsonAsync(await student.PostAsync("/api/clearance/me/request", null));
            var clearanceId = (await GetJsonAsync(student, "/api/clearance/me")).GetProperty("clearance").GetProperty("id").GetGuid();
            await JsonAsync(await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { clearanceId }, action = "approve" }));

            var ojtDeficiency = (await GetJsonAsync(student, "/api/clearance/me")).GetProperty("deficiencies").EnumerateArray()
                .Single(d => d.GetProperty("source").GetString() == "Ojt");
            Assert.Equal("Open", ojtDeficiency.GetProperty("status").GetString());
            Assert.False(ojtDeficiency.GetProperty("canUploadProof").GetBoolean());

            // Completing the OJT settles it. Arranged directly: an approved day that meets a small requirement.
            Guid ojtId;
            await GetJsonAsync(student, "/api/ojt/me"); // the student's OJT record is made on first visit
            await using (var scope = app.Scope(out var db))
            {
                ojtId = (await db.StudentOjts.SingleAsync(o => o.StudentRegistrationId == registration.Id)).Id;
            }
            await using (var scope = app.Scope(out var db))
            {
                var placement = new OjtPlacement
                {
                    StudentOjtId = ojtId, PlacementNo = 1, Status = PlacementStatus.Ready, StartDate = InstitutionClock.Today.AddDays(-3),
                    MoaStatus = MoaStatus.Signed, EstablishmentStatus = EstablishmentReview.Confirmed,
                    HostEstablishment = new HostEstablishment { Name = $"Done {Guid.NewGuid():N}"[..18], Address = "Lucap" }
                };
                placement.DutyDays.Add(new DutyDay { WorkDate = InstitutionClock.Today.AddDays(-2), Status = DutyDayStatus.Approved, ApprovedMinutes = 120, Activities = "Work" });
                db.OjtPlacements.Add(placement);
                (await db.StudentOjts.SingleAsync(o => o.Id == ojtId)).RequiredHours = 2;
                await db.SaveChangesAsync();
            }
            await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/students/{ojtId}/complete", new { finalGrade = (string?)null }));

            var after = (await GetJsonAsync(student, "/api/clearance/me")).GetProperty("deficiencies").EnumerateArray()
                .Single(d => d.GetProperty("id").GetGuid() == ojtDeficiency.GetProperty("id").GetGuid());
            Assert.Equal("Settled", after.GetProperty("status").GetString());
        }

        [SqlFact]
        public async Task Only_a_current_signatory_of_an_office_can_work_its_queue()
        {
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var cashier = await app.SignedInAsync(Cashier, StaffPassword);
            var cashierOffice = (await GetJsonAsync(cashier, "/api/clearance/staff/offices")).GetProperty("offices")[0].GetProperty("id").GetGuid();

            Assert.Equal(HttpStatusCode.OK, (await cashier.GetAsync($"/api/clearance/staff/queue?officeId={cashierOffice}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await registrar.GetAsync($"/api/clearance/staff/queue?officeId={cashierOffice}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await registrar.GetAsync("/api/clearance/setup")).StatusCode);
        }
    }
}
