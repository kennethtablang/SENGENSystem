using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The pass-11 endpoints through the real pipeline: a student correcting their own SIS (F-04),
    /// the Registrar's queue carrying the enrolled marker and the duplicate flag (F-14, F-03), and
    /// the seat-count reconcile (F-08 follow-up). Unit tests cover their policy; these cover the
    /// wiring, the authorization, and the SQL.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class SelfServiceAndQueueTests(SengenAppFactory app)
    {
        private readonly EnlistmentScenario scenario = new(app);

        private async Task SetStatusAsync(StudentRegistration student, RegistrationStatus status)
        {
            await using var scope = app.Scope(out var db);
            (await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id)).Status = status;
            await db.SaveChangesAsync();
        }

        // ---- F-04: My SIS ----

        [SqlFact]
        public async Task A_student_corrects_their_own_pending_sis_in_capitals_and_the_account_name_follows()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term);
            await SetStatusAsync(student, RegistrationStatus.Submitted);
            var client = await app.SignedInAsync(email, StudentPassword);

            var response = await client.PutAsJsonAsync("/api/registration/mine",
                new { firstName = "  juan   carlos ", birthplace = "alaminos city" });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await using var scope = app.Scope(out var db);
            var saved = await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id);
            Assert.Equal("JUAN CARLOS", saved.FirstName);
            Assert.Equal("ALAMINOS CITY", saved.Birthplace);
            // The provisioned account greets the student by the corrected name.
            Assert.Equal("Juan Carlos", (await db.Users.SingleAsync(u => u.Id == saved.UserId)).FirstName);
            Assert.True(await db.AuditEntries.AnyAsync(a =>
                a.Action == AuditAction.RegistrationSelfCorrected && a.EntityId == student.Id.ToString()));
        }

        [SqlFact]
        public async Task A_confirmed_sis_stays_editable_and_stays_confirmed()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term); // Confirmed by default
            var client = await app.SignedInAsync(email, StudentPassword);

            var mine = await client.GetFromJsonAsync<JsonElement>("/api/registration/mine");
            Assert.True(mine.GetProperty("canEdit").GetBoolean());

            var response = await client.PutAsJsonAsync("/api/registration/mine",
                new { civilStatus = "Married", guardianName = "maria santos", schoolName = "alaminos nhs" });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            await using var scope = app.Scope(out var db);
            var saved = await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id);
            Assert.Equal(RegistrationStatus.Confirmed, saved.Status);
            Assert.Equal(CivilStatus.Married, saved.CivilStatus);
            Assert.Equal("MARIA SANTOS", saved.GuardianName);
            Assert.Equal("ALAMINOS NHS", saved.SchoolName);
        }

        [SqlFact]
        public async Task A_rejected_sis_is_locked_to_the_student()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term);
            await SetStatusAsync(student, RegistrationStatus.Rejected);
            var client = await app.SignedInAsync(email, StudentPassword);

            var mine = await client.GetFromJsonAsync<JsonElement>("/api/registration/mine");
            Assert.False(mine.GetProperty("canEdit").GetBoolean());

            var response = await client.PutAsJsonAsync("/api/registration/mine", new { firstName = "CHANGED" });
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

            await using var scope = app.Scope(out var db);
            Assert.Equal("INTEGRATION", (await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id)).FirstName);
        }

        // ---- FR-SIS-16: a student's edit reaches the Admission Officer, Registrar and Super Admin ----

        [SqlFact]
        public async Task A_student_edit_notifies_the_admission_officer_registrar_and_super_admin_and_audits_old_and_new()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term);
            var client = await app.SignedInAsync(email, StudentPassword);

            (await client.PutAsJsonAsync("/api/registration/mine", new { mobileNumber = "09998887777" }))
                .EnsureSuccessStatusCode();

            await using var check = app.Scope(out var after);
            var noticed = await after.Notifications
                .Where(n => n.Kind == NotificationKind.Registration && n.Body.Contains(student.StudentNumber)
                    && n.Title == "Student updated their SIS")
                .Join(after.Users, n => n.UserId, u => u.Id, (n, u) => new { u.Role, n.Body, n.LinkTo })
                .ToListAsync();

            Assert.Contains(noticed, n => n.Role == UserRole.AdmissionOfficer);
            Assert.Contains(noticed, n => n.Role == UserRole.Registrar);
            Assert.Contains(noticed, n => n.Role == UserRole.SuperAdmin);
            Assert.DoesNotContain(noticed, n => n.Role is UserRole.AcademicHead or UserRole.FacultyMember or UserRole.Student);
            // The notice names the field and opens the record; the value itself is only in the audit trail.
            Assert.All(noticed, n => Assert.Contains("mobile number", n.Body));
            Assert.All(noticed, n => Assert.DoesNotContain("09998887777", n.Body));
            Assert.All(noticed, n => Assert.Equal($"/registrations?open={student.Id}", n.LinkTo));

            var audit = await after.AuditEntries.SingleAsync(a =>
                a.Action == AuditAction.RegistrationSelfCorrected && a.EntityId == student.Id.ToString());
            Assert.Contains("mobile number: (blank) -> 09998887777", audit.Summary);
        }

        [SqlFact]
        public async Task An_edit_that_changes_nothing_notifies_no_one()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term);
            var client = await app.SignedInAsync(email, StudentPassword);

            (await client.PutAsJsonAsync("/api/registration/mine", new { firstName = "integration" }))
                .EnsureSuccessStatusCode(); // already INTEGRATION once in capitals

            await using var scope = app.Scope(out var db);
            Assert.False(await db.Notifications.AnyAsync(n => n.Body.Contains(student.StudentNumber)));
        }

        [SqlFact]
        public async Task An_invalid_option_is_refused()
        {
            var term = await scenario.ActiveTermAsync();
            var (_, email) = await scenario.StudentAsync(term);
            var client = await app.SignedInAsync(email, StudentPassword);

            var response = await client.PutAsJsonAsync("/api/registration/mine", new { gender = "Unknown", lastTerm = "Fourth" });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        // ---- FR-SIS-17: the Registrar and the Admission Officer correct a student's details ----

        private const string AdmissionOfficer = "admissionofficer@stialaminos.local";

        [SqlFact]
        public async Task The_admission_officer_corrects_details_and_the_student_is_told()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, _) = await scenario.StudentAsync(term);
            var officer = await app.SignedInAsync(AdmissionOfficer, StaffPassword);

            Assert.Equal(HttpStatusCode.OK, (await officer.GetAsync($"/api/registration/{student.Id}")).StatusCode);
            var response = await officer.PutAsJsonAsync($"/api/registration/{student.Id}",
                new { birthplace = "dagupan city", guardianRelationship = "Father" });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            await using var scope = app.Scope(out var db);
            var saved = await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id);
            Assert.Equal("DAGUPAN CITY", saved.Birthplace);
            Assert.Equal(GuardianRelationship.Father, saved.GuardianRelationship);
            Assert.Equal(RegistrationStatus.Confirmed, saved.Status);

            var audit = await db.AuditEntries.SingleAsync(a =>
                a.Action == AuditAction.RegistrationUpdatedByStaff && a.EntityId == student.Id.ToString());
            Assert.Contains("birthplace:", audit.Summary);
            Assert.Contains("-> DAGUPAN CITY", audit.Summary);

            var told = await db.Notifications.SingleAsync(n => n.UserId == saved.UserId && n.Title == "Your SIS was updated");
            Assert.Contains("Admission Office", told.Body);
            Assert.Contains("birthplace", told.Body);
            Assert.Equal("/my-registration", told.LinkTo);
        }

        [SqlFact]
        public async Task Only_the_registrar_changes_the_email_and_the_watchers_are_told()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term);

            var officer = await app.SignedInAsync(AdmissionOfficer, StaffPassword);
            var refused = await officer.PutAsJsonAsync($"/api/registration/{student.Id}", new { email = "taken.over@example.test" });
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            (await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { email = "Corrected.Mail@example.test" }))
                .EnsureSuccessStatusCode();

            await using var scope = app.Scope(out var db);
            Assert.Equal("CORRECTED.MAIL@EXAMPLE.TEST", (await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id)).Email);
            var roles = await db.Notifications
                .Where(n => n.Title == "Email changed on a SIS" && n.Body.Contains(student.StudentNumber))
                .Join(db.Users, n => n.UserId, u => u.Id, (n, u) => u.Role)
                .ToListAsync();
            Assert.Contains(UserRole.AdmissionOfficer, roles);
            Assert.Contains(UserRole.SuperAdmin, roles);
        }

        [SqlFact]
        public async Task The_admission_officer_cannot_confirm_or_reject()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, _) = await scenario.StudentAsync(term);
            await SetStatusAsync(student, RegistrationStatus.Submitted);
            var officer = await app.SignedInAsync(AdmissionOfficer, StaffPassword);

            var response = await officer.PutAsJsonAsync($"/api/registration/{student.Id}", new { status = "Confirmed" });
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

            await using var scope = app.Scope(out var db);
            Assert.Equal(RegistrationStatus.Submitted, (await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id)).Status);
        }

        [SqlFact]
        public async Task The_registrar_corrects_a_name_and_the_account_follows()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, _) = await scenario.StudentAsync(term);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            (await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { firstName = "ana  marie" }))
                .EnsureSuccessStatusCode();
            var blanked = await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { guardianName = " " });
            Assert.Equal(HttpStatusCode.BadRequest, blanked.StatusCode);

            await using var scope = app.Scope(out var db);
            var saved = await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id);
            Assert.Equal("ANA MARIE", saved.FirstName);
            Assert.Equal("Ana Marie", (await db.Users.SingleAsync(u => u.Id == saved.UserId)).FirstName);
        }

        [SqlFact]
        public async Task A_student_cannot_use_the_staff_routes_even_for_their_own_record()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term);
            var client = await app.SignedInAsync(email, StudentPassword);

            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/registration/{student.Id}")).StatusCode);
            // The staff route also changes the email and status, which a student may not.
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.PutAsJsonAsync($"/api/registration/{student.Id}", new { email = "x@example.test" })).StatusCode);
        }

        [SqlFact]
        public async Task Program_and_email_are_not_student_editable_and_required_fields_cannot_be_blanked()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term);
            await SetStatusAsync(student, RegistrationStatus.Submitted);
            var client = await app.SignedInAsync(email, StudentPassword);

            // Unknown properties are ignored by the binder: the request type has no program or email.
            (await client.PutAsJsonAsync("/api/registration/mine", new { program = "HRA", email = "x@example.test" }))
                .EnsureSuccessStatusCode();
            var blanked = await client.PutAsJsonAsync("/api/registration/mine", new { lastName = "   " });
            Assert.Equal(HttpStatusCode.BadRequest, blanked.StatusCode);

            await using var scope = app.Scope(out var db);
            var saved = await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id);
            Assert.Equal(ProgramTrack.ITP, saved.Program);
            Assert.Equal(email.ToUpperInvariant(), saved.Email);
            Assert.StartsWith("TEST", saved.LastName);
        }

        [SqlFact]
        public async Task Staff_cannot_use_the_student_self_service_route()
        {
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            Assert.Equal(HttpStatusCode.Forbidden, (await registrar.GetAsync("/api/registration/mine")).StatusCode);
        }

        // ---- F-14 / F-03 on the Registrar's queue ----

        [SqlFact]
        public async Task The_queue_marks_an_enrolled_student_and_flags_a_likely_duplicate()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, _) = await scenario.StudentAsync(term);
            var (twin, _) = await scenario.StudentAsync(term);
            await using (var scope = app.Scope(out var db))
            {
                // Same person, second mailbox: same name and birth date as the first.
                var row = await db.StudentRegistrations.SingleAsync(r => r.Id == twin.Id);
                row.LastName = student.LastName;
                await db.SaveChangesAsync();
            }

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var page = await registrar.GetFromJsonAsync<JsonElement>(
                $"/api/registration?search={Uri.EscapeDataString(student.StudentNumber)}&pageSize=200");
            var row1 = page.GetProperty("registrations").EnumerateArray()
                .Single(r => r.GetProperty("id").GetGuid() == student.Id);

            Assert.Equal(1, row1.GetProperty("likelyDuplicateCount").GetInt32());
            // The plan resolves (an ITP curriculum exists); with nothing approved it reads as not started.
            Assert.Equal(JsonValueKind.Object, row1.GetProperty("enrollment").ValueKind);

            var detail = await registrar.GetFromJsonAsync<JsonElement>($"/api/registration/{student.Id}");
            Assert.Contains(detail.GetProperty("likelyDuplicates").EnumerateArray(),
                d => d.GetProperty("id").GetGuid() == twin.Id);
        }

        [SqlFact]
        public async Task A_rejected_registration_leaves_the_queue_and_stops_flagging_its_twin()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, _) = await scenario.StudentAsync(term);
            var (twin, _) = await scenario.StudentAsync(term);
            await using (var scope = app.Scope(out var db))
            {
                var row = await db.StudentRegistrations.SingleAsync(r => r.Id == twin.Id);
                row.LastName = student.LastName;
                row.Status = RegistrationStatus.Rejected; // the second attempt, set aside
                await db.SaveChangesAsync();
            }

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            async Task<List<JsonElement>> ListAsync(string query) =>
                (await registrar.GetFromJsonAsync<JsonElement>($"/api/registration?{query}&pageSize=200"))
                    .GetProperty("registrations").EnumerateArray().ToList();

            // Not in the default queue, nor in a search, nor under "All".
            Assert.DoesNotContain(await ListAsync(""), r => r.GetProperty("id").GetGuid() == twin.Id);
            Assert.DoesNotContain(await ListAsync($"search={Uri.EscapeDataString(twin.StudentNumber)}"),
                r => r.GetProperty("id").GetGuid() == twin.Id);
            Assert.DoesNotContain(await ListAsync("status=All"), r => r.GetProperty("id").GetGuid() == twin.Id);
            // Still found on purpose, so a mistaken rejection can be reversed.
            Assert.Contains(await ListAsync("status=Rejected"), r => r.GetProperty("id").GetGuid() == twin.Id);

            // The kept record no longer carries the Possible duplicate tag.
            var kept = (await ListAsync($"search={Uri.EscapeDataString(student.StudentNumber)}"))
                .Single(r => r.GetProperty("id").GetGuid() == student.Id);
            Assert.Equal(0, kept.GetProperty("likelyDuplicateCount").GetInt32());
            var detail = await registrar.GetFromJsonAsync<JsonElement>($"/api/registration/{student.Id}");
            Assert.Empty(detail.GetProperty("likelyDuplicates").EnumerateArray());
        }

        [SqlFact]
        public async Task A_rejected_registration_can_be_restored_to_the_queue()
        {
            var term = await scenario.ActiveTermAsync();
            var (student, email) = await scenario.StudentAsync(term);
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            (await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { status = "Rejected" })).EnsureSuccessStatusCode();
            var hidden = await registrar.GetFromJsonAsync<JsonElement>(
                $"/api/registration?search={Uri.EscapeDataString(student.StudentNumber)}&pageSize=200");
            Assert.DoesNotContain(hidden.GetProperty("registrations").EnumerateArray(), r => r.GetProperty("id").GetGuid() == student.Id);

            // The Admission Officer cannot restore; the Registrar can.
            var officer = await app.SignedInAsync(AdmissionOfficer, StaffPassword);
            Assert.Equal(HttpStatusCode.Forbidden,
                (await officer.PutAsJsonAsync($"/api/registration/{student.Id}", new { status = "Submitted" })).StatusCode);
            (await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { status = "Submitted" })).EnsureSuccessStatusCode();

            var back = await registrar.GetFromJsonAsync<JsonElement>(
                $"/api/registration?search={Uri.EscapeDataString(student.StudentNumber)}&pageSize=200");
            Assert.Contains(back.GetProperty("registrations").EnumerateArray(),
                r => r.GetProperty("id").GetGuid() == student.Id && r.GetProperty("status").GetString() == "Submitted");

            await using (var scope = app.Scope(out var db))
            {
                var actions = await db.AuditEntries.Where(a => a.EntityId == student.Id.ToString())
                    .Select(a => a.Action).ToListAsync();
                Assert.Contains(AuditAction.RegistrationRejected, actions);
                Assert.Contains(AuditAction.RegistrationRestored, actions);
                Assert.True(await db.Notifications.AnyAsync(n => n.UserId == student.UserId && n.Title == "Your registration is under review again"));
            }

            // The student can edit again.
            var client = await app.SignedInAsync(email, StudentPassword);
            (await client.PutAsJsonAsync("/api/registration/mine", new { birthplace = "LINGAYEN" })).EnsureSuccessStatusCode();
        }

        // ---- Table sorting: the order matches what the columns show ----

        [SqlFact]
        public async Task Name_and_requirements_columns_sort_by_what_the_table_shows()
        {
            var term = await scenario.ActiveTermAsync();
            var tag = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            var students = new List<StudentRegistration>();
            // Surnames run against first names, so a surname sort would give BEN, CARLA, ANNA.
            foreach (var (first, last) in new[] { ("ANNA", "Z"), ("BEN", "A"), ("CARLA", "M") })
            {
                var (student, _) = await scenario.StudentAsync(term);
                students.Add(student);
                await using var scope = app.Scope(out var db);
                var row = await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id);
                row.FirstName = first;
                row.LastName = $"{last}SORT{tag}";
                await db.SaveChangesAsync();
            }

            await using (var scope = app.Scope(out var db))
            {
                // Two HRS-only papers: on file for ANNA (an ITP student) and received, but they do
                // not apply to her program, so the table shows her as 0/2, not 2/4.
                var otherProgramOnly = new[] { $"SORTA{tag}", $"SORTB{tag}" };
                foreach (var code in otherProgramOnly)
                {
                    db.AdmissionRequirements.Add(new AdmissionRequirement
                    {
                        Code = code,
                        Name = $"Sort check {code}",
                        Programs = [new AdmissionRequirementProgram { Program = ProgramTrack.HRS }]
                    });
                }
                void Paper(StudentRegistration r, string code, bool received) =>
                    db.RegistrationDocuments.Add(new RegistrationDocument
                    {
                        StudentRegistrationId = r.Id,
                        RequirementCode = code,
                        Status = received ? DocumentStatus.Submitted : DocumentStatus.NotSubmitted
                    });
                // Shown: ANNA 0/2, BEN 1/2, CARLA 2/2.
                for (var i = 0; i < 3; i++)
                {
                    Paper(students[i], $"SORTX{tag}", received: i >= 1);
                    Paper(students[i], $"SORTY{tag}", received: i >= 2);
                }
                foreach (var code in otherProgramOnly) Paper(students[0], code, received: true);
                await db.SaveChangesAsync();
            }

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            async Task<List<string>> NamesAsync(string url, string itemsKey) =>
                (await registrar.GetFromJsonAsync<JsonElement>(url)).GetProperty(itemsKey).EnumerateArray()
                    .Select(r => r.GetProperty("fullName").GetString()!.Split(' ')[0]).ToList();

            string[] ascending = ["ANNA", "BEN", "CARLA"];
            string[] descending = ["CARLA", "BEN", "ANNA"];
            var search = $"SORT{tag}";

            Assert.Equal(ascending, await NamesAsync($"/api/registration?search={search}&sort=fullName&dir=asc", "registrations"));
            Assert.Equal(descending, await NamesAsync($"/api/registration?search={search}&sort=fullName&dir=desc", "registrations"));
            Assert.Equal(ascending, await NamesAsync($"/api/documents?search={search}&sort=submittedCount&dir=asc", "checklists"));
            Assert.Equal(descending, await NamesAsync($"/api/documents?search={search}&sort=submittedCount&dir=desc", "checklists"));
            Assert.Equal(ascending, await NamesAsync($"/api/registration?search={search}&sort=documentsSubmitted&dir=asc", "registrations"));
            Assert.Equal(descending, await NamesAsync($"/api/documents?search={search}&sort=fullName&dir=desc", "checklists"));
            // Sorted in memory, the board still pages: two per page, ANNA and BEN then CARLA.
            Assert.Equal(["CARLA"], await NamesAsync($"/api/documents?search={search}&sort=submittedCount&dir=asc&page=2&pageSize=2", "checklists"));
        }

        // ---- F-08 follow-up: seat-count reconcile ----

        [SqlFact]
        public async Task Drift_is_listed_and_corrected_on_purpose_and_audited()
        {
            var term = await scenario.ActiveTermAsync();
            var subject = (await scenario.SubjectsAsync(term, 1))[0];
            var section = await scenario.SectionAsync(subject, term, capacity: 5);
            var (student, _) = await scenario.StudentAsync(term);
            await scenario.RequestAsync(student, section, SlotRequestStatus.Approved); // count 1, truthful
            await using (var scope = app.Scope(out var db))
            {
                (await db.Sections.SingleAsync(s => s.Id == section.Id)).EnrolledCount = 3; // drift
                await db.SaveChangesAsync();
            }

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var list = await registrar.GetFromJsonAsync<JsonElement>("/api/enlistment/seat-counts/mismatches");
            var mine = list.GetProperty("sections").EnumerateArray()
                .Single(m => m.GetProperty("sectionId").GetGuid() == section.Id);
            Assert.Equal(3, mine.GetProperty("enrolledCount").GetInt32());
            Assert.Equal(1, mine.GetProperty("approvedRequests").GetInt32());

            var fix = await registrar.PostAsync($"/api/enlistment/seat-counts/{section.Id}/reconcile", null);
            Assert.Equal(HttpStatusCode.OK, fix.StatusCode);

            await using var check = app.Scope(out var after);
            Assert.Equal(1, (await after.Sections.SingleAsync(s => s.Id == section.Id)).EnrolledCount);
            Assert.Equal(1, await after.AuditEntries.CountAsync(a =>
                a.Action == AuditAction.SeatCountReconciled && a.EntityId == section.Id.ToString()));
        }

        [SqlFact]
        public async Task Reconcile_refuses_when_more_students_are_approved_than_there_are_seats()
        {
            var term = await scenario.ActiveTermAsync();
            var subject = (await scenario.SubjectsAsync(term, 1))[0];
            var section = await scenario.SectionAsync(subject, term, capacity: 2);
            foreach (var _ in Enumerable.Range(0, 2))
            {
                var (s, _) = await scenario.StudentAsync(term);
                await scenario.RequestAsync(s, section, SlotRequestStatus.Approved);
            }
            await using (var scope = app.Scope(out var db))
            {
                // Capacity lowered underneath two approvals: three live approvals in a two-seat
                // section is a decision for a person, and the CHECK forbids writing 3 anyway.
                var (third, _) = await scenario.StudentAsync(term);
                db.SlotRequests.Add(new SlotRequest
                {
                    StudentRegistrationId = third.Id, SectionId = section.Id, Status = SlotRequestStatus.Approved
                });
                await db.SaveChangesAsync();
            }

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var response = await registrar.PostAsync($"/api/enlistment/seat-counts/{section.Id}/reconcile", null);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("Raise its capacity", await MessageAsync(response));
        }
    }
}
