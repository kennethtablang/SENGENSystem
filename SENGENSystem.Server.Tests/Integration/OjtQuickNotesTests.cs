using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// OJT reviewers' quick notes: shared by the Academic Head and the OJT Coordinators, one title per box, and
    /// what they returned for several students is offered back. Students and other staff cannot reach them.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class OjtQuickNotesTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string AcademicHead = "academichead@stialaminos.local";

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private async Task<(HttpClient Client, Guid Id)> CoordinatorAsync(HttpClient head, string program = "ITP")
        {
            var user = new User { FirstName = "Nora", LastName = $"Notes{Guid.NewGuid():N}"[..14], Email = $"notes.{Guid.NewGuid():N}@example.com", PasswordHash = string.Empty, Role = UserRole.FacultyMember };
            await using (var scope = app.Scope(out var db))
            {
                user.PasswordHash = await db.Users.Where(u => u.Email == AcademicHead).Select(u => u.PasswordHash).SingleAsync();
                db.Users.Add(user);
                await db.SaveChangesAsync();
            }
            await JsonAsync(await head.PutAsJsonAsync($"/api/ojt/admin/coordinators/{user.Id}", new { programs = new[] { program } }));
            return (await app.SignedInAsync(user.Email, StaffPassword), user.Id);
        }

        [SqlFact]
        public async Task Reviewers_share_quick_notes_and_a_coordinator_deletes_only_their_own()
        {
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var (coordinator, _) = await CoordinatorAsync(head);
            var tag = Guid.NewGuid().ToString("N")[..8];
            Task<HttpResponseMessage> Save(HttpClient who, string use, string title) =>
                who.PostAsJsonAsync("/api/ojt/admin/notes", new { use, title, message = $"Please add the agency stamp {tag}." });

            await JsonAsync(await Save(head, "ReturnDay", $"Head {tag}"));
            await JsonAsync(await Save(coordinator, "ReturnDay", $"Coord {tag}"));
            Assert.Equal(HttpStatusCode.BadRequest, (await Save(coordinator, "ReturnDay", $"Head {tag}")).StatusCode); // same title, same box
            await JsonAsync(await Save(coordinator, "ReturnMoa", $"Head {tag}")); // another box may reuse it
            Assert.Equal(HttpStatusCode.BadRequest, (await Save(head, "Lunch", $"Odd {tag}")).StatusCode);

            var notes = (await JsonAsync(await coordinator.GetAsync("/api/ojt/admin/notes"))).GetProperty("notes").EnumerateArray()
                .Where(n => n.GetProperty("title").GetString()!.EndsWith(tag)).ToList();
            Assert.Equal(3, notes.Count); // the coordinator sees the head's note too
            Guid Id(string title, string use) => notes.Single(n => n.GetProperty("title").GetString() == title && n.GetProperty("use").GetString() == use).GetProperty("id").GetGuid();

            Assert.Equal(HttpStatusCode.BadRequest, (await coordinator.DeleteAsync($"/api/ojt/admin/notes/{Id($"Head {tag}", "ReturnDay")}")).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await coordinator.DeleteAsync($"/api/ojt/admin/notes/{Id($"Coord {tag}", "ReturnDay")}")).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await head.DeleteAsync($"/api/ojt/admin/notes/{Id($"Head {tag}", "ReturnMoa")}")).StatusCode);

            var registrar = await app.SignedInAsync("registrar@stialaminos.local", StaffPassword);
            Assert.Equal(HttpStatusCode.Forbidden, (await registrar.GetAsync("/api/ojt/admin/notes")).StatusCode);
        }

        [SqlFact]
        public async Task A_remark_returned_to_two_students_is_offered_and_one_for_a_single_student_is_not()
        {
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var tag = Guid.NewGuid().ToString("N")[..8];
            var shared = $"Your journal needs the agency coordinator's initials {tag}.";
            var lone = $"Only for one student {tag}.";
            var program = ProgramTrack.ITP;
            await using (var scope = app.Scope(out var db))
            {
                var s = new EnlistmentScenario(app);
                var term = await s.ActiveTermAsync();
                var agency = new HostEstablishment { Name = $"Agency {tag}", Address = "Lucap" }; // one agency, several students
                foreach (var text in new[] { shared, shared, lone })
                {
                    var (registration, _) = await s.StudentAsync(term);
                    program = registration.Program;
                    db.OjtPlacements.Add(new OjtPlacement
                    {
                        StudentOjt = new StudentOjt { StudentRegistrationId = registration.Id, SemesterId = term.Id, RequiredHours = 320, Status = OjtStatus.InProgress },
                        Status = PlacementStatus.Ready, StartDate = Common.InstitutionClock.Today.AddDays(-10),
                        HostEstablishment = agency,
                        DutyDays = [new DutyDay { WorkDate = Common.InstitutionClock.Today.AddDays(-2), Status = DutyDayStatus.Returned, Remarks = text, ReviewedAtUtc = DateTime.UtcNow }]
                    });
                }
                await db.SaveChangesAsync();
            }

            var recent = (await JsonAsync(await head.GetAsync("/api/ojt/admin/notes"))).GetProperty("recent").EnumerateArray().ToList();
            var offered = Assert.Single(recent, n => n.GetProperty("message").GetString() == shared);
            Assert.Equal(("ReturnDay", 2), (offered.GetProperty("use").GetString(), offered.GetProperty("times").GetInt32()));
            Assert.DoesNotContain(recent, n => n.GetProperty("message").GetString() == lone);

            // A coordinator is offered what was written for their own programs' students only.
            var other = Enum.GetValues<ProgramTrack>().First(p => p != program).ToString();
            var (outside, _) = await CoordinatorAsync(head, other);
            Assert.DoesNotContain(shared, (await JsonAsync(await outside.GetAsync("/api/ojt/admin/notes"))).GetRawText());
            var (inside, _) = await CoordinatorAsync(head, program.ToString());
            Assert.Contains((await JsonAsync(await inside.GetAsync("/api/ojt/admin/notes"))).GetProperty("recent").EnumerateArray(),
                n => n.GetProperty("message").GetString() == shared);
        }
    }
}
