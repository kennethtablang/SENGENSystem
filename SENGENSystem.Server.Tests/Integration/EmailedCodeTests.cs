using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common.Notifications;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// Two-step sign-in and the email change send their code or link straight to the mail server
    /// (a secret has no place in the outbox). These check both the flow, with a mail server that
    /// takes the message, and what the person is told when it does not: never "we emailed you"
    /// for a message that did not go. The test host itself has no mail server.
    /// </summary>
    [Collection(AppCollection.Name)]
    public partial class EmailedCodeTests(SengenAppFactory app)
    {
        private const string Password = "Code@Check2026";

        private sealed class KeepingSender : IEmailSender
        {
            public ConcurrentQueue<(string To, string Subject, string Body)> Sent { get; } = new();

            public Task<EmailResult> SendAsync(string toEmail, string toName, string subject, string htmlBody, CancellationToken cancellationToken = default)
            {
                Sent.Enqueue((toEmail, subject, htmlBody));
                return Task.FromResult(EmailResult.Ok("Kept."));
            }

            public string Last(string to) => Sent.Where(m => m.To == to).Select(m => m.Body).Last();
        }

        private WebApplicationFactory<Program> WithMail(KeepingSender sender) =>
            app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IEmailSender>(sender)));

        private static async Task<HttpClient> SignedInAsync(WebApplicationFactory<Program> host, string email)
        {
            var client = host.CreateClient();
            var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
            using var body = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.RootElement.GetProperty("token").GetString());
            return client;
        }

        [GeneratedRegex(@">(\d{6})</span>")]
        private static partial Regex SixDigits();

        [SqlFact]
        public async Task Two_step_sign_in_sends_a_code_refuses_a_wrong_one_and_resends()
        {
            var email = $"tfa-{Guid.NewGuid():N}@test.local";
            await app.CreateStudentUserAsync(email, Password);
            var mail = new KeepingSender();
            await using var host = WithMail(mail);
            var me = await SignedInAsync(host, email);

            Assert.Equal(HttpStatusCode.OK, (await me.PostAsync("/api/profile/2fa/start", null)).StatusCode);
            var enable = await me.PostAsJsonAsync("/api/profile/2fa/enable", new { code = SixDigits().Match(mail.Last(email)).Groups[1].Value });
            Assert.Equal(HttpStatusCode.OK, enable.StatusCode);

            var anon = host.CreateClient();
            var login = await anon.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
            using var step = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
            Assert.True(step.RootElement.GetProperty("twoFactorRequired").GetBoolean());
            Assert.True(step.RootElement.GetProperty("codeSent").GetBoolean());
            var challenge = step.RootElement.GetProperty("challengeToken").GetString();
            var first = SixDigits().Match(mail.Last(email)).Groups[1].Value;

            var wrong = await anon.PostAsJsonAsync("/api/auth/2fa/verify", new { challengeToken = challenge, code = first == "000000" ? "111111" : "000000" });
            Assert.NotEqual(HttpStatusCode.OK, wrong.StatusCode);

            var before = mail.Sent.Count(m => m.To == email);
            Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/api/auth/2fa/resend", new { challengeToken = challenge })).StatusCode);
            Assert.Equal(before + 1, mail.Sent.Count(m => m.To == email));

            var right = await anon.PostAsJsonAsync("/api/auth/2fa/verify", new { challengeToken = challenge, code = SixDigits().Match(mail.Last(email)).Groups[1].Value });
            Assert.Equal(HttpStatusCode.OK, right.StatusCode);
            using var signed = JsonDocument.Parse(await right.Content.ReadAsStringAsync());
            Assert.False(string.IsNullOrEmpty(signed.RootElement.GetProperty("token").GetString()));
        }

        [SqlFact]
        public async Task When_the_code_cannot_be_emailed_the_person_is_told_and_two_step_stays_off()
        {
            var email = $"tfa-down-{Guid.NewGuid():N}@test.local";
            var userId = await app.CreateStudentUserAsync(email, Password);
            var me = await SignedInAsync(app, email);

            var start = await me.PostAsync("/api/profile/2fa/start", null);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, start.StatusCode);
            Assert.Contains("could not email", await start.Content.ReadAsStringAsync());

            await using (var scope = app.Scope(out var db))
            {
                var user = await db.Users.SingleAsync(u => u.Id == userId);
                Assert.False(user.TwoFactorEnabled);
                user.TwoFactorEnabled = true; // turned on while mail still worked
                await db.SaveChangesAsync();
            }

            var anon = app.CreateClient();
            var login = await anon.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
            using var step = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
            Assert.True(step.RootElement.GetProperty("twoFactorRequired").GetBoolean());
            Assert.False(step.RootElement.GetProperty("codeSent").GetBoolean());

            var resend = await anon.PostAsJsonAsync("/api/auth/2fa/resend",
                new { challengeToken = step.RootElement.GetProperty("challengeToken").GetString() });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, resend.StatusCode);

            // A challenge that does not exist still gets the neutral answer.
            Assert.Equal(HttpStatusCode.OK, (await anon.PostAsJsonAsync("/api/auth/2fa/resend", new { challengeToken = "no-such-challenge" })).StatusCode);
        }

        private static object Sis(string email) => new
        {
            studentType = "NewStudent", program = "ITP", lastName = "Mailcheck", firstName = "Sis", middleName = "",
            dateOfBirth = "2007-03-04", birthplace = "Alaminos", citizenship = "Filipino", civilStatus = "Single",
            gender = "Female", email, mobileNumber = "09171234567", addressLine = "1 Rizal St.", barangay = "Poblacion",
            cityMunicipality = "Alaminos", province = "Pangasinan", zipCode = "2404", lastSchoolLevel = "HighSchool",
            schoolName = "Alaminos National High School", schoolProgram = "STEM", schoolYear = "2025-2026",
            yearGradeLastAttended = "Grade12", lastTerm = "Second", fatherName = "", fatherMobile = "", motherName = "",
            motherMobile = "", guardianRelationship = "Mother", guardianName = "Rosa Mailcheck", guardianMobile = "09181234567",
            referredBy = "", acceptedTerms = true
        };

        [SqlFact]
        public async Task A_submitted_SIS_says_whether_the_confirmation_and_the_login_details_were_emailed()
        {
            // No mail server: saved, and the answer says neither email went (the page then says so).
            var unsentTo = $"sis-{Guid.NewGuid():N}@test.local";
            var unsent = await app.CreateClient().PostAsJsonAsync("/api/registration", Sis(unsentTo));
            Assert.True(unsent.StatusCode == HttpStatusCode.Created, await unsent.Content.ReadAsStringAsync());
            using (var body = JsonDocument.Parse(await unsent.Content.ReadAsStringAsync()))
            {
                Assert.False(body.RootElement.GetProperty("emailSent").GetBoolean());
                Assert.False(body.RootElement.GetProperty("loginDetailsSent").GetBoolean());
            }

            var mail = new KeepingSender();
            await using var host = WithMail(mail);
            var sentTo = $"sis-{Guid.NewGuid():N}@test.local";
            var sent = await host.CreateClient().PostAsJsonAsync("/api/registration", Sis(sentTo));
            Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
            using (var body = JsonDocument.Parse(await sent.Content.ReadAsStringAsync()))
            {
                Assert.True(body.RootElement.GetProperty("emailSent").GetBoolean());
                Assert.True(body.RootElement.GetProperty("loginDetailsSent").GetBoolean());
            }
            Assert.Equal(2, mail.Sent.Count(m => string.Equals(m.To, sentTo, StringComparison.OrdinalIgnoreCase)));
        }

        [SqlFact]
        public async Task The_email_changes_only_when_the_link_sent_to_the_new_address_is_opened()
        {
            var email = $"move-{Guid.NewGuid():N}@test.local";
            var newer = $"moved-{Guid.NewGuid():N}@test.local";
            var userId = await app.CreateStudentUserAsync(email, Password);

            // No mail server: the change is held, and the answer says the link did not go.
            var unsent = await (await SignedInAsync(app, email)).PostAsJsonAsync("/api/profile/email/request", new { newEmail = newer, confirmEmail = newer });
            Assert.Equal(HttpStatusCode.OK, unsent.StatusCode);
            using (var body = JsonDocument.Parse(await unsent.Content.ReadAsStringAsync()))
            {
                Assert.False(body.RootElement.GetProperty("sent").GetBoolean());
            }

            var mail = new KeepingSender();
            await using var host = WithMail(mail);
            var request = await (await SignedInAsync(host, email)).PostAsJsonAsync("/api/profile/email/request", new { newEmail = newer, confirmEmail = newer });
            using (var body = JsonDocument.Parse(await request.Content.ReadAsStringAsync()))
            {
                Assert.True(body.RootElement.GetProperty("sent").GetBoolean());
            }
            Assert.Contains(mail.Sent, m => m.To == newer);

            await using (var scope = app.Scope(out var db))
            {
                Assert.Equal(email, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId)).Email);
            }

            var token = Uri.UnescapeDataString(Regex.Match(mail.Last(newer), @"confirm-email\?token=([^""'&<\s]+)").Groups[1].Value);
            var confirm = await host.CreateClient().PostAsJsonAsync("/api/profile/email/confirm", new { token });
            Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

            await using (var scope = app.Scope(out var db))
            {
                Assert.Equal(newer, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId)).Email);
            }
        }
    }
}
