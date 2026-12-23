using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// FR-PUB-01, a schedule is published only constraint-verified: a double-booking already saved (left by
    /// older code, two people placing classes at the same moment, a row written outside the system) stops
    /// finalize and publish, naming the clash, until it is moved apart on the board.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class ScheduleClashTests(SengenAppFactory app)
    {
        private const string AcademicHead = "academichead@stialaminos.local";
        private readonly EnlistmentScenario scenario = new(app);

        /// <summary>A term of its own, with two draft classes in one room at overlapping times on Monday.</summary>
        private async Task<(Semester Term, Guid Later)> ClashingTermAsync(bool finalized)
        {
            var tag = Guid.NewGuid().ToString("N")[..6];
            var term = new Semester
            {
                Name = $"Clash test {tag}", Term = SemesterTerm.SecondSemester,
                StartDate = new DateOnly(2032, 1, 5), EndDate = new DateOnly(2032, 5, 30),
                SchoolYear = new SchoolYear { Name = $"AY clash {tag}", StartDate = new DateOnly(2031, 8, 1), EndDate = new DateOnly(2032, 5, 30) }
            };
            await using (var scope = app.Scope(out var db))
            {
                db.Semesters.Add(term);
                await db.SaveChangesAsync();
            }
            var subjects = await scenario.SubjectsAsync(await scenario.ActiveTermAsync(), 2);
            var first = await scenario.SectionAsync(subjects[0], term, publishedAt: (DayOfWeek.Monday, 8 * 60, 10 * 60));
            var second = await scenario.SectionAsync(subjects[1], term, publishedAt: (DayOfWeek.Monday, 9 * 60, 11 * 60));
            await using (var scope = app.Scope(out var db))
            {
                foreach (var row in await db.ScheduleAssignments.Where(a => a.SemesterId == term.Id).ToListAsync())
                {
                    row.IsPublished = false;
                    row.IsFinalized = finalized;
                }
                await db.SaveChangesAsync();
                var later = await db.ScheduleAssignments.Where(a => a.SectionId == second.Id).Select(a => a.Id).SingleAsync();
                return (term, later);
            }
        }

        private static async Task<string> TextAsync(HttpResponseMessage r) => await r.Content.ReadAsStringAsync();

        [SqlFact]
        public async Task A_double_booked_room_stops_finalize_until_the_class_is_moved()
        {
            var (term, later) = await ClashingTermAsync(finalized: false);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);

            var refused = await head.PostAsync($"/api/scheduling/{term.Id}/finalize", null);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            var message = await TextAsync(refused);
            Assert.Contains("is booked twice on Monday 09:00–10:00", message);
            Assert.Contains("teaches two classes", message); // the same teacher too, as the test rows share one
            await using (var scope = app.Scope(out var db))
            {
                Assert.False(await db.ScheduleAssignments.AnyAsync(a => a.SemesterId == term.Id && a.IsFinalized));
            }

            // Move the later class to Wednesday; the timetable is clean and finalizes.
            await using (var scope = app.Scope(out var db))
            {
                var row = await db.ScheduleAssignments.Include(a => a.TimeSlot).SingleAsync(a => a.Id == later);
                var slot = new TimeSlot { Day = DayOfWeek.Wednesday, StartMinutes = 9 * 60, EndMinutes = 11 * 60, IsAllowable = false };
                db.TimeSlots.Add(slot);
                row.TimeSlot = slot;
                await db.SaveChangesAsync();
            }
            var finalize = await head.PostAsync($"/api/scheduling/{term.Id}/finalize", null);
            Assert.True(finalize.IsSuccessStatusCode, $"{(int)finalize.StatusCode}: {await TextAsync(finalize)}");
        }

        [SqlFact]
        public async Task Generating_refuses_a_block_offered_a_subject_without_its_co_requisite()
        {
            // Checklist AH-05 (FR-SCHED-04): the pair is in the same year and term, and only the
            // dependent subject has a section for the block.
            var tag = Guid.NewGuid().ToString("N")[..6];
            var term = new Semester
            {
                Name = $"Co-requisite test {tag}", Term = SemesterTerm.FirstSemester,
                StartDate = new DateOnly(2033, 8, 1), EndDate = new DateOnly(2033, 12, 20),
                SchoolYear = new SchoolYear { Name = $"AY coreq {tag}", StartDate = new DateOnly(2033, 8, 1), EndDate = new DateOnly(2034, 5, 30) }
            };
            await using (var scope = app.Scope(out var db))
            {
                db.Semesters.Add(term);
                await db.SaveChangesAsync();
            }
            var subjects = await scenario.SubjectsAsync(term, 2, secondRequiresFirst: true);
            var section = await scenario.SectionAsync(subjects[1], term);

            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var response = await head.PostAsJsonAsync("/api/scheduling/generate", new { semesterId = term.Id });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            var reasons = JsonDocument.Parse(await TextAsync(response)).RootElement.GetProperty("reasons").EnumerateArray()
                .Select(r => r.GetString()!).ToList();
            Assert.Contains(reasons, r => r.Contains($"Block {section.CohortKey} is offered {subjects[1].Code} but not its same-term co-requisite {subjects[0].Code}"));
            await using (var scope = app.Scope(out var db))
            {
                Assert.False(await db.ScheduleAssignments.AnyAsync(a => a.SemesterId == term.Id));
            }
        }

        [SqlFact]
        public async Task A_clash_in_a_finalized_draft_stops_publish_and_the_preview_says_why()
        {
            var (term, _) = await ClashingTermAsync(finalized: true);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var preview = JsonDocument.Parse(await TextAsync(await registrar.GetAsync($"/api/publishing/{term.Id}/preview"))).RootElement;
            Assert.Contains("clash", preview.GetProperty("blockedReason").GetString());

            var refused = await registrar.PostAsync($"/api/publishing/{term.Id}/publish", null);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Contains("before you publish", await TextAsync(refused));
            await using var scope = app.Scope(out var db);
            Assert.False(await db.ScheduleAssignments.AnyAsync(a => a.SemesterId == term.Id && a.IsPublished));
            Assert.False(await db.OutboxEmails.AnyAsync(m => m.DedupeKey!.StartsWith($"published:{term.Id}:")));
        }
    }
}
