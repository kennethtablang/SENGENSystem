using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// A returning student moves up one year when the school year turns over — once. The check used
    /// to compare against the term of their original registration, which never moves, so the second
    /// semester of a new year counted as another turnover and promoted them again.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class TermActivationYearLevelTests(SengenAppFactory app)
    {
        private const string AdmissionOfficer = "admissionofficer@stialaminos.local";

        [SqlFact]
        public async Task The_first_activation_into_a_new_school_year_promotes_by_one()
        {
            var (first, nextFirst, _) = await TwoSchoolYearsAsync();
            var (student, _) = await new EnlistmentScenario(app).StudentAsync(first);
            var pending = await ActivationAsync(student.Id, nextFirst, TermActivationStatus.Pending);

            await ValidateAsync(pending);

            Assert.Equal(2, await YearLevelAsync(student.Id));
        }

        [SqlFact]
        public async Task The_second_semester_of_that_year_does_not_promote_again()
        {
            var (first, nextFirst, nextSecond) = await TwoSchoolYearsAsync();
            var (student, _) = await new EnlistmentScenario(app).StudentAsync(first);
            // Already activated into the new year's first semester, and promoted for it.
            await ActivationAsync(student.Id, nextFirst, TermActivationStatus.Validated);
            await using (var scope = app.Scope(out var db))
            {
                (await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id)).YearLevel = 2;
                await db.SaveChangesAsync();
            }
            var pending = await ActivationAsync(student.Id, nextSecond, TermActivationStatus.Pending);

            await ValidateAsync(pending);

            Assert.Equal(2, await YearLevelAsync(student.Id));
        }

        /// <summary>Year one's first semester, then year two's first and second — none of them active.</summary>
        private async Task<(Semester First, Semester NextFirst, Semester NextSecond)> TwoSchoolYearsAsync()
        {
            var tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            await using var scope = app.Scope(out var db);
            var yearOne = new SchoolYear { Name = $"AY one {tag}", StartDate = new DateOnly(2020, 8, 1), EndDate = new DateOnly(2021, 5, 31) };
            var yearTwo = new SchoolYear { Name = $"AY two {tag}", StartDate = new DateOnly(2021, 8, 1), EndDate = new DateOnly(2022, 5, 31) };
            Semester Term(SchoolYear year, SemesterTerm term, DateOnly start) => new()
            {
                Name = $"{year.Name} {term}",
                SchoolYear = year,
                Term = term,
                StartDate = start,
                EndDate = start.AddMonths(4)
            };
            var first = Term(yearOne, SemesterTerm.FirstSemester, new DateOnly(2020, 8, 1));
            var nextFirst = Term(yearTwo, SemesterTerm.FirstSemester, new DateOnly(2021, 8, 1));
            var nextSecond = Term(yearTwo, SemesterTerm.SecondSemester, new DateOnly(2022, 1, 5));
            db.Semesters.AddRange(first, nextFirst, nextSecond);
            await db.SaveChangesAsync();
            return (first, nextFirst, nextSecond);
        }

        private async Task<Guid> ActivationAsync(Guid registrationId, Semester term, TermActivationStatus status)
        {
            await using var scope = app.Scope(out var db);
            var activation = new TermActivation
            {
                StudentRegistrationId = registrationId,
                SemesterId = term.Id,
                Status = status,
                ValidatedAtUtc = status == TermActivationStatus.Validated ? DateTime.UtcNow : null
            };
            db.TermActivations.Add(activation);
            await db.SaveChangesAsync();
            return activation.Id;
        }

        private async Task ValidateAsync(Guid activationId)
        {
            var officer = await app.SignedInAsync(AdmissionOfficer, StaffPassword);
            var response = await officer.PostAsJsonAsync(
                $"/api/registration/term-activation/{activationId}/validate", new { approve = true });
            Assert.True(response.StatusCode == HttpStatusCode.OK,
                $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        private async Task<int> YearLevelAsync(Guid registrationId)
        {
            await using var scope = app.Scope(out var db);
            return await db.StudentRegistrations.AsNoTracking()
                .Where(r => r.Id == registrationId).Select(r => r.YearLevel).SingleAsync();
        }
    }
}
