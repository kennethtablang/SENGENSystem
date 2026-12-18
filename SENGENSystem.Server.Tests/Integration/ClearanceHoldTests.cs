using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>An unfinished clearance keeps a student out of the next term until it is done or the Academic Head allows it.</summary>
    [Collection(AppCollection.Name)]
    public class ClearanceHoldTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string Holds = "/api/clearance/holds";

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private async Task<Guid> PeriodAsync(Semester term)
        {
            await using var scope = app.Scope(out var db);
            var period = new ClearancePeriod { SemesterId = term.Id, OpenDate = term.EndDate.AddDays(-20), CloseDate = term.EndDate };
            db.ClearancePeriods.Add(period);
            await db.SaveChangesAsync();
            return period.Id;
        }

        private async Task ClearanceAsync(Guid student, Guid period, ClearanceStatus status)
        {
            await using var scope = app.Scope(out var db);
            db.Clearances.Add(new Clearance { StudentRegistrationId = student, PeriodId = period, Status = status });
            await db.SaveChangesAsync();
        }

        private static async Task<bool> EligibleAsync(HttpClient student) =>
            (await JsonAsync(await student.GetAsync("/api/enlistment/sections"))).GetProperty("eligibility").GetProperty("eligible").GetBoolean();

        [SqlFact]
        public async Task An_unfinished_clearance_stops_activation_authorization_and_enlistment_until_it_is_allowed()
        {
            var s = new EnlistmentScenario(app);
            var active = await s.ActiveTermAsync();
            var past = await s.PastTermAsync();
            var (registration, email) = await s.StudentAsync(active);
            await ClearanceAsync(registration.Id, await PeriodAsync(past), ClearanceStatus.Open);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            var admission = await app.SignedInAsync("admissionofficer@stialaminos.local", StaffPassword);
            var who = new { studentNumber = registration.StudentNumber, lastName = registration.LastName };
            var activation = new { who.studentNumber, who.lastName, semesterId = active.Id, yearLevel = 1, confirmed = true };
            const string request = "/api/registration/term-activation";

            // Every way into the term says which clearance is in the way.
            Assert.False(await EligibleAsync(student));
            Assert.Contains(past.Name, (await JsonAsync(await student.GetAsync("/api/clearance/me"))).GetProperty("enrollmentBlock").GetString());
            Assert.Contains(past.Name, (await JsonAsync(await app.CreateClient().PostAsJsonAsync($"{request}/lookup", who))).GetProperty("clearanceBlock").GetString());
            Assert.Equal(HttpStatusCode.Conflict, (await app.CreateClient().PostAsJsonAsync(request, activation)).StatusCode);
            Guid filed;
            await using (var scope = app.Scope(out var db))
            {
                (await db.StudentRegistrations.SingleAsync(r => r.Id == registration.Id)).IsPreAuthorized = false;
                var row = new TermActivation { StudentRegistrationId = registration.Id, SemesterId = active.Id }; // filed before the rule
                db.TermActivations.Add(row);
                await db.SaveChangesAsync();
                filed = row.Id;
            }
            Assert.Equal(HttpStatusCode.Conflict, (await admission.PostAsJsonAsync($"{request}/{filed}/validate", new { approve = true })).StatusCode);
            Assert.Contains(past.Name, await (await admission.PostAsync($"/api/pre-authorization/{registration.Id}", null)).Content.ReadAsStringAsync());

            // Only the Academic Head allows it, with a reason.
            var allow = new { registrationIds = new[] { registration.Id }, reason = "Balance is covered by a promissory note." };
            Assert.Equal(HttpStatusCode.Forbidden, (await admission.PostAsJsonAsync($"{Holds}/allow", allow)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await head.PostAsJsonAsync($"{Holds}/allow", new { allow.registrationIds, reason = " " })).StatusCode);
            async Task<int> ListedAsync(string view) =>
                (await JsonAsync(await head.GetAsync($"{Holds}?view={view}&search={registration.StudentNumber}"))).GetProperty("total").GetInt32();
            Assert.Equal((1, 0), (await ListedAsync("blocked"), await ListedAsync("allowed")));
            await JsonAsync(await head.PostAsJsonAsync($"{Holds}/allow", allow));
            Assert.Equal((0, 1), (await ListedAsync("blocked"), await ListedAsync("allowed")));
            Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsJsonAsync($"{Holds}/allow", allow)).StatusCode);

            await JsonAsync(await admission.PostAsJsonAsync($"{request}/{filed}/validate", new { approve = true }));
            await using (var scope = app.Scope(out var db))
            {
                (await db.StudentRegistrations.SingleAsync(r => r.Id == registration.Id)).IsPreAuthorized = true;
                await db.SaveChangesAsync();
                Assert.Contains("promissory note", (await db.AuditEntries.SingleAsync(a => a.Action == AuditAction.ClearanceOverrideChanged && a.EntityId == registration.Id.ToString())).Summary);
            }
            Assert.True(await EligibleAsync(student));

            // Withdrawn, the block is back.
            await JsonAsync(await head.PostAsync($"{Holds}/{registration.Id}/withdraw", null));
            Assert.False(await EligibleAsync(student));
        }

        [SqlFact]
        public async Task Finished_current_and_unscheduled_clearances_block_nobody()
        {
            var s = new EnlistmentScenario(app);
            var active = await s.ActiveTermAsync();
            var (cleared, clearedEmail) = await s.StudentAsync(active);
            var past = await s.PastTermAsync();
            await ClearanceAsync(cleared.Id, await PeriodAsync(past), ClearanceStatus.FullyCleared);

            // Enrolled in a term that never had a clearance period, as before the school used this.
            var (old, oldEmail) = await s.StudentAsync(active);
            var before = await s.PastTermAsync();
            await s.RequestAsync(old, await s.SectionAsync((await s.SubjectsAsync(active, 1))[0], before), SlotRequestStatus.Approved);

            foreach (var email in new[] { clearedEmail, oldEmail })
            {
                var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
                Assert.True(await EligibleAsync(student));
            }
        }

        [SqlFact]
        public async Task A_clearance_never_requested_also_blocks_and_can_still_be_requested_late()
        {
            var s = new EnlistmentScenario(app);
            var active = await s.ActiveTermAsync();
            var past = await s.PastTermAsync();
            var period = await PeriodAsync(past);
            var (registration, email) = await s.StudentAsync(active);
            await s.RequestAsync(registration, await s.SectionAsync((await s.SubjectsAsync(active, 1))[0], past), SlotRequestStatus.Approved);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            Assert.False(await EligibleAsync(student));

            var mine = await JsonAsync(await student.GetAsync("/api/clearance/me"));
            Assert.Equal(period, mine.GetProperty("periodId").GetGuid());
            Assert.True(mine.GetProperty("isLateRequest").GetBoolean());
            Assert.True(mine.GetProperty("canRequest").GetBoolean());
            await JsonAsync(await student.PostAsync($"/api/clearance/me/request?earlierPeriod={period}", null));
            Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync($"/api/clearance/me/request?earlierPeriod={period}", null)).StatusCode);

            // Someone who was not enrolled then cannot ask for it.
            var (_, other) = await s.StudentAsync(active);
            var stranger = await app.SignedInAsync(other, EnlistmentScenario.StudentPassword);
            Assert.Equal(HttpStatusCode.Conflict, (await stranger.PostAsync($"/api/clearance/me/request?earlierPeriod={period}", null)).StatusCode);
        }
    }
}
