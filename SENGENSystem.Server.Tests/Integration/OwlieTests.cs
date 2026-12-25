using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Owlie;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// Owlie AI (FR-HELP-01): off until the Super Admin turns it on, told who is asking and which pages they
    /// can open, never anyone's records. A fake stands in for the AI service, so no test sends anything out.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class OwlieTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string Password = "Owlie@Test2026";
        private const string Settings = "/api/parameters/owlie";
        private const string Chat = "/api/owlie/chat";

        private sealed class FakeOwlie : IOwlieModel
        {
            public ConcurrentQueue<OwlieQuestion> Asked { get; } = new();

            public OwlieUnavailableException? Fail { get; set; }

            /// <summary>Fails after the first words have gone out, as a dropped connection would.</summary>
            public OwlieUnavailableException? FailPartway { get; set; }

            public OwlieCheck Check { get; set; } = new(true, "Owlie can reach Claude (test).");

            public bool HasKey => true;

            public async IAsyncEnumerable<OwlieChunk> StreamAsync(OwlieQuestion question, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
            {
                if (Fail is { } fail) throw fail;
                Asked.Enqueue(question);
                yield return new OwlieChunk("Open ");
                await Task.Yield();
                if (FailPartway is { } partway) throw partway;
                yield return new OwlieChunk("[Subject enlistment](/enlistment).");
                yield return new OwlieChunk(null, new OwlieAnswer("Open [Subject enlistment](/enlistment)."));
            }

            public Task<OwlieCheck> CheckAsync(CancellationToken ct) => Task.FromResult(Check);
        }

        private WebApplicationFactory<Program> With(FakeOwlie owlie, int questions = 20) =>
            app.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            {
                s.AddSingleton<IOwlieModel>(owlie);
                s.Configure<OwlieOptions>(o => o.QuestionsPerWindow = questions);
            }));

        // The token comes from the shared app; the second host signs with the same key and reads the same database.
        private static HttpClient As(WebApplicationFactory<Program> host, HttpClient signedIn)
        {
            var client = host.CreateClient();
            client.DefaultRequestHeaders.Authorization = signedIn.DefaultRequestHeaders.Authorization;
            return client;
        }

        private async Task<HttpClient> StudentAsync()
        {
            var email = $"owlie-{Guid.NewGuid():N}@test.local";
            await app.CreateStudentUserAsync(email, Password);
            return await app.SignedInAsync(email, Password);
        }

        private async Task SetAsync(bool on)
        {
            await using var scope = app.Scope(out var db);
            var s = await db.GetSettingsForUpdateAsync();
            s.OwlieEnabled = on;
            await db.SaveChangesAsync();
        }

        private static object Ask(params string[] texts) =>
            new { page = "/enlistment", messages = texts.Select((t, i) => new { role = i % 2 == 0 ? "user" : "assistant", text = t }).ToArray() };

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        [SqlFact]
        public async Task Owlie_stays_off_until_the_Super_Admin_turns_it_on()
        {
            await SetAsync(false);
            try
            {
                var owlie = new FakeOwlie();
                using var host = With(owlie);
                var student = await StudentAsync();
                var registrar = await app.SignedInAsync("registrar@stialaminos.local", StaffPassword);
                var schoolAdmin = await app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");
                var super = await app.SignedInAsync("superadmin@stialaminos.local", SengenAppFactory.SuperAdminPassword);

                Assert.False((await JsonAsync(await student.GetAsync("/api/owlie/status"))).GetProperty("enabled").GetBoolean());
                Assert.Equal(HttpStatusCode.Conflict, (await As(host, student).PostAsJsonAsync(Chat, Ask("How do I enlist?"))).StatusCode);
                Assert.Empty(owlie.Asked);

                // Only the Super Admin has the switch; the School Admin carries every other role, not this one.
                foreach (var someone in new[] { student, registrar, schoolAdmin })
                {
                    Assert.Equal(HttpStatusCode.Forbidden, (await someone.PutAsJsonAsync(Settings, new { enabled = true })).StatusCode);
                }

                await JsonAsync(await super.PutAsJsonAsync(Settings, new { enabled = true }));
                var shown = await JsonAsync(await super.GetAsync(Settings));
                Assert.True(shown.GetProperty("enabled").GetBoolean());
                Assert.True((await JsonAsync(await student.GetAsync("/api/owlie/status"))).GetProperty("enabled").GetBoolean());
                await using (var scope = app.Scope(out var db))
                {
                    Assert.True(await db.AuditEntries.AnyAsync(a => a.Action == AuditAction.OwlieSettingsChanged && a.Summary.Contains("on")));
                }

                await JsonAsync(await super.PutAsJsonAsync(Settings, new { enabled = false }));
                Assert.Equal(HttpStatusCode.Conflict, (await As(host, student).PostAsJsonAsync(Chat, Ask("How do I enlist?"))).StatusCode);
            }
            finally
            {
                await SetAsync(false);
            }
        }

        [SqlFact]
        public async Task Owlie_is_told_who_is_asking_and_which_pages_they_can_open()
        {
            await SetAsync(true);
            try
            {
                var owlie = new FakeOwlie();
                using var host = With(owlie);
                var student = As(host, await StudentAsync());
                var registrar = As(host, await app.SignedInAsync("registrar@stialaminos.local", StaffPassword));

                var answer = await JsonAsync(await student.PostAsJsonAsync(Chat, Ask("How do I enlist?")));
                Assert.Equal("Open [Subject enlistment](/enlistment).", answer.GetProperty("reply").GetString());
                Assert.True(owlie.Asked.TryDequeue(out var asked));
                Assert.Contains("You are Owlie", asked!.Guide);
                Assert.Contains("Role: Student.", asked.Context);
                // Only what the answer needs (RA 10173): the role and page, not who the person is.
                Assert.DoesNotContain("First name", asked.Context);
                Assert.DoesNotContain("Test", asked.Context);
                Assert.Contains("They are on the page Subject enlistment (/enlistment).", asked.Context);
                Assert.Contains("Subject enlistment (/enlistment)", Pages(asked.Context));
                Assert.DoesNotContain("/approvals", asked.Context);
                Assert.DoesNotContain("/users", asked.Context);

                // How things stand today, the same for everyone: the term, enlistment and the unit limit.
                await using (var scope = app.Scope(out var db))
                {
                    var settings = await db.GetSettingsAsync(CancellationToken.None);
                    var term = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive);
                    Assert.Contains("# Right now at the school", asked.Context);
                    if (term is not null) Assert.Contains($"Active term: {term.Name}.", asked.Context);
                    Assert.Contains(settings.MaxEnlistmentUnitsPerStudent > 0 ? $"Unit limit: {settings.MaxEnlistmentUnitsPerStudent} units" : "Unit limit: none", asked.Context);
                    Assert.Contains(settings.AutoApproveSeats ? "approved automatically" : "The Registrar approves each seat request.", asked.Context);
                }
                Assert.Matches("Subject enlistment is (open|not open)", asked.Context);

                await JsonAsync(await registrar.PostAsJsonAsync(Chat, Ask("Where do I approve requests?")));
                Assert.True(owlie.Asked.TryDequeue(out asked));
                Assert.Contains("Role: Registrar.", asked!.Context);
                Assert.Contains("Enlistment approvals (/approvals)", Pages(asked.Context));
                Assert.DoesNotContain("Subject enlistment (/enlistment)", Pages(asked.Context));

                // The whole conversation goes along, taking turns and ending with the new question.
                await JsonAsync(await student.PostAsJsonAsync(Chat, Ask("How do I enlist?", "Open Subject enlistment.", "And if a section is full?")));
                Assert.True(owlie.Asked.TryDequeue(out asked));
                Assert.Equal([true, false, true], asked!.Turns.Select(t => t.FromPerson));
                Assert.Equal("And if a section is full?", asked.Turns[^1].Text);

                // A question that is empty, too long, or not the last message is refused before anything is sent.
                Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsJsonAsync(Chat, Ask("   "))).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsJsonAsync(Chat, Ask(new string('a', OwlieEndpoints.MaxQuestionLength + 1)))).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsJsonAsync(Chat, Ask("Hi", "Hello!"))).StatusCode);
                Assert.Empty(owlie.Asked);

                // When the AI service cannot answer, the person is told why, in words.
                owlie.Fail = new OwlieUnavailableException("Owlie isn't set up correctly on the server. Let the Super Admin know.", StatusCodes.Status503ServiceUnavailable);
                var failed = await student.PostAsJsonAsync(Chat, Ask("How do I enlist?"));
                Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
                Assert.Contains("Super Admin", await failed.Content.ReadAsStringAsync());
            }
            finally
            {
                await SetAsync(false);
            }
        }

        [SqlFact]
        public async Task The_answer_comes_as_it_is_written_and_a_failure_says_why()
        {
            await SetAsync(true);
            try
            {
                var owlie = new FakeOwlie();
                using var host = With(owlie);
                var student = As(host, await StudentAsync());

                // Pieces first, then the finished answer, one JSON object per line.
                var lines = await LinesAsync(await student.PostAsJsonAsync(Chat + "/stream", Ask("How do I enlist?")));
                Assert.Equal("Open ", lines[0].GetProperty("text").GetString());
                var done = lines[^1];
                Assert.True(done.GetProperty("done").GetBoolean());
                Assert.Equal("Open [Subject enlistment](/enlistment).", done.GetProperty("reply").GetString());
                Assert.False(done.GetProperty("declined").GetBoolean());

                // Failing before the first word still answers with the status and the reason.
                owlie.Fail = new OwlieUnavailableException("Owlie isn't set up on this server yet. Let the Super Admin know.", StatusCodes.Status503ServiceUnavailable);
                var early = await student.PostAsJsonAsync(Chat + "/stream", Ask("How do I enlist?"));
                Assert.Equal(HttpStatusCode.ServiceUnavailable, early.StatusCode);
                Assert.Contains("Super Admin", await early.Content.ReadAsStringAsync());

                // Failing partway ends the answer with a line that says why.
                owlie.Fail = null;
                owlie.FailPartway = new OwlieUnavailableException("Owlie couldn't answer just now. Try again in a moment.", StatusCodes.Status502BadGateway);
                lines = await LinesAsync(await student.PostAsJsonAsync(Chat + "/stream", Ask("How do I enlist?")));
                Assert.Contains("Try again", lines[^1].GetProperty("error").GetString());

                // Turned off, the stream is refused like the plain question.
                await SetAsync(false);
                Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsJsonAsync(Chat + "/stream", Ask("How do I enlist?"))).StatusCode);
            }
            finally
            {
                await SetAsync(false);
            }
        }

        [SqlFact]
        public async Task The_Super_Admin_can_check_that_Owlie_reaches_its_AI_service()
        {
            var owlie = new FakeOwlie { Check = new OwlieCheck(false, "The AI service refused the key.") };
            using var host = With(owlie);
            var super = As(host, await app.SignedInAsync("superadmin@stialaminos.local", SengenAppFactory.SuperAdminPassword));
            var check = await JsonAsync(await super.PostAsync(Settings + "/check", null));
            Assert.False(check.GetProperty("ok").GetBoolean());
            Assert.Contains("refused", check.GetProperty("message").GetString());

            var registrar = As(host, await app.SignedInAsync("registrar@stialaminos.local", StaffPassword));
            Assert.Equal(HttpStatusCode.Forbidden, (await registrar.PostAsync(Settings + "/check", null)).StatusCode);
        }

        /// <summary>Only the list of pages the person can open, from the context Owlie is given.</summary>
        private static string Pages(string context) => context[context.IndexOf("# Pages this person can open", StringComparison.Ordinal)..];

        private static async Task<List<JsonElement>> LinesAsync(HttpResponseMessage response)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.StartsWith("application/x-ndjson", response.Content.Headers.ContentType?.ToString());
            var body = await response.Content.ReadAsStringAsync();
            return body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToList();
        }

        [SqlFact]
        public async Task Personal_details_typed_to_Owlie_never_reach_the_AI_service()
        {
            await SetAsync(true);
            try
            {
                var owlie = new FakeOwlie();
                using var host = With(owlie);
                var student = As(host, await StudentAsync());

                await JsonAsync(await student.PostAsJsonAsync(Chat, Ask(
                    "Hi, I'm 2026-000015, Student ID 02000123456, email juan.cruz@gmail.com, cell 0917 123 4567. My password is Hello123. Why can't I enlist?",
                    "Open Subject enlistment.",
                    "My classmate's number is +63 918-765-4321 and LRN 123456789012, can you check her?")));
                Assert.True(owlie.Asked.TryDequeue(out var asked));
                var sent = string.Join("\n", asked!.Turns.Select(t => t.Text));
                foreach (var secret in new[] { "2026-000015", "02000123456", "juan.cruz@gmail.com", "0917 123 4567", "Hello123", "918-765-4321", "123456789012" })
                {
                    Assert.DoesNotContain(secret, sent);
                }
                Assert.Contains(OwlieRedaction.Email, sent);
                Assert.Contains(OwlieRedaction.Phone, sent);
                Assert.Contains(OwlieRedaction.IdNumber, sent);
                Assert.Contains("password is " + OwlieRedaction.Secret, sent);
                Assert.Contains("Why can't I enlist?", sent);
            }
            finally
            {
                await SetAsync(false);
            }
        }

        [Theory]
        [InlineData("What does AY 2026-2027 mean?", "What does AY 2026-2027 mean?")]
        [InlineData("Is enlistment open on 2026-12-28?", "Is enlistment open on 2026-12-28?")]
        [InlineData("Why does it say my password is wrong?", "Why does it say my password is wrong?")]
        [InlineData("Can I take CS101 and 3 more units?", "Can I take CS101 and 3 more units?")]
        [InlineData("OTP: 482913", "OTP: [removed]")]
        [InlineData("text me at 639171234567", "text me at [phone number removed]")]
        public void Ordinary_questions_are_left_as_they_are_and_secrets_are_not(string typed, string sent) =>
            Assert.Equal(sent, OwlieRedaction.Redact(typed).Text);

        [SqlFact]
        public async Task One_person_cannot_ask_without_limit()
        {
            await SetAsync(true);
            try
            {
                var owlie = new FakeOwlie();
                using var host = With(owlie, questions: 2);
                var student = As(host, await StudentAsync());
                var other = As(host, await StudentAsync());

                await JsonAsync(await student.PostAsJsonAsync(Chat, Ask("One?")));
                await JsonAsync(await student.PostAsJsonAsync(Chat, Ask("Two?")));
                Assert.Equal(HttpStatusCode.TooManyRequests, (await student.PostAsJsonAsync(Chat, Ask("Three?"))).StatusCode);
                // Counted per account, not per address: everyone on campus shares one address.
                await JsonAsync(await other.PostAsJsonAsync(Chat, Ask("One?")));
                Assert.Equal(3, owlie.Asked.Count);
            }
            finally
            {
                await SetAsync(false);
            }
        }
    }
}
