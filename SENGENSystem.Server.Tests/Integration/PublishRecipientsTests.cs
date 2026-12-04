using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// FR-PUB-03: publishing a term's schedule tells the term's students. A returning student is in
    /// the term through a validated term activation — their registration still names the semester
    /// they first enrolled in — and must be told as surely as a new enrollee.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class PublishRecipientsTests(SengenAppFactory app)
    {
        [SqlFact]
        public async Task A_returning_student_activated_into_the_term_is_told_it_was_published()
        {
            var scenario = new EnlistmentScenario(app);
            var earlierTerm = await scenario.ActiveTermAsync();
            var (returning, _) = await scenario.StudentAsync(earlierTerm);

            var (semester, _) = await ScheduleScenario.IsolatedSemesterAsync(app);
            await using (var scope = app.Scope(out var db))
            {
                db.TermActivations.Add(new TermActivation
                {
                    StudentRegistrationId = returning.Id,
                    SemesterId = semester.Id,
                    Status = TermActivationStatus.Validated,
                    ValidatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            var generated = await head.PostAsJsonAsync("/api/scheduling/generate", new { semesterId = semester.Id });
            Assert.True(generated.StatusCode == HttpStatusCode.OK,
                $"{(int)generated.StatusCode}: {await generated.Content.ReadAsStringAsync()}");

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var preview = await registrar.GetFromJsonAsync<JsonElement>($"/api/publishing/{semester.Id}/preview");

            Assert.Equal(1, preview.GetProperty("studentsToNotify").GetInt32());
        }
    }
}
