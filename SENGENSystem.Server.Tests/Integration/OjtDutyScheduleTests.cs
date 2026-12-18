using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>The weekly duty schedule of a placement and its overlap warnings (INT-03).</summary>
    [Collection(AppCollection.Name)]
    public class OjtDutyScheduleTests(SengenAppFactory app)
    {
        private static readonly object Monday = new { days = new[] { new { day = "Monday", start = "08:00", end = "17:00" } } };

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            return JsonDocument.Parse(text).RootElement.Clone();
        }

        private static async Task<JsonElement> GetAsync(HttpClient client, string url) => await JsonAsync(await client.GetAsync(url));

        private static string[] Texts(JsonElement list) => list.EnumerateArray().Select(x => x.GetString()!).ToArray();

        /// <summary>A student still preparing their placement, with an OJT class and an open Monday 10:00 class.</summary>
        private async Task<(HttpClient Student, OjtPlacement Placement, Section Class, StudentRegistration Registration)> SetUpAsync(EnlistmentScenario s)
        {
            var term = await s.ActiveTermAsync();
            var subjects = await s.SubjectsAsync(term, 2);
            // The OJT subject's own class also meets on Monday morning; it must never count as an overlap.
            var ojtClass = await s.SectionAsync(subjects[0], term, publishedAt: (DayOfWeek.Monday, 480, 540));
            var section = await s.SectionAsync(subjects[1], term, publishedAt: (DayOfWeek.Monday, 600, 720));
            var (registration, email) = await s.StudentAsync(term);
            await s.RequestAsync(registration, ojtClass, SlotRequestStatus.Approved);

            var placement = new OjtPlacement
            {
                StudentOjt = new StudentOjt { StudentRegistrationId = registration.Id, SemesterId = term.Id, RequiredHours = 320 },
                HostEstablishment = new HostEstablishment { Name = $"Agency {Guid.NewGuid():N}", Address = "Alaminos City", HeadName = "A", HeadTitle = "B", ContactNo = "1" }
            };
            await using var scope = app.Scope(out var db);
            (await db.Subjects.SingleAsync(x => x.Id == subjects[0].Id)).IsInternship = true;
            db.OjtPlacements.Add(placement);
            await db.SaveChangesAsync();
            return (await app.SignedInAsync(email, EnlistmentScenario.StudentPassword), placement, section, registration);
        }

        [SqlFact]
        public async Task A_class_during_duty_hours_is_warned_about_and_allowed_once_accepted()
        {
            var s = new EnlistmentScenario(app);
            var (student, _, section, registration) = await SetUpAsync(s);
            Assert.Empty(Texts((await JsonAsync(await student.PutAsJsonAsync("/api/ojt/me/duty-schedule", Monday))).GetProperty("overlaps")));

            var card = (await GetAsync(student, "/api/enlistment/sections?all=true")).GetProperty("sections").EnumerateArray()
                .Single(x => x.GetProperty("sectionId").GetGuid() == section.Id);
            Assert.Equal("Monday 10:00 AM–12:00 PM, during duty on Monday 8:00 AM–5:00 PM", Assert.Single(Texts(card.GetProperty("ojtOverlaps"))));

            var warned = await student.PostAsJsonAsync("/api/enlistment/requests", new { sectionId = section.Id });
            Assert.Equal(HttpStatusCode.Conflict, warned.StatusCode);
            Assert.True(JsonDocument.Parse(await warned.Content.ReadAsStringAsync()).RootElement.GetProperty("requiresConfirmation").GetBoolean());
            await JsonAsync(await student.PostAsJsonAsync("/api/enlistment/requests", new { sectionId = section.Id, acceptOjtOverlap = true }));

            // The Registrar sees it beside the request, and can still approve.
            var registrar = await app.SignedInAsync(EnlistmentScenario.Registrar, EnlistmentScenario.StaffPassword);
            var row = (await GetAsync(registrar, $"/api/enlistment/approvals?status=Requested&search={registration.StudentNumber}")).GetProperty("requests").EnumerateArray().Single();
            Assert.Single(Texts(row.GetProperty("ojtOverlaps")));
            await JsonAsync(await registrar.PostAsync($"/api/enlistment/approvals/{row.GetProperty("requestId").GetGuid()}/approve", null));
        }

        [SqlFact]
        public async Task Saving_a_schedule_over_classes_already_taken_warns_the_student_and_the_academic_head()
        {
            var s = new EnlistmentScenario(app);
            var (student, placement, section, registration) = await SetUpAsync(s);
            await s.RequestAsync(registration, section, SlotRequestStatus.Approved);

            var saved = await JsonAsync(await student.PutAsJsonAsync("/api/ojt/me/duty-schedule", Monday));
            var overlap = Assert.Single(Texts(saved.GetProperty("overlaps")));
            Assert.Contains("Monday 10:00 AM–12:00 PM", overlap);
            Assert.Equal([overlap], Texts((await GetAsync(student, "/api/ojt/me")).GetProperty("dutyOverlaps")));

            var head = await app.SignedInAsync("academichead@stialaminos.local", EnlistmentScenario.StaffPassword);
            var row = (await GetAsync(head, "/api/ojt/admin/students")).GetProperty("students").EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == placement.StudentOjtId);
            Assert.Contains("Duty overlaps a class", Texts(row.GetProperty("flags")));

            // Once marked ready the schedule is accepted: only the Academic Head changes it, on the same day too.
            await using (var scope = app.Scope(out var db))
            {
                var p = await db.OjtPlacements.SingleAsync(x => x.Id == placement.Id);
                (p.Status, p.StartDate) = (PlacementStatus.Ready, InstitutionClock.Today);
                await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.Conflict, (await student.PutAsJsonAsync("/api/ojt/me/duty-schedule", Monday)).StatusCode);
            var url = $"/api/ojt/admin/placements/{placement.Id}/duty-schedule";
            var moved = new { days = new[] { new { day = "Monday", start = "13:00", end = "21:00" } } };
            Assert.Empty(Texts((await JsonAsync(await head.PutAsJsonAsync(url, moved))).GetProperty("overlaps")));
            Assert.Empty(Texts((await GetAsync(head, $"/api/ojt/admin/students/{placement.StudentOjtId}")).GetProperty("dutyOverlaps")));

            await using var after = app.Scope(out var check);
            Assert.True(await check.Notifications.AnyAsync(n => n.UserId == registration.UserId && n.Title == "Your duty schedule was changed"));
        }

        [SqlFact]
        public async Task A_schedule_with_a_wrong_day_or_time_is_refused_and_an_empty_one_clears_it()
        {
            var (student, _, _, _) = await SetUpAsync(new EnlistmentScenario(app));
            Task<HttpResponseMessage> SaveAsync(params (string Day, string Start, string End)[] days) => student.PutAsJsonAsync(
                "/api/ojt/me/duty-schedule", new { days = days.Select(d => new { day = d.Day, start = d.Start, end = d.End }) });

            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(("Someday", "08:00", "17:00"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(("Monday", "08:00", ""))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(("Monday", "08:00", "05:00"))).StatusCode); // 21 hours
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(("Monday", "08:00", "12:00"), ("Monday", "13:00", "17:00"))).StatusCode);
            await JsonAsync(await SaveAsync(("Friday", "22:00", "06:00"), ("Tuesday", "08:00", "17:00")));

            async Task<JsonElement> ScheduleAsync() => (await GetAsync(student, "/api/ojt/me")).GetProperty("live").GetProperty("dutySchedule");
            Assert.Equal(["Tuesday", "Friday"], (await ScheduleAsync()).EnumerateArray().Select(d => d.GetProperty("day").GetString()!));
            await JsonAsync(await SaveAsync());
            Assert.Equal(0, (await ScheduleAsync()).GetArrayLength());
        }
    }
}
