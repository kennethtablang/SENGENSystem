using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// Checklist STU-11 to STU-13: the emails and bell notices a student gets along the way. The schedule
    /// going live and a document reminder are emailed (FR-NOTIF-01); a seat the Registrar releases is a
    /// bell notice (FR-NOTIF-03). The credit evaluation's notice is checked in ShiftProgramTests.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class StudentNoticeTests(SengenAppFactory app)
    {
        private const string AdmissionOfficer = "admissionofficer@stialaminos.local";
        private readonly EnlistmentScenario scenario = new(app);

        [SqlFact]
        public async Task Publishing_a_schedule_emails_each_student_with_a_seat_and_the_teacher()
        {
            // A term of its own, so publishing it touches no other test's classes.
            var tag = Guid.NewGuid().ToString("N")[..6];
            var term = new Semester
            {
                Name = $"Notice test {tag}", Term = SemesterTerm.FirstSemester,
                StartDate = new DateOnly(2031, 4, 1), EndDate = new DateOnly(2031, 5, 30),
                SchoolYear = new SchoolYear { Name = $"AY test {tag}", StartDate = new DateOnly(2030, 8, 1), EndDate = new DateOnly(2031, 5, 30) }
            };
            await using (var scope = app.Scope(out var db))
            {
                db.Semesters.Add(term);
                await db.SaveChangesAsync();
            }
            var subject = (await scenario.SubjectsAsync(await scenario.ActiveTermAsync(), 1))[0];
            var section = await scenario.SectionAsync(subject, term, publishedAt: (DayOfWeek.Tuesday, 9 * 60, 11 * 60));
            var (student, _) = await scenario.StudentAsync(term);
            await scenario.RequestAsync(student, section, SlotRequestStatus.Approved);
            string teacherEmail;
            await using (var scope = app.Scope(out var db))
            {
                var assignment = await db.ScheduleAssignments.Include(a => a.FacultyProfile!).ThenInclude(p => p.User)
                    .SingleAsync(a => a.SectionId == section.Id);
                assignment.IsPublished = false; // a finalized draft, ready to publish
                teacherEmail = assignment.FacultyProfile!.User!.Email;
                await db.SaveChangesAsync();
            }

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var response = await registrar.PostAsync($"/api/publishing/{term.Id}/publish", null);
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");

            await using var check = app.Scope(out var read);
            var queued = await read.OutboxEmails.Where(m => m.Kind == "SchedulePublished" && m.DedupeKey!.StartsWith($"published:{term.Id}:"))
                .Select(m => m.ToEmail).ToListAsync();
            Assert.Contains(student.Email, queued, StringComparer.OrdinalIgnoreCase);
            Assert.Contains(teacherEmail, queued, StringComparer.OrdinalIgnoreCase);
        }

        [SqlFact]
        public async Task A_seat_the_registrar_releases_is_a_bell_notice_with_the_reason()
        {
            var term = await scenario.ActiveTermAsync();
            var subject = (await scenario.SubjectsAsync(term, 1))[0];
            var section = await scenario.SectionAsync(subject, term);
            var (student, _) = await scenario.StudentAsync(term);
            var request = await scenario.RequestAsync(student, section, SlotRequestStatus.Approved);

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var response = await registrar.PostAsJsonAsync($"/api/enlistment/approvals/{request}/drop", new { reason = "Section merged" });
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");

            await using var check = app.Scope(out var read);
            var notice = await read.Notifications.SingleAsync(n => n.UserId == student.UserId && n.Title == $"Seat released: {subject.Code}");
            Assert.Contains("Section merged", notice.Body);
        }

        [SqlFact]
        public async Task A_document_reminder_is_emailed_with_the_missing_papers()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, _) = await scenario.StudentAsync(term);
            string paper;
            await using (var scope = app.Scope(out var db))
            {
                var requirement = await db.AdmissionRequirements.OrderBy(r => r.Code).FirstAsync();
                paper = requirement.Name;
                db.RegistrationDocuments.Add(new RegistrationDocument
                {
                    StudentRegistrationId = student.Id, RequirementCode = requirement.Code, Status = DocumentStatus.NotSubmitted
                });
                await db.SaveChangesAsync();
            }

            var officer = await app.SignedInAsync(AdmissionOfficer, StaffPassword);
            var response = await officer.PostAsJsonAsync("/api/documents/reminders", new { registrationId = student.Id });
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");

            await using var check = app.Scope(out var read);
            var email = await read.OutboxEmails.SingleAsync(m => m.Kind == "DocumentReminder" && m.ToEmail == student.Email);
            Assert.Contains(System.Net.WebUtility.HtmlEncode(paper), email.HtmlBody);
        }
    }
}
