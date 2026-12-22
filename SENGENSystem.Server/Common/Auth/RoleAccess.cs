using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Ojt;

namespace SENGENSystem.Server.Common.Auth
{
    /// <summary>
    /// The ticks of the Role access page, held in memory because every request asks. A save refreshes them at
    /// once; the half minute is for a second copy of the server.
    /// </summary>
    public sealed class RoleAccess(IServiceScopeFactory scopes)
    {
        private static readonly TimeSpan KeepFor = TimeSpan.FromSeconds(30);

        private volatile Snapshot? current;

        private sealed record Snapshot(IReadOnlyDictionary<(string, UserRole), bool> Changed, DateTime ReadAtUtc);

        public void Forget() => current = null;

        /// <summary>Whether a role has a function: what an admin ticked, or the built-in default.</summary>
        public async Task<bool> HasAsync(AppFunction function, UserRole role, CancellationToken ct) => Has(await ChangedAsync(ct), function, role);

        public static bool Has(IReadOnlyDictionary<(string, UserRole), bool> changed, AppFunction function, UserRole role) =>
            function.CanChange(role) && changed.TryGetValue((function.Key, role), out var allowed) ? allowed : function.Defaults.Contains(role);

        public async Task<IReadOnlyDictionary<(string, UserRole), bool>> ChangedAsync(CancellationToken ct)
        {
            if (current is { } known && DateTime.UtcNow - known.ReadAtUtc < KeepFor) return known.Changed;
            await using var scope = scopes.CreateAsyncScope();
            var rules = await scope.ServiceProvider.GetRequiredService<AppDbContext>().RoleFunctionRules.AsNoTracking().ToListAsync(ct);
            var changed = rules.ToDictionary(r => (r.Function, r.Role), r => r.Allowed);
            current = new Snapshot(changed, DateTime.UtcNow);
            return changed;
        }

        /// <summary>The pages this user gained and lost against their role's defaults, for the client's sidebar.</summary>
        public async Task<object> ForUserAsync(ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
        {
            if (RoleOf(user) is not { } mine) return new { on = Array.Empty<string>(), off = Array.Empty<string>() };
            var changed = await ChangedAsync(ct);
            string[] Pages(bool has) => RoleFunctions.All.Where(f => f.Defaults.Contains(mine) != has && Has(changed, f, mine) == has).Select(f => f.Key).ToArray();
            // A person, not a role: a faculty member the Academic Head made OJT Coordinator.
            var coordinates = mine == UserRole.FacultyMember && OjtCommon.UserId(user) is { } id && (await OjtCoordinators.ProgramsAsync(db, id, ct)).Count > 0;
            return new { on = coordinates ? [.. Pages(true), OjtCoordinators.Home, OjtCoordinators.Page] : Pages(true), off = Pages(false) };
        }

        /// <summary>The account's own role, from its token: an admin carries every other role too, added after sign-in.</summary>
        public static UserRole? RoleOf(ClaimsPrincipal user) =>
            PasswordChangeGate.TokenRoles(user).Select(r => Enum.TryParse<UserRole>(r, out var role) ? role : (UserRole?)null).FirstOrDefault(r => r is not null);
    }

    /// <summary>
    /// Makes the Role access page real on the server, not only in the sidebar. A request to a function turned
    /// off for the role is refused. A request to one the role was given borrows the rights of the role that
    /// owns it, for this request only, so every existing role check keeps working as written.
    /// </summary>
    public static class RoleAccessGate
    {
        public static IApplicationBuilder UseRoleAccess(this IApplicationBuilder app) =>
            app.Use(async (context, next) =>
            {
                // The School Admin reaches every office function through its extra roles, but not the ones
                // marked as not theirs: OJT monitoring, OJT setup and File backups belong to the Academic
                // Head, the OJT Coordinators and the Super Admin (the user's decision, Dec 23 2026), and a
                // student's own pages to the student. Refused only where every function behind the address
                // is such a one, so an address shared with an office function still answers.
                if (context.User.Identity is ClaimsIdentity { IsAuthenticated: true }
                    && RoleAccess.RoleOf(context.User) == UserRole.SchoolAdmin
                    && context.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } adminRoute }
                    && RoleFunctions.Behind(context.Request.Method, adminRoute) is { Count: > 0 } adminFunctions
                    && adminFunctions.All(f => !f.SchoolAdminHasIt && f.Scope != FunctionScope.SuperAdminOnly)
                    && !RoleFunctions.IsShared(adminRoute))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(
                        new { message = "This function is not part of the School Admin's work." }, context.RequestAborted);
                    return;
                }

                if (context.User.Identity is ClaimsIdentity { IsAuthenticated: true } identity
                    && context.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } route }
                    && RoleAccess.RoleOf(context.User) is { } role and not (UserRole.SchoolAdmin or UserRole.SuperAdmin)
                    && RoleFunctions.Behind(context.Request.Method, route) is { Count: > 0 } functions)
                {
                    var changed = await context.RequestServices.GetRequiredService<RoleAccess>().ChangedAsync(context.RequestAborted);
                    var has = functions.Where(f => RoleAccess.Has(changed, f, role)).ToList();
                    if (has.Count == 0 && functions.Any(f => f.Defaults.Contains(role)) && !RoleFunctions.IsShared(route))
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        await context.Response.WriteAsJsonAsync(
                            new { message = "This function is turned off for your role. Ask the School Admin if you need it." }, context.RequestAborted);
                        return;
                    }
                    foreach (var borrowed in has.Where(f => !f.Defaults.Contains(role)).Select(f => f.ActsAs).Distinct())
                    {
                        identity.AddClaim(new Claim(identity.RoleClaimType, borrowed.ToString()));
                    }
                }
                await next();
            });
    }
}
