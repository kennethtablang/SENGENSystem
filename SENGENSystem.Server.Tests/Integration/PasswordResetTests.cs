using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auth;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// Both ways a password is reset must leave the account usable with the new password at once:
    /// the Super Admin's reset (which exists for the locked-out user) has to lift the lockout, and a
    /// self-service reset has to clear the forced-change flag, since the owner chose that password.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class PasswordResetTests(SengenAppFactory app)
    {
        private const string SuperAdmin = "superadmin@stialaminos.local";
        private const string NewPassword = "Fresh@Reset2026";

        [SqlFact]
        public async Task An_admin_reset_lifts_the_lockout_so_the_new_password_signs_in()
        {
            var email = $"locked-{Guid.NewGuid():N}@test.local";
            var userId = await app.CreateStudentUserAsync(email, "Old@Password2026");
            await UpdateAsync(userId, u =>
            {
                u.FailedLoginCount = 0;
                u.LockedOutUntilUtc = DateTime.UtcNow.AddMinutes(15);
            });

            var admin = await app.SignedInAsync(SuperAdmin, SengenAppFactory.SuperAdminPassword);
            var reset = await admin.PostAsJsonAsync($"/api/users/{userId}/password", new { newPassword = NewPassword });
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

            var login = await app.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password = NewPassword });
            Assert.True(login.StatusCode == HttpStatusCode.OK,
                $"{(int)login.StatusCode}: {await login.Content.ReadAsStringAsync()}");
        }

        [SqlFact]
        public async Task A_self_service_reset_clears_the_forced_change_and_the_lockout()
        {
            var email = $"forgot-{Guid.NewGuid():N}@test.local";
            var userId = await app.CreateStudentUserAsync(email, "Temp@Issued2026");
            var token = OneTimeToken.Generate();
            await UpdateAsync(userId, u =>
            {
                u.MustChangePassword = true; // a provisioned student's emailed temporary password
                u.LockedOutUntilUtc = DateTime.UtcNow.AddMinutes(15);
                u.PasswordResetTokenHash = OneTimeToken.Hash(token);
                u.PasswordResetExpiresUtc = DateTime.UtcNow.AddMinutes(60);
            });

            var reset = await app.CreateClient().PostAsJsonAsync("/api/auth/reset-password",
                new { email, token, newPassword = NewPassword });
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

            await using (var scope = app.Scope(out var db))
            {
                var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
                Assert.False(user.MustChangePassword);
                Assert.Null(user.LockedOutUntilUtc);
            }

            var login = await app.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password = NewPassword });
            Assert.True(login.StatusCode == HttpStatusCode.OK,
                $"{(int)login.StatusCode}: {await login.Content.ReadAsStringAsync()}");
        }

        private async Task UpdateAsync(Guid userId, Action<User> change)
        {
            await using var scope = app.Scope(out var db);
            var user = await db.Users.FindAsync(userId);
            change(user!);
            await db.SaveChangesAsync();
        }
    }
}
