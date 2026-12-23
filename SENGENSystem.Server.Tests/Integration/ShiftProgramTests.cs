using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Registration;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// FR-SIS-22: a student shifts to another course. What they passed carries over where the new curriculum
    /// has the same subject, the rest goes through the credit evaluation, and they cannot enlist until it is done.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class ShiftProgramTests(SengenAppFactory app)
    {
        private const string AdmissionOfficer = "admissionofficer@stialaminos.local";
        private readonly EnlistmentScenario scenario = new(app);

        /// <summary>The HRS curriculum a shift starting in <paramref name="term"/> lands on, with a subject sharing <paramref name="shared"/>'s code and one of its own.</summary>
        private async Task<(Curriculum Curriculum, Subject Shared, Subject Own)> HrsCurriculumAsync(Semester term, Subject shared)
        {
            await using var scope = app.Scope(out var db);
            var resolved = await StudentCurriculum.ResolveForAsync(db, nameof(ProgramTrack.HRS), term.Id, default);
            var curriculum = resolved is null
                ? new Curriculum { ProgramCode = nameof(ProgramTrack.HRS), ProgramName = "HRS", IsActive = true }
                : await db.Curricula.SingleAsync(c => c.Id == resolved.Id);
            if (resolved is null) db.Curricula.Add(curriculum);
            Subject Make(string code, string title) => new()
            {
                Curriculum = curriculum, ProgramCode = curriculum.ProgramCode, Code = code, Title = title,
                Units = 3, Hours = 3, LectureHours = 3, YearLevel = 1, Term = term.Term
            };
            var sharedCopy = Make(shared.Code, shared.Title);
            var own = Make($"H{Guid.NewGuid():N}"[..9], "Hospitality subject");
            db.Subjects.AddRange(sharedCopy, own);
            await db.SaveChangesAsync();
            return (curriculum, sharedCopy, own);
        }

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
            JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

        [SqlFact]
        public async Task A_shiftee_keeps_what_they_passed_and_is_evaluated_before_enlisting()
        {
            var term = await scenario.ActiveTermAsync();
            var past = await scenario.PastTermAsync();
            var itp = (await scenario.SubjectsAsync(term, 1))[0];
            var (hrs, shared, own) = await HrsCurriculumAsync(term, itp);
            var (student, email) = await scenario.StudentAsync(term);
            await scenario.RecordAsync(student, itp, past, SubjectVerdict.Passed);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var preview = await JsonAsync(await registrar.GetAsync($"/api/registration/{student.Id}/shift?program=HRS&semesterId={term.Id}"));
            Assert.Equal(0, preview.GetProperty("blockers").GetArrayLength());
            Assert.Contains(preview.GetProperty("carryOver").EnumerateArray(), c => c.GetProperty("subjectId").GetGuid() == shared.Id);

            var response = await registrar.PostAsJsonAsync($"/api/registration/{student.Id}/shift",
                new { program = "HRS", semesterId = term.Id, reason = "Approved shifting form" });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            await using (var scope = app.Scope(out var db))
            {
                var saved = await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id);
                Assert.Equal((ProgramTrack.HRS, ProgramTrack.ITP, term.Id), (saved.Program, saved.ShiftedFromProgram!.Value, saved.ProgramEntrySemesterId!.Value));
                var shift = await db.ProgramShifts.SingleAsync(s => s.StudentRegistrationId == student.Id);
                Assert.Equal((ProgramTrack.ITP, ProgramTrack.HRS, "Approved shifting form"), (shift.FromProgram, shift.ToProgram, shift.Reason));
                var evaluation = await db.TransfereeEvaluations.Include(e => e.Items).SingleAsync(e => e.StudentRegistrationId == student.Id);
                Assert.Equal(hrs.Id, evaluation.CurriculumId);
                Assert.Equal(TransfereeEvaluationStatus.InProgress, evaluation.Status);
                var item = Assert.Single(evaluation.Items);
                Assert.Equal((shared.Id, SubjectCreditDecision.Credited), (item.SubjectId, item.Decision));
                Assert.Contains("passed", item.SourceSubject);
                Assert.DoesNotContain(evaluation.Items, i => i.SubjectId == own.Id);
                // Their ITP result stays on file.
                Assert.True(await db.StudentSubjectRecords.AnyAsync(r => r.StudentRegistrationId == student.Id && r.SubjectId == itp.Id));
                Assert.True(await db.AuditEntries.AnyAsync(a => a.Action == AuditAction.ProgramShifted && a.EntityId == student.Id.ToString()));
                Assert.True(await db.Notifications.AnyAsync(n => n.UserId == saved.UserId && n.Title == "You are now in HRS"));
            }

            // The evaluation queue lists them as a shiftee, and they cannot enlist until it is completed.
            var queue = await JsonAsync(await registrar.GetAsync($"/api/transferee-evaluations?search={student.StudentNumber}"));
            var row = queue.GetProperty("evaluations").EnumerateArray().Single(r => r.GetProperty("registrationId").GetGuid() == student.Id);
            Assert.Equal("ITP", row.GetProperty("shiftedFrom").GetString());

            var section = await scenario.SectionAsync(own, term);
            var studentClient = await app.SignedInAsync(email, StudentPassword);
            var refused = await studentClient.PostAsJsonAsync("/api/enlistment/requests", new { sectionId = section.Id });
            Assert.False(refused.IsSuccessStatusCode);
            Assert.Contains("count in HRS", await refused.Content.ReadAsStringAsync());

            // The Registrar rules on the rest of the sheet (the shift wrote only the carried subject)
            // and completes it; the student can then request the new course's subjects.
            var sheet = await JsonAsync(await registrar.GetAsync($"/api/transferee-evaluations/{student.Id}"));
            var rest = sheet.GetProperty("subjects").EnumerateArray()
                .Where(s => s.GetProperty("decision").GetString() == "Undecided")
                .Select(s => new { subjectId = s.GetProperty("subjectId").GetGuid(), decision = "ToTake" }).ToList();
            Assert.NotEmpty(rest);
            var save = await registrar.PutAsJsonAsync($"/api/transferee-evaluations/{student.Id}", new { remarks = "Shiftee", items = rest });
            Assert.True(save.IsSuccessStatusCode, $"{(int)save.StatusCode}: {await save.Content.ReadAsStringAsync()}");
            var complete = await registrar.PostAsJsonAsync($"/api/transferee-evaluations/{student.Id}/complete", new { remarks = "Done" });
            Assert.True(complete.IsSuccessStatusCode, $"{(int)complete.StatusCode}: {await complete.Content.ReadAsStringAsync()}");
            // Checklist STU-13: the student is told on the bell, in the words of their own move.
            await using (var scope = app.Scope(out var db))
            {
                var notice = await db.Notifications.SingleAsync(n => n.UserId == student.UserId && n.Title == "Your credit evaluation is complete");
                Assert.Contains("from your ITP subjects toward HRS", notice.Body);
            }
            // No longer held back by the evaluation (this test's class is simply not published).
            var after = await studentClient.PostAsJsonAsync("/api/enlistment/requests", new { sectionId = section.Id });
            Assert.DoesNotContain("count in HRS", await after.Content.ReadAsStringAsync());
        }

        [SqlFact]
        public async Task A_transferee_who_shifts_keeps_their_credits_where_the_subject_is_the_same()
        {
            var term = await scenario.ActiveTermAsync();
            var itp = (await scenario.SubjectsAsync(term, 1))[0];
            var (_, shared, _) = await HrsCurriculumAsync(term, itp);
            var (student, _) = await scenario.StudentAsync(term);
            await using (var scope = app.Scope(out var db))
            {
                (await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id)).StudentType = StudentType.Transferee;
                db.TransfereeEvaluations.Add(new TransfereeEvaluation
                {
                    StudentRegistrationId = student.Id, Status = TransfereeEvaluationStatus.Completed,
                    Items = [new TransfereeEvaluationItem { SubjectId = itp.Id, Decision = SubjectCreditDecision.Credited, SourceSubject = "ENG 1 at OLD COLLEGE", SourceGrade = "1.75" }]
                });
                await db.SaveChangesAsync();
            }
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var response = await registrar.PostAsJsonAsync($"/api/registration/{student.Id}/shift",
                new { program = "HRS", semesterId = term.Id, reason = "Shifting form" });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await using var check = app.Scope(out var db2);
            var evaluation = await db2.TransfereeEvaluations.Include(e => e.Items).SingleAsync(e => e.StudentRegistrationId == student.Id);
            Assert.Equal(TransfereeEvaluationStatus.InProgress, evaluation.Status);
            var item = Assert.Single(evaluation.Items);
            Assert.Equal(shared.Id, item.SubjectId);
            Assert.Contains("ENG 1 at OLD COLLEGE (1.75)", item.SourceSubject);
            Assert.Contains("ENG 1 at OLD COLLEGE", (await db2.ProgramShifts.SingleAsync(s => s.StudentRegistrationId == student.Id)).PreviousCredits);
        }

        [SqlFact]
        public async Task A_shift_is_the_registrars_and_waits_for_this_terms_classes()
        {
            var term = await scenario.ActiveTermAsync();
            var past = await scenario.PastTermAsync();
            var itp = (await scenario.SubjectsAsync(term, 1))[0];
            await HrsCurriculumAsync(term, itp);
            var (student, _) = await scenario.StudentAsync(term);
            await scenario.RecordAsync(student, itp, past, SubjectVerdict.Passed);
            var body = new { program = "HRS", semesterId = term.Id, reason = "Shifting form" };

            var officer = await app.SignedInAsync(AdmissionOfficer, StaffPassword);
            Assert.Equal(HttpStatusCode.Forbidden, (await officer.PostAsJsonAsync($"/api/registration/{student.Id}/shift", body)).StatusCode);

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            // With results on file, a plain correction is refused and points to the shift.
            var correction = await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { program = "HRS" });
            Assert.Equal(HttpStatusCode.Conflict, correction.StatusCode);
            Assert.Contains("Use Shift course", await MessageAsync(correction));

            var noReason = await registrar.PostAsJsonAsync($"/api/registration/{student.Id}/shift", new { program = "HRS", semesterId = term.Id });
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

            await scenario.RequestAsync(student, await scenario.SectionAsync(itp, term));
            var seats = await registrar.PostAsJsonAsync($"/api/registration/{student.Id}/shift", body);
            Assert.Equal(HttpStatusCode.Conflict, seats.StatusCode);
            Assert.Contains("Cancel or drop them first", await MessageAsync(seats));

            var (pending, _) = await scenario.StudentAsync(term);
            await using (var scope = app.Scope(out var db))
            {
                (await db.StudentRegistrations.SingleAsync(r => r.Id == pending.Id)).Status = RegistrationStatus.Submitted;
                await db.SaveChangesAsync();
            }
            var unconfirmed = await registrar.PostAsJsonAsync($"/api/registration/{pending.Id}/shift", body);
            Assert.Equal(HttpStatusCode.Conflict, unconfirmed.StatusCode);
            Assert.Contains("Only a confirmed registration", await MessageAsync(unconfirmed));
        }
    }
}
