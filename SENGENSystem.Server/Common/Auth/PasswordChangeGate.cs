using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;

namespace SENGENSystem.Server.Common.Auth
{
    /// <summary>
    /// The per-request check of a signed-in caller against their account row. It does two things.
    /// <para>
    /// <b>1. The token must still describe a live account.</b> A JWT is good for its whole lifetime
    /// (8 hours) and carries the role it was issued with. Before this check, deactivating a user or
    /// changing their role took effect only when the token expired: a deactivated Registrar could
    /// keep approving seats for the rest of the day, and a demoted School Admin kept every role. Now
    /// an authenticated <c>/api</c> or <c>/hubs</c> request whose account is gone, inactive, or no
    /// longer holds the role in the token is answered 401. The client treats that as an ended
    /// session and sends them to sign in, which issues a token with the current role.
    /// </para>
    /// <para>
    /// The role compared is the one in the <i>token</i>, not the principal's role set:
    /// <see cref="SchoolAdminClaimsTransformation"/> has already added every role to an admin by the
    /// time this runs, so a School Admin demoted to Registrar would still pass an
    /// <c>IsInRole</c> check. The transformation's claims carry the local issuer; the token's do not.
    /// </para>
    /// <para>
    /// The same 401 ends a token issued before the account's last password change or reset — one
    /// carrying an older session version (<see cref="SessionRevocation"/>) — so a reset signs out
    /// whoever had the old password.
    /// </para>
    /// <para>
    /// <b>2. <see cref="Domain.User.MustChangePassword"/>, enforced by the server rather than only by
    /// the screen.</b> The flag marks a password someone else knows — a provisioned student's emailed
    /// temporary password, or an admin seeded with the default that sits in source control — and
    /// the client's first-login screen was the only thing honouring it: the same token could call
    /// any endpoint directly and never change the password at all. While the flag is set, an
    /// authenticated <c>/api</c> request is refused with 403 unless it is one of the few the
    /// first-login screen needs: the auth endpoints (who am I, sign out, 2FA) and the password
    /// change itself. The flag is read from the account row, not the token, because the client
    /// keeps its token across the change — a claim baked in at sign-in would still say "must
    /// change" after the password had been changed.
    /// </para>
    /// <para>
    /// <c>/api/auth</c> is skipped, except <c>/api/auth/me</c>: sign-in and 2FA are anonymous (a
    /// stale header must not block signing back in), but <c>me</c> is how the client restores a
    /// session on page load, so an ended token must be refused there too. <c>me</c> stays exempt
    /// from the must-change rule — the first-login screen needs it.
    /// </para>
    /// </summary>
    public static class PasswordChangeGate
    {
        public static IApplicationBuilder UsePasswordChangeGate(this IApplicationBuilder app) =>
            app.Use(async (context, next) =>
            {
                var path = context.Request.Path;
                if (context.User.Identity?.IsAuthenticated != true
                    || !(path.StartsWithSegments("/api") || path.StartsWithSegments("/hubs"))
                    || (path.StartsWithSegments("/api/auth") && !path.StartsWithSegments("/api/auth/me")))
                {
                    await next();
                    return;
                }

                var id = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? context.User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub);
                if (Guid.TryParse(id, out var userId))
                {
                    var db = context.RequestServices.GetRequiredService<AppDbContext>();
                    var account = await db.Users.AsNoTracking()
                        .Where(u => u.Id == userId)
                        .Select(u => new { u.IsActive, u.Role, u.MustChangePassword, u.SessionVersion })
                        .FirstOrDefaultAsync(context.RequestAborted);

                    string? ended =
                        account is null || !account.IsActive ? "This account is no longer active."
                        : !TokenRoles(context.User).Contains(account.Role.ToString()) ? "Your role was changed — sign in again to continue."
                        : SessionRevocation.IsRevoked(context.User, account.SessionVersion) ? "Your password was changed — sign in again with the new one."
                        : null;
                    if (ended is not null)
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        await context.Response.WriteAsJsonAsync(new { message = ended }, context.RequestAborted);
                        return;
                    }

                    var exempt = path.StartsWithSegments("/api/auth")
                        || (path.StartsWithSegments("/api/profile/password") && HttpMethods.IsPut(context.Request.Method));
                    if (account!.MustChangePassword && !exempt && path.StartsWithSegments("/api"))
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        await context.Response.WriteAsJsonAsync(new
                        {
                            message = "Set a new password before continuing — the one you signed in with was issued to you."
                        }, context.RequestAborted);
                        return;
                    }
                }

                await next();
            });

        /// <summary>The role claims the token itself carried — not those added locally after sign-in.</summary>
        internal static IEnumerable<string> TokenRoles(ClaimsPrincipal user) =>
            user.Identities
                .SelectMany(i => i.FindAll(i.RoleClaimType))
                .Where(c => c.Issuer != ClaimsIdentity.DefaultIssuer)
                .Select(c => c.Value);
    }
}
