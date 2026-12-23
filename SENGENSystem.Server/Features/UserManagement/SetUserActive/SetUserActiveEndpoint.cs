using SENGENSystem.Server.Common.Auth;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.UserManagement.UpdateUser;

namespace SENGENSystem.Server.Features.UserManagement.SetUserActive
{
    // Vertical slice: the School Admin deactivates or reactivates an account (FR-AUTH-07). Login
    // already refuses inactive accounts. Guards prevent locking administration out: an admin
    // can't deactivate their own account or the last active School Admin.
    public record SetUserActiveRequest(bool IsActive);

    public static class SetUserActiveEndpoint
    {
        public static IEndpointRouteBuilder MapSetUserActive(this IEndpointRouteBuilder app)
        {
            app.MapPost("/api/users/{id:guid}/active", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.SuperAdmin)));
            return app;
        }

        private static async Task<IResult> HandleAsync(
            Guid id,
            SetUserActiveRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            AuditLog audit,
            CancellationToken cancellationToken)
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
            if (user is null)
            {
                return Results.NotFound(new { message = "User not found." });
            }

            // Privilege guard (AccountAuthority): only at or below the caller's own rank.
            if (AccountAuthority.RefuseManaging(principal, user) is { } refusal)
            {
                return AccountAuthority.Forbidden(refusal);
            }

            if (!request.IsActive)
            {
                Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var callerId);
                if (callerId == user.Id)
                {
                    return Results.BadRequest(new { message = "You can't deactivate your own account." });
                }

                if (await AccountAuthority.IsLastActiveAdminAsync(db, user, cancellationToken))
                {
                    return Results.BadRequest(new { message = $"You can't deactivate the last active {user.Role}." });
                }
            }

            if (user.IsActive == request.IsActive)
            {
                return Results.Ok(UserDto.From(user, await ProfileOfAsync(db, user, cancellationToken))); // no-op, already in the requested state
            }

            user.IsActive = request.IsActive;

            if (request.IsActive)
            {
                audit.Record(AuditAction.UserAccountUpdated,
                    $"Reactivated the account of {user.FullName} ({user.Email}).",
                    "User", user.Id.ToString());
            }
            else
            {
                audit.Record(AuditAction.UserAccountDeactivated,
                    $"Deactivated the account of {user.FullName} ({user.Email}).",
                    "User", user.Id.ToString());
            }

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(UserDto.From(user, await ProfileOfAsync(db, user, cancellationToken)));
        }

        // The list row is replaced with this answer, so a Faculty member keeps their department on screen.
        private static async Task<TeachingProfileView?> ProfileOfAsync(AppDbContext db, User user, CancellationToken ct) =>
            user.Role == UserRole.FacultyMember
                ? (await FacultyDepartments.ForUsersAsync(db, [user.Id], ct)).GetValueOrDefault(user.Id)
                : null;
    }
}
