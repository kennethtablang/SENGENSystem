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

            public bool HasKey => true;

            public Task<OwlieAnswer> AskAsync(OwlieQuestion question, CancellationToken ct)
            {
                if (Fail is { } fail) throw fail;
                Asked.Enqueue(question);
                return Task.FromResult(new OwlieAnswer("Open [Subject enlistment](/enlistment)."));
            }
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
                var schoolAdmin = await app.SignedInAsync("admin@stialaminos.local", StaffPassword);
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
                Assert.Contains("First name: Test.", asked.Context);
                Assert.Contains("They are on the page /enlistment.", asked.Context);
                Assert.Contains("Subject enlistment (/enlistment)", asked.Context);
                Assert.DoesNotContain("/approvals", asked.Context);
                Assert.DoesNotContain("/users", asked.Context);

                await JsonAsync(await registrar.PostAsJsonAsync(Chat, Ask("Where do I approve requests?")));
                Assert.True(owlie.Asked.TryDequeue(out asked));
                Assert.Contains("Role: Registrar.", asked!.Context);
                Assert.Contains("Enlistment approvals (/approvals)", asked.Context);
                Assert.DoesNotContain("Subject enlistment (/enlistment)", asked.Context);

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
