using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// A Faculty member made in User management used to get no teaching profile, so they never
    /// appeared on Faculty load and could not be given classes; only the seed data made profiles.
    /// Now creating a Faculty member, or giving an account that role, creates the profile in the
    /// department picked in the dialog, and the dialog can move a teacher to another department.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class FacultyProfileProvisioningTests(SengenAppFactory app)
    {
        private const string SuperAdmin = "superadmin@stialaminos.local";
        private const string AcademicHead = "academichead@stialaminos.local";

        private static string NewEmail() => $"teacher.{Guid.NewGuid():N}@example.test";

        private Task<HttpClient> AdminAsync() => app.SignedInAsync(SuperAdmin, SengenAppFactory.SuperAdminPassword);

        private async Task<List<string>> DepartmentsAsync(HttpClient admin)
        {
            var body = await admin.GetFromJsonAsync<JsonElement>("/api/users/departments");
            return body.GetProperty("departments").EnumerateArray().Select(d => d.GetString()!).ToList();
        }

        private async Task<FacultyProfile?> ProfileAsync(string email)
        {
            await using var scope = app.Scope(out var db);
            return await db.FacultyProfiles.AsNoTracking().Include(f => f.User)
                .SingleOrDefaultAsync(f => f.User!.Email == email);
        }

        private async Task<Guid> UserIdAsync(string email)
        {
            await using var scope = app.Scope(out var db);
            return await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
        }

        [SqlFact]
        public async Task The_departments_are_the_programs_that_have_a_curriculum()
        {
            var admin = await AdminAsync();
            var departments = await DepartmentsAsync(admin);

            await using var scope = app.Scope(out var db);
            var programs = await db.Curricula.Select(c => c.ProgramCode.ToUpper()).Distinct().ToListAsync();
            Assert.NotEmpty(programs);
            Assert.All(programs, p => Assert.Contains(p, departments));
        }

        [SqlFact]
        public async Task A_new_faculty_member_gets_a_teaching_profile_and_shows_on_faculty_load()
        {
            var admin = await AdminAsync();
            var department = (await DepartmentsAsync(admin)).First();
            var email = NewEmail();

            var created = await admin.PostAsJsonAsync("/api/users", new
            {
                firstName = "Teresa", lastName = "Lagman", email, role = "FacultyMember",
                password = "Lagman2026x", department
            });

            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.Equal(department, (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("department").GetString());

            var profile = await ProfileAsync(email);
            Assert.NotNull(profile);
            Assert.Equal(department, profile!.ProgramCode);
            Assert.Equal(24, profile.MaxLoadUnits);

            // The Academic Head can now give them classes: they are on the Faculty load list.
            var head = await app.SignedInAsync(AcademicHead, EnlistmentScenario.StaffPassword);
            var load = await head.GetFromJsonAsync<JsonElement>("/api/faculty-load");
            var ids = load.GetProperty("faculty").EnumerateArray().Select(f => f.GetProperty("facultyProfileId").GetGuid());
            Assert.Contains(profile.Id, ids);
        }

        [SqlFact]
        public async Task A_faculty_member_needs_a_department_from_the_list()
        {
            var admin = await AdminAsync();

            foreach (var department in new string?[] { null, "", "NOT-A-PROGRAM" })
            {
                var email = NewEmail();
                var response = await admin.PostAsJsonAsync("/api/users", new
                {
                    firstName = "No", lastName = "Department", email, role = "FacultyMember",
                    password = "Nodept2026x", department
                });

                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
                Assert.True(errors.TryGetProperty("department", out _), $"no department error for '{department}'");

                await using var scope = app.Scope(out var db);
                Assert.False(await db.Users.AnyAsync(u => u.Email == email), "the account was created anyway");
            }
        }

        [SqlFact]
        public async Task Other_roles_need_no_department_and_get_no_profile()
        {
            var admin = await AdminAsync();
            var email = NewEmail();

            var created = await admin.PostAsJsonAsync("/api/users", new
            {
                firstName = "Office", lastName = "Cashier", email, role = "Cashier", password = "Cashier2026x"
            });

            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.Null(await ProfileAsync(email));
        }

        [SqlFact]
        public async Task Making_an_account_a_faculty_member_creates_the_profile_and_the_department_can_change()
        {
            var admin = await AdminAsync();
            var departments = await DepartmentsAsync(admin);
            Assert.True(departments.Count >= 2, "the test needs two departments");
            var email = NewEmail();

            var created = await admin.PostAsJsonAsync("/api/users", new
            {
                firstName = "Role", lastName = "Changer", email, role = "Registrar", password = "Changer2026x"
            });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var id = await UserIdAsync(email);

            // To Faculty member without a department: refused, nothing changes.
            var noDept = await admin.PutAsJsonAsync($"/api/users/{id}", new
            {
                firstName = "Role", lastName = "Changer", email, role = "FacultyMember"
            });
            Assert.Equal(HttpStatusCode.BadRequest, noDept.StatusCode);
            Assert.Null(await ProfileAsync(email));

            // With one: the profile is created there.
            var toFaculty = await admin.PutAsJsonAsync($"/api/users/{id}", new
            {
                firstName = "Role", lastName = "Changer", email, role = "FacultyMember", department = departments[0]
            });
            Assert.Equal(HttpStatusCode.OK, toFaculty.StatusCode);
            var first = await ProfileAsync(email);
            Assert.Equal(departments[0], first!.ProgramCode);

            // Moving department keeps the same profile (its load and classes stay attached).
            var moved = await admin.PutAsJsonAsync($"/api/users/{id}", new
            {
                firstName = "Role", lastName = "Changer", email, role = "FacultyMember", department = departments[1]
            });
            Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
            var second = await ProfileAsync(email);
            Assert.Equal(first.Id, second!.Id);
            Assert.Equal(departments[1], second.ProgramCode);

            // Editing the name without sending a department leaves it alone.
            var renamed = await admin.PutAsJsonAsync($"/api/users/{id}", new
            {
                firstName = "Renamed", lastName = "Changer", email, role = "FacultyMember"
            });
            Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
            Assert.Equal(departments[1], (await ProfileAsync(email))!.ProgramCode);

            // The list shows it beside the role.
            var list = await admin.GetFromJsonAsync<JsonElement>($"/api/users?search={Uri.EscapeDataString(email)}");
            var row = list.GetProperty("users").EnumerateArray().Single(u => u.GetProperty("email").GetString() == email);
            Assert.Equal(departments[1], row.GetProperty("department").GetString());
        }

        [SqlFact]
        public async Task The_Employee_ID_and_load_ceiling_are_set_and_changed_in_User_management()
        {
            var admin = await AdminAsync();
            var department = (await DepartmentsAsync(admin)).First();
            var email = NewEmail();
            var employeeId = $"emp-{Guid.NewGuid():N}"[..12];

            // Set when the account is made; the Employee ID is kept upper-case.
            var created = await admin.PostAsJsonAsync("/api/users", new
            {
                firstName = "Rafael", lastName = "Dumlao", email, role = "FacultyMember",
                password = "Dumlao2026x", department, employeeId, maxLoadUnits = 30
            });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var body = await created.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(employeeId.ToUpperInvariant(), body.GetProperty("employeeId").GetString());
            Assert.Equal(30, body.GetProperty("maxLoadUnits").GetInt32());
            var profile = await ProfileAsync(email);
            Assert.Equal(employeeId.ToUpperInvariant(), profile!.EmployeeId);
            Assert.Equal(30, profile.MaxLoadUnits);

            // Another teacher cannot take the same Employee ID, and the ceiling stays within 1–60.
            var clash = await admin.PostAsJsonAsync("/api/users", new
            {
                firstName = "Other", lastName = "Teacher", email = NewEmail(), role = "FacultyMember",
                password = "Teacher2026x", department, employeeId = employeeId.ToUpperInvariant()
            });
            Assert.Equal(HttpStatusCode.BadRequest, clash.StatusCode);
            Assert.Contains("employeeId", await clash.Content.ReadAsStringAsync());

            var id = await UserIdAsync(email);
            var tooHigh = await admin.PutAsJsonAsync($"/api/users/{id}", new
            {
                firstName = "Rafael", lastName = "Dumlao", email, role = "FacultyMember", maxLoadUnits = 61
            });
            Assert.Equal(HttpStatusCode.BadRequest, tooHigh.StatusCode);
            Assert.Contains("maxLoadUnits", await tooHigh.Content.ReadAsStringAsync());

            // Changed later; leaving a field out keeps it, an empty Employee ID removes it.
            var changed = await admin.PutAsJsonAsync($"/api/users/{id}", new
            {
                firstName = "Rafael", lastName = "Dumlao", email, role = "FacultyMember", maxLoadUnits = 18
            });
            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
            profile = await ProfileAsync(email);
            Assert.Equal(18, profile!.MaxLoadUnits);
            Assert.Equal(employeeId.ToUpperInvariant(), profile.EmployeeId);

            var cleared = await admin.PutAsJsonAsync($"/api/users/{id}", new
            {
                firstName = "Rafael", lastName = "Dumlao", email, role = "FacultyMember", employeeId = ""
            });
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
            profile = await ProfileAsync(email);
            Assert.Equal("", profile!.EmployeeId);
            Assert.Equal(18, profile.MaxLoadUnits);

            // The audit trail says what changed.
            await using var scope = app.Scope(out var db);
            Assert.True(await db.AuditEntries.AnyAsync(a => a.Summary.Contains("load ceiling changed from 30 to 18 units")));
        }

        [SqlFact]
        public async Task The_ceiling_cannot_drop_below_the_load_already_assigned()
        {
            var admin = await AdminAsync();
            var department = (await DepartmentsAsync(admin)).First();
            var email = NewEmail();
            Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/users", new
            {
                firstName = "Loaded", lastName = "Teacher", email, role = "FacultyMember",
                password = "Loaded2026x", department
            })).StatusCode);

            var profile = await ProfileAsync(email);
            await using (var scope = app.Scope(out var db))
            {
                // A 3-unit class in a cohort of its own, as Faculty load would assign it.
                var semester = await db.Semesters.SingleAsync(s => s.IsActive);
                var subject = await db.Subjects.Where(s => s.Units >= 3).OrderBy(s => s.Code).FirstAsync();
                var tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
                var cohort = new ClassSection { SemesterId = semester.Id, ProgramCode = subject.ProgramCode, YearLevel = 1, SectionName = $"C{tag}" };
                db.ClassSections.Add(cohort);
                db.FacultyLoadAssignments.Add(new FacultyLoadAssignment
                {
                    FacultyProfileId = profile!.Id, SemesterId = semester.Id, SubjectId = subject.Id, ClassSection = cohort
                });
                await db.SaveChangesAsync();
            }

            var id = await UserIdAsync(email);
            var response = await admin.PutAsJsonAsync($"/api/users/{id}", new
            {
                firstName = "Loaded", lastName = "Teacher", email, role = "FacultyMember", maxLoadUnits = 1
            });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("already have", await response.Content.ReadAsStringAsync());
            Assert.Equal(24, (await ProfileAsync(email))!.MaxLoadUnits);
        }
    }
}
