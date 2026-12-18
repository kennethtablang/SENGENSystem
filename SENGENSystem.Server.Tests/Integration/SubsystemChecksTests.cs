using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;
using Xunit.Abstractions;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// Non-functional checks of OJT Monitoring and Student Clearance: 200 approvals within 10 seconds
    /// (NFR-03), no record opened by changing an ID or an address (NFR-10), and a new office or new
    /// hours without a code change (NFR-12).
    /// </summary>
    [Collection(AppCollection.Name)]
    public class SubsystemChecksTests(SengenAppFactory app, ITestOutputHelper output)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string AcademicHead = "academichead@stialaminos.local";

        /// <summary>Addresses that check the owner themselves, or are public on purpose.</summary>
        private static readonly string[] StudentMayCall =
            ["/api/ojt/me", "/api/ojt/files/", "/api/clearance/me", "/api/clearance/certificates/{id:guid}/pdf", "/api/clearance/verify/"];

        private List<(string Method, string Pattern, bool IsUpload)> Routes() =>
            app.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
                .Select(e => (Pattern: "/" + e.RoutePattern.RawText!.Trim('/'), Methods: e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [],
                    IsUpload: e.Metadata.GetMetadata<IAcceptsMetadata>()?.ContentTypes.Contains("multipart/form-data") == true))
                .Where(e => e.Pattern.StartsWith("/api/ojt") || e.Pattern.StartsWith("/api/clearance"))
                .SelectMany(e => e.Methods.Select(m => (m, e.Pattern, e.IsUpload)))
                .Distinct().ToList();

        private static Task<HttpResponseMessage> CallAsync(HttpClient client, string method, string pattern, bool isUpload)
        {
            var url = Regex.Replace(pattern, @"\{[^}]+\}", m => m.Value.Contains("guid") ? Guid.NewGuid().ToString() : "ITP");
            var request = new HttpRequestMessage(new HttpMethod(method), url);
            if (method is "POST" or "PUT") request.Content = isUpload ? new MultipartFormDataContent { { new StringContent("x"), "details" } } : JsonContent.Create(new { });
            return client.SendAsync(request);
        }

        private async Task<(StudentRegistration Registration, HttpClient Client)> StudentAsync(EnlistmentScenario s, Semester term)
        {
            var (registration, email) = await s.StudentAsync(term);
            return (registration, await app.SignedInAsync(email, EnlistmentScenario.StudentPassword));
        }

        private async Task<Guid> OpenPeriodAsync(Semester term)
        {
            await using var scope = app.Scope(out var db);
            var period = await db.ClearancePeriods.FirstOrDefaultAsync(p => p.SemesterId == term.Id);
            if (period is null) db.ClearancePeriods.Add(period = new ClearancePeriod { SemesterId = term.Id });
            period.OpenDate = InstitutionClock.Today.AddDays(-1);
            period.CloseDate = InstitutionClock.Today.AddDays(30);
            await db.SaveChangesAsync();
            return period.Id;
        }

        [SqlFact]
        public async Task Every_OJT_and_clearance_address_refuses_a_visitor_and_a_student_outside_their_own_pages()
        {
            var s = new EnlistmentScenario(app);
            var (_, student) = await StudentAsync(s, await s.ActiveTermAsync());
            var visitor = app.CreateClient();
            var routes = Routes();
            Assert.True(routes.Count > 60, $"Only {routes.Count} routes were found.");

            var wrong = new List<string>();
            foreach (var (method, pattern, isUpload) in routes)
            {
                if (!pattern.StartsWith("/api/clearance/verify/"))
                {
                    var asVisitor = (await CallAsync(visitor, method, pattern, isUpload)).StatusCode;
                    if (asVisitor != HttpStatusCode.Unauthorized) wrong.Add($"visitor {method} {pattern}: {(int)asVisitor}");
                }
                if (!StudentMayCall.Any(pattern.StartsWith))
                {
                    var asStudent = (await CallAsync(student, method, pattern, isUpload)).StatusCode;
                    if (asStudent != HttpStatusCode.Forbidden) wrong.Add($"student {method} {pattern}: {(int)asStudent}");
                }
            }
            output.WriteLine($"{routes.Count} addresses checked.");
            Assert.Empty(wrong);
        }

        [SqlFact]
        public async Task Another_students_ids_open_and_change_nothing()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var subject = (await s.SubjectsAsync(term, 1))[0];
            var section = await s.SectionAsync(subject, term);
            var (owner, _) = await StudentAsync(s, term);
            var (otherRegistration, other) = await StudentAsync(s, term);
            await s.RequestAsync(owner, section, SlotRequestStatus.Approved);
            await s.RequestAsync(otherRegistration, section, SlotRequestStatus.Approved);
            var periodId = await OpenPeriodAsync(term);

            var file = new StoredFile { FileName = "photo.png", ContentType = "image/png", Content = [1], SizeBytes = 1, UploadedByUserId = owner.UserId!.Value };
            var punch = new DtrPunch { TimeInUtc = DateTime.UtcNow.AddHours(-30), TimeOutUtc = DateTime.UtcNow.AddHours(-26) };
            var image = new JournalImage { FileId = file.Id, Caption = "Mine" };
            var day = new DutyDay { WorkDate = InstitutionClock.Today.AddDays(-2), Activities = "Owner's work", Punches = [punch], Images = [image] };
            Guid itemId, deficiencyId, certificateId;
            await using (var scope = app.Scope(out var db))
            {
                (await db.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
                db.StoredFiles.Add(file);
                db.OjtPlacements.Add(new OjtPlacement
                {
                    StudentOjt = new StudentOjt { StudentRegistrationId = owner.Id, SemesterId = term.Id, RequiredHours = 320, Status = OjtStatus.InProgress },
                    HostEstablishment = new HostEstablishment { Name = $"Agency {Guid.NewGuid():N}", Address = "A", HeadName = "A", HeadTitle = "B", ContactNo = "1" },
                    Status = PlacementStatus.Ready, StartDate = InstitutionClock.Today.AddDays(-5), DutyDays = [day]
                });
                var office = await db.ClearanceOffices.Where(o => o.IsActive).OrderBy(o => o.SignOrder).FirstAsync();
                var item = new ClearanceItem { OfficeId = office.Id, SignOrder = office.SignOrder, Status = ClearanceItemStatus.Ready };
                var clearance = new Domain.Clearance { StudentRegistrationId = owner.Id, PeriodId = periodId, Status = ClearanceStatus.Open, Items = [item] };
                var deficiency = new Deficiency
                {
                    StudentRegistrationId = owner.Id, SemesterId = term.Id, OfficeId = office.Id, Category = "Balance", Details = "Owner's balance"
                };
                var certificate = new ClearanceCertificate { ClearanceId = clearance.Id, ReferenceNo = $"T-{Guid.NewGuid():N}"[..16] };
                db.AddRange(clearance, deficiency, certificate);
                await db.SaveChangesAsync();
                (itemId, deficiencyId, certificateId) = (item.Id, deficiency.Id, certificate.Id);
            }

            static MultipartFormDataContent Upload(params (string Name, string Value)[] fields)
            {
                var form = new MultipartFormDataContent();
                var content = new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray());
                content.Headers.ContentType = new("application/pdf");
                form.Add(content, "file", "x.pdf");
                foreach (var (name, value) in fields) form.Add(new StringContent(value), name);
                return form;
            }

            var why = new { timeIn = "08:00", timeOut = "17:00", reason = "Not my record" };
            var answers = new Dictionary<string, HttpResponseMessage>
            {
                ["open day"] = await other.GetAsync($"/api/ojt/me/days/{day.Id}"),
                ["write journal"] = await other.PutAsJsonAsync($"/api/ojt/me/days/{day.Id}/journal", new { activities = "Changed", reflection = "" }),
                ["send day"] = await other.PostAsync($"/api/ojt/me/days/{day.Id}/submit", null),
                ["add photo"] = await other.PostAsync($"/api/ojt/me/days/{day.Id}/images", Upload(("caption", "x"), ("confirmAllowed", "true"))),
                ["delete photo"] = await other.DeleteAsync($"/api/ojt/me/images/{image.Id}"),
                ["correct time"] = await other.PostAsJsonAsync($"/api/ojt/me/punches/{punch.Id}/correct", why),
                ["remove time"] = await other.PostAsJsonAsync($"/api/ojt/me/punches/{punch.Id}/remove", why),
                ["open photo"] = await other.GetAsync($"/api/ojt/files/{file.Id}"),
                ["request signing"] = await other.PostAsync($"/api/clearance/me/items/{itemId}/request-signing", null),
                ["upload proof"] = await other.PostAsync($"/api/clearance/me/deficiencies/{deficiencyId}/proof", Upload()),
                ["open certificate"] = await other.GetAsync($"/api/clearance/certificates/{certificateId}/pdf")
            };
            Assert.Empty(answers.Where(a => a.Value.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Forbidden))
                .Select(a => $"{a.Key}: {(int)a.Value.StatusCode}"));

            await using var check = app.Scope(out var after);
            Assert.Equal("Owner's work", (await after.DutyDays.SingleAsync(d => d.Id == day.Id)).Activities);
            Assert.True(await after.DtrPunches.AnyAsync(p => p.Id == punch.Id && !p.IsManual));
            Assert.Equal(ClearanceItemStatus.Ready, (await after.ClearanceItems.SingleAsync(i => i.Id == itemId)).Status);
            Assert.Equal(DeficiencyStatus.Open, (await after.Deficiencies.SingleAsync(d => d.Id == deficiencyId)).Status);
        }

        [SqlFact]
        public async Task Two_hundred_clearance_requests_are_approved_within_ten_seconds()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var periodId = await OpenPeriodAsync(term);
            var subject = (await s.SubjectsAsync(term, 1))[0];
            var section = await s.SectionAsync(subject, term);

            var registrations = Enumerable.Range(0, 200).Select(i =>
            {
                var tag = Guid.NewGuid().ToString("N")[..10];
                var email = $"bulk.{tag}@example.test";
                var user = new User { Email = email, FirstName = "BULK", LastName = tag, PasswordHash = "none", Role = UserRole.Student, IsActive = true };
                return new StudentRegistration
                {
                    StudentNumber = $"BK-{tag}", FirstName = "BULK", LastName = tag, Email = email, Program = ProgramTrack.ITP,
                    StudentType = StudentType.NewStudent, Status = RegistrationStatus.Confirmed, IsPreAuthorized = true, YearLevel = 1,
                    SemesterId = term.Id, DateOfBirth = new DateOnly(2007, 5, 5), UserId = user.Id, User = user
                };
            }).ToList();
            var clearances = registrations.Select(r => new Domain.Clearance { StudentRegistrationId = r.Id, PeriodId = periodId }).ToList();
            await using (var scope = app.Scope(out var db))
            {
                (await db.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
                db.AddRange(registrations);
                db.AddRange(clearances);
                // Half are on OJT: their unfinished hours are looked up and posted as they are approved.
                db.AddRange(registrations.Take(100).Select(r => new SlotRequest
                    { StudentRegistrationId = r.Id, SectionId = section.Id, Status = SlotRequestStatus.Approved }));
                await db.SaveChangesAsync();
            }

            try
            {
                var head = await app.SignedInAsync(AcademicHead, StaffPassword);
                var clock = Stopwatch.StartNew();
                var response = await head.PostAsJsonAsync("/api/clearance/requests/decide",
                    new { clearanceIds = clearances.Select(c => c.Id), action = "approve" });
                clock.Stop();
                output.WriteLine($"200 requests approved in {clock.Elapsed.TotalSeconds:0.0} s.");
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());

                await using var scope = app.Scope(out var db);
                var ids = clearances.Select(c => c.Id).ToList();
                Assert.Equal(200, await db.Clearances.CountAsync(c => ids.Contains(c.Id) && c.Status == ClearanceStatus.Open));
                var students = registrations.Select(r => r.Id).ToList();
                Assert.Equal(100, await db.Deficiencies.CountAsync(d => students.Contains(d.StudentRegistrationId) && d.Source == DeficiencySource.Ojt));
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"Took {clock.Elapsed.TotalSeconds:0.0} s.");
            }
            finally
            {
                // The database is shared by the suite: 200 open clearances would skew the counts other tests read.
                await using var scope = app.Scope(out var db);
                var ids = clearances.Select(c => c.Id).ToList();
                await db.Clearances.Where(c => ids.Contains(c.Id)).ExecuteDeleteAsync();
            }
        }

        [SqlFact]
        public async Task A_new_office_and_new_hours_take_effect_without_a_code_change()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var periodId = await OpenPeriodAsync(term);
            var admin = await app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var (registration, student) = await StudentAsync(s, term);
            var name = $"Library {Guid.NewGuid():N}"[..20];

            // Put at the School Admin's own place, it goes right before that office, which still signs last.
            int lastOrder;
            await using (var scope = app.Scope(out var db))
            {
                lastOrder = await db.ClearanceOffices.Where(o => o.Kind == ClearanceOfficeKind.SchoolAdmin && o.IsActive).Select(o => o.SignOrder).SingleAsync();
            }
            var added = await admin.PostAsJsonAsync("/api/clearance/setup/offices", new { name, kind = "Other", signOrder = lastOrder, isActive = true });
            Assert.True(added.IsSuccessStatusCode, await added.Content.ReadAsStringAsync());
            var tooLate = await admin.PostAsJsonAsync("/api/clearance/setup/offices", new { name = name + "2", kind = "Other", signOrder = lastOrder + 2, isActive = true });
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, tooLate.StatusCode);
            await using (var scope = app.Scope(out var db))
            {
                var order = await db.ClearanceOffices.Where(o => o.IsActive).OrderBy(o => o.SignOrder).Select(o => new { o.Name, o.Kind, o.SignOrder }).ToListAsync();
                Assert.Equal(ClearanceOfficeKind.SchoolAdmin, order[^1].Kind);
                Assert.Equal(lastOrder + 1, order[^1].SignOrder);
                Assert.Equal(name, order[^2].Name);
            }
            OjtRequirement? before;
            await using (var scope = app.Scope(out var db))
            {
                before = await db.OjtRequirements.AsNoTracking().FirstOrDefaultAsync(r => r.Program == ProgramTrack.HRS && r.SemesterId == term.Id);
                db.Clearances.Add(new Domain.Clearance { StudentRegistrationId = registration.Id, PeriodId = periodId });
                await db.SaveChangesAsync();
            }
            try
            {
                Guid clearanceId;
                await using (var scope = app.Scope(out var db))
                {
                    clearanceId = await db.Clearances.Where(c => c.StudentRegistrationId == registration.Id).Select(c => c.Id).SingleAsync();
                }
                Assert.True((await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { clearanceId }, action = "approve" })).IsSuccessStatusCode);
                Assert.Contains(name, await student.GetStringAsync("/api/clearance/me"));

                var saved = await head.PutAsJsonAsync("/api/ojt/admin/requirements/HRS", new { requiredHours = 455, maxHoursPerDay = 9, applyToExisting = false });
                Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
                await using var check = app.Scope(out var after);
                var now = await after.OjtRequirements.SingleAsync(r => r.Program == ProgramTrack.HRS && r.SemesterId == term.Id);
                Assert.Equal((455, 9), (now.RequiredHours, now.MaxHoursPerDay));
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                await db.ClearanceOffices.Where(o => o.Name == name).ExecuteUpdateAsync(u => u.SetProperty(o => o.IsActive, false));
                await db.ClearanceOffices.Where(o => o.Kind == ClearanceOfficeKind.SchoolAdmin).ExecuteUpdateAsync(u => u.SetProperty(o => o.SignOrder, lastOrder));
                if (before is null) await db.OjtRequirements.Where(r => r.Program == ProgramTrack.HRS && r.SemesterId == term.Id).ExecuteDeleteAsync();
            }
        }
    }
}
