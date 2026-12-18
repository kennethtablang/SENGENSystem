using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Auth.Me
{
    // Vertical slice: return the authenticated user's profile (session restore for the client).
    public static class MeEndpoint
    {
        public static IEndpointRouteBuilder MapMe(this IEndpointRouteBuilder app)
        {
            app.MapGet("/api/auth/me", HandleAsync).RequireAuthorization();
            app.MapGet("/api/auth/idle", IdleAsync).RequireAuthorization();
            return app;
        }

        // How long this account may sit idle before its pages sign it out; 0 means never (NFR-09).
        private static async Task<IResult> IdleAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
            var role = await db.Users.Where(u => u.Id == userId).Select(u => (UserRole?)u.Role).FirstOrDefaultAsync(cancellationToken);
            var settings = await db.GetSettingsAsync(cancellationToken);
            return Results.Ok(new { minutes = role == UserRole.Student ? settings.StudentIdleMinutes : settings.StaffIdleMinutes });
        }

        private static async Task<IResult> HandleAsync(
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken)
        {
            var idClaim = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(idClaim, out var userId))
            {
                return Results.Unauthorized();
            }

            var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken);
            return user is null
                ? Results.Unauthorized()
                : Results.Ok(AuthUserDto.From(user));
        }
    }
}
