using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Ojt;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// A faculty member the Academic Head makes OJT Coordinator does the daily work for their own program's
    /// students, sees nobody else's, and decides nothing that is the Academic Head's.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class OjtCoordinatorTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string AcademicHead = "academichead@stialaminos.local";
        private const string List = "/api/ojt/admin/students?status=All";

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private sealed record OnOjt(Guid OjtId, Guid PlacementId, Guid DayId, Guid PhotoId, Guid MedicalId, HttpClient Client);

        /// <summary>A started OJT with a day waiting for review, a journal photo and a medical certificate.</summary>
        private async Task<OnOjt> StudentAsync(ProgramTrack program)
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var (registration, email) = await s.StudentAsync(term);
            await using var scope = app.Scope(out var db);
            (await db.StudentRegistrations.SingleAsync(r => r.Id == registration.Id)).Program = program;
            StoredFile File(string name, bool sensitive) => new()
            {
                FileName = name, ContentType = "image/png", Content = [0x89, 0x50, 0x4E, 0x47], IsSensitive = sensitive, UploadedByUserId = registration.UserId!.Value
            };
            var photo = File("photo.png", false);
            var medical = File("medical.png", true);
            db.StoredFiles.AddRange(photo, medical);
            var day = new DutyDay
            {
                WorkDate = InstitutionClock.Today.AddDays(-2), Status = DutyDayStatus.Submitted, SubmittedAtUtc = DateTime.UtcNow, Activities = "Work",
                Punches = [new DtrPunch { TimeInUtc = DateTime.UtcNow.AddDays(-2).AddHours(-8), TimeOutUtc = DateTime.UtcNow.AddDays(-2) }],
                Images = [new JournalImage { FileId = photo.Id }]
            };
            var placement = new OjtPlacement
            {
                StudentOjt = new StudentOjt { StudentRegistrationId = registration.Id, SemesterId = term.Id, RequiredHours = 320, Status = OjtStatus.InProgress },
                PlacementNo = 1, Status = PlacementStatus.Ready, StartDate = InstitutionClock.Today.AddDays(-7), MoaStatus = MoaStatus.Signed, EstablishmentStatus = EstablishmentReview.Confirmed,
                HostEstablishment = new HostEstablishment { Name = $"Agency {Guid.NewGuid():N}"[..20], Address = "Lucap" },
                DutyDays = [day], Documents = [new OjtDocument { FileId = medical.Id, Type = OjtDocumentType.MedicalCertificate }]
            };
            db.OjtPlacements.Add(placement);
            await db.SaveChangesAsync();
            return new(placement.StudentOjtId, placement.Id, day.Id, photo.Id, medical.Id, await app.SignedInAsync(email, EnlistmentScenario.StudentPassword));
        }

        private async Task<(HttpClient Client, Guid Id, string Email)> FacultyAsync()
        {
            var email = $"coord.{Guid.NewGuid():N}@example.com";
            var user = new User { FirstName = "Cora", LastName = $"Dinator{Guid.NewGuid():N}", Email = email, PasswordHash = string.Empty, Role = UserRole.FacultyMember };
            await using (var scope = app.Scope(out var db))
            {
                // The seeded staff password, so the test does not need the hasher.
                user.PasswordHash = await db.Users.Where(u => u.Email == AcademicHead).Select(u => u.PasswordHash).SingleAsync();
                db.Users.Add(user);
                await db.SaveChangesAsync();
            }
            return (await app.SignedInAsync(email, StaffPassword), user.Id, email);
        }

        private static Task<HttpResponseMessage> AssignAsync(HttpClient client, Guid userId, params string[] programs) =>
            client.PutAsJsonAsync($"/api/ojt/admin/coordinators/{userId}", new { programs });

        [SqlFact]
        public async Task A_coordinator_does_the_daily_work_for_their_program_and_no_other()
        {
            var mine = await StudentAsync(ProgramTrack.HRS);
            var other = await StudentAsync(ProgramTrack.HRA);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var (faculty, id, email) = await FacultyAsync();

            Assert.Equal(HttpStatusCode.Forbidden, (await faculty.GetAsync(List)).StatusCode); // not yet
            await JsonAsync(await AssignAsync(head, id, "HRS"));

            // The page appears in the sidebar, with their own count, and they are told.
            var access = await JsonAsync(await faculty.GetAsync("/api/role-access/mine"));
            Assert.Contains(access.GetProperty("on").EnumerateArray(), p => p.GetString() == "/ojt/monitoring");
            Assert.True((await JsonAsync(await faculty.GetAsync("/api/nav/badges"))).GetProperty("ojtReview").GetInt32() >= 1);
            Assert.Contains("OJT monitoring", (await JsonAsync(await faculty.GetAsync("/api/dashboard/subsystems"))).ToString());
            await using (var scope = app.Scope(out var db))
            {
                Assert.True(await db.Notifications.AnyAsync(n => n.UserId == id && n.Title == "You are an OJT Coordinator"));
                Assert.True(await db.AuditEntries.AnyAsync(a => a.Action == AuditAction.OjtCoordinatorChanged && a.EntityId == id.ToString()));
            }
            Assert.Contains(email, (await JsonAsync(await mine.Client.GetAsync("/api/ojt/me"))).GetProperty("coordinators").ToString());
            Assert.DoesNotContain("Cora Dinator", (await JsonAsync(await other.Client.GetAsync("/api/ojt/me"))).GetProperty("coordinators").ToString());

            // Lists: their program only.
            var listed = await JsonAsync(await faculty.GetAsync(List));
            Assert.Equal("HRS", Assert.Single(listed.GetProperty("coordinates").EnumerateArray()).GetString());
            Assert.All(listed.GetProperty("students").EnumerateArray(), r => Assert.Equal("HRS", r.GetProperty("program").GetString()));
            Assert.Contains(listed.GetProperty("students").EnumerateArray(), r => r.GetProperty("id").GetGuid() == mine.OjtId);
            var attendance = (await JsonAsync(await faculty.GetAsync("/api/ojt/admin/attendance"))).GetProperty("rows").EnumerateArray().ToList();
            Assert.Contains(attendance, r => r.GetProperty("ojtId").GetGuid() == mine.OjtId);
            Assert.All(attendance, r => Assert.Equal("HRS", r.GetProperty("program").GetString()));
            using (var book = new XLWorkbook(await (await faculty.GetAsync("/api/ojt/admin/report")).Content.ReadAsStreamAsync()))
            {
                Assert.All(book.Worksheet(1).RowsUsed().Skip(1).Where(r => !r.Cell(3).IsEmpty()), r => Assert.Equal("HRS", r.Cell(3).GetString()));
            }

            // One student: theirs opens, another program's does not exist for them.
            Assert.False((await JsonAsync(await faculty.GetAsync($"/api/ojt/admin/students/{mine.OjtId}"))).GetProperty("canDecide").GetBoolean());
            Assert.True((await JsonAsync(await head.GetAsync($"/api/ojt/admin/students/{mine.OjtId}"))).GetProperty("canDecide").GetBoolean());
            foreach (var url in new[] { $"students/{other.OjtId}", $"students/{other.OjtId}/journal/pdf", $"students/{other.OjtId}/resume/pdf", $"students/{other.OjtId}/consent/pdf",
                         $"days/{other.DayId}", $"placements/{other.PlacementId}/moa/pdf", $"placements/{other.PlacementId}/endorsement/pdf" })
            {
                Assert.True(HttpStatusCode.NotFound == (await faculty.GetAsync($"/api/ojt/admin/{url}")).StatusCode, url);
            }

            // Duty days: none is approved when one of them is not theirs.
            Task<HttpResponseMessage> Approve(params Guid[] days) => faculty.PostAsJsonAsync("/api/ojt/admin/days/review", new { dayIds = days, action = "approve" });
            Assert.Equal(HttpStatusCode.NotFound, (await Approve(mine.DayId, other.DayId)).StatusCode);
            await JsonAsync(await Approve(mine.DayId));
            await using (var scope = app.Scope(out var db))
            {
                Assert.Equal(DutyDayStatus.Approved, (await db.DutyDays.SingleAsync(d => d.Id == mine.DayId)).Status);
                Assert.Equal(DutyDayStatus.Submitted, (await db.DutyDays.SingleAsync(d => d.Id == other.DayId)).Status);
                var entry = await db.AuditEntries.SingleAsync(a => a.Action == AuditAction.OjtDutyDayReviewed && a.EntityId == mine.DayId.ToString());
                Assert.Equal((id, "FacultyMember"), (entry.ActorUserId!.Value, entry.ActorRole)); // their own name on it, not the Academic Head's
            }

            // Files: journal photos of their program. Medical certificates stay with the Academic Head.
            async Task<HttpStatusCode> FileAsync(Guid file) => (await faculty.GetAsync($"/api/ojt/files/{file}")).StatusCode;
            Assert.Equal(HttpStatusCode.OK, await FileAsync(mine.PhotoId));
            Assert.Equal(HttpStatusCode.NotFound, await FileAsync(mine.MedicalId));
            Assert.Equal(HttpStatusCode.NotFound, await FileAsync(other.PhotoId));
        }

        [SqlFact]
        public async Task What_binds_the_school_stays_with_the_Academic_Head_and_the_assignment_can_end()
        {
            var mine = await StudentAsync(ProgramTrack.HRS);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var (faculty, id, _) = await FacultyAsync();
            await JsonAsync(await AssignAsync(head, id, "HRS", "HRA"));
            await JsonAsync(await faculty.GetAsync($"/api/ojt/admin/students/{mine.OjtId}"));

            foreach (var action in new[] { "moa/generate", "moa/released", "moa/signed", "moa/cancel", "moa/agency/terms/accept", "moa/agency/accept", "moa/agency/return", "ready", "termination-request/decline" })
            {
                Assert.True(HttpStatusCode.Forbidden == (await faculty.PostAsJsonAsync($"/api/ojt/admin/placements/{mine.PlacementId}/{action}", new { })).StatusCode, action);
            }
            var form = new MultipartFormDataContent { { new StringContent("Other"), "reason" }, { new StringContent("No reason at all"), "details" } };
            Assert.Equal(HttpStatusCode.Forbidden, (await faculty.PostAsync($"/api/ojt/admin/placements/{mine.PlacementId}/terminate", form)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await faculty.PostAsJsonAsync($"/api/ojt/admin/students/{mine.OjtId}/complete", new { })).StatusCode);
            foreach (var url in new[] { "/api/ojt/admin/setup", "/api/ojt/admin/papers", "/api/ojt/admin/coordinators", "/api/file-backups", "/api/clearance/requests", "/api/scheduling/board" })
            {
                Assert.True(HttpStatusCode.Forbidden == (await faculty.GetAsync(url)).StatusCode, url);
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await AssignAsync(faculty, id, "ITP")).StatusCode); // not to themselves either

            // Only an active faculty member, and only a real program.
            await using (var scope = app.Scope(out var db))
            {
                var registrar = await db.Users.Where(u => u.Email == "registrar@stialaminos.local").Select(u => u.Id).SingleAsync();
                Assert.Equal(HttpStatusCode.BadRequest, (await AssignAsync(head, registrar, "ITP")).StatusCode);
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await AssignAsync(head, id, "BSIT")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await AssignAsync(head, Guid.NewGuid(), "ITP")).StatusCode);

            await JsonAsync(await AssignAsync(head, id)); // ended: refused at once, and the page is gone
            Assert.Equal(HttpStatusCode.Forbidden, (await faculty.GetAsync(List)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await faculty.GetAsync($"/api/ojt/files/{mine.PhotoId}")).StatusCode);
            Assert.Equal(0, (await JsonAsync(await faculty.GetAsync("/api/role-access/mine"))).GetProperty("on").GetArrayLength());
        }

        /// <summary>An address with no record in it answers with many students at once, so it must filter by <see cref="OjtScope"/> itself.</summary>
        [SqlFact]
        public void Only_lists_that_filter_by_program_are_open_to_coordinators_without_naming_a_record()
        {
            var open = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                .Where(e => e.Metadata.GetMetadata<CoordinatorsTooAttribute>() is not null).Select(e => e.RoutePattern.RawText!).ToList();
            Assert.Equal(17, open.Count);
            // The quick notes are not about any student, so they need no program filter.
            Assert.Equal(["/api/ojt/admin/attendance", "/api/ojt/admin/days/review", "/api/ojt/admin/notes", "/api/ojt/admin/notes", "/api/ojt/admin/report", "/api/ojt/admin/students"],
                open.Where(r => !r.Contains('{')).Select(r => r.TrimEnd('/')).Order());
        }
    }
}
