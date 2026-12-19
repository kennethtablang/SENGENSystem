using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common.Auth;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The Role access page: a tick taken away is refused by the server, a tick given opens that function and
    /// nothing else, and the limits hold (no office function for a student, nothing of the Super Admin's).
    /// </summary>
    [Collection(AppCollection.Name)]
    public class RoleAccessTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string Registrar = "registrar@stialaminos.local";
        private const string Cashier = "cashier@stialaminos.local";
        private const string Admission = "admissionofficer@stialaminos.local";

        private Task<HttpClient> AdminAsync() => app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");

        private static Task<HttpResponseMessage> SetAsync(HttpClient admin, string function, string role, bool allowed) =>
            admin.PutAsJsonAsync("/api/role-access", new { changes = new[] { new { function, role, allowed } } });

        private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string url) => (await client.GetAsync(url)).StatusCode;

        private async Task ResetAsync()
        {
            await using (var scope = app.Scope(out var db)) await db.RoleFunctionRules.ExecuteDeleteAsync();
            app.Services.GetRequiredService<RoleAccess>().Forget();
        }

        [SqlFact]
        public async Task A_function_turned_off_is_refused_at_once_and_works_again_when_turned_back_on()
        {
            var admin = await AdminAsync();
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            try
            {
                Assert.Equal(HttpStatusCode.OK, await StatusAsync(registrar, "/api/enlistment/approvals"));
                Assert.Equal(HttpStatusCode.OK, (await SetAsync(admin, "/approvals", "Registrar", false)).StatusCode);

                var refused = await registrar.GetAsync("/api/enlistment/approvals");
                Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
                Assert.Contains("turned off for your role", await refused.Content.ReadAsStringAsync());
                Assert.Equal(HttpStatusCode.OK, await StatusAsync(admin, "/api/enlistment/approvals"));      // admins keep everything
                Assert.Equal(HttpStatusCode.OK, await StatusAsync(registrar, "/api/documents"));             // the rest is untouched
                var mine = await registrar.GetFromJsonAsync<JsonElement>("/api/role-access/mine");
                Assert.Equal("/approvals", Assert.Single(mine.GetProperty("off").EnumerateArray()).GetString());
                var badges = await registrar.GetFromJsonAsync<JsonElement>("/api/nav/badges");
                Assert.Equal(1, badges.GetProperty("roleAccess").GetProperty("off").GetArrayLength());

                Assert.Equal(HttpStatusCode.OK, (await SetAsync(admin, "/approvals", "Registrar", true)).StatusCode);
                Assert.Equal(HttpStatusCode.OK, await StatusAsync(registrar, "/api/enlistment/approvals"));
                await using var scope = app.Scope(out var db);
                Assert.False(await db.RoleFunctionRules.AnyAsync());                                         // the default again, so nothing stored
                Assert.Equal(2, await db.AuditEntries.CountAsync(a => a.Action == AuditAction.RoleAccessChanged && a.EntityId == "Registrar /approvals"));
            }
            finally { await ResetAsync(); }
        }

        [SqlFact]
        public async Task A_function_given_to_a_role_opens_that_function_and_nothing_else()
        {
            var admin = await AdminAsync();
            var cashier = await app.SignedInAsync(Cashier, StaffPassword);
            try
            {
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(cashier, "/api/enlistment/approvals"));
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(cashier, "/api/audit"));
                await SetAsync(admin, "/approvals", "Cashier", true);
                await SetAsync(admin, "/audit", "Cashier", true);

                Assert.Equal(HttpStatusCode.OK, await StatusAsync(cashier, "/api/enlistment/approvals"));
                Assert.Equal(HttpStatusCode.OK, await StatusAsync(cashier, "/api/audit"));
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(cashier, "/api/documents"));        // also the Registrar's
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(cashier, "/api/school-years"));     // also the School Admin's
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(cashier, "/api/role-access"));
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(cashier, "/api/users"));

                // Registration (SIS) comes with the Admission Officer's rights: correcting, not deciding.
                Guid registration;
                await using (var scope = app.Scope(out var db)) registration = await db.StudentRegistrations.Select(r => r.Id).FirstAsync();
                await SetAsync(admin, "/registrations", "Cashier", true);
                Assert.Equal(HttpStatusCode.OK, await StatusAsync(cashier, $"/api/registration/{registration}"));
                Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PutAsJsonAsync($"/api/registration/{registration}", new { status = "Rejected" })).StatusCode);

                await SetAsync(admin, "/audit", "Cashier", false);
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(cashier, "/api/audit"));
            }
            finally { await ResetAsync(); }
        }

        [SqlFact]
        public async Task A_list_two_pages_share_is_refused_only_when_both_are_off()
        {
            var admin = await AdminAsync();
            var admission = await app.SignedInAsync(Admission, StaffPassword);
            try
            {
                await SetAsync(admin, "/registrations", "AdmissionOfficer", false);
                await SetAsync(admin, "/term-activations", "AdmissionOfficer", false);
                Assert.Equal(HttpStatusCode.OK, await StatusAsync(admission, "/api/registration"));          // Assign student number reads it too
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(admission, "/api/registration/term-activation"));
                await SetAsync(admin, "/assign-student-number", "AdmissionOfficer", false);
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(admission, "/api/registration"));
            }
            finally { await ResetAsync(); }
        }

        [SqlFact]
        public async Task Reports_bring_the_dashboard_figures_they_read_but_turning_them_off_leaves_the_dashboard_alone()
        {
            var admin = await AdminAsync();
            var cashier = await app.SignedInAsync(Cashier, StaffPassword);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            try
            {
                foreach (var page in new[] { "/reports", "/reports/faculty-load" })
                {
                    Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(cashier, "/api/dashboard/metrics"));
                    await SetAsync(admin, page, "Cashier", true);
                    Assert.Equal(HttpStatusCode.OK, await StatusAsync(cashier, "/api/dashboard/metrics"));
                    await SetAsync(admin, page, "Cashier", false);
                    await SetAsync(admin, page, "Registrar", false);
                }
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(registrar, "/api/reports/enlistment"));
                Assert.Equal(HttpStatusCode.OK, await StatusAsync(registrar, "/api/dashboard/metrics"));
            }
            finally { await ResetAsync(); }
        }

        [SqlFact]
        public async Task The_limits_hold_and_only_admins_may_change_access()
        {
            var admin = await AdminAsync();
            foreach (var (function, role) in new[]
            {
                ("/users", "Registrar"), ("/parameters", "SchoolAdmin"), ("/survey-admin", "AcademicHead"), // the Super Admin's
                ("/approvals", "Student"), ("/audit", "Student"),                                           // an office function for a student
                ("/ojt/monitoring", "Registrar"), ("/file-backups", "Cashier"),                             // opens medical certificates
                ("/approvals", "SchoolAdmin"), ("/approvals", "SuperAdmin"),                                // an admin cannot be locked out
                ("/role-access", "Registrar"), ("/nothing", "Registrar"), ("/approvals", "99"), ("/approvals", "Nobody")
            })
            {
                Assert.True(HttpStatusCode.BadRequest == (await SetAsync(admin, function, role, true)).StatusCode, $"{function} for {role}");
                Assert.True(HttpStatusCode.BadRequest == (await SetAsync(admin, function, role, false)).StatusCode, $"{function} for {role}");
            }

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(registrar, "/api/role-access"));
            Assert.Equal(HttpStatusCode.Forbidden, (await SetAsync(registrar, "/audit", "Registrar", true)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(app.CreateClient(), "/api/role-access/mine"));

            var super = await app.SignedInAsync("superadmin@stialaminos.local", SengenAppFactory.SuperAdminPassword);
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(super, "/api/role-access"));
            await using var scope = app.Scope(out var db);
            Assert.False(await db.RoleFunctionRules.AnyAsync());
        }

        /// <summary>A new endpoint guarded by a role must be put behind a function, or the page would miss it.</summary>
        [SqlFact]
        public void Every_address_a_role_guards_belongs_to_a_function_that_role_has()
        {
            // Allowed by the endpoint for a role whose own page does not call it.
            string[] known =
            [
                "AcademicHead POST /api/enlistment/approvals/sections/{sectionId:guid}/capacity",
                "AcademicHead GET /api/prospectus/students/{registrationId:guid}/registration-form.pdf"
            ];
            var problems = new List<string>();
            foreach (var endpoint in app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
            {
                var roles = endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>().SelectMany(p => p.Requirements).OfType<RolesAuthorizationRequirement>().ToList();
                var route = endpoint.RoutePattern.RawText!;
                if (roles.Count == 0 || RoleFunctions.IsShared(route)) continue;
                foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
                {
                    var functions = RoleFunctions.Behind(method, route);
                    if (functions.Count == 0) problems.Add($"{method} {route} is behind no function");
                    else problems.AddRange(roles.Select(r => r.AllowedRoles).Aggregate((a, b) => a.Intersect(b))
                        .Where(r => r is not ("SchoolAdmin" or "SuperAdmin") && !functions.Any(f => f.Defaults.Contains(Enum.Parse<UserRole>(r))))
                        .Select(r => $"{r} {method} {route}").Except(known));
                }
            }
            Assert.True(problems.Count == 0, string.Join('\n', problems));
        }

        /// <summary>
        /// Every button of a function, not only its page: a role given the function passes the role check of each
        /// address behind it, saving and approving included.
        /// </summary>
        [SqlFact]
        public void A_role_given_a_function_passes_every_role_check_behind_it()
        {
            var problems = new List<string>();
            var endpoints = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
            foreach (var function in RoleFunctions.All.Where(f => f.Scope == FunctionScope.Office))
            {
                var checkedAny = false;
                foreach (var endpoint in endpoints)
                {
                    var route = endpoint.RoutePattern.RawText!;
                    var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
                    if (!methods.Any(m => RoleFunctions.Behind(m, route).Contains(function))) continue;
                    checkedAny = true;
                    if (route.StartsWith("/api/clearance/admin/")) continue; // waive, reverse, revoke: the School Admin's, and the page shows them to no one else
                    var refused = endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>().SelectMany(p => p.Requirements).OfType<RolesAuthorizationRequirement>()
                        .Any(r => !r.AllowedRoles.Contains(function.ActsAs.ToString()));
                    if (refused) problems.Add($"{function.Key}: {string.Join(',', methods)} {route} refuses {function.ActsAs}");
                }
                if (!checkedAny) problems.Add($"{function.Key} has no address");
            }
            Assert.True(problems.Count == 0, string.Join('\n', problems));
        }

        /// <summary>The sidebar and the server must agree on who has a function from the start.</summary>
        [Fact]
        public void The_sidebar_has_the_same_functions_and_defaults()
        {
            var nav = File.ReadAllText(Path.Combine(SourceFolder(), "..", "..", "sengensystem.client", "src", "features", "shell", "nav.js"));
            // A list of roles several entries share is named once: put it back in place.
            foreach (Match shared in Regex.Matches(nav, @"const (\w+) = (\['[^\]]*\]);")) nav = nav.Replace($"roles: {shared.Groups[1].Value}", $"roles: {shared.Groups[2].Value}");
            nav = nav[..nav.IndexOf("export const navMinor", StringComparison.Ordinal)];
            var pages = Regex.Matches(nav, @"to: '([^']+)',\s+label: '([^']+)',.*?roles: \[([^\]]*)\]", RegexOptions.Singleline)
                .Where(m => m.Groups[1].Value is not ("/" or "/notifications" or "/survey" or "/role-access")) // always on
                .ToDictionary(m => m.Groups[1].Value, m => (Label: m.Groups[2].Value,
                    Roles: string.Join(',', Regex.Matches(m.Groups[3].Value, @"\w+").Select(r => r.Value).Except(["SchoolAdmin", "SuperAdmin"]).Order())));

            Assert.Equal(pages.Keys.Order(), RoleFunctions.All.Select(f => f.Key).Order());
            foreach (var f in RoleFunctions.All)
            {
                Assert.Equal((f.Key, f.Label, string.Join(',', f.Defaults.Select(r => r.ToString()).Order())), (f.Key, pages[f.Key].Label, pages[f.Key].Roles));
            }
        }

        private static string SourceFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
    }
}
