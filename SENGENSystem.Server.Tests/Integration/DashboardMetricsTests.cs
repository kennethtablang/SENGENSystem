using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    [Collection(AppCollection.Name)]
    public class DashboardMetricsTests(SengenAppFactory app)
    {
        private readonly EnlistmentScenario scenario = new(app);

        [SqlFact]
        public async Task A_registration_filed_early_in_the_morning_counts_for_that_day()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, _) = await scenario.StudentAsync(term);
            var today = InstitutionClock.Today;
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            async Task<(int Yesterday, int Today)> CountsAsync()
            {
                var metrics = await registrar.GetFromJsonAsync<JsonElement>($"/api/dashboard/metrics?semesterId={term.Id}");
                int On(DateOnly day) => metrics.GetProperty("intakeTrend").EnumerateArray()
                    .Single(d => d.GetProperty("date").GetString() == day.ToString("yyyy-MM-dd")).GetProperty("count").GetInt32();
                return (On(today.AddDays(-1)), On(today));
            }
            async Task FiledAtAsync(DateTime local)
            {
                await using var scope = app.Scope(out var db);
                await db.StudentRegistrations.Where(r => r.Id == student.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.CreatedAtUtc, InstitutionClock.ToUtc(local)));
            }

            await FiledAtAsync(today.AddDays(-1).ToDateTime(new TimeOnly(23, 30)));
            var before = await CountsAsync();
            await FiledAtAsync(today.ToDateTime(new TimeOnly(0, 30)));
            var after = await CountsAsync();

            Assert.Equal((before.Yesterday - 1, before.Today + 1), after);
        }
    }
}
