using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;
using Xunit;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// How many database queries the pages every student opens at enlistment time cost. On
    /// enrollment day each of these runs for hundreds of students in the same minutes, and each
    /// query is a round trip to the database, so a change that quietly adds queries here shows up
    /// as a slower site for everyone. Raising a budget is fine when a feature needs it; do it on
    /// purpose.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class QueryBudgetTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private readonly EnlistmentScenario scenario = new(app);

        [SqlFact]
        public async Task The_pages_a_student_opens_at_enlistment_stay_within_their_query_budget()
        {
            var term = await scenario.ActiveTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2);
            var section = await scenario.SectionAsync(subjects[0], term);
            await scenario.SectionAsync(subjects[1], term);
            var (student, email) = await scenario.StudentAsync(term);
            await scenario.RequestAsync(student, section, SlotRequestStatus.Approved);
            var client = await app.SignedInAsync(email, StudentPassword);
            // A school that has run terms already has their clearances, and the enlistment pages check
            // them. Two of its own (earlier terms nobody was enrolled in, so they block no one) keep the
            // count the same whatever other tests left behind, and show it does not grow with the
            // number of terms: that check used to cost one query per term.
            await PastClearancesAsync(2);

            var counts = new Dictionary<string, int>();
            foreach (var path in Budgets.Keys) counts[path] = await CountAsync(client, path);
            AssertWithin(Budgets, counts);
        }

        [SqlFact]
        public async Task My_clearance_and_the_student_dashboard_stay_within_their_query_budget()
        {
            // My clearance refreshes itself every 20 seconds while it is open, so on a clearance day
            // it is the page most students have open at once.
            var term = await scenario.ActiveTermAsync();
            await using (var scope = app.Scope(out var db))
            {
                var period = await db.ClearancePeriods.FirstOrDefaultAsync(p => p.SemesterId == term.Id);
                if (period is null) db.ClearancePeriods.Add(period = new ClearancePeriod { SemesterId = term.Id });
                period.OpenDate = InstitutionClock.Today.AddDays(-1);
                period.CloseDate = InstitutionClock.Today.AddDays(30);
                await db.SaveChangesAsync();
            }
            var (_, email) = await scenario.StudentAsync(term);
            var student = await app.SignedInAsync(email, StudentPassword);
            await PastClearancesAsync(2);

            var counts = new Dictionary<string, int>
            {
                ["/api/clearance/me (not requested)"] = await CountAsync(student, "/api/clearance/me"),
            };
            // Requested, approved, and waiting in the first office's queue.
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            Assert.True((await student.PostAsync("/api/clearance/me/request", null)).IsSuccessStatusCode);
            var me = JsonDocument.Parse(await student.GetStringAsync("/api/clearance/me")).RootElement;
            var clearanceId = me.GetProperty("clearance").GetProperty("id").GetGuid();
            Assert.True((await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { clearanceId }, action = "approve" })).IsSuccessStatusCode);
            me = JsonDocument.Parse(await student.GetStringAsync("/api/clearance/me")).RootElement;
            var first = me.GetProperty("clearance").GetProperty("items").EnumerateArray().Single(i => i.GetProperty("signOrder").GetInt32() == 1).GetProperty("id").GetGuid();
            Assert.True((await student.PostAsync($"/api/clearance/me/items/{first}/request-signing", null)).IsSuccessStatusCode);

            counts["/api/clearance/me (in a queue)"] = await CountAsync(student, "/api/clearance/me");
            counts["/api/dashboard/subsystems"] = await CountAsync(student, "/api/dashboard/subsystems");
            AssertWithin(ClearanceBudgets, counts);
        }

        /// <summary>Earlier terms, each with a semester clearance that nobody was enrolled in, so they block no one.</summary>
        private async Task PastClearancesAsync(int terms)
        {
            for (var i = 0; i < terms; i++)
            {
                var past = await scenario.PastTermAsync();
                await using var scope = app.Scope(out var db);
                db.ClearancePeriods.Add(new ClearancePeriod { SemesterId = past.Id, OpenDate = past.EndDate.AddDays(-20), CloseDate = past.EndDate });
                await db.SaveChangesAsync();
            }
        }

        /// <summary>The queries one GET of <paramref name="path"/> runs, after a first call that compiles them.</summary>
        private async Task<int> CountAsync(HttpClient client, string path)
        {
            await client.GetAsync(path); // warm: the first call of a kind compiles its queries
            var tag = Guid.NewGuid().ToString("N");
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add(QueryCounter.Header, tag);
            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            if (Environment.GetEnvironmentVariable("SENGEN_QUERY_DUMP") is { Length: > 0 } dump)
                File.AppendAllLines(dump, [$"### {path}", .. app.Queries.TextsFor(tag).Select(q => "  " + string.Join(' ', q.Split((char[])['\r', '\n', ' '], StringSplitOptions.RemoveEmptyEntries)))]);
            return app.Queries.For(tag);
        }

        private static void AssertWithin(Dictionary<string, int> budgets, Dictionary<string, int> counts)
        {
            var over = budgets.Where(b => counts[b.Key] > b.Value).Select(b => $"{b.Key}: {counts[b.Key]} queries, budget {b.Value}").ToList();
            Assert.True(over.Count == 0, "Over budget: " + string.Join("; ", over) + " | all: " + string.Join(", ", counts.Select(c => $"{c.Key}={c.Value}")));
        }

        // Measured 24 Dec 2026 with an earlier term's clearance on file, after the active term was read
        // once per request, the recommender reused the plan's grades, and the clearance check asked
        // about all earlier terms in one query (with these two earlier terms they were 17, 17 and 20 for the three enlistment pages, and one more for each further term).
        private static readonly Dictionary<string, int> Budgets = new()
        {
            ["/api/auth/me"] = 2,
            ["/api/nav/badges"] = 7,
            ["/api/notifications?take=8"] = 3,
            ["/api/registration/link"] = 3,
            ["/api/enlistment/mine"] = 14,
            ["/api/enlistment/sections"] = 15,
            ["/api/enlistment/recommended"] = 16,
        };

        // Measured 25 Dec 2026, after the clearance hold check was asked once per request and the
        // active term read once (before: 20, 19 and 17; the hold check ran up to four times a request).
        private static readonly Dictionary<string, int> ClearanceBudgets = new()
        {
            ["/api/clearance/me (not requested)"] = 12,
            ["/api/clearance/me (in a queue)"] = 14,
            ["/api/dashboard/subsystems"] = 15,
        };
    }
}
