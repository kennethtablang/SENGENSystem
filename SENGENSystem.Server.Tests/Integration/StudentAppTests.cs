using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>The installable student app: only students sign in through it, and its releases folder drives updates.</summary>
    [Collection(AppCollection.Name)]
    public class StudentAppTests(SengenAppFactory app)
    {
        private const string AppIdentity = "Mozilla/5.0 (Linux; Android 16; wv) SENGENStudentApp/1.0.0 (build 1)";

        private static HttpRequestMessage SignIn(string email, string password, bool fromApp)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new { email, password }) };
            if (fromApp) request.Headers.TryAddWithoutValidation("User-Agent", AppIdentity);
            return request;
        }

        [SqlFact]
        public async Task Only_students_can_sign_in_through_the_app()
        {
            const string registrar = "registrar@stialaminos.local";
            const string staffPassword = "Staff@Sengen2026";
            var email = $"app-{Guid.NewGuid():N}@test.local";
            await app.CreateStudentUserAsync(email, EnlistmentScenario.StudentPassword);
            var client = app.CreateClient();

            var student = await client.SendAsync(SignIn(email, EnlistmentScenario.StudentPassword, fromApp: true));
            Assert.Equal(HttpStatusCode.OK, student.StatusCode);

            var staff = await client.SendAsync(SignIn(registrar, staffPassword, fromApp: true));
            Assert.Equal(HttpStatusCode.Forbidden, staff.StatusCode);
            var text = await staff.Content.ReadAsStringAsync();
            Assert.Contains("students only", text);
            Assert.DoesNotContain("token", text);

            // A wrong password gets the ordinary answer, so the app can't be used to find staff accounts.
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(SignIn(registrar, "not-it", fromApp: true))).StatusCode);
            // The same staff account still works on the website.
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(SignIn(registrar, staffPassword, fromApp: false))).StatusCode);

            await using var scope = app.Scope(out var db);
            Assert.True(await db.AuditEntries.AnyAsync(a => a.Action == AuditAction.LoginFailed && a.Summary.Contains("student app")));
        }

        [SqlFact]
        public async Task The_newest_release_whose_file_is_complete_is_offered_and_downloads_intact()
        {
            var folder = Directory.CreateTempSubdirectory("sengen-app-releases").FullName;
            try
            {
                var apk = RandomNumberGenerator.GetBytes(5000);
                var sha = Convert.ToHexStringLower(SHA256.HashData(apk));
                await File.WriteAllBytesAsync(Path.Combine(folder, "SEN-GEN-Student-1.0.1.apk"), apk);
                await File.WriteAllBytesAsync(Path.Combine(folder, "half.apk"), apk[..100]); // still being uploaded
                await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(folder)!, "outside.apk"), "secret");

                object Entry(string version, int build, string file, long size, bool required = false) =>
                    new { version, build, file, sha256 = sha, size, releasedOn = "2026-12-18", required, notes = new[] { $"Notes for {version}" } };
                await File.WriteAllTextAsync(Path.Combine(folder, "releases.json"), JsonSerializer.Serialize(new[]
                {
                    Entry("1.0.0", 1, "SEN-GEN-Student-1.0.0.apk", 5000), // its file was cleaned up
                    Entry("1.0.1", 2, "SEN-GEN-Student-1.0.1.apk", 5000, required: true),
                    Entry("1.0.2", 3, "half.apk", 5000),
                    Entry("1.0.3", 4, "../outside.apk", 6)
                }));

                await using var server = app.WithWebHostBuilder(b => b.UseSetting("StudentApp:ReleasesFolder", folder));
                var client = server.CreateClient();
                var body = await client.GetFromJsonAsync<JsonElement>("/api/student-app/releases");
                Assert.Equal(2, body.GetProperty("latest").GetProperty("build").GetInt32());
                Assert.Equal([4, 3, 2, 1], body.GetProperty("releases").EnumerateArray().Select(r => r.GetProperty("build").GetInt32()));
                Assert.True(body.GetProperty("latest").GetProperty("required").GetBoolean());

                var download = await client.GetAsync("/api/student-app/releases/2/download");
                Assert.Equal("application/vnd.android.package-archive", download.Content.Headers.ContentType?.MediaType);
                Assert.Equal(sha, Convert.ToHexStringLower(SHA256.HashData(await download.Content.ReadAsByteArrayAsync())));

                // A phone whose connection broke off asks only for the rest.
                var rest = new HttpRequestMessage(HttpMethod.Get, "/api/student-app/releases/2/download");
                rest.Headers.Range = new(3000, null);
                var resumed = await client.SendAsync(rest);
                Assert.Equal(HttpStatusCode.PartialContent, resumed.StatusCode);
                Assert.Equal(apk[3000..], await resumed.Content.ReadAsByteArrayAsync());

                foreach (var missing in new[] { 1, 3, 4, 99 })
                {
                    Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/student-app/releases/{missing}/download")).StatusCode);
                }

                // A broken list offers nothing instead of failing.
                await File.WriteAllTextAsync(Path.Combine(folder, "releases.json"), "[ not json");
                Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>("/api/student-app/releases")).GetProperty("latest").ValueKind);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
                File.Delete(Path.Combine(Path.GetTempPath(), "outside.apk"));
            }
        }
    }
}
