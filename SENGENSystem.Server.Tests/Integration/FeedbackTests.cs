using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// Bug reports and feedback: a report is thanked the moment it is saved, the admins are told, and
    /// the reporter is emailed when it is resolved or closed — once, even if two admins race.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class FeedbackTests(SengenAppFactory app)
    {
        private const string Password = "Student@Test2026";
        private const string SchoolAdmin = "admin@stialaminos.local";
        private const string SchoolAdminPassword = "Admin@Sengen2026";

        private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0xFF, 0xD9];

        private async Task<(HttpClient Client, Guid UserId, string Email)> NewReporterAsync()
        {
            var email = $"feedback.{Guid.NewGuid():N}@example.test";
            var id = await app.CreateStudentUserAsync(email, Password);
            return (await app.SignedInAsync(email, Password), id, email);
        }

        private static MultipartFormDataContent BugForm(string title, byte[]? screenshot = null, string kind = "Bug", string? severity = "Blocking")
        {
            var form = new MultipartFormDataContent
            {
                { new StringContent(kind), "kind" },
                { new StringContent(title), "title" },
                { new StringContent("The enlistment page shows an error when I pick a section."), "description" },
                { new StringContent("/enlistment"), "pagePath" },
                { new StringContent("Test browser"), "browserInfo" }
            };
            if (severity is not null) form.Add(new StringContent(severity), "severity");
            if (screenshot is not null)
            {
                var file = new ByteArrayContent(screenshot);
                file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
                form.Add(file, "screenshot", "screenshot.jpg");
            }
            return form;
        }

        private static async Task<(Guid Id, string Reference)> SubmitAsync(HttpClient client, MultipartFormDataContent form)
        {
            var response = await client.PostAsync("/api/feedback", form);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return (json.RootElement.GetProperty("id").GetGuid(), json.RootElement.GetProperty("reference").GetString()!);
        }

        private async Task<string> RowVersionAsync(HttpClient admin, Guid id)
        {
            using var json = JsonDocument.Parse(await admin.GetStringAsync($"/api/admin/feedback/{id}"));
            return json.RootElement.GetProperty("rowVersion").GetString()!;
        }

        [SqlFact]
        public async Task A_report_is_thanked_on_the_bell_and_by_email_and_the_admins_are_told()
        {
            var (client, userId, email) = await NewReporterAsync();

            var (id, reference) = await SubmitAsync(client, BugForm("Section picker error", Jpeg));

            Assert.StartsWith("FB-", reference);
            await using var scope = app.Scope(out var db);
            var thanks = await db.OutboxEmails.AsNoTracking().SingleAsync(m => m.DedupeKey == $"feedback-thanks:{id}");
            Assert.Equal(email, thanks.ToEmail);
            Assert.Contains(reference, thanks.Subject);
            Assert.Contains("Thank you", thanks.HtmlBody);

            Assert.True(await db.Notifications.AnyAsync(n =>
                n.UserId == userId && n.Kind == NotificationKind.Feedback && n.Title.StartsWith("Thank you")));
            var adminId = await db.Users.Where(u => u.Email == SchoolAdmin).Select(u => u.Id).SingleAsync();
            Assert.True(await db.Notifications.AnyAsync(n =>
                n.UserId == adminId && n.Kind == NotificationKind.Feedback && n.Title.Contains(reference)));

            using var mine = JsonDocument.Parse(await client.GetStringAsync("/api/feedback/mine"));
            var row = mine.RootElement.GetProperty("reports").EnumerateArray().Single();
            Assert.Equal("New", row.GetProperty("status").GetString());
            Assert.True(row.GetProperty("hasScreenshot").GetBoolean());

            // The reporter sees their own screenshot; another user does not.
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/feedback/{id}/screenshot")).StatusCode);
            var (other, _, _) = await NewReporterAsync();
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/feedback/{id}/screenshot")).StatusCode);
        }

        [SqlFact]
        public async Task Resolving_a_bug_emails_the_reporter_that_it_is_fixed()
        {
            var (client, userId, email) = await NewReporterAsync();
            var (id, reference) = await SubmitAsync(client, BugForm("Fix me"));
            var admin = await app.SignedInAsync(SchoolAdmin, SchoolAdminPassword);

            var inReview = await admin.PutAsJsonAsync($"/api/admin/feedback/{id}",
                new { status = "InReview", rowVersion = await RowVersionAsync(admin, id) });
            Assert.Equal(HttpStatusCode.OK, inReview.StatusCode);

            var resolve = await admin.PutAsJsonAsync($"/api/admin/feedback/{id}", new
            {
                status = "Resolved",
                responseToReporter = "Fixed in today's update.",
                rowVersion = await RowVersionAsync(admin, id)
            });
            Assert.Equal(HttpStatusCode.OK, resolve.StatusCode);

            await using var scope = app.Scope(out var db);
            var outcome = await db.OutboxEmails.AsNoTracking()
                .SingleAsync(m => m.DedupeKey == $"feedback-outcome:{id}:Resolved");
            Assert.Equal(email, outcome.ToEmail);
            Assert.StartsWith("Fixed:", outcome.Subject);
            Assert.Contains("Fixed in today's update.", outcome.HtmlBody);
            // Moving to In review is news on the bell, but not an email.
            Assert.False(await db.OutboxEmails.AnyAsync(m => m.DedupeKey == $"feedback-outcome:{id}:InReview"));
            Assert.True(await db.Notifications.AnyAsync(n =>
                n.UserId == userId && n.Kind == NotificationKind.Feedback && n.Title.StartsWith("Fixed")));

            using var mine = JsonDocument.Parse(await client.GetStringAsync("/api/feedback/mine"));
            var row = mine.RootElement.GetProperty("reports").EnumerateArray().Single();
            Assert.Equal("Resolved", row.GetProperty("status").GetString());
            Assert.Equal("Fixed in today's update.", row.GetProperty("responseToReporter").GetString());
            Assert.Equal(reference, row.GetProperty("reference").GetString());
        }

        [SqlFact]
        public async Task A_stale_save_is_refused_so_the_reporter_is_not_emailed_twice()
        {
            var (client, _, _) = await NewReporterAsync();
            var (id, _) = await SubmitAsync(client, BugForm("Race me"));
            var admin = await app.SignedInAsync(SchoolAdmin, SchoolAdminPassword);
            var seen = await RowVersionAsync(admin, id);

            var first = await admin.PutAsJsonAsync($"/api/admin/feedback/{id}", new { status = "Resolved", rowVersion = seen });
            var second = await admin.PutAsJsonAsync($"/api/admin/feedback/{id}",
                new { status = "Closed", responseToReporter = "Duplicate.", rowVersion = seen });

            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
            await using var scope = app.Scope(out var db);
            Assert.Equal(1, await db.OutboxEmails.CountAsync(m => m.DedupeKey!.StartsWith($"feedback-outcome:{id}")));
        }

        [SqlFact]
        public async Task Closing_needs_a_reason_and_only_admins_can_triage()
        {
            var (client, _, _) = await NewReporterAsync();
            var (id, _) = await SubmitAsync(client, BugForm("Idea", kind: "Suggestion", severity: null));
            var admin = await app.SignedInAsync(SchoolAdmin, SchoolAdminPassword);

            var noReason = await admin.PutAsJsonAsync($"/api/admin/feedback/{id}", new { status = "Closed" });
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/feedback")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.PutAsJsonAsync($"/api/admin/feedback/{id}", new { status = "Resolved" })).StatusCode);
        }

        [SqlFact]
        public async Task A_bug_without_a_severity_or_a_fake_screenshot_is_refused()
        {
            var (client, _, _) = await NewReporterAsync();

            var noSeverity = await client.PostAsync("/api/feedback", BugForm("No severity", severity: null));
            Assert.Equal(HttpStatusCode.BadRequest, noSeverity.StatusCode);

            var html = "<html><script>alert(1)</script></html>"u8.ToArray();
            var fake = await client.PostAsync("/api/feedback", BugForm("Fake picture", html));
            Assert.Equal(HttpStatusCode.BadRequest, fake.StatusCode);
        }
    }
}
