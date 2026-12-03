using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common.Auth;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// A token already issued must stop working when the account behind it changes: deactivated,
    /// moved to another role, or its password changed or reset. Before the account check in
    /// <c>PasswordChangeGate</c>, all of these took effect only when the 8-hour token expired.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class SessionRevocationTests(SengenAppFactory app)
    {
        private const string Probe = "/api/notifications";

        [SqlFact]
        public async Task A_live_account_with_its_issued_role_is_let_through()
        {
            var (_, client) = await AccountAsync(UserRole.Registrar);

            var response = await client.GetAsync(Probe);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        [SqlFact]
        public async Task A_deactivated_account_is_refused_on_its_existing_token()
        {
            var (userId, client) = await AccountAsync(UserRole.Registrar);

            await UpdateAsync(userId, u => u.IsActive = false);
            var response = await client.GetAsync(Probe);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [SqlFact]
        public async Task A_role_change_ends_the_session_issued_under_the_old_role()
        {
            var (userId, client) = await AccountAsync(UserRole.Registrar);

            await UpdateAsync(userId, u => u.Role = UserRole.FacultyMember);
            var response = await client.GetAsync(Probe);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [SqlFact]
        public async Task A_demoted_school_admin_is_refused_although_their_token_was_elevated_to_every_role()
        {
            // SchoolAdminClaimsTransformation hands an admin every role claim, Registrar included,
            // so a check against the principal's roles would still pass after the demotion.
            var (userId, client) = await AccountAsync(UserRole.SchoolAdmin);

            await UpdateAsync(userId, u => u.Role = UserRole.Registrar);
            var response = await client.GetAsync(Probe);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [SqlFact]
        public async Task Changing_your_password_ends_other_sessions_and_keeps_yours_on_the_returned_token()
        {
            var (userId, changer) = await AccountAsync(UserRole.Registrar);
            var otherDevice = await ClientForAsync(userId);

            var change = await changer.PutAsJsonAsync("/api/profile/password",
                new { currentPassword = Password, newPassword = "Changed@Pass2026" });
            Assert.Equal(HttpStatusCode.OK, change.StatusCode);
            var fresh = (await change.Content.ReadFromJsonAsync<TokenBody>())!.Token;
            Assert.False(string.IsNullOrEmpty(fresh));

            Assert.Equal(HttpStatusCode.Unauthorized, (await otherDevice.GetAsync(Probe)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await changer.GetAsync(Probe)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await WithToken(fresh).GetAsync(Probe)).StatusCode);
        }

        [SqlFact]
        public async Task An_admin_password_reset_ends_the_users_open_sessions()
        {
            var (userId, client) = await AccountAsync(UserRole.Registrar);

            var admin = await app.SignedInAsync("superadmin@stialaminos.local", SengenAppFactory.SuperAdminPassword);
            var reset = await admin.PostAsJsonAsync($"/api/users/{userId}/password", new { newPassword = "Admin@Reset2026" });
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Probe)).StatusCode);
            // The session restore on page load is refused too, not only the API calls after it.
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        }

        [SqlFact]
        public async Task A_forgot_password_reset_ends_the_users_open_sessions()
        {
            var (userId, client) = await AccountAsync(UserRole.Registrar);
            var token = OneTimeToken.Generate();
            string email = string.Empty;
            await UpdateAsync(userId, u =>
            {
                email = u.Email;
                u.PasswordResetTokenHash = OneTimeToken.Hash(token);
                u.PasswordResetExpiresUtc = DateTime.UtcNow.AddMinutes(60);
            });

            var reset = await app.CreateClient().PostAsJsonAsync("/api/auth/reset-password",
                new { email, token, newPassword = "Email@Reset2026" });
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Probe)).StatusCode);
        }

        private const string Password = "Session@Test2026";

        private sealed record TokenBody(string Token);

        private HttpClient WithToken(string token)
        {
            var client = app.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        /// <summary>A second session for an existing account — another device signed in.</summary>
        private async Task<HttpClient> ClientForAsync(Guid userId)
        {
            await using var scope = app.Scope(out var db);
            var user = await db.Users.FindAsync(userId);
            return WithToken(scope.ServiceProvider.GetRequiredService<JwtTokenService>().CreateToken(user!));
        }

        private async Task<(Guid UserId, HttpClient Client)> AccountAsync(UserRole role)
        {
            await using var scope = app.Scope(out var db);
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            var user = new User
            {
                Email = $"session-{Guid.NewGuid():N}@test.local",
                FirstName = "Session",
                LastName = "Test",
                Role = role,
                IsActive = true
            };
            user.PasswordHash = hasher.HashPassword(user, Password);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var token = scope.ServiceProvider.GetRequiredService<JwtTokenService>().CreateToken(user);
            var client = app.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return (user.Id, client);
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
