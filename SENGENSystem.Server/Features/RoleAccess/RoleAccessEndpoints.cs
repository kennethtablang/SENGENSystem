using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Auth;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.RoleAccess
{
    public record RoleAccessChange(string? Function, string? Role, bool Allowed);

    public record SaveRoleAccessRequest(List<RoleAccessChange>? Changes);

    /// <summary>The Role access page: which functions each role has. For the School Admin and the Super Admin.</summary>
    public static class RoleAccessEndpoints
    {
        public static IEndpointRouteBuilder MapRoleAccess(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/role-access").RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.SchoolAdmin)));
            group.MapGet("", GetAsync);
            group.MapPut("", SaveAsync);
            app.MapGet("/api/role-access/mine", async (ClaimsPrincipal user, Common.Auth.RoleAccess access, AppDbContext db, CancellationToken ct) =>
                Results.Ok(await access.ForUserAsync(user, db, ct))).RequireAuthorization();
            return app;
        }

        private static async Task<IResult> GetAsync(Common.Auth.RoleAccess access, CancellationToken ct)
        {
            var changed = await access.ChangedAsync(ct);
            return Results.Ok(new
            {
                functions = RoleFunctions.All.Select(f => new
                {
                    key = f.Key,
                    label = f.Label,
                    group = f.Group,
                    roles = Enum.GetValues<UserRole>().ToDictionary(r => r.ToString(), r => new
                    {
                        allowed = r == UserRole.SuperAdmin ? f.SchoolAdminHasIt || f.Defaults is not [UserRole.Student] // all but a student's own OJT and clearance
                            : r == UserRole.SchoolAdmin ? f.SchoolAdminHasIt
                            : Common.Auth.RoleAccess.Has(changed, f, r),
                        byDefault = f.Defaults.Contains(r),
                        canChange = f.CanChange(r)
                    })
                })
            });
        }

        private static async Task<IResult> SaveAsync(SaveRoleAccessRequest request, AppDbContext db, Common.Auth.RoleAccess access, AuditLog audit, CancellationToken ct)
        {
            var wanted = new Dictionary<(AppFunction Function, UserRole Role), bool>();
            foreach (var change in request.Changes ?? [])
            {
                var function = RoleFunctions.All.FirstOrDefault(f => f.Key == change.Function);
                if (function is null || !Enum.TryParse<UserRole>(change.Role, out var role) || !Enum.IsDefined(role))
                {
                    return Results.BadRequest(new { message = "Unknown function or role." });
                }
                if (!function.CanChange(role)) return Results.BadRequest(new { message = $"{function.Label} cannot be changed for this role." });
                wanted[(function, role)] = change.Allowed;
            }
            if (wanted.Count == 0) return Results.BadRequest(new { message = "Nothing was changed." });

            var rules = await db.RoleFunctionRules.ToListAsync(ct);
            var count = 0;
            foreach (var ((function, role), allowed) in wanted)
            {
                var rule = rules.FirstOrDefault(r => r.Function == function.Key && r.Role == role);
                var before = rule?.Allowed ?? function.Defaults.Contains(role);
                if (before == allowed) continue;
                if (allowed == function.Defaults.Contains(role)) db.RoleFunctionRules.Remove(rule!); // back to the default
                else db.RoleFunctionRules.Add(new RoleFunctionRule { Function = function.Key, Role = role, Allowed = allowed });
                audit.Record(AuditAction.RoleAccessChanged, $"{function.Label}: {(allowed ? "turned on for" : "turned off for")} {role}.", nameof(RoleFunctionRule), $"{role} {function.Key}");
                count++;
            }
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                return Results.Conflict(new { message = "Another admin changed these at the same time. Reload the page and try again." });
            }
            finally
            {
                access.Forget();
            }
            return Results.Ok(new { message = count == 0 ? "No change." : $"Saved. {count} {(count == 1 ? "change applies" : "changes apply")} now." });
        }
    }
}
