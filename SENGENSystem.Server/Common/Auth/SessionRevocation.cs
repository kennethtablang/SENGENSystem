using System.Globalization;
using System.Security.Claims;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Common.Auth
{
    /// <summary>
    /// Signing out every session an account has open, without keeping a list of sessions: each
    /// token carries the account's <see cref="User.SessionVersion"/> from when it was issued, and
    /// <see cref="PasswordChangeGate"/> refuses one whose number is no longer current.
    /// </summary>
    public static class SessionRevocation
    {
        /// <summary>The claim the session version travels in.</summary>
        public const string ClaimType = "sv";

        public static Claim ClaimFor(User user) =>
            new(ClaimType, user.SessionVersion.ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer32);

        /// <summary>End every token issued so far. A token created afterwards carries the new number.</summary>
        public static void RevokeAll(User user) => user.SessionVersion++;

        /// <summary>
        /// Whether this principal's token was issued under an earlier session version. A token with
        /// no version (issued before tokens carried one) counts as version 0, so sessions open when
        /// this shipped stay valid until that account's password next changes.
        /// </summary>
        public static bool IsRevoked(ClaimsPrincipal principal, int currentVersion)
        {
            var claim = principal.FindFirstValue(ClaimType);
            var tokenVersion = int.TryParse(claim, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
            return tokenVersion != currentVersion;
        }
    }
}
