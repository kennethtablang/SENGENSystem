using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// REG-01: the Registrar corrects a student's program and student type, and what depends on them
    /// follows. REG-13 / AH-14: the Academic Head can read the academic record but not change it.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class AdmissionCorrectionTests(SengenAppFactory app)
    {
        private const string AdmissionOfficer = "admissionofficer@stialaminos.local";
        private const string AcademicHead = "academichead@stialaminos.local";
        private readonly EnlistmentScenario scenario = new(app);

        [SqlFact]
        public async Task The_registrar_changes_the_program_and_type_and_the_checklist_follows()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, _) = await scenario.StudentAsync(term);
            var code = $"HRS-TOR-{Guid.NewGuid():N}"[..20];
            await using (var scope = app.Scope(out var db))
            {
                db.AdmissionRequirements.Add(new AdmissionRequirement
                {
                    Code = code, Name = $"Integration paper {code}", AppliesToNewStudents = false, AppliesToTransferees = true,
                    Programs = [new AdmissionRequirementProgram { Program = ProgramTrack.HRS }]
                });
                await db.SaveChangesAsync();
            }
            try
            {
                var officer = await app.SignedInAsync(AdmissionOfficer, StaffPassword);
                var refused = await officer.PutAsJsonAsync($"/api/registration/{student.Id}", new { program = "HRS" });
                Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

                var registrar = await app.SignedInAsync(Registrar, StaffPassword);
                var bad = await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { program = "NURSING" });
                Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

                var ok = await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { program = "HRS", studentType = "Transferee" });
                Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

                await using var check = app.Scope(out var db2);
                var saved = await db2.StudentRegistrations.Include(r => r.Documents).SingleAsync(r => r.Id == student.Id);
                Assert.Equal(ProgramTrack.HRS, saved.Program);
                Assert.Equal(StudentType.Transferee, saved.StudentType);
                Assert.Contains(saved.Documents, d => d.RequirementCode == code && d.Status == DocumentStatus.NotSubmitted);
                Assert.True(await db2.AuditEntries.AnyAsync(a => a.Action == AuditAction.RegistrationUpdatedByStaff
                    && a.EntityId == student.Id.ToString() && a.Summary.Contains("program: ITP -> HRS")));
                Assert.True(await db2.Notifications.AnyAsync(n => n.UserId == saved.UserId && n.Body.Contains("program, student type")));
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                await db.RegistrationDocuments.Where(d => d.RequirementCode == code).ExecuteDeleteAsync();
                await db.AdmissionRequirements.Where(r => r.Code == code).ExecuteDeleteAsync();
            }
        }

        [SqlFact]
        public async Task A_program_change_waits_until_the_students_classes_are_cancelled()
        {
            var term = await scenario.ActiveTermAsync();
            var subject = (await scenario.SubjectsAsync(term, 1))[0];
            var section = await scenario.SectionAsync(subject, term);
            var (student, _) = await scenario.StudentAsync(term);
            await scenario.RequestAsync(student, section);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var response = await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { program = "HRA" });

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("Cancel or drop them first", await MessageAsync(response));
            // The type alone is not tied to the classes.
            var type = await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { studentType = "Transferee" });
            Assert.Equal(HttpStatusCode.OK, type.StatusCode);
        }

        [SqlFact]
        public async Task A_completed_evaluation_must_be_reopened_and_an_unfinished_one_is_cleared()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, _) = await scenario.StudentAsync(term);
            await using (var scope = app.Scope(out var db))
            {
                (await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id)).StudentType = StudentType.Transferee;
                db.TransfereeEvaluations.Add(new TransfereeEvaluation
                {
                    StudentRegistrationId = student.Id, Status = TransfereeEvaluationStatus.Completed
                });
                await db.SaveChangesAsync();
            }
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var refused = await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { studentType = "NewStudent" });
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Contains("Reopen it first", await MessageAsync(refused));

            await using (var scope = app.Scope(out var db))
            {
                (await db.TransfereeEvaluations.SingleAsync(e => e.StudentRegistrationId == student.Id)).Status = TransfereeEvaluationStatus.InProgress;
                await db.SaveChangesAsync();
            }
            var ok = await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { studentType = "NewStudent" });
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

            await using var check = app.Scope(out var db2);
            Assert.False(await db2.TransfereeEvaluations.AnyAsync(e => e.StudentRegistrationId == student.Id));
            Assert.Equal(StudentType.NewStudent, (await db2.StudentRegistrations.SingleAsync(r => r.Id == student.Id)).StudentType);
        }

        [SqlFact]
        public async Task The_academic_head_can_read_academic_records_but_not_change_them()
        {
            var term = await scenario.ActiveTermAsync();
            var subject = (await scenario.SubjectsAsync(term, 1))[0];
            var (student, _) = await scenario.StudentAsync(term);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);

            Assert.Equal(HttpStatusCode.OK, (await head.GetAsync($"/api/academic-records/{student.Id}")).StatusCode);

            var body = new { semesterId = term.Id, items = new[] { new { subjectId = subject.Id, verdict = "Passed", remarks = (string?)null } } };
            var save = await head.PutAsJsonAsync($"/api/academic-records/{student.Id}", body);
            Assert.Equal(HttpStatusCode.Forbidden, save.StatusCode);
            Assert.Contains("kept by the Registrar", await MessageAsync(save));
            Assert.Equal(HttpStatusCode.Forbidden, (await head.PostAsJsonAsync("/api/academic-records/close-term", new { semesterId = term.Id })).StatusCode);
            using var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "results.xlsx" } };
            Assert.Equal(HttpStatusCode.Forbidden, (await head.PostAsync("/api/academic-records/import", form)).StatusCode);

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            Assert.Equal(HttpStatusCode.OK, (await registrar.PutAsJsonAsync($"/api/academic-records/{student.Id}", body)).StatusCode);
        }

        [SqlFact]
        public async Task A_class_section_needs_a_course_that_has_a_curriculum()
        {
            var term = await scenario.ActiveTermAsync();
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var course = "NC" + Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();

            var response = await head.PostAsJsonAsync("/api/class-sections",
                new { semesterId = term.Id, programCode = course, yearLevel = 1, sectionName = "Q" });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains($"There is no curriculum for {course}", await response.Content.ReadAsStringAsync());
        }

        [SqlFact]
        public async Task Importing_the_same_results_again_reports_them_unchanged_and_a_changed_verdict_updated()
        {
            var term = await scenario.ActiveTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2);
            var (student, _) = await scenario.StudentAsync(term);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            async Task<JsonElement> ImportAsync(string secondVerdict)
            {
                using var book = new XLWorkbook();
                book.AddWorksheet().Cell(1, 1).InsertData(new[]
                {
                    new[] { "StudentNumber", "SubjectCode", "Term", "Verdict" },
                    [student.StudentNumber, subjects[0].Code, term.Name, "Passed"],
                    [student.StudentNumber, subjects[1].Code, term.Name, secondVerdict]
                });
                using var stream = new MemoryStream();
                book.SaveAs(stream);
                using var form = new MultipartFormDataContent { { new ByteArrayContent(stream.ToArray()), "file", "results.xlsx" } };
                var response = await registrar.PostAsync("/api/academic-records/import", form);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
            }

            var first = await ImportAsync("Passed");
            Assert.Equal(2, first.GetProperty("loaded").GetInt32());

            var again = await ImportAsync("Passed");
            Assert.Equal((0, 0, 2), (again.GetProperty("loaded").GetInt32(), again.GetProperty("updated").GetInt32(), again.GetProperty("unchanged").GetInt32()));

            var changed = await ImportAsync("Failed");
            Assert.Equal((0, 1, 1), (changed.GetProperty("loaded").GetInt32(), changed.GetProperty("updated").GetInt32(), changed.GetProperty("unchanged").GetInt32()));
            await using var scope = app.Scope(out var db);
            Assert.Equal(2, await db.StudentSubjectRecords.CountAsync(r => r.StudentRegistrationId == student.Id));
            Assert.Equal(SubjectVerdict.Failed, (await db.StudentSubjectRecords.SingleAsync(r => r.StudentRegistrationId == student.Id && r.SubjectId == subjects[1].Id)).Verdict);
        }
    }
}
