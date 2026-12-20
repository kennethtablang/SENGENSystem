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
    /// What a student is told to take (FR-ENL-24) and whether they are regular or irregular (FR-ENL-25). Each test
    /// has a curriculum of its own, tied to the student's entry year, so subjects of other tests never join the list.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class RecommendedSubjectsTests(SengenAppFactory app)
    {
        private static readonly (DayOfWeek, int, int) Monday8To10 = (DayOfWeek.Monday, 8 * 60, 10 * 60);
        private static readonly (DayOfWeek, int, int) Monday9To11 = (DayOfWeek.Monday, 9 * 60, 11 * 60);
        private static readonly (DayOfWeek, int, int) Tuesday8To10 = (DayOfWeek.Tuesday, 8 * 60, 10 * 60);
        private static readonly (DayOfWeek, int, int) Friday8To10 = (DayOfWeek.Friday, 8 * 60, 10 * 60);

        private readonly EnlistmentScenario scenario = new(app);

        private sealed record World(Semester Term, Semester Entry, Curriculum Curriculum, StudentRegistration Student, HttpClient Client);

        private async Task<World> WorldAsync(int yearLevel, StudentType type = StudentType.NewStudent)
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term);
            var tag = Guid.NewGuid().ToString("N")[..6];
            var year = new SchoolYear { Name = $"Entry {tag}", StartDate = new DateOnly(2020, 6, 1), EndDate = new DateOnly(2021, 5, 31) };
            var entry = new Semester
            {
                Name = $"Entry term {tag}", SchoolYearId = year.Id, Term = term.Term,
                StartDate = new DateOnly(2020, 6, 1), EndDate = new DateOnly(2020, 10, 31)
            };
            var curriculum = new Curriculum { ProgramCode = nameof(ProgramTrack.ITP), ProgramName = "ITP of its own", IsActive = false };
            await using (var scope = app.Scope(out var db))
            {
                db.AddRange(year, entry, curriculum);
                db.CurriculumSchoolYears.Add(new CurriculumSchoolYear { CurriculumId = curriculum.Id, SchoolYearId = year.Id });
                var saved = await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id);
                (saved.SemesterId, saved.YearLevel, saved.StudentType) = (entry.Id, yearLevel, type);
                await db.SaveChangesAsync();
            }
            return new(term, entry, curriculum, student, await app.SignedInAsync(email, StudentPassword));
        }

        private async Task<Subject> SubjectAsync(World world, string name, int year, Subject? needs = null)
        {
            await using var scope = app.Scope(out var db);
            var subject = new Subject
            {
                CurriculumId = world.Curriculum.Id, ProgramCode = world.Curriculum.ProgramCode, Code = $"{name}{Guid.NewGuid().ToString("N")[..5]}",
                Title = name, Units = 3, Hours = 3, LectureHours = 3, YearLevel = year, Term = world.Term.Term
            };
            db.Subjects.Add(subject);
            if (needs is not null) db.SubjectPrerequisites.Add(new SubjectPrerequisite { SubjectId = subject.Id, PrerequisiteSubjectId = needs.Id });
            await db.SaveChangesAsync();
            return subject;
        }

        private async Task<Section> ClassAsync(World world, Subject subject, (DayOfWeek, int, int) at, string block, int year, int capacity = 40)
        {
            var section = await scenario.SectionAsync(subject, world.Term, capacity, at);
            await using var scope = app.Scope(out var db);
            var saved = await db.Sections.SingleAsync(s => s.Id == section.Id);
            (saved.Block, saved.YearLevel) = (block, year);
            await db.SaveChangesAsync();
            return section;
        }

        private static async Task<JsonElement> OkAsync(HttpResponseMessage response)
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {body}");
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.Clone();
        }

        private static async Task<JsonElement> RecommendedAsync(World world, string? block = null) =>
            (await OkAsync(await world.Client.GetAsync($"/api/enlistment/recommended{(block is null ? "" : $"?block={block}")}"))).GetProperty("recommendation");

        private static JsonElement Of(JsonElement recommendation, Subject subject) =>
            recommendation.GetProperty("subjects").EnumerateArray().Single(s => s.GetProperty("code").GetString() == subject.Code);

        private static string Status(JsonElement recommendation, Subject subject) => Of(recommendation, subject).GetProperty("status").GetString()!;

        private static Guid ClassOf(JsonElement recommendation, Subject subject) =>
            Of(recommendation, subject).GetProperty("class").GetProperty("sectionId").GetGuid();

        private static string Note(JsonElement recommendation, Subject subject) => Of(recommendation, subject).GetProperty("note").GetString()!;

        [SqlFact]
        public async Task The_list_follows_the_curriculum_and_says_what_cannot_be_taken_yet()
        {
            var world = await WorldAsync(yearLevel: 2);
            var passed = await SubjectAsync(world, "PASSED", 1);
            var failed = await SubjectAsync(world, "FAILED", 1);
            var missed = await SubjectAsync(world, "MISSED", 1);
            var locked = await SubjectAsync(world, "LOCKED", 2, needs: failed);
            var moved = await SubjectAsync(world, "MOVED", 2);
            var noClass = await SubjectAsync(world, "NOCLASS", 2);
            var full = await SubjectAsync(world, "FULL", 2);
            await SubjectAsync(world, "LATER", 3);
            await scenario.RecordAsync(world.Student, passed, world.Entry, SubjectVerdict.Passed);
            await scenario.RecordAsync(world.Student, failed, world.Entry, SubjectVerdict.Failed);
            var again = await ClassAsync(world, failed, Monday8To10, "A", 1);
            await ClassAsync(world, locked, Friday8To10, "A", 2);
            // The student's block has this class at the time of the one they take again; the other block does not.
            await ClassAsync(world, moved, Monday9To11, "A", 2);
            var elsewhere = await ClassAsync(world, moved, Tuesday8To10, "B", 2);
            await scenario.RequestAsync((await scenario.StudentAsync(world.Term)).Registration, await ClassAsync(world, full, Friday8To10, "A", 2, capacity: 1), SlotRequestStatus.Approved);

            var list = await RecommendedAsync(world, "A");

            Assert.False(list.GetProperty("irregular").GetBoolean());
            Assert.Equal(
                new[] { failed.Code, locked.Code, moved.Code, noClass.Code, full.Code }.Order(),
                list.GetProperty("subjects").EnumerateArray().Select(s => s.GetProperty("code").GetString()).Order());
            Assert.Equal(missed.Code, Assert.Single(list.GetProperty("noResult").EnumerateArray()).GetString());
            Assert.Equal("Locked", Status(list, locked));
            Assert.Contains(failed.Code, Note(list, locked));
            Assert.Equal("NoClass", Status(list, noClass));
            Assert.Equal("Full", Status(list, full));
            Assert.Equal(again.Id, ClassOf(list, failed));
            Assert.Equal(elsewhere.Id, ClassOf(list, moved));
            Assert.True(Of(list, moved).GetProperty("class").GetProperty("otherBlock").GetBoolean());

            var sent = await OkAsync(await world.Client.PostAsJsonAsync("/api/enlistment/requests/recommended", new { sectionIds = new[] { again.Id, elsewhere.Id } }));
            Assert.Equal(2, sent.GetProperty("requested").GetInt32());
            list = await RecommendedAsync(world);
            Assert.Equal("Requested", Status(list, failed));
            Assert.Equal("Requested", Status(list, moved));
        }

        [SqlFact]
        public async Task A_transferee_is_irregular_and_gets_a_list_only_after_the_evaluation()
        {
            var world = await WorldAsync(yearLevel: 2, StudentType.Transferee);
            var credited = await SubjectAsync(world, "CREDITED", 1);
            var carried = await SubjectAsync(world, "CARRIED", 1);
            var current = await SubjectAsync(world, "CURRENT", 2, needs: credited);
            var blocked = await SubjectAsync(world, "BLOCKED", 2);
            var firstYear = await ClassAsync(world, carried, Monday8To10, "C", 1);
            var secondYear = await ClassAsync(world, current, Tuesday8To10, "A", 2);
            await ClassAsync(world, blocked, Monday9To11, "A", 2);
            var evaluation = new TransfereeEvaluation
            {
                StudentRegistrationId = world.Student.Id, CurriculumId = world.Curriculum.Id, Status = TransfereeEvaluationStatus.InProgress,
                Items =
                [
                    new() { SubjectId = credited.Id, Decision = SubjectCreditDecision.Credited },
                    new() { SubjectId = carried.Id, Decision = SubjectCreditDecision.ToTake },
                    new() { SubjectId = current.Id, Decision = SubjectCreditDecision.ToTake },
                    new() { SubjectId = blocked.Id, Decision = SubjectCreditDecision.ToTake }
                ]
            };
            await using (var scope = app.Scope(out var db))
            {
                db.TransfereeEvaluations.Add(evaluation);
                await db.SaveChangesAsync();
            }

            var before = await RecommendedAsync(world);
            Assert.True(before.GetProperty("irregular").GetBoolean());
            Assert.True(before.GetProperty("waitingForEvaluation").GetBoolean());
            Assert.Empty(before.GetProperty("subjects").EnumerateArray());

            await using (var scope = app.Scope(out var db))
            {
                (await db.TransfereeEvaluations.SingleAsync(e => e.Id == evaluation.Id)).Status = TransfereeEvaluationStatus.Completed;
                await db.SaveChangesAsync();
            }
            var list = await RecommendedAsync(world);

            Assert.True(list.GetProperty("irregular").GetBoolean());
            Assert.Equal(3, list.GetProperty("creditedUnits").GetInt32());
            Assert.Equal(firstYear.Id, ClassOf(list, carried));
            Assert.Equal(secondYear.Id, ClassOf(list, current));
            // Both cannot be taken, and the subject from the earlier year goes first.
            Assert.Equal("Conflict", Status(list, blocked));
            Assert.Contains(carried.Code, Note(list, blocked));
        }

        [SqlTheory]
        [InlineData(false, "Requested")]
        [InlineData(true, "Approved")]
        public async Task Enrolling_in_all_asks_for_every_class_and_explains_the_ones_it_could_not(bool automatic, string expected)
        {
            var world = await WorldAsync(yearLevel: 1);
            var partner = await SubjectAsync(world, "Z", 1);
            // Taken together with the other, and sorts ahead of it: the order must be worked out.
            var dependent = await SubjectAsync(world, "A", 1, needs: partner);
            var full = await SubjectAsync(world, "FULL", 1);
            var sections = new[]
            {
                await ClassAsync(world, dependent, Monday8To10, "A", 1),
                await ClassAsync(world, partner, Tuesday8To10, "A", 1),
                await ClassAsync(world, full, Friday8To10, "A", 1, capacity: 1)
            };
            var outside = await scenario.SectionAsync((await scenario.SubjectsAsync(world.Term, 1))[0], world.Term, publishedAt: (DayOfWeek.Thursday, 480, 600));
            // The last seat goes to someone else after the student opened the page.
            await scenario.RequestAsync((await scenario.StudentAsync(world.Term)).Registration, sections[2], SlotRequestStatus.Approved);

            async Task SetAsync(bool on)
            {
                await using var scope = app.Scope(out var db);
                (await db.GetSettingsForUpdateAsync()).AutoApproveSeats = on;
                await db.SaveChangesAsync();
            }
            JsonElement sent;
            await SetAsync(automatic);
            try
            {
                sent = await OkAsync(await world.Client.PostAsJsonAsync("/api/enlistment/requests/recommended",
                    new { sectionIds = sections.Select(s => s.Id).Append(outside.Id) }));
            }
            finally
            {
                await SetAsync(false);
            }

            var outcomes = sent.GetProperty("subjects").EnumerateArray()
                .ToDictionary(s => s.GetProperty("sectionCode").GetString()!, s => (Status: s.GetProperty("status").GetString(), Message: s.GetProperty("message").GetString()));
            Assert.Equal(expected, outcomes[sections[0].SectionCode].Status);
            Assert.Equal(expected, outcomes[sections[1].SectionCode].Status);
            Assert.Equal("NotRequested", outcomes[sections[2].SectionCode].Status);
            Assert.Contains("full", outcomes[sections[2].SectionCode].Message);
            Assert.Equal("NotRequested", outcomes[outside.SectionCode].Status);
            Assert.Contains("not one of your subjects", outcomes[outside.SectionCode].Message);
            await using (var scope = app.Scope(out var db))
            {
                // One email for all of them, not one per subject.
                Assert.Equal(automatic ? 1 : 0, await db.OutboxEmails.CountAsync(e => e.Kind == "EnlistmentApproval" && e.ToEmail == world.Student.Email));
            }

            // Their seats now say which block they are in, so it is the only one offered.
            var list = await RecommendedAsync(world, "B");
            Assert.Equal("A", list.GetProperty("block").GetString());
            Assert.Equal("A", Assert.Single(list.GetProperty("blocks").EnumerateArray()).GetProperty("block").GetString());
            Assert.Equal(HttpStatusCode.BadRequest,
                (await world.Client.PostAsJsonAsync("/api/enlistment/requests/recommended", new { sectionIds = new[] { Guid.NewGuid() } })).StatusCode);
        }
    }
}
