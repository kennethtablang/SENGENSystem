using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common.Auth;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// A token already issued must stop working when the account behind it changes: deactivated,
    /// or moved to another role. Before the account check in <c>PasswordChangeGate</c>, both took
    /// effect only when the 8-hour token expired.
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
            user.PasswordHash = hasher.HashPassword(user, "Session@Test2026");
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
