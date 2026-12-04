using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>Scheduling fixtures shared by the generate and publish tests.</summary>
    internal static class ScheduleScenario
    {
        /// <summary>A semester of its own with one subject allocated to one cohort — nothing else touches it.</summary>
        public static async Task<(Semester Semester, FacultyLoadAssignment Load)> IsolatedSemesterAsync(SengenAppFactory app)
        {
            var tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            Semester semester;
            await using (var scope = app.Scope(out var db))
            {
                semester = new Semester
                {
                    Name = $"Schedule test {tag}",
                    Term = SemesterTerm.FirstSemester,
                    StartDate = new DateOnly(2030, 8, 1),
                    EndDate = new DateOnly(2030, 12, 15)
                };
                db.Semesters.Add(semester);
                await db.SaveChangesAsync();
            }

            var subject = (await new EnlistmentScenario(app).SubjectsAsync(semester, 1))[0];

            await using (var scope = app.Scope(out var db))
            {
                var cohort = new ClassSection { SemesterId = semester.Id, ProgramCode = "ITP", YearLevel = 1, SectionName = $"R{tag}"[..6] };
                var load = new FacultyLoadAssignment
                {
                    SemesterId = semester.Id,
                    SubjectId = subject.Id,
                    ClassSection = cohort,
                    FacultyProfileId = await db.FacultyProfiles.OrderBy(p => p.EmployeeId).Select(p => p.Id).FirstAsync()
                };
                db.ClassSections.Add(cohort);
                db.FacultyLoadAssignments.Add(load);
                await db.SaveChangesAsync();
                return (semester, load);
            }
        }
    }
}
