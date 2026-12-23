using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The rest of the seat lifecycle through the real endpoints: a student's request and the
    /// checks it runs (FR-ENL-04/07), the bulk approval's "approved 47 of 50, here is why three
    /// didn't" contract (FR-ENL-11), and a student dropping an approved seat, which is the only
    /// way besides a staff release that a seat comes back (F-08).
    /// </summary>
    [Collection(AppCollection.Name)]
    public class RequestAndBulkTests(SengenAppFactory app)
    {
        private readonly EnlistmentScenario scenario = new(app);

        private static readonly (DayOfWeek, int, int) Thursday8To10 = (DayOfWeek.Thursday, 8 * 60, 10 * 60);
        private static readonly (DayOfWeek, int, int) Thursday9To11 = (DayOfWeek.Thursday, 9 * 60, 11 * 60);
        private static readonly (DayOfWeek, int, int) Friday8To10 = (DayOfWeek.Friday, 8 * 60, 10 * 60);

        private static Task<HttpResponseMessage> RequestSeatAsync(HttpClient student, Section section) =>
            student.PostAsJsonAsync("/api/enlistment/requests", new { sectionId = section.Id });

        [SqlFact]
        public async Task An_eligible_student_can_request_a_published_seat()
        {
            var term = await scenario.ActiveTermAsync();
            var subject = (await scenario.SubjectsAsync(term, 1))[0];
            var section = await scenario.SectionAsync(subject, term, publishedAt: Thursday8To10);
            var (student, email) = await scenario.StudentAsync(term);

            var response = await RequestSeatAsync(await app.SignedInAsync(email, StudentPassword), section);

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            await using var scope = app.Scope(out var db);
            var row = await db.SlotRequests.SingleAsync(r => r.StudentRegistrationId == student.Id);
            Assert.Equal(SlotRequestStatus.Requested, row.Status);
            // A request is not a seat: nothing is taken until the Registrar approves.
            Assert.Equal(0, (await db.Sections.SingleAsync(s => s.Id == section.Id)).EnrolledCount);
        }

        [SqlFact]
        public async Task A_second_section_of_the_same_subject_is_refused()
        {
            var term = await scenario.ActiveTermAsync();
            var subject = (await scenario.SubjectsAsync(term, 1))[0];
            var first = await scenario.SectionAsync(subject, term, publishedAt: Thursday8To10);
            var second = await scenario.SectionAsync(subject, term, publishedAt: Friday8To10);
            var (_, email) = await scenario.StudentAsync(term);
            var client = await app.SignedInAsync(email, StudentPassword);

            Assert.Equal(HttpStatusCode.Created, (await RequestSeatAsync(client, first)).StatusCode);
            var response = await RequestSeatAsync(client, second);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("already have", await MessageAsync(response));
        }

        [SqlFact]
        public async Task A_request_that_clashes_with_one_already_held_is_refused_at_request_time()
        {
            var term = await scenario.ActiveTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2);
            var held = await scenario.SectionAsync(subjects[0], term, publishedAt: Thursday8To10);
            var clashing = await scenario.SectionAsync(subjects[1], term, publishedAt: Thursday9To11);
            var (_, email) = await scenario.StudentAsync(term);
            var client = await app.SignedInAsync(email, StudentPassword);

            Assert.Equal(HttpStatusCode.Created, (await RequestSeatAsync(client, held)).StatusCode);
            var response = await RequestSeatAsync(client, clashing);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("overlaps", await MessageAsync(response));
        }

        [SqlFact]
        public async Task The_per_student_unit_ceiling_is_enforced()
        {
            var term = await scenario.ActiveTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2); // 3 units each
            var a = await scenario.SectionAsync(subjects[0], term, publishedAt: Thursday8To10);
            var b = await scenario.SectionAsync(subjects[1], term, publishedAt: Friday8To10);
            var (_, email) = await scenario.StudentAsync(term);
            var client = await app.SignedInAsync(email, StudentPassword);

            int original;
            await using (var scope = app.Scope(out var db))
            {
                var settings = await db.GetSettingsForUpdateAsync();
                original = settings.MaxEnlistmentUnitsPerStudent;
                settings.MaxEnlistmentUnitsPerStudent = 3;
                await db.SaveChangesAsync();
            }
            try
            {
                Assert.Equal(HttpStatusCode.Created, (await RequestSeatAsync(client, a)).StatusCode);
                var response = await RequestSeatAsync(client, b);

                Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
                var message = await MessageAsync(response);
                Assert.Contains("over your 3-unit limit", message);
                Assert.Contains("ask the Registrar for an overload", message);
            }
            finally
            {
                // Shared database: the next test must not inherit a 3-unit ceiling.
                await using var scope = app.Scope(out var db);
                (await db.GetSettingsForUpdateAsync()).MaxEnlistmentUnitsPerStudent = original;
                await db.SaveChangesAsync();
            }
        }

        [SqlFact]
        public async Task The_unit_limit_is_25_units_unless_the_Parameters_page_changes_it()
        {
            Assert.Equal(25, SystemSettings.DefaultMaxEnlistmentUnits);
            Assert.Equal(25, new SystemSettings().MaxEnlistmentUnitsPerStudent);
            await using var scope = app.Scope(out var db);
            Assert.Equal(25, (await db.GetSettingsAsync()).MaxEnlistmentUnitsPerStudent);
        }

        [SqlFact]
        public async Task The_Registrar_can_let_one_student_go_over_the_unit_limit()
        {
            var term = await scenario.ActiveTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2); // 3 units each
            var a = await scenario.SectionAsync(subjects[0], term, publishedAt: Thursday8To10);
            var b = await scenario.SectionAsync(subjects[1], term, publishedAt: Friday8To10);
            var (registration, email) = await scenario.StudentAsync(term);
            var student = await app.SignedInAsync(email, StudentPassword);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var path = $"/api/enlistment/approvals/overloads/{registration.Id}";

            int original;
            await using (var scope = app.Scope(out var db))
            {
                var settings = await db.GetSettingsForUpdateAsync();
                original = settings.MaxEnlistmentUnitsPerStudent;
                settings.MaxEnlistmentUnitsPerStudent = 3;
                await db.SaveChangesAsync();
            }
            try
            {
                Assert.Equal(HttpStatusCode.Created, (await RequestSeatAsync(student, a)).StatusCode);
                Assert.Equal(HttpStatusCode.Conflict, (await RequestSeatAsync(student, b)).StatusCode);

                // The Registrar finds the student, with the units they hold.
                var found = await registrar.GetFromJsonAsync<JsonElement>(
                    $"/api/enlistment/approvals/overloads?q={Uri.EscapeDataString(registration.LastName)}");
                Assert.Equal(3, found.GetProperty("limit").GetInt32());
                var match = found.GetProperty("matches").EnumerateArray()
                    .Single(m => m.GetProperty("registrationId").GetGuid() == registration.Id);
                Assert.Equal(3, match.GetProperty("heldUnits").GetInt32());

                // An overload has to be above the limit, and needs a reason; a student can't grant one.
                Assert.Equal(HttpStatusCode.BadRequest, (await registrar.PutAsJsonAsync(path, new { maxUnits = 3, reason = "Graduating this term" })).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await registrar.PutAsJsonAsync(path, new { maxUnits = 6, reason = "" })).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await student.PutAsJsonAsync(path, new { maxUnits = 6, reason = "I want more" })).StatusCode);

                var granted = await registrar.PutAsJsonAsync(path, new { maxUnits = 6, reason = "Graduating this term" });
                Assert.Equal(HttpStatusCode.OK, granted.StatusCode);

                // Now the second subject fits, and the student was told.
                Assert.Equal(HttpStatusCode.Created, (await RequestSeatAsync(student, b)).StatusCode);
                await using (var scope = app.Scope(out var db))
                {
                    var userId = await db.StudentRegistrations.Where(r => r.Id == registration.Id).Select(r => r.UserId).SingleAsync();
                    Assert.True(await db.Notifications.AnyAsync(n => n.UserId == userId && n.Kind == NotificationKind.UnitOverload));
                    Assert.True(await db.AuditEntries.AnyAsync(e => e.Action == AuditAction.UnitOverloadGranted && e.EntityId == registration.Id.ToString()));
                }

                // Listed for the term; below what they hold is refused; removing it keeps their seats.
                var list = await registrar.GetFromJsonAsync<JsonElement>("/api/enlistment/approvals/overloads");
                var row = list.GetProperty("overloads").EnumerateArray().Single(o => o.GetProperty("registrationId").GetGuid() == registration.Id);
                Assert.Equal(6, row.GetProperty("maxUnits").GetInt32());
                Assert.Equal(6, row.GetProperty("heldUnits").GetInt32());
                Assert.Equal(HttpStatusCode.BadRequest, (await registrar.PutAsJsonAsync(path, new { maxUnits = 5, reason = "Lowering it again" })).StatusCode);

                Assert.Equal(HttpStatusCode.OK, (await registrar.DeleteAsync(path)).StatusCode);
                await using (var scope = app.Scope(out var db))
                {
                    Assert.False(await db.UnitOverloads.AnyAsync(o => o.StudentRegistrationId == registration.Id));
                    Assert.Equal(2, await db.SlotRequests.CountAsync(r => r.StudentRegistrationId == registration.Id
                        && (r.Status == SlotRequestStatus.Requested || r.Status == SlotRequestStatus.Approved)));
                }
                Assert.Equal(HttpStatusCode.NotFound, (await registrar.DeleteAsync(path)).StatusCode);
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                (await db.GetSettingsForUpdateAsync()).MaxEnlistmentUnitsPerStudent = original;
                await db.SaveChangesAsync();
            }
        }

        [SqlFact]
        public async Task Bulk_approval_grants_what_fits_and_explains_what_it_skipped()
        {
            // One full section must not poison the run: three students want two seats in one
            // section, and a fourth wants a seat elsewhere. Three are granted, one is skipped with
            // its reason, and the counts end at capacity.
            var term = await scenario.ActiveTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2);
            var tight = await scenario.SectionAsync(subjects[0], term, capacity: 2, publishedAt: Thursday8To10);
            var roomy = await scenario.SectionAsync(subjects[1], term, publishedAt: Friday8To10);

            var ids = new List<Guid>();
            for (var i = 0; i < 3; i++)
            {
                var (s, _) = await scenario.StudentAsync(term);
                ids.Add(await scenario.RequestAsync(s, tight));
            }
            var (other, _) = await scenario.StudentAsync(term);
            ids.Add(await scenario.RequestAsync(other, roomy));

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var response = await registrar.PostAsJsonAsync("/api/enlistment/approvals/bulk-approve", new { requestIds = ids });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(3, body.GetProperty("approvedCount").GetInt32());
            Assert.Equal(1, body.GetProperty("skippedCount").GetInt32());
            var skipped = body.GetProperty("outcomes").EnumerateArray().Single(o => !o.GetProperty("approved").GetBoolean());
            Assert.Contains("is full", skipped.GetProperty("reason").GetString());

            await using var scope = app.Scope(out var db);
            Assert.Equal(2, (await db.Sections.SingleAsync(s => s.Id == tight.Id)).EnrolledCount);
            Assert.Equal(1, (await db.Sections.SingleAsync(s => s.Id == roomy.Id)).EnrolledCount);
        }

        [SqlFact]
        public async Task Every_section_marks_the_ones_outside_the_students_own_subjects()
        {
            var term = await scenario.ActiveTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2);
            await using (var scope = app.Scope(out var db))
            {
                (await db.Subjects.SingleAsync(s => s.Id == subjects[1].Id)).YearLevel = 3;
                await db.SaveChangesAsync();
            }
            var own = await scenario.SectionAsync(subjects[0], term, publishedAt: Thursday8To10);
            var other = await scenario.SectionAsync(subjects[1], term, publishedAt: Friday8To10);
            var (_, email) = await scenario.StudentAsync(term);
            var student = await app.SignedInAsync(email, StudentPassword);

            var cards = (await student.GetFromJsonAsync<JsonElement>("/api/enlistment/sections?all=true"))
                .GetProperty("sections").EnumerateArray().ToList();

            Assert.True(cards.Single(c => c.GetProperty("sectionId").GetGuid() == own.Id).GetProperty("inYourSubjects").GetBoolean());
            Assert.False(cards.Single(c => c.GetProperty("sectionId").GetGuid() == other.Id).GetProperty("inYourSubjects").GetBoolean());
            Assert.False((await RequestSeatAsync(student, other)).IsSuccessStatusCode);
        }

        [SqlFact]
        public async Task A_students_seats_approved_together_come_in_one_email()
        {
            var term = await scenario.ActiveTermAsync();
            var subjects = await scenario.SubjectsAsync(term, 2);
            var first = await scenario.SectionAsync(subjects[0], term, publishedAt: Thursday8To10);
            var second = await scenario.SectionAsync(subjects[1], term, publishedAt: Friday8To10);
            var (student, email) = await scenario.StudentAsync(term);
            var (other, otherEmail) = await scenario.StudentAsync(term);
            var ids = new List<Guid>
            {
                await scenario.RequestAsync(student, first),
                await scenario.RequestAsync(student, second),
                await scenario.RequestAsync(other, first)
            };

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var response = await registrar.PostAsJsonAsync("/api/enlistment/approvals/bulk-approve", new { requestIds = ids });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await using var scope = app.Scope(out var db);
            var mail = Assert.Single(await db.OutboxEmails.Where(e => e.ToEmail == email).ToListAsync());
            Assert.StartsWith("2 Slots Approved", mail.Subject);
            Assert.Contains(subjects[0].Code, mail.HtmlBody);
            Assert.Contains(subjects[1].Code, mail.HtmlBody);
            Assert.StartsWith("Slot Approved: " + subjects[0].Code, Assert.Single(await db.OutboxEmails.Where(e => e.ToEmail == otherEmail).ToListAsync()).Subject);
        }

        [SqlFact]
        public async Task A_student_dropping_an_approved_seat_gives_it_back()
        {
            var term = await scenario.ActiveTermAsync();
            var subject = (await scenario.SubjectsAsync(term, 1))[0];
            var section = await scenario.SectionAsync(subject, term, publishedAt: Thursday8To10);
            var (student, email) = await scenario.StudentAsync(term);
            var requestId = await scenario.RequestAsync(student, section, SlotRequestStatus.Approved);

            var client = await app.SignedInAsync(email, StudentPassword);
            var response = await client.DeleteAsync($"/api/enlistment/requests/{requestId}");

            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            await using var scope = app.Scope(out var db);
            Assert.Equal(SlotRequestStatus.Dropped, (await db.SlotRequests.SingleAsync(r => r.Id == requestId)).Status);
            Assert.Equal(0, (await db.Sections.SingleAsync(s => s.Id == section.Id)).EnrolledCount);
            Assert.True(await db.AuditEntries.AnyAsync(a => a.Action == AuditAction.SlotDropped));
        }
    }
}
