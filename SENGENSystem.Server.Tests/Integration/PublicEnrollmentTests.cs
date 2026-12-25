using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The landing page's live information (/api/public/enrollment): answered without signing in,
    /// it follows the active term's stage and the term-activation switch, and lists only the active
    /// requirements that apply to some program.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class PublicEnrollmentTests(SengenAppFactory app)
    {
        private readonly EnlistmentScenario scenario = new(app);

        private async Task<JsonElement> GetAsync()
        {
            var response = await app.CreateClient().GetAsync("/api/public/enrollment");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        [SqlFact]
        public async Task Anyone_sees_the_term_its_stage_and_the_active_requirements()
        {
            var term = await scenario.ActiveTermAsync(); // stage: Enlistment
            var active = $"PUB-ON-{Guid.NewGuid():N}"[..20];
            var inactive = $"PUB-OFF-{Guid.NewGuid():N}"[..20];
            var noProgram = $"PUB-NONE-{Guid.NewGuid():N}"[..20];
            await using (var scope = app.Scope(out var db))
            {
                db.AdmissionRequirements.AddRange(
                    new AdmissionRequirement
                    {
                        Code = active, Name = $"Public paper {active}", AppliesToNewStudents = false, AppliesToTransferees = true,
                        IsRequiredForAuthorization = true,
                        Programs = [new AdmissionRequirementProgram { Program = ProgramTrack.HRS }, new AdmissionRequirementProgram { Program = ProgramTrack.ITP }]
                    },
                    new AdmissionRequirement
                    {
                        Code = inactive, Name = $"Public paper {inactive}", IsActive = false,
                        Programs = [new AdmissionRequirementProgram { Program = ProgramTrack.ITP }]
                    },
                    new AdmissionRequirement { Code = noProgram, Name = $"Public paper {noProgram}" });
                await db.SaveChangesAsync();
            }
            try
            {
                var body = await GetAsync();

                Assert.Equal(term.Name, body.GetProperty("term").GetProperty("name").GetString());
                Assert.Equal("Enlistment", body.GetProperty("term").GetProperty("stage").GetString());
                Assert.Equal("Subject enlistment", body.GetProperty("term").GetProperty("stageLabel").GetString());
                Assert.Equal(
                    ["Preparation", "Registration", "Document submission", "Subject enlistment", "Enrollment closed"],
                    body.GetProperty("term").GetProperty("stages").EnumerateArray().Select(x => x.GetProperty("label").GetString()));
                Assert.True(body.GetProperty("registration").GetProperty("open").GetBoolean());
                Assert.Equal(["ITP", "HRS", "HRA"], body.GetProperty("programs").EnumerateArray().Select(p => p.GetProperty("code").GetString()));

                var names = body.GetProperty("requirements").EnumerateArray().Select(r => r.GetProperty("name").GetString()).ToList();
                Assert.Contains($"Public paper {active}", names);
                Assert.DoesNotContain($"Public paper {inactive}", names);
                Assert.DoesNotContain($"Public paper {noProgram}", names);

                var paper = body.GetProperty("requirements").EnumerateArray().Single(r => r.GetProperty("name").GetString() == $"Public paper {active}");
                Assert.False(paper.GetProperty("newStudents").GetBoolean());
                Assert.True(paper.GetProperty("transferees").GetBoolean());
                Assert.True(paper.GetProperty("neededToEnlist").GetBoolean());
                Assert.Equal(["ITP", "HRS"], paper.GetProperty("programs").EnumerateArray().Select(p => p.GetString()));
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                await db.AdmissionRequirements.Where(r => r.Code == active || r.Code == inactive || r.Code == noProgram).ExecuteDeleteAsync();
            }
        }

        [SqlFact]
        public async Task It_says_when_registration_and_term_activation_are_closed()
        {
            var term = await scenario.ActiveTermAsync();
            bool wasOpen;
            await using (var scope = app.Scope(out var db))
            {
                var settings = await db.GetSettingsForUpdateAsync();
                wasOpen = settings.TermActivationOpen;
                settings.TermActivationOpen = false;
                (await db.Semesters.SingleAsync(s => s.Id == term.Id)).EnrollmentStage = EnrollmentStage.Closed;
                await db.SaveChangesAsync();
            }
            try
            {
                var body = await GetAsync();
                Assert.False(body.GetProperty("registration").GetProperty("open").GetBoolean());
                Assert.Contains("has closed", body.GetProperty("registration").GetProperty("reason").GetString());
                Assert.False(body.GetProperty("termActivation").GetProperty("open").GetBoolean());
                Assert.Equal("Closed", body.GetProperty("term").GetProperty("stage").GetString());
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                (await db.GetSettingsForUpdateAsync()).TermActivationOpen = wasOpen;
                (await db.Semesters.SingleAsync(s => s.Id == term.Id)).EnrollmentStage = EnrollmentStage.Enlistment;
                await db.SaveChangesAsync();
            }
        }
    }
}
