using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// Generation reads the semester's timetable, runs the engine for a few seconds, then replaces
    /// what it read. Anything done to that timetable in the meantime — a class placed on the board,
    /// a draft published — must make the generate refuse, not be discarded without anyone knowing.
    /// <para>
    /// The window is made deterministic rather than raced: the test holds a schema lock on the
    /// faculty-load table, which generation reads just after taking its snapshot, makes its change on
    /// a second connection while generation waits on that lock, then lets it go.
    /// </para>
    /// </summary>
    [Collection(AppCollection.Name)]
    public class GenerateConcurrencyTests(SengenAppFactory app)
    {
        private const string AcademicHead = "academichead@stialaminos.local";

        [SqlFact]
        public async Task A_class_placed_while_the_engine_runs_makes_the_generate_refuse()
        {
            var (semester, load) = await ScheduleScenario.IsolatedSemesterAsync(app);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);

            Guid placedId = default;
            var response = await GenerateWhileAsync(head, semester, async db =>
            {
                var cohort = await db.ClassSections.SingleAsync(c => c.Id == load.ClassSectionId);
                var subject = await db.Subjects.SingleAsync(s => s.Id == load.SubjectId);
                var section = new Section
                {
                    SubjectId = subject.Id,
                    SemesterId = semester.Id,
                    SectionCode = $"{cohort.ProgramCode}-{cohort.YearLevel}{cohort.SectionName}-{subject.Code}",
                    ProgramCode = cohort.ProgramCode,
                    YearLevel = cohort.YearLevel,
                    Block = cohort.SectionName,
                    Capacity = 40
                };
                var placed = new ScheduleAssignment
                {
                    SemesterId = semester.Id,
                    Section = section,
                    TimeSlot = new TimeSlot { Day = DayOfWeek.Saturday, StartMinutes = 7 * 60, EndMinutes = 10 * 60, IsAllowable = false },
                    RoomId = await db.Rooms.Where(r => r.Kind == RoomKind.LectureRoom).OrderBy(r => r.Name).Select(r => r.Id).FirstAsync(),
                    FacultyProfileId = load.FacultyProfileId,
                    IsManualOverride = true
                };
                db.Sections.Add(section);
                db.ScheduleAssignments.Add(placed);
                await db.SaveChangesAsync();
                placedId = placed.Id;
            });

            await AssertConcurrencyConflictAsync(response);
            await using var check = app.Scope(out var after);
            Assert.True(await after.ScheduleAssignments.AnyAsync(a => a.Id == placedId), "The placed class was deleted.");
        }

        [SqlFact]
        public async Task A_draft_published_while_the_engine_runs_is_not_silently_replaced()
        {
            var (semester, _) = await ScheduleScenario.IsolatedSemesterAsync(app);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var first = await head.PostAsJsonAsync("/api/scheduling/generate", new { semesterId = semester.Id });
            Assert.True(first.StatusCode == HttpStatusCode.OK,
                $"{(int)first.StatusCode}: {await first.Content.ReadAsStringAsync()}");

            // The draft is finalized and published while a second generate is running. That run
            // passed the "already published — confirm first" gate before any of it was published.
            var response = await GenerateWhileAsync(head, semester, async db =>
            {
                foreach (var row in await db.ScheduleAssignments.Where(a => a.SemesterId == semester.Id).ToListAsync())
                {
                    row.IsFinalized = true;
                    row.FinalizedAtUtc = DateTime.UtcNow;
                    row.IsPublished = true;
                }
                await db.SaveChangesAsync();
            });

            await AssertConcurrencyConflictAsync(response);
            await using var check = app.Scope(out var after);
            Assert.True(await after.ScheduleAssignments.AnyAsync(a => a.SemesterId == semester.Id && a.IsPublished),
                "The published timetable was replaced without anyone confirming it.");
        }

        /// <summary>
        /// Starts a generate for the semester, waits until it is parked just after its snapshot,
        /// runs <paramref name="meanwhile"/> on a separate connection, then lets the generate finish.
        /// </summary>
        private async Task<HttpResponseMessage> GenerateWhileAsync(
            HttpClient head, Semester semester, Func<AppDbContext, Task> meanwhile)
        {
            await using var holder = app.Scope(out var lockDb);
            await using var tx = await lockDb.Database.BeginTransactionAsync();
            // A schema change, rolled back at the end: even a row-versioned read waits on it.
            await lockDb.Database.ExecuteSqlRawAsync("ALTER TABLE FacultyLoadAssignments ADD GenerateRaceProbe int NULL");
            var holderSession = await lockDb.Database.SqlQuery<short>($"SELECT @@SPID AS [Value]").SingleAsync();

            var generating = head.PostAsJsonAsync("/api/scheduling/generate", new { semesterId = semester.Id });

            Assert.True(await BlockedOnAsync(holderSession),
                "Generation never waited on the held faculty-load table, so the window could not be opened.");

            await using (var other = app.Scope(out var db))
            {
                await meanwhile(db);
            }
            await tx.RollbackAsync();

            return await generating;
        }

        private static async Task AssertConcurrencyConflictAsync(HttpResponseMessage response)
        {
            Assert.True(response.StatusCode == HttpStatusCode.Conflict,
                $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            Assert.Equal("schedule-concurrency",
                (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reference").GetString());
        }

        /// <summary>Waits (up to 20 s) for some request to be blocked by the given session.</summary>
        private async Task<bool> BlockedOnAsync(short session)
        {
            await using var scope = app.Scope(out var db);
            for (var i = 0; i < 200; i++)
            {
                var blocked = await db.Database.SqlQuery<int>(
                    $"SELECT COUNT(*) AS [Value] FROM sys.dm_exec_requests WHERE blocking_session_id = {session}").SingleAsync();
                if (blocked > 0) return true;
                await Task.Delay(100);
            }
            return false;
        }
    }
}
