using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>Refusals the two flow tests do not reach: hours not set, impossible times, file types, a closed period, and the queue lock.</summary>
    [Collection(AppCollection.Name)]
    public class OjtAndClearanceRulesTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private static readonly byte[] Pdf = "%PDF-1.4\n% test\n%%EOF"u8.ToArray();

        private static string Day(int offset) => InstitutionClock.Today.AddDays(offset).ToString("yyyy-MM-dd");

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static async Task RefusedAsync(HttpStatusCode status, string because, HttpResponseMessage response)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Contains(because, await response.Content.ReadAsStringAsync());
        }

        /// <summary>A student with a placement whose MOA is signed; started ten days ago, or still waiting to be marked ready.</summary>
        private async Task<(HttpClient Client, Guid PlacementId, ProgramTrack Program, Guid TermId)> PlacedStudentAsync(bool started)
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var subject = (await s.SubjectsAsync(term, 1))[0];
            var section = await s.SectionAsync(subject, term);
            var (registration, email) = await s.StudentAsync(term);
            await s.RequestAsync(registration, section, SlotRequestStatus.Approved);
            var placement = new OjtPlacement
            {
                StudentOjt = new StudentOjt
                {
                    StudentRegistrationId = registration.Id, SemesterId = term.Id, RequiredHours = started ? 320 : 0,
                    Status = started ? OjtStatus.InProgress : OjtStatus.NotStarted
                },
                HostEstablishment = new HostEstablishment { Name = $"Agency {Guid.NewGuid():N}", Address = "Alaminos City", HeadName = "A", HeadTitle = "B", ContactNo = "1" },
                EstablishmentStatus = EstablishmentReview.Confirmed,
                MoaStatus = MoaStatus.Signed,
                Status = started ? PlacementStatus.Ready : PlacementStatus.Preparing,
                StartDate = started ? InstitutionClock.Today.AddDays(-10) : null
            };
            await using var scope = app.Scope(out var db);
            (await db.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
            db.OjtPlacements.Add(placement);
            await db.SaveChangesAsync();
            return (await app.SignedInAsync(email, EnlistmentScenario.StudentPassword), placement.Id, registration.Program, term.Id);
        }

        [SqlFact]
        public async Task No_student_starts_OJT_until_the_programs_hours_are_set()
        {
            var (student, placementId, program, termId) = await PlacedStudentAsync(started: false);
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            Task<HttpResponseMessage> ReadyAsync() => head.PostAsJsonAsync($"/api/ojt/admin/placements/{placementId}/ready", new { startDate = Day(0) });

            List<OjtRequirement> set;
            await using (var scope = app.Scope(out var db))
            {
                set = await db.OjtRequirements.AsNoTracking().Where(r => r.Program == program && r.SemesterId == termId).ToListAsync();
                await db.OjtRequirements.Where(r => r.Program == program && r.SemesterId == termId).ExecuteDeleteAsync();
            }
            try
            {
                await RefusedAsync(HttpStatusCode.Conflict, "Set the required OJT hours", await ReadyAsync());
                Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync("/api/ojt/me/time-in", null)).StatusCode);

                await JsonAsync(await head.PutAsJsonAsync($"/api/ojt/admin/requirements/{program}", new { requiredHours = 300, maxHoursPerDay = 8, applyToExisting = false }));
                await JsonAsync(await ReadyAsync());
                await JsonAsync(await student.PostAsync("/api/ojt/me/time-in", null));
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                await db.OjtRequirements.Where(r => r.Program == program && r.SemesterId == termId).ExecuteDeleteAsync();
                db.OjtRequirements.AddRange(set);
                await db.SaveChangesAsync();
            }
        }

        [SqlFact]
        public async Task Typed_times_that_overlap_are_in_the_future_or_before_the_start_are_refused()
        {
            var (student, _, _, _) = await PlacedStudentAsync(started: true);
            Task<HttpResponseMessage> TypeAsync(int day, string timeIn, string timeOut) => student.PostAsJsonAsync("/api/ojt/me/manual-time",
                new { date = Day(day), timeIn, timeOut, reason = "The phone was out of battery." });

            await JsonAsync(await TypeAsync(-3, "08:00", "12:00"));
            await RefusedAsync(HttpStatusCode.BadRequest, "overlaps", await TypeAsync(-3, "11:00", "15:00"));
            await JsonAsync(await TypeAsync(-3, "12:00", "15:00"));
            Assert.Equal(HttpStatusCode.BadRequest, (await TypeAsync(1, "08:00", "12:00")).StatusCode);
            await RefusedAsync(HttpStatusCode.BadRequest, "before your start date", await TypeAsync(-11, "08:00", "12:00"));
        }

        [SqlFact]
        public async Task After_a_termination_the_next_agency_repeats_every_step_and_the_approved_hours_stay()
        {
            var (student, firstId, _, _) = await PlacedStudentAsync(started: true);
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            async Task<JsonElement> MeAsync() => await JsonAsync(await student.GetAsync("/api/ojt/me"));
            async Task TimeInRefusedAsync() => Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync("/api/ojt/me/time-in", null)).StatusCode);
            Task<HttpResponseMessage> HeadAsync(Guid id, string step, object? body = null) => head.PostAsJsonAsync($"/api/ojt/admin/placements/{id}/{step}", body ?? new { });

            await JsonAsync(await student.PostAsJsonAsync("/api/ojt/me/manual-time", new { date = Day(-3), timeIn = "08:00", timeOut = "14:00", reason = "The phone was out of battery." }));
            var dayId = (await MeAsync()).GetProperty("days")[0].GetProperty("day").GetProperty("id").GetGuid();
            await JsonAsync(await student.PutAsJsonAsync($"/api/ojt/me/days/{dayId}/journal", new { activities = "Encoded the stock records.", reflection = "Learned to check twice." }));
            await JsonAsync(await student.PostAsync($"/api/ojt/me/days/{dayId}/submit", null));
            await JsonAsync(await head.PostAsync($"/api/ojt/admin/placements/{firstId}/terminate", new MultipartFormDataContent
            {
                { new StringContent(nameof(TerminationReason.AgencyClosedOrStopped)), "reason" },
                { new StringContent("The office closed."), "details" },
                { new StringContent(Day(-1)), "lastDutyDate" }
            }));
            await TimeInRefusedAsync();
            // A day already sent can still be approved after the agency ended.
            await JsonAsync(await head.PostAsJsonAsync("/api/ojt/admin/days/review", new { dayIds = new[] { dayId }, action = "approve" }));

            await JsonAsync(await student.PutAsJsonAsync("/api/ojt/me/establishment", new
            {
                name = $"Agency {Guid.NewGuid():N}", address = "Alaminos City", headName = "Ana Cruz", headTitle = "Manager", contactNo = "0917 000 0000",
                supervisorName = "", supervisorContact = "", submit = true
            }));
            var nextId = (await MeAsync()).GetProperty("live").GetProperty("id").GetGuid();
            Assert.NotEqual(firstId, nextId);
            await TimeInRefusedAsync();
            Assert.Equal(HttpStatusCode.Conflict, (await HeadAsync(nextId, "ready", new { startDate = Day(0) })).StatusCode); // no MOA yet
            await JsonAsync(await HeadAsync(nextId, "establishment", new { action = "confirm" }));
            Assert.True((await head.PostAsync($"/api/ojt/admin/placements/{nextId}/moa/generate", null)).IsSuccessStatusCode);
            await JsonAsync(await head.PostAsync($"/api/ojt/admin/placements/{nextId}/moa/released", null));
            await JsonAsync(await HeadAsync(nextId, "moa/signed", new { signedOn = Day(0) }));
            await TimeInRefusedAsync();
            await JsonAsync(await HeadAsync(nextId, "ready", new { startDate = Day(0) }));
            await JsonAsync(await student.PostAsync("/api/ojt/me/time-in", null));

            var me = await MeAsync();
            Assert.Equal(6, me.GetProperty("hours").GetProperty("approvedHours").GetDouble());
            Assert.Equal(["Terminated", "Ready"], me.GetProperty("placements").EnumerateArray().Select(p => p.GetProperty("status").GetString()));
        }

        [SqlFact]
        public async Task An_entry_takes_five_pictures_and_refuses_the_sixth()
        {
            var (student, _, _, _) = await PlacedStudentAsync(started: true);
            await JsonAsync(await student.PostAsJsonAsync("/api/ojt/me/manual-time", new { date = Day(-3), timeIn = "08:00", timeOut = "12:00", reason = "The phone was out of battery." }));
            var dayId = (await JsonAsync(await student.GetAsync("/api/ojt/me"))).GetProperty("days")[0].GetProperty("day").GetProperty("id").GetGuid();
            async Task<HttpResponseMessage> AttachAsync(byte[] content) => await student.PostAsync($"/api/ojt/me/days/{dayId}/images", new MultipartFormDataContent
            {
                { new StringContent("Cabling"), "caption" }, { new StringContent("true"), "confirmAllowed" }, { new ByteArrayContent(content), "file", "work.png" }
            });
            byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0];

            Assert.Equal(HttpStatusCode.BadRequest, (await AttachAsync(Pdf)).StatusCode);
            for (var i = 0; i < 5; i++) await JsonAsync(await AttachAsync(png));
            await RefusedAsync(HttpStatusCode.Conflict, "at most 5", await AttachAsync(png));
        }

        [SqlFact]
        public async Task Only_real_PDF_JPG_and_PNG_files_are_taken()
        {
            var (student, _, _, _) = await PlacedStudentAsync(started: true);
            async Task<HttpResponseMessage> UploadAsync(string name, string type, byte[] content)
            {
                var file = new ByteArrayContent(content);
                file.Headers.ContentType = new MediaTypeHeaderValue(type);
                return await student.PostAsync("/api/ojt/me/documents", new MultipartFormDataContent
                {
                    { new StringContent(nameof(OjtDocumentType.SignedDtr)), "type" },
                    { new StringContent(Day(0)[..7]), "coverMonth" },
                    { file, "file", name }
                });
            }

            Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync("notes.txt", "text/plain", "hello"u8.ToArray())).StatusCode);
            // The content decides, not the name: a program renamed to .pdf is still refused.
            Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync("dtr.pdf", "application/pdf", "MZ this is a program"u8.ToArray())).StatusCode);
            await JsonAsync(await UploadAsync("dtr.pdf", "application/pdf", Pdf));
        }

        [SqlFact]
        public async Task The_audit_trail_pages_newest_first_without_repeating_or_losing_an_entry()
        {
            var admin = await app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");
            var marker = $"paging {Guid.NewGuid():N}";
            var at = DateTime.UtcNow;
            await using (var scope = app.Scope(out var db))
            {
                // Five entries share one moment, as one save with several entries does.
                db.AuditEntries.AddRange(Enumerable.Range(0, 12).Select(i => new AuditEntry
                {
                    Action = AuditAction.OjtMarkedReady, ActorName = "Test", ActorRole = "Test", Summary = $"{marker} {i:00}",
                    OldValue = new string('o', 900), NewValue = $"new {i}", OccurredAtUtc = at.AddSeconds(Math.Max(0, i - 4))
                }));
                await db.SaveChangesAsync();
            }

            foreach (var order in new[] { "", "&sort=occurredatutc&dir=desc", "&sort=occurredatutc&dir=asc", "&sort=summary&dir=asc" })
            {
                var seen = new List<(string Summary, DateTimeOffset At)>();
                for (var page = 1; page <= 3; page++)
                {
                    var body = await JsonAsync(await admin.GetAsync($"/api/audit?search={Uri.EscapeDataString(marker)}&pageSize=5&page={page}{order}"));
                    Assert.Equal(12, body.GetProperty("total").GetInt32());
                    seen.AddRange(body.GetProperty("entries").EnumerateArray().Select(e =>
                    {
                        Assert.Equal(900, e.GetProperty("oldValue").GetString()!.Length);
                        return (e.GetProperty("summary").GetString()!, e.GetProperty("occurredAtUtc").GetDateTimeOffset());
                    }));
                }
                Assert.Equal(12, seen.Select(x => x.Summary).Distinct().Count());
                var times = seen.Select(x => x.At).ToList();
                if (order.Contains("summary")) Assert.Equal(seen.Select(x => x.Summary).Order(), seen.Select(x => x.Summary));
                else Assert.Equal(order.Contains("asc") ? times.Order() : times.OrderDescending(), times);
            }
        }

        [SqlFact]
        public async Task A_clearance_can_only_be_requested_while_the_period_is_open()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var (_, email) = await s.StudentAsync(term);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);

            await SetPeriodAsync(term, -20, -1);
            await RefusedAsync(HttpStatusCode.Conflict, "not open", await student.PostAsync("/api/clearance/me/request", null));
            await SetPeriodAsync(term, 1, 20);
            await RefusedAsync(HttpStatusCode.Conflict, "not open", await student.PostAsync("/api/clearance/me/request", null));
            await SetPeriodAsync(term, 0, 0);
            await JsonAsync(await student.PostAsync("/api/clearance/me/request", null));
            await SetPeriodAsync(term, -1, 30);
        }

        private async Task SetPeriodAsync(Semester term, int opens, int closes)
        {
            await using var scope = app.Scope(out var db);
            var period = await db.ClearancePeriods.FirstOrDefaultAsync(p => p.SemesterId == term.Id);
            if (period is null) db.ClearancePeriods.Add(period = new ClearancePeriod { SemesterId = term.Id });
            period.OpenDate = InstitutionClock.Today.AddDays(opens);
            period.CloseDate = InstitutionClock.Today.AddDays(closes);
            await db.SaveChangesAsync();
        }

        [SqlFact]
        public async Task Reversing_a_signature_ends_the_turn_at_a_later_office_and_no_one_decides_their_own_clearance()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            await SetPeriodAsync(term, -1, 30);
            var (registration, email) = await s.StudentAsync(term);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            var admin = await app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");
            HttpClient[] offices = [await app.SignedInAsync("cashier@stialaminos.local", StaffPassword),
                await app.SignedInAsync("admissionofficer@stialaminos.local", StaffPassword), await app.SignedInAsync("registrar@stialaminos.local", StaffPassword)];
            Task<HttpResponseMessage> DecideAsync(Guid id) => head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { id }, action = "approve" });
            Task<HttpResponseMessage> AdminAsync(Guid itemId, string action) => admin.PostAsJsonAsync($"/api/clearance/admin/items/{itemId}/{action}", new { reason = "Signed by mistake." });
            async Task LinkAsync(string? staffEmail)
            {
                await using var scope = app.Scope(out var db);
                var userId = staffEmail is null ? registration.UserId : await db.Users.Where(u => u.Email == staffEmail).Select(u => (Guid?)u.Id).SingleAsync();
                await db.StudentRegistrations.Where(r => r.Id == registration.Id).ExecuteUpdateAsync(u => u.SetProperty(r => r.UserId, userId));
            }

            await JsonAsync(await student.PostAsync("/api/clearance/me/request", null));
            var clearanceId = (await JsonAsync(await student.GetAsync("/api/clearance/me"))).GetProperty("clearance").GetProperty("id").GetGuid();
            try
            {
                await LinkAsync("academichead@stialaminos.local");
                await RefusedAsync(HttpStatusCode.Conflict, "your own clearance", await DecideAsync(clearanceId));
            }
            finally
            {
                await LinkAsync(null);
            }
            await JsonAsync(await DecideAsync(clearanceId));

            List<Guid> items;
            await using (var scope = app.Scope(out var db))
            {
                items = await db.ClearanceItems.Where(i => i.ClearanceId == clearanceId).OrderBy(i => i.SignOrder).Select(i => i.Id).ToListAsync();
            }
            async Task<Guid> AskAsync(int n)
            {
                await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{items[n]}/request-signing", null));
                await using var scope = app.Scope(out var db);
                return await db.SigningRequests.Where(r => r.ItemId == items[n] && r.Status == SigningRequestStatus.Waiting).Select(r => r.Id).SingleAsync();
            }
            Task<HttpResponseMessage> SignAsync(int n, Guid requestId) => offices[n].PostAsync($"/api/clearance/staff/signing/{requestId}/sign", null);
            for (var n = 0; n < 2; n++) await JsonAsync(await SignAsync(n, await AskAsync(n)));
            var atRegistrar = await AskAsync(2);

            try
            {
                await LinkAsync("admin@stialaminos.local");
                await RefusedAsync(HttpStatusCode.Conflict, "your own clearance", await AdminAsync(items[0], "reverse"));
                await RefusedAsync(HttpStatusCode.Conflict, "your own clearance", await AdminAsync(items[2], "waive"));
            }
            finally
            {
                await LinkAsync(null);
            }

            // The Cashier's signature is reversed while the student waits at the Registrar.
            await JsonAsync(await AdminAsync(items[0], "reverse"));
            Assert.Equal(HttpStatusCode.Conflict, (await SignAsync(2, atRegistrar)).StatusCode);
            await using (var scope = app.Scope(out var db))
            {
                Assert.Equal([ClearanceItemStatus.Ready, ClearanceItemStatus.Locked, ClearanceItemStatus.Locked],
                    await db.ClearanceItems.Where(i => i.ClearanceId == clearanceId).OrderBy(i => i.SignOrder).Take(3).Select(i => i.Status).ToListAsync());
                var id = items[0].ToString();
                var entry = await db.AuditEntries.SingleAsync(a => a.EntityId == id && a.Action == AuditAction.ClearanceSignOffReversed);
                Assert.Contains("Cashier, Admission Office", entry.Summary);

                // Even a request left open by an older version cannot be signed out of order.
                await db.SigningRequests.Where(r => r.Id == atRegistrar).ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, SigningRequestStatus.Waiting));
            }
            await RefusedAsync(HttpStatusCode.Conflict, "earlier office", await SignAsync(2, atRegistrar));
            await using (var scope = app.Scope(out var db))
            {
                await db.SigningRequests.Where(r => r.Id == atRegistrar).ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, SigningRequestStatus.Cancelled));
            }

            // The student goes through the offices again, in order.
            for (var n = 0; n < 3; n++) await JsonAsync(await SignAsync(n, await AskAsync(n)));
        }

        [SqlFact]
        public async Task A_substitute_signs_only_on_their_dates_and_two_signatories_never_get_the_same_student()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            await SetPeriodAsync(term, -1, 30);
            var (_, email) = await s.StudentAsync(term);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            var cashier = await app.SignedInAsync("cashier@stialaminos.local", StaffPassword);
            var registrar = await app.SignedInAsync("registrar@stialaminos.local", StaffPassword);
            var admin = await app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");

            await JsonAsync(await student.PostAsync("/api/clearance/me/request", null));
            var requested = (await JsonAsync(await student.GetAsync("/api/clearance/me"))).GetProperty("clearance");
            Assert.Equal(0, requested.GetProperty("items").GetArrayLength()); // nothing to sign before the Academic Head approves
            var clearanceId = requested.GetProperty("id").GetGuid();
            await JsonAsync(await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { clearanceId }, action = "approve" }));
            Guid officeId, registrarId, itemId, requestId;
            await using (var scope = app.Scope(out var db))
            {
                officeId = await db.ClearanceOffices.Where(o => o.Kind == ClearanceOfficeKind.Cashier && o.IsActive).Select(o => o.Id).SingleAsync();
                registrarId = await db.Users.Where(u => u.Email == "registrar@stialaminos.local").Select(u => u.Id).SingleAsync();
                itemId = await db.ClearanceItems.Where(i => i.ClearanceId == clearanceId && i.OfficeId == officeId).Select(i => i.Id).SingleAsync();
            }
            await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{itemId}/request-signing", null));
            await using (var scope = app.Scope(out var db))
            {
                requestId = await db.SigningRequests.Where(r => r.ItemId == itemId).Select(r => r.Id).SingleAsync();
            }

            Task<HttpResponseMessage> SubstituteAsync(string? from, string? to) => admin.PostAsJsonAsync("/api/clearance/setup/signatories",
                new { officeId, userId = registrarId, validFrom = from, validTo = to, isSubstitute = true });
            Task<HttpResponseMessage> ActAsync(HttpClient who, string action) => who.PostAsync($"/api/clearance/staff/signing/{requestId}/{action}", null);
            try
            {
                await RefusedAsync(HttpStatusCode.BadRequest, "Write a note",
                    await cashier.PostAsJsonAsync($"/api/clearance/staff/signing/{requestId}/hold", new { message = " ", dueDate = Day(5) }));
                await RefusedAsync(HttpStatusCode.BadRequest, "start and an end date", await SubstituteAsync(null, null));
                await JsonAsync(await SubstituteAsync(Day(-9), Day(-1)));
                Assert.Equal(HttpStatusCode.Forbidden, (await ActAsync(registrar, "open")).StatusCode);
                await JsonAsync(await SubstituteAsync(Day(0), Day(1)));

                // Pressed together, again and again: one gets the student and the other is told so.
                for (var round = 0; round < 8; round++)
                {
                    var both = await Task.WhenAll(ActAsync(cashier, "open"), ActAsync(registrar, "open"));
                    Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], both.Select(r => r.StatusCode).Order());
                    var (winner, loser) = both[0].IsSuccessStatusCode ? (cashier, registrar) : (registrar, cashier);
                    Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(loser, "sign")).StatusCode);
                    await JsonAsync(await ActAsync(winner, "release"));
                }

                var signed = await Task.WhenAll(ActAsync(cashier, "sign"), ActAsync(registrar, "sign"));
                Assert.Single(signed, r => r.IsSuccessStatusCode);
                await using var check = app.Scope(out var after);
                Assert.Equal(1, await after.AuditEntries.CountAsync(a => a.EntityId == itemId.ToString() && a.Action == AuditAction.ClearanceSigned));
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                await db.ClearanceSignatories.Where(x => x.UserId == registrarId && x.OfficeId == officeId).ExecuteDeleteAsync();
            }
        }
    }
}
