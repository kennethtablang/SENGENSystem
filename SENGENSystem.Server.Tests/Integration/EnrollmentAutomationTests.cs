using ClosedXML.Excel;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Documents;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The steps the system can take by itself: approving a seat that passes every check, clearing a student who
    /// is ready, and filling in a term's passes. Each test also holds the other side:
    /// what must still wait for a person. The settings are turned off again, because the database is shared.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class EnrollmentAutomationTests(SengenAppFactory app)
    {
        private const string Admission = "admissionofficer@stialaminos.local";

        private readonly EnlistmentScenario scenario = new(app);

        private static readonly (DayOfWeek, int, int) Monday8To10 = (DayOfWeek.Monday, 8 * 60, 10 * 60);

        /// <summary>Turns settings on for one test and back off when it ends.</summary>
        private async Task<IAsyncDisposable> WithAsync(bool seats = false, bool clearing = false, bool closing = false)
        {
            async Task SetAsync(bool s, bool c, bool t)
            {
                await using var scope = app.Scope(out var db);
                var settings = await db.GetSettingsForUpdateAsync();
                (settings.AutoApproveSeats, settings.AutoPreAuthorize, settings.CloseTermEnabled) = (s, c, t);
                await db.SaveChangesAsync();
            }
            await SetAsync(seats, clearing, closing);
            return new Undo(() => SetAsync(false, false, false));
        }

        private sealed class Undo(Func<Task> undo) : IAsyncDisposable
        {
            public async ValueTask DisposeAsync() => await undo();
        }

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return doc.RootElement.Clone();
        }

        // ---------- #1 Seats ----------

        [SqlFact]
        public async Task A_request_that_passes_every_check_is_approved_at_once_when_the_setting_is_on()
        {
            var term = await scenario.ActiveTermAsync();
            var section = await scenario.SectionAsync((await scenario.SubjectsAsync(term, 1))[0], term, publishedAt: Monday8To10);
            var (student, email) = await scenario.StudentAsync(term);
            var client = await app.SignedInAsync(email, StudentPassword);

            await using var on = await WithAsync(seats: true);
            var response = await client.PostAsJsonAsync("/api/enlistment/requests", new { sectionId = section.Id });

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Equal("Approved", (await JsonAsync(response)).GetProperty("status").GetString());
            await using var scope = app.Scope(out var db);
            var seat = await db.SlotRequests.SingleAsync(r => r.StudentRegistrationId == student.Id);
            Assert.Equal(SlotRequestStatus.Approved, seat.Status);
            Assert.Null(seat.DecidedByUserId);
            Assert.Equal(1, (await db.Sections.SingleAsync(s => s.Id == section.Id)).EnrolledCount);
            Assert.Equal(1, await db.OutboxEmails.CountAsync(e => e.DedupeKey == $"slot-approved:{seat.Id}"));
            Assert.Contains(await db.AuditEntries.Where(a => a.EntityId == seat.Id.ToString()).Select(a => a.Summary).ToListAsync(),
                s => s.StartsWith("Automatically approved"));
        }

        [SqlFact]
        public async Task The_last_seat_goes_to_one_student_and_the_next_is_refused()
        {
            var term = await scenario.ActiveTermAsync();
            var section = await scenario.SectionAsync((await scenario.SubjectsAsync(term, 1))[0], term, capacity: 1, publishedAt: Monday8To10);
            var (_, first) = await scenario.StudentAsync(term);
            var (_, second) = await scenario.StudentAsync(term);
            var a = await app.SignedInAsync(first, StudentPassword);
            var b = await app.SignedInAsync(second, StudentPassword);

            await using var on = await WithAsync(seats: true);
            await Task.WhenAll(
                a.PostAsJsonAsync("/api/enlistment/requests", new { sectionId = section.Id }),
                b.PostAsJsonAsync("/api/enlistment/requests", new { sectionId = section.Id }));

            await using var scope = app.Scope(out var db);
            Assert.Equal(1, (await db.Sections.SingleAsync(s => s.Id == section.Id)).EnrolledCount);
            Assert.Equal(1, await db.SlotRequests.CountAsync(r => r.SectionId == section.Id && r.Status == SlotRequestStatus.Approved));
        }

        [SqlFact]
        public async Task A_missing_prerequisite_on_a_student_with_no_record_still_waits_for_the_Registrar()
        {
            var term = await scenario.ActiveTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2, secondRequiresFirst: true);
            var section = await scenario.SectionAsync(subjects[1], term, publishedAt: Monday8To10);
            var (student, email) = await scenario.StudentAsync(term);
            var client = await app.SignedInAsync(email, StudentPassword);

            await using var on = await WithAsync(seats: true);
            var response = await client.PostAsJsonAsync("/api/enlistment/requests", new { sectionId = section.Id });

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Contains(subjects[0].Code, await MessageAsync(response));
            await using var scope = app.Scope(out var db);
            Assert.Equal(SlotRequestStatus.Requested, (await db.SlotRequests.SingleAsync(r => r.StudentRegistrationId == student.Id)).Status);
        }

        // ---------- #3 Close the term ----------

        [SqlFact]
        public async Task Closing_a_term_passes_approved_subjects_and_leaves_results_drops_and_OJT_alone()
        {
            await using var on = await WithAsync(closing: true);
            var term = await scenario.PastTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 5);
            await using (var scope = app.Scope(out var db))
            {
                (await db.Subjects.SingleAsync(s => s.Id == subjects[4].Id)).IsInternship = true;
                await db.SaveChangesAsync();
            }
            var (student, _) = await scenario.StudentAsync(term);
            SlotRequestStatus[] statuses = [SlotRequestStatus.Approved, SlotRequestStatus.Approved, SlotRequestStatus.Dropped, SlotRequestStatus.Requested, SlotRequestStatus.Approved];
            for (var i = 0; i < subjects.Length; i++)
            {
                await scenario.RequestAsync(student, await scenario.SectionAsync(subjects[i], term), statuses[i]);
            }
            await scenario.RecordAsync(student, subjects[1], term, SubjectVerdict.Failed);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var preview = (await JsonAsync(await registrar.GetAsync($"/api/academic-records/close-term?semesterId={term.Id}"))).GetProperty("term");
            Assert.Equal(1, preview.GetProperty("toPass").GetInt32());
            Assert.Equal(1, preview.GetProperty("ojtLeftOut").GetInt32());

            var first = await JsonAsync(await registrar.PostAsJsonAsync("/api/academic-records/close-term", new { semesterId = term.Id }));
            var again = await JsonAsync(await registrar.PostAsJsonAsync("/api/academic-records/close-term", new { semesterId = term.Id }));

            Assert.Equal(1, first.GetProperty("passed").GetInt32());
            Assert.Equal(0, again.GetProperty("passed").GetInt32());
            await using var check = app.Scope(out var read);
            var verdicts = await read.StudentSubjectRecords.Where(r => r.SemesterId == term.Id).ToDictionaryAsync(r => r.SubjectId, r => r.Verdict);
            Assert.Equal(2, verdicts.Count);
            Assert.Equal(SubjectVerdict.Passed, verdicts[subjects[0].Id]);
            Assert.Equal(SubjectVerdict.Failed, verdicts[subjects[1].Id]);
        }

        /// <summary>
        /// Checklist, Close the term: after closing, one result changed to Failed by hand and one to Dropped by
        /// an Excel import both stay when the term is closed again.
        /// </summary>
        [SqlFact]
        public async Task Results_changed_after_closing_by_hand_or_by_import_stay_when_closed_again()
        {
            await using var on = await WithAsync(closing: true);
            var term = await scenario.PastTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2);
            var (student, _) = await scenario.StudentAsync(term);
            foreach (var subject in subjects)
            {
                await scenario.RequestAsync(student, await scenario.SectionAsync(subject, term), SlotRequestStatus.Approved);
            }
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            Assert.Equal(2, (await JsonAsync(await registrar.PostAsJsonAsync("/api/academic-records/close-term", new { semesterId = term.Id }))).GetProperty("passed").GetInt32());

            var byHand = new { semesterId = term.Id, items = new[] { new { subjectId = subjects[0].Id, verdict = "Failed", remarks = "Corrected by hand" } } };
            Assert.Equal(HttpStatusCode.OK, (await registrar.PutAsJsonAsync($"/api/academic-records/{student.Id}", byHand)).StatusCode);
            using var book = new XLWorkbook();
            book.AddWorksheet().Cell(1, 1).InsertData(new[]
            {
                new[] { "StudentNumber", "SubjectCode", "Term", "Verdict" },
                [student.StudentNumber, subjects[1].Code, term.Name, "Dropped"]
            });
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            using var form = new MultipartFormDataContent { { new ByteArrayContent(stream.ToArray()), "file", "results.xlsx" } };
            Assert.Equal(1, (await JsonAsync(await registrar.PostAsync("/api/academic-records/import", form))).GetProperty("updated").GetInt32());

            var preview = (await JsonAsync(await registrar.GetAsync($"/api/academic-records/close-term?semesterId={term.Id}"))).GetProperty("term");
            Assert.Equal(0, preview.GetProperty("toPass").GetInt32());
            Assert.Equal(0, (await JsonAsync(await registrar.PostAsJsonAsync("/api/academic-records/close-term", new { semesterId = term.Id }))).GetProperty("passed").GetInt32());
            await using var check = app.Scope(out var read);
            var verdicts = await read.StudentSubjectRecords.Where(r => r.StudentRegistrationId == student.Id).ToDictionaryAsync(r => r.SubjectId, r => r.Verdict);
            Assert.Equal(SubjectVerdict.Failed, verdicts[subjects[0].Id]);
            Assert.Equal(SubjectVerdict.Dropped, verdicts[subjects[1].Id]);
        }

        [SqlFact]
        public async Task A_result_for_a_subject_code_shared_by_programs_goes_to_the_students_own_subject()
        {
            var term = await scenario.PastTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 3);
            var tag = Guid.NewGuid().ToString("N")[..6];
            Subject[] others;
            await using (var scope = app.Scope(out var db))
            {
                // Another program's catalog with the same codes. The third subject is in that one and a
                // second other catalog only, so nothing says which is meant.
                var elsewhere = new[] { "X", "Y" }.Select(p => new Curriculum { ProgramCode = p + tag, ProgramName = p, IsActive = true }).ToArray();
                others = elsewhere.SelectMany(c => subjects.Select(s => new Subject
                {
                    Curriculum = c, ProgramCode = c.ProgramCode, Code = s.Code, Title = s.Title, Units = 3, Hours = 3, LectureHours = 3, YearLevel = 1, Term = term.Term
                })).ToArray();
                db.Subjects.AddRange(others);
                (await db.Subjects.SingleAsync(s => s.Id == subjects[2].Id)).IsArchived = true;
                await db.SaveChangesAsync();
            }
            var (student, _) = await scenario.StudentAsync(term);
            // The second subject was taken in another program's class, which counts before the curriculum.
            await scenario.RequestAsync(student, await scenario.SectionAsync(others[1], term), SlotRequestStatus.Approved);

            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet();
            sheet.Cell(1, 1).InsertData(new[]
            {
                new[] { "StudentNumber", "SubjectCode", "Term", "Verdict" },
                [student.StudentNumber, subjects[0].Code, term.Name, "Failed"],
                [student.StudentNumber, subjects[1].Code, term.Name, "Failed"],
                [student.StudentNumber, subjects[2].Code, term.Name, "Failed"]
            });
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            using var form = new MultipartFormDataContent { { new ByteArrayContent(stream.ToArray()), "file", "results.xlsx" } };
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var report = await JsonAsync(await registrar.PostAsync("/api/academic-records/import", form));

            Assert.Equal(2, report.GetProperty("loaded").GetInt32());
            Assert.Contains("not in this student's", report.GetProperty("rows")[2].GetProperty("errors")[0].GetString());
            await using var check = app.Scope(out var read);
            var recorded = await read.StudentSubjectRecords.Where(r => r.StudentRegistrationId == student.Id).Select(r => r.SubjectId).ToListAsync();
            Assert.Equal(new[] { subjects[0].Id, others[1].Id }.Order(), recorded.Order());
        }

        [SqlFact]
        public async Task Closing_a_term_is_off_until_the_school_turns_it_on()
        {
            var term = await scenario.PastTermAsync();
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var preview = await JsonAsync(await registrar.GetAsync($"/api/academic-records/close-term?semesterId={term.Id}"));
            var refused = await registrar.PostAsJsonAsync("/api/academic-records/close-term", new { semesterId = term.Id });

            Assert.False(preview.GetProperty("enabled").GetBoolean());
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Contains("turned off", await MessageAsync(refused));
        }

        [SqlFact]
        public async Task A_term_still_enrolling_cannot_be_closed_and_a_student_cannot_close_one()
        {
            await using var on = await WithAsync(closing: true);
            var term = await scenario.ActiveTermAsync();
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var (_, email) = await scenario.StudentAsync(term);
            var student = await app.SignedInAsync(email, StudentPassword);

            var refused = await registrar.PostAsJsonAsync("/api/academic-records/close-term", new { semesterId = term.Id });
            var forbidden = await student.PostAsJsonAsync("/api/academic-records/close-term", new { semesterId = term.Id });

            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Contains("still open", await MessageAsync(refused));
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        // ---------- #4 Clearing ----------

        /// <summary>A confirmed student not yet cleared, with every gating paper on file except the last. Returns that one's id.</summary>
        private async Task<(Guid StudentId, string Email, Guid LastPaper)> AlmostReadyAsync()
        {
            var (student, email) = await scenario.StudentAsync(await scenario.ActiveTermAsync());
            await using var scope = app.Scope(out var db);
            (await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id)).IsPreAuthorized = false;
            var catalog = await DocumentChecklist.LoadCatalogAsync(db, default);
            var papers = catalog.GatingCodesFor(student.StudentType, student.Program)
                .Select(code => new RegistrationDocument { StudentRegistrationId = student.Id, RequirementCode = code, Status = DocumentStatus.Submitted }).ToList();
            Assert.NotEmpty(papers);
            papers[^1].Status = DocumentStatus.NotSubmitted;
            db.RegistrationDocuments.AddRange(papers);
            await db.SaveChangesAsync();
            return (student.Id, email, papers[^1].Id);
        }

        private async Task<StudentRegistration> ReadAsync(Guid id)
        {
            await using var scope = app.Scope(out var db);
            return await db.StudentRegistrations.AsNoTracking().SingleAsync(r => r.Id == id);
        }

        [SqlTheory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Recording_the_last_required_paper_clears_the_student_only_when_the_setting_is_on(bool automatic)
        {
            var (id, _, paper) = await AlmostReadyAsync();
            var officer = await app.SignedInAsync(Admission, StaffPassword);

            await using var on = await WithAsync(clearing: automatic);
            var response = await officer.PutAsJsonAsync($"/api/documents/{paper}", new { status = "Submitted" });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var after = await ReadAsync(id);
            Assert.Equal(automatic, after.IsPreAuthorized);
            Assert.Null(after.PreAuthorizedByUserId);
        }

        [SqlFact]
        public async Task A_revoked_student_is_not_cleared_again_until_a_person_does_it()
        {
            var (id, email, paper) = await AlmostReadyAsync();
            var officer = await app.SignedInAsync(Admission, StaffPassword);
            var student = await app.SignedInAsync(email, StudentPassword);

            await using var on = await WithAsync(clearing: true);
            await officer.PutAsJsonAsync($"/api/documents/{paper}", new { status = "Submitted" });
            Assert.True((await ReadAsync(id)).IsPreAuthorized);
            Assert.True((await officer.DeleteAsync($"/api/pre-authorization/{id}")).IsSuccessStatusCode);

            await student.GetAsync("/api/enlistment/sections");
            Assert.False((await ReadAsync(id)).IsPreAuthorized);

            Assert.True((await officer.PostAsync($"/api/pre-authorization/{id}", null)).IsSuccessStatusCode);
            var after = await ReadAsync(id);
            Assert.True(after.IsPreAuthorized);
            Assert.Null(after.PreAuthorizationRevokedAtUtc);
        }

        [SqlFact]
        public async Task A_student_who_was_already_ready_is_cleared_on_opening_the_enlistment_page()
        {
            var (id, email, paper) = await AlmostReadyAsync();
            await (await app.SignedInAsync(Admission, StaffPassword)).PutAsJsonAsync($"/api/documents/{paper}", new { status = "Submitted" });
            Assert.False((await ReadAsync(id)).IsPreAuthorized);
            var student = await app.SignedInAsync(email, StudentPassword);

            await using var on = await WithAsync(clearing: true);
            var page = await JsonAsync(await student.GetAsync("/api/enlistment/sections"));

            Assert.True(page.GetProperty("eligibility").GetProperty("eligible").GetBoolean());
            Assert.True((await ReadAsync(id)).IsPreAuthorized);
        }
    }
}
