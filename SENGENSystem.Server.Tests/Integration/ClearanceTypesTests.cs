using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>More than one kind of clearance (CLR-02, BR-C7), what setup says is missing, and the idle sign-out setting (NFR-09).</summary>
    [Collection(AppCollection.Name)]
    public class ClearanceTypesTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";

        private static string Day(int offset) => InstitutionClock.Today.AddDays(offset).ToString("yyyy-MM-dd");

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static async Task<JsonElement> GetAsync(HttpClient client, string url) => await JsonAsync(await client.GetAsync(url));

        private static List<string?> Texts(JsonElement list) => list.EnumerateArray().Select(x => x.GetString()).ToList();

        private Task<HttpClient> AdminAsync() => app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");

        /// <summary>Opens a type's period today, written directly: the term's dates are shared by every test.</summary>
        private async Task OpenPeriodAsync(Semester term, Guid typeId)
        {
            await using var scope = app.Scope(out var db);
            var period = await db.ClearancePeriods.FirstOrDefaultAsync(p => p.SemesterId == term.Id && p.ClearanceTypeId == typeId);
            if (period is null) db.ClearancePeriods.Add(period = new ClearancePeriod { SemesterId = term.Id, ClearanceTypeId = typeId });
            period.OpenDate = InstitutionClock.Today.AddDays(-1);
            period.CloseDate = InstitutionClock.Today.AddDays(30);
            await db.SaveChangesAsync();
        }

        [SqlFact]
        public async Task A_student_can_have_two_kinds_of_clearance_each_with_its_own_offices_in_one_queue()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var admin = await AdminAsync();
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            var cashier = await app.SignedInAsync("cashier@stialaminos.local", StaffPassword);
            var registrar = await app.SignedInAsync("registrar@stialaminos.local", StaffPassword);
            await OpenPeriodAsync(term, ClearanceType.DefaultId);
            var (_, email) = await s.StudentAsync(term);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);

            // With one kind, nothing says "type": the student simply has a clearance.
            Assert.Equal(1, (await GetAsync(student, "/api/clearance/me")).GetProperty("types").GetArrayLength());

            var offices = (await GetAsync(admin, "/api/clearance/setup")).GetProperty("offices").EnumerateArray()
                .ToDictionary(o => o.GetProperty("kind").GetString()!, o => o.GetProperty("id").GetGuid());
            var name = $"Graduation {Guid.NewGuid():N}"[..20];
            object Type(string typeName, bool active, params string[] kinds) => new { name = typeName, isActive = active, officeIds = kinds.Select(k => offices[k]) };

            // Refused: no office but the School Admin, and a name already taken.
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/clearance/setup/types", Type(name, true, "SchoolAdmin"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/clearance/setup/types", Type("Semester clearance", true, "Cashier"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await registrar.PostAsJsonAsync("/api/clearance/setup/types", Type(name, true, "Cashier"))).StatusCode);
            var typeId = (await JsonAsync(await admin.PostAsJsonAsync("/api/clearance/setup/types", Type(name, true, "Cashier", "Registrar")))).GetProperty("id").GetGuid();
            try
            {
                Assert.Contains(Texts((await GetAsync(admin, "/api/clearance/setup")).GetProperty("todo")), t => t!.StartsWith($"{name}: set the opening"));
                await OpenPeriodAsync(term, typeId);

                // Requested separately: the second is not "already requested".
                await JsonAsync(await student.PostAsync($"/api/clearance/me/request?type={ClearanceType.DefaultId}", null));
                await JsonAsync(await student.PostAsync($"/api/clearance/me/request?type={typeId}", null));
                Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync($"/api/clearance/me/request?type={typeId}", null)).StatusCode);

                async Task<JsonElement> MineAsync(Guid type) => await GetAsync(student, $"/api/clearance/me?type={type}");
                var ids = new[] { ClearanceType.DefaultId, typeId };
                var clearances = new List<Guid>();
                foreach (var id in ids) clearances.Add((await MineAsync(id)).GetProperty("clearance").GetProperty("id").GetGuid());
                Assert.NotEqual(clearances[0], clearances[1]);
                var requests = (await GetAsync(head, "/api/clearance/requests")).GetProperty("requests").EnumerateArray()
                    .Where(r => clearances.Contains(r.GetProperty("id").GetGuid())).Select(r => r.GetProperty("type").GetString()).Order().ToList();
                Assert.Equal(new[] { name, "Semester clearance" }.Order(), requests);
                await JsonAsync(await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = clearances, action = "approve" }));

                // Each has its own offices, numbered from one.
                static List<(int, string?)> Steps(JsonElement mine) => mine.GetProperty("clearance").GetProperty("items").EnumerateArray()
                    .Select(i => (i.GetProperty("signOrder").GetInt32(), i.GetProperty("office").GetString())).ToList();
                Assert.Equal(5, Steps(await MineAsync(ClearanceType.DefaultId)).Count);
                Assert.Equal([(1, "Cashier"), (2, "Registrar"), (3, "School Admin")], Steps(await MineAsync(typeId)));

                // One line at the office: the two requests get different numbers, and each says which clearance it is for.
                foreach (var id in ids)
                {
                    var first = (await MineAsync(id)).GetProperty("clearance").GetProperty("items")[0].GetProperty("id").GetGuid();
                    await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{first}/request-signing", null));
                }
                var waiting = (await GetAsync(cashier, $"/api/clearance/staff/queue?officeId={offices["Cashier"]}")).GetProperty("waiting").EnumerateArray().ToList();
                Assert.Equal(waiting.Count, waiting.Select(w => w.GetProperty("queueNo").GetInt32()).Distinct().Count());
                var graduation = Assert.Single(waiting, w => w.GetProperty("type").GetString() == name);
                await JsonAsync(await cashier.PostAsync($"/api/clearance/staff/signing/{graduation.GetProperty("id").GetGuid()}/sign", null));

                // Signing one leaves the other where it was.
                Assert.Equal("Signed", (await MineAsync(typeId)).GetProperty("clearance").GetProperty("items")[0].GetProperty("status").GetString());
                Assert.Equal("Waiting", (await MineAsync(ClearanceType.DefaultId)).GetProperty("clearance").GetProperty("items")[0].GetProperty("status").GetString());

                // Finish the short one: its certificate is issued while the semester clearance is still open.
                foreach (var (client, n) in new[] { (registrar, 1), (admin, 2) })
                {
                    var item = (await MineAsync(typeId)).GetProperty("clearance").GetProperty("items")[n].GetProperty("id").GetGuid();
                    await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{item}/request-signing", null));
                    await using var scope = app.Scope(out var db);
                    var request = await db.SigningRequests.Where(r => r.ItemId == item).Select(r => r.Id).SingleAsync();
                    await JsonAsync(n == 1 ? await client.PostAsync($"/api/clearance/staff/signing/{request}/sign", null)
                        : await client.PostAsJsonAsync($"/api/clearance/staff/signing/{request}/fully-cleared", new { confirm = true }));
                }
                var done = await MineAsync(typeId);
                Assert.Equal("FullyCleared", done.GetProperty("clearance").GetProperty("status").GetString());
                var pdf = await student.GetAsync($"/api/clearance/certificates/{done.GetProperty("certificate").GetProperty("id").GetGuid()}/pdf");
                Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
                Assert.Equal(JsonValueKind.Null, (await MineAsync(ClearanceType.DefaultId)).GetProperty("certificate").ValueKind);

                // The status page lists both, and the plain page opens the one still in progress.
                var rows = (await GetAsync(admin, "/api/clearance/staff/overview")).GetProperty("rows").EnumerateArray()
                    .Where(r => clearances.Contains(r.GetProperty("id").GetGuid())).ToList();
                Assert.Equal(2, rows.Count);
                Assert.Equal(ClearanceType.DefaultId, (await GetAsync(student, "/api/clearance/me")).GetProperty("typeId").GetGuid());
                Assert.True((await admin.GetAsync("/api/clearance/staff/overview/export")).IsSuccessStatusCode);

                // No longer offered: new students do not see it, this one keeps theirs.
                await JsonAsync(await admin.PutAsJsonAsync($"/api/clearance/setup/types/{typeId}", Type(name, false, "Cashier", "Registrar")));
                var (_, otherEmail) = await s.StudentAsync(term);
                var other = await app.SignedInAsync(otherEmail, EnlistmentScenario.StudentPassword);
                Assert.Equal(1, (await GetAsync(other, "/api/clearance/me")).GetProperty("types").GetArrayLength());
                Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsync($"/api/clearance/me/request?type={typeId}", null)).StatusCode);
                Assert.Equal(2, (await GetAsync(student, "/api/clearance/me")).GetProperty("types").GetArrayLength());
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                var ids = await db.Clearances.Where(c => c.Period!.ClearanceTypeId == typeId).Select(c => c.Id).ToListAsync();
                await db.ClearanceCertificates.Where(c => ids.Contains(c.ClearanceId)).ExecuteDeleteAsync();
                await db.SigningRequests.Where(r => ids.Contains(r.Item!.ClearanceId)).ExecuteDeleteAsync();
                await db.ClearanceItems.Where(i => ids.Contains(i.ClearanceId)).ExecuteDeleteAsync();
                await db.Clearances.Where(c => ids.Contains(c.Id)).ExecuteDeleteAsync();
                await db.ClearancePeriods.Where(p => p.ClearanceTypeId == typeId).ExecuteDeleteAsync();
                await db.ClearanceTypes.Where(t => t.Id == typeId).ExecuteDeleteAsync();
            }
        }

        [SqlFact]
        public async Task Setup_and_the_request_list_say_when_an_office_has_no_one_to_sign()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            await OpenPeriodAsync(term, ClearanceType.DefaultId);
            var admin = await AdminAsync();
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            async Task<bool> WarnedAsync() =>
                Texts((await GetAsync(admin, "/api/clearance/setup")).GetProperty("todo")).Any(t => t!.StartsWith("Cashier: no one can sign today"));

            Assert.False(await WarnedAsync());
            await using (var scope = app.Scope(out var db))
            {
                await db.ClearanceSignatories.Where(x => x.Office!.Kind == ClearanceOfficeKind.Cashier)
                    .ExecuteUpdateAsync(u => u.SetProperty(x => x.ValidTo, InstitutionClock.Today.AddDays(-1)));
            }
            try
            {
                Assert.True(await WarnedAsync());
                Assert.Contains("Cashier", Texts((await GetAsync(head, "/api/clearance/requests")).GetProperty("unstaffedOffices")));
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                await db.ClearanceSignatories.Where(x => x.Office!.Kind == ClearanceOfficeKind.Cashier)
                    .ExecuteUpdateAsync(u => u.SetProperty(x => x.ValidTo, (DateOnly?)null));
            }
            Assert.False(await WarnedAsync());
        }

        [SqlFact]
        public async Task Idle_sign_out_is_off_until_set_and_can_differ_for_staff_and_students()
        {
            var s = new EnlistmentScenario(app);
            var (_, email) = await s.StudentAsync(await s.ActiveTermAsync());
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var admin = await app.SignedInAsync("superadmin@stialaminos.local", SengenAppFactory.SuperAdminPassword);
            static async Task<int> MinutesAsync(HttpClient who) => (await GetAsync(who, "/api/auth/idle")).GetProperty("minutes").GetInt32();
            Task<HttpResponseMessage> SaveAsync(HttpClient who, int staff, int students) =>
                who.PutAsJsonAsync("/api/parameters/settings", new { staffIdleMinutes = staff, studentIdleMinutes = students });

            Assert.Equal((0, 0), (await MinutesAsync(admin), await MinutesAsync(student)));
            Assert.Equal(HttpStatusCode.Forbidden, (await SaveAsync(student, 15, 0)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(admin, 2, 0)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(admin, 15, -1)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(admin, 481, 0)).StatusCode);
            try
            {
                await JsonAsync(await SaveAsync(admin, 15, 60));
                Assert.Equal((15, 60), (await MinutesAsync(admin), await MinutesAsync(student)));
                Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/auth/idle")).StatusCode);
            }
            finally
            {
                await JsonAsync(await SaveAsync(admin, 0, 0));
            }
        }
    }
}
