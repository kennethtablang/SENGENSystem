using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Ojt;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>Wrong clicks on Time in and Time out: undo, correction with a reason, and what the Academic Head sees.</summary>
    [Collection(AppCollection.Name)]
    public class OjtTimeLogTests(SengenAppFactory app)
    {
        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static async Task<JsonElement> GetAsync(HttpClient client, string url) => await JsonAsync(await client.GetAsync(url));

        private Task<HttpClient> HeadAsync() => app.SignedInAsync("academichead@stialaminos.local", "Staff@Sengen2026");

        /// <summary>A student already marked ready and started, so the DTR is open.</summary>
        private async Task<(HttpClient Client, Guid PlacementId)> StartedStudentAsync()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var subject = (await s.SubjectsAsync(term, 1))[0];
            var section = await s.SectionAsync(subject, term);
            var (registration, email) = await s.StudentAsync(term);
            await s.RequestAsync(registration, section, SlotRequestStatus.Approved);

            var placement = new OjtPlacement
            {
                StudentOjt = new StudentOjt { StudentRegistrationId = registration.Id, SemesterId = term.Id, RequiredHours = 320, Status = OjtStatus.InProgress },
                HostEstablishment = new HostEstablishment { Name = $"Agency {Guid.NewGuid():N}", Address = "Alaminos City", HeadName = "A", HeadTitle = "B", ContactNo = "1" },
                EstablishmentStatus = EstablishmentReview.Confirmed,
                MoaStatus = MoaStatus.Signed,
                Status = PlacementStatus.Ready,
                StartDate = InstitutionClock.Today.AddDays(-10)
            };
            await using var scope = app.Scope(out var db);
            (await db.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
            db.OjtPlacements.Add(placement);
            await db.SaveChangesAsync();
            return (await app.SignedInAsync(email, EnlistmentScenario.StudentPassword), placement.Id);
        }

        /// <summary>Puts one clocked session on a past day, so the test does not depend on the time it runs.</summary>
        private async Task<(Guid DayId, Guid PunchId)> PastSessionAsync(Guid placementId, int daysAgo, int fromHour, int? toHour, int toMinute = 0)
        {
            var date = InstitutionClock.Today.AddDays(-daysAgo);
            var punch = new DtrPunch
            {
                TimeInUtc = InstitutionClock.ToUtc(date.ToDateTime(new TimeOnly(fromHour, 0, 25))),
                TimeOutUtc = toHour is { } h ? InstitutionClock.ToUtc(date.ToDateTime(new TimeOnly(h, toMinute))) : null
            };
            var day = new DutyDay { PlacementId = placementId, WorkDate = date, Punches = [punch] };
            await using var scope = app.Scope(out var db);
            db.DutyDays.Add(day);
            await db.SaveChangesAsync();
            return (day.Id, punch.Id);
        }

        private static string Ago(int days) => InstitutionClock.Today.AddDays(-days).ToString("yyyy-MM-dd");

        private async Task<List<DtrLogAction>> LogAsync(Guid placementId)
        {
            await using var scope = app.Scope(out var db);
            return await db.DtrLogEntries.Where(e => e.PlacementId == placementId).OrderBy(e => e.AtUtc).Select(e => e.Action).ToListAsync();
        }

        private async Task ShiftAsync(Guid placementId, Action<DtrPunch> change)
        {
            await using var scope = app.Scope(out var db);
            change(await db.DtrPunches.SingleAsync(p => p.DutyDay!.PlacementId == placementId));
            await db.SaveChangesAsync();
        }

        [SqlFact]
        public async Task A_wrong_time_in_can_be_undone_for_five_minutes_and_stays_in_the_history()
        {
            var (student, placementId) = await StartedStudentAsync();
            Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync("/api/ojt/me/time/undo", null)).StatusCode);

            await JsonAsync(await student.PostAsync("/api/ojt/me/time-in", null));
            var undo = (await GetAsync(student, "/api/ojt/me")).GetProperty("today").GetProperty("undo");
            Assert.Equal("time in", undo.GetProperty("action").GetString());
            Assert.InRange(undo.GetProperty("secondsLeft").GetInt32(), 200, 300);

            await JsonAsync(await student.PostAsync("/api/ojt/me/time/undo", null));
            var me = await GetAsync(student, "/api/ojt/me");
            Assert.True(me.GetProperty("today").GetProperty("canTimeIn").GetBoolean());
            Assert.Empty(me.GetProperty("days").EnumerateArray());
            Assert.Equal([DtrLogAction.TimedIn, DtrLogAction.TimeInUndone], await LogAsync(placementId));

            // Past the window the click can no longer be taken back silently.
            await JsonAsync(await student.PostAsync("/api/ojt/me/time-in", null));
            await ShiftAsync(placementId, p => p.TimeInUtc = DateTime.UtcNow.AddMinutes(-6));
            Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsync("/api/ojt/me/time/undo", null)).StatusCode);
        }

        [SqlFact]
        public async Task Undoing_a_time_out_puts_the_student_back_on_duty_with_the_same_time_in()
        {
            var (student, placementId) = await StartedStudentAsync();
            await JsonAsync(await student.PostAsync("/api/ojt/me/time-in", null));
            await ShiftAsync(placementId, p => p.TimeInUtc = DateTime.UtcNow.AddMinutes(-3));
            await JsonAsync(await student.PostAsync("/api/ojt/me/time-out", null));
            await JsonAsync(await student.PostAsync("/api/ojt/me/time/undo", null));

            var today = (await GetAsync(student, "/api/ojt/me")).GetProperty("today");
            Assert.True(today.GetProperty("canTimeOut").GetBoolean());
            Assert.Equal([DtrLogAction.TimedIn, DtrLogAction.TimedOut, DtrLogAction.TimeOutUndone], await LogAsync(placementId));
        }

        [SqlFact]
        public async Task Two_time_ins_at_the_same_moment_start_only_one_session()
        {
            var (student, placementId) = await StartedStudentAsync();
            var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => student.PostAsync("/api/ojt/me/time-in", null)));
            Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
            Assert.All(answers.Where(a => a.StatusCode != HttpStatusCode.OK), a => Assert.Equal(HttpStatusCode.Conflict, a.StatusCode));
            await using var scope = app.Scope(out var db);
            Assert.Equal(1, await db.DtrPunches.CountAsync(p => p.DutyDay!.PlacementId == placementId));
        }

        [SqlFact]
        public async Task A_correction_needs_a_reason_and_shows_the_academic_head_the_original_time()
        {
            var (student, placementId) = await StartedStudentAsync();
            var (dayId, punchId) = await PastSessionAsync(placementId, 2, 8, 8, 4); // timed out by accident after 4 minutes
            var head = await HeadAsync();
            var url = $"/api/ojt/me/punches/{punchId}/correct";

            Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsJsonAsync(url, new { timeIn = "08:00", timeOut = "12:00", reason = "" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsJsonAsync(url, new { timeIn = "08:00", timeOut = "07:00", reason = "Clicked by accident" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsJsonAsync(url, new { timeIn = "08:00", timeOut = "", reason = "Clicked by accident" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsJsonAsync(url, new { timeIn = "08:00", timeOut = "08:04", reason = "Clicked by accident" })).StatusCode);

            var before = (await GetAsync(head, $"/api/ojt/admin/days/{dayId}")).GetProperty("day").GetProperty("summary").GetProperty("alerts");
            Assert.Contains("Session under 15 minutes", before.EnumerateArray().Select(a => a.GetString()));

            await JsonAsync(await student.PostAsJsonAsync(url, new { timeIn = "08:00", timeOut = "12:00", reason = "Clicked time out by accident." }));
            var after = await GetAsync(head, $"/api/ojt/admin/days/{dayId}");
            // 8:00:25 to 12:00 — the clocked second is kept, and only whole minutes count.
            Assert.Equal(3.98, after.GetProperty("day").GetProperty("summary").GetProperty("workedHours").GetDouble());
            Assert.True(after.GetProperty("day").GetProperty("punches")[0].GetProperty("isManual").GetBoolean());
            var entry = Assert.Single(after.GetProperty("log").EnumerateArray());
            Assert.Equal(entry.GetProperty("beforeInUtc").GetString(), entry.GetProperty("afterInUtc").GetString()); // untouched to the second
            Assert.Equal("Corrected", entry.GetProperty("action").GetString());
            Assert.Equal("Clicked time out by accident.", entry.GetProperty("reason").GetString());
            Assert.NotEqual(entry.GetProperty("beforeOutUtc").GetString(), entry.GetProperty("afterOutUtc").GetString());

            // Sent for review: no more changes.
            await using (var scope = app.Scope(out var db))
            {
                (await db.DutyDays.SingleAsync(d => d.Id == dayId)).Status = DutyDayStatus.Submitted;
                await db.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.Conflict, (await student.PostAsJsonAsync(url, new { timeIn = "08:00", timeOut = "13:00", reason = "One more hour" })).StatusCode);
        }

        [SqlFact]
        public async Task A_student_cannot_touch_another_students_time_and_removal_keeps_the_history()
        {
            var (student, placementId) = await StartedStudentAsync();
            var (other, _) = await StartedStudentAsync();
            var (_, punchId) = await PastSessionAsync(placementId, 3, 8, 12);
            var body = new { timeIn = "08:00", timeOut = "17:00", reason = "Not my record" };
            Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"/api/ojt/me/punches/{punchId}/correct", body)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"/api/ojt/me/punches/{punchId}/remove", body)).StatusCode);

            Assert.Equal(HttpStatusCode.BadRequest, (await student.PostAsJsonAsync($"/api/ojt/me/punches/{punchId}/remove", new { reason = "" })).StatusCode);
            await JsonAsync(await student.PostAsJsonAsync($"/api/ojt/me/punches/{punchId}/remove", new { reason = "I was not on duty that day." }));
            await using var scope = app.Scope(out var db);
            Assert.False(await db.DtrPunches.AnyAsync(p => p.Id == punchId));
            var entry = await db.DtrLogEntries.SingleAsync(e => e.PunchId == punchId);
            Assert.Equal(DtrLogAction.Removed, entry.Action);
            Assert.NotNull(entry.BeforeInUtc);
            Assert.NotNull(entry.BeforeOutUtc);
        }

        /// <summary>A shift that started yesterday and is still open, however late in the day the test runs.</summary>
        private async Task<Guid> OpenSinceYesterdayAsync(Guid placementId, int hoursAgo)
        {
            var day = new DutyDay
            {
                PlacementId = placementId,
                WorkDate = InstitutionClock.Today.AddDays(-1),
                Punches = [new DtrPunch { TimeInUtc = DateTime.UtcNow.AddHours(-hoursAgo) }]
            };
            await using var scope = app.Scope(out var db);
            db.DutyDays.Add(day);
            await db.SaveChangesAsync();
            return day.Id;
        }

        [SqlFact]
        public async Task A_night_shift_is_timed_out_after_midnight_and_counts_for_the_day_it_started()
        {
            var (student, placementId) = await StartedStudentAsync();
            var dayId = await OpenSinceYesterdayAsync(placementId, 6);
            var today = (await GetAsync(student, "/api/ojt/me")).GetProperty("today");
            Assert.True(today.GetProperty("canTimeOut").GetBoolean());
            Assert.Equal(JsonValueKind.Null, today.GetProperty("missedTimeOut").ValueKind);

            await JsonAsync(await student.PostAsync("/api/ojt/me/time-out", null));
            await JsonAsync(await student.PostAsync("/api/ojt/me/time/undo", null));
            await JsonAsync(await student.PostAsync("/api/ojt/me/time-out", null));
            var summary = (await GetAsync(student, $"/api/ojt/me/days/{dayId}")).GetProperty("day").GetProperty("summary");
            Assert.Equal(Ago(1), summary.GetProperty("workDate").GetString());
            Assert.InRange(summary.GetProperty("workedHours").GetDouble(), 5.9, 6.1);

            // Open for longer than a shift can be, it is a forgotten time out after all.
            var (forgot, forgotPlacement) = await StartedStudentAsync();
            await OpenSinceYesterdayAsync(forgotPlacement, 13);
            Assert.Equal(HttpStatusCode.Conflict, (await forgot.PostAsync("/api/ojt/me/time-out", null)).StatusCode);
        }

        [SqlFact]
        public async Task A_typed_night_shift_ends_the_next_morning_but_a_mistyped_time_out_is_refused()
        {
            var (student, _) = await StartedStudentAsync();
            Task<HttpResponseMessage> TypeAsync(int daysAgo, string timeIn, string timeOut) => student.PostAsJsonAsync("/api/ojt/me/manual-time",
                new { date = Ago(daysAgo), timeIn, timeOut, reason = "The phone was out of battery." });

            await JsonAsync(await TypeAsync(4, "22:00", "06:00"));
            var day = (await GetAsync(student, "/api/ojt/me")).GetProperty("days")[0].GetProperty("day");
            Assert.Equal(Ago(4), day.GetProperty("workDate").GetString());
            Assert.Equal(8, day.GetProperty("workedHours").GetDouble());

            Assert.Equal(HttpStatusCode.BadRequest, (await TypeAsync(6, "08:00", "05:00")).StatusCode);
            // The next morning is already taken by the night shift.
            Assert.Equal(HttpStatusCode.BadRequest, (await TypeAsync(3, "05:00", "09:00")).StatusCode);
            await JsonAsync(await TypeAsync(3, "06:00", "09:00"));
            Assert.True((await student.GetAsync($"/api/ojt/me/dtr/pdf?month={Ago(4)[..7]}")).IsSuccessStatusCode);
        }

        private async Task SweepAsync()
        {
            await using var scope = app.Scope(out var db);
            await OjtReminders.SweepAsync(db, scope.ServiceProvider.GetRequiredService<EmailOutbox>(),
                scope.ServiceProvider.GetRequiredService<Notifier>(), "https://sengen.test", InstitutionClock.Today, CancellationToken.None);
        }

        [SqlFact]
        public async Task Forgotten_time_outs_and_unsent_days_are_reminded_once()
        {
            var (_, forgotPlacement) = await StartedStudentAsync();
            var (_, unsentPlacement) = await StartedStudentAsync();
            var (_, recentPlacement) = await StartedStudentAsync();
            var (_, openPunch) = await PastSessionAsync(forgotPlacement, 2, 8, null);
            await PastSessionAsync(unsentPlacement, 5, 8, 17);
            await PastSessionAsync(unsentPlacement, 4, 8, 17);
            await PastSessionAsync(recentPlacement, 1, 8, 17);
            var (waitingDay, _) = await PastSessionAsync(recentPlacement, 6, 8, 17);
            await using (var setup = app.Scope(out var db))
            {
                var day = await db.DutyDays.SingleAsync(d => d.Id == waitingDay);
                (day.Status, day.SubmittedAtUtc) = (DutyDayStatus.Submitted, DateTime.UtcNow.AddDays(-5));
                await db.SaveChangesAsync();
            }

            await SweepAsync();
            await SweepAsync();

            await using var scope = app.Scope(out var after);
            async Task<(OjtPlacement Placement, List<OutboxEmail> Mail)> UnsentMailAsync(Guid placementId)
            {
                var p = await after.OjtPlacements.Include(x => x.StudentOjt).ThenInclude(o => o!.StudentRegistration).SingleAsync(x => x.Id == placementId);
                return (p, await after.OutboxEmails.Where(e => e.DedupeKey!.StartsWith($"ojt-unsent:{p.StudentOjtId}:")).ToListAsync());
            }

            Assert.Equal(1, await after.OutboxEmails.CountAsync(e => e.DedupeKey == $"ojt-timeout:{openPunch}"));
            Assert.Empty((await UnsentMailAsync(forgotPlacement)).Mail);
            Assert.Empty((await UnsentMailAsync(recentPlacement)).Mail);
            var (unsent, mail) = await UnsentMailAsync(unsentPlacement);
            Assert.Equal("2 duty days are not sent for review", Assert.Single(mail).Subject);
            Assert.Equal(1, await after.Notifications.CountAsync(n => n.UserId == unsent.StudentOjt!.StudentRegistration!.UserId && n.Title == mail[0].Subject));

            var headId = await after.Users.Where(u => u.Email == "academichead@stialaminos.local").Select(u => u.Id).SingleAsync();
            var toHead = Assert.Single(await after.OutboxEmails.Where(e => e.DedupeKey!.StartsWith($"ojt-review:{headId}:")).ToListAsync());
            Assert.Contains("to review", toHead.HtmlBody);
        }

        [SqlFact]
        public async Task Daily_attendance_shows_who_is_on_duty_who_is_missing_and_who_forgot_to_time_out()
        {
            var (onDuty, onDutyPlacement) = await StartedStudentAsync();
            var (forgot, forgotPlacement) = await StartedStudentAsync();
            await JsonAsync(await onDuty.PostAsync("/api/ojt/me/time-in", null));
            await PastSessionAsync(forgotPlacement, 2, 8, null);
            var head = await HeadAsync();

            async Task<JsonElement> RowAsync(Guid placementId, string query)
            {
                await using var scope = app.Scope(out var db);
                var ojtId = await db.OjtPlacements.Where(p => p.Id == placementId).Select(p => p.StudentOjtId).SingleAsync();
                return (await GetAsync(head, $"/api/ojt/admin/attendance{query}")).GetProperty("rows").EnumerateArray()
                    .Single(r => r.GetProperty("ojtId").GetGuid() == ojtId);
            }

            Assert.Equal("OnDuty", (await RowAsync(onDutyPlacement, "")).GetProperty("state").GetString());
            Assert.Equal("NotTimedIn", (await RowAsync(forgotPlacement, "")).GetProperty("state").GetString());
            var past = await RowAsync(forgotPlacement, $"?date={Ago(2)}");
            Assert.Equal("NoTimeOut", past.GetProperty("state").GetString());
            Assert.Contains("No time out", past.GetProperty("alerts").EnumerateArray().Select(a => a.GetString()));

            // The student is asked to settle the forgotten time out before anything else.
            var today = (await GetAsync(forgot, "/api/ojt/me")).GetProperty("today");
            Assert.Equal(Ago(2), today.GetProperty("missedTimeOut").GetProperty("date").GetString());
            Assert.False(today.GetProperty("canTimeOut").GetBoolean());

            Assert.Equal(HttpStatusCode.Forbidden, (await onDuty.GetAsync("/api/ojt/admin/attendance")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await head.GetAsync($"/api/ojt/admin/attendance?date={Ago(-1)}")).StatusCode);
        }
    }
}
