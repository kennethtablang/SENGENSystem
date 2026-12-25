using System.Collections.Concurrent;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Domain.UserRole;

namespace SENGENSystem.Server.Common.Auth
{
    /// <summary>Who a function may be given to on the Role access page.</summary>
    public enum FunctionScope
    {
        /// <summary>Any office role. Never a student.</summary>
        Office,

        /// <summary>
        /// Only the roles that have it from the start, who can lose it and get it back: a person's own records,
        /// and the OJT pages and backups, which open medical certificates.
        /// </summary>
        OwnRolesOnly,

        /// <summary>The Super Admin's alone; nothing to change.</summary>
        SuperAdminOnly
    }

    /// <summary>
    /// A page of the system and the server addresses behind it. <paramref name="ActsAs"/> is the role whose
    /// rights someone given the function borrows, on these addresses only.
    /// </summary>
    public sealed record AppFunction(string Key, string Label, string Group, UserRole[] Defaults, UserRole ActsAs, FunctionScope Scope, bool SchoolAdminHasIt, string[] Api)
    {
        public bool CanChange(UserRole role) =>
            role is not (UserRole.SchoolAdmin or UserRole.SuperAdmin) && Scope != FunctionScope.SuperAdminOnly
            && (Defaults.Contains(role) || (Scope == FunctionScope.Office && role != Student));
    }

    /// <summary>
    /// Every function the Role access page lists. The client's sidebar (<c>shell/nav.js</c>) holds the same
    /// defaults; a test compares the two, and another checks that every address a role guards belongs here.
    /// Address patterns: an optional method, then the route, where <c>*</c> is one part and <c>**</c> the rest.
    /// </summary>
    public static class RoleFunctions
    {
        private static AppFunction Office(string key, string label, string group, UserRole[] defaults, params string[] api) =>
            new(key, label, group, defaults, defaults.FirstOrDefault(r => r != Student, SchoolAdmin), FunctionScope.Office, true, api);

        private static AppFunction Own(string key, string label, string group, UserRole role, params string[] api) =>
            new(key, label, group, [role], role, FunctionScope.OwnRolesOnly, false, api);

        private static AppFunction SuperAdminOnly(string key, string label, params string[] api) =>
            new(key, label, "Administration", [], SuperAdmin, FunctionScope.SuperAdminOnly, false, api);

        public static readonly IReadOnlyList<AppFunction> All =
        [
            Office("/documents", "Document requirements", "Enrollment", [Student, AdmissionOfficer, Registrar], "/api/documents/**", "/api/requirements/**"),
            Own("/my-registration", "My SIS", "Enrollment", Student, "/api/registration/mine") with { SchoolAdminHasIt = true },
            Office("/registrations", "Registration (SIS)", "Enrollment", [Registrar, AdmissionOfficer],
                "GET /api/registration", "/api/registration/{id:guid}", "/api/registration/{id:guid}/shift", "/api/registration/bulk-confirm", "GET /api/prospectus/students/*/registration-form.pdf") with { ActsAs = AdmissionOfficer }, // confirming or rejecting stays with the Registrar
            Office("/term-activations", "Term activations", "Enrollment", [AdmissionOfficer],
                "GET /api/registration", "GET /api/registration/term-activation", "/api/registration/term-activation/*/validate", "/api/registration/term-activation/bulk-approve"),
            Office("/term-activation-control", "Term activation control", "Enrollment", [Registrar, AcademicHead], "/api/registration/term-activation/control"),
            Office("/assign-student-number", "Assign student number", "Enrollment", [AdmissionOfficer],
                "GET /api/registration", "/api/registration/student-number/**", "/api/registration/*/student-number"),
            Office("/evaluate-transferee", "Evaluate transferee", "Enrollment", [Registrar, AdmissionOfficer, AcademicHead],
                "/api/transferee-evaluations/**", "GET /api/prospectus/curriculum.pdf", "GET /api/prospectus/students/*/evaluation.pdf"),
            Office("/academic-records", "Academic records", "Enrollment", [Registrar, AcademicHead], "/api/academic-records/**"),
            Office("/prospectus", "Curriculum prospectus", "Enrollment", [Registrar, AcademicHead, AdmissionOfficer],
                "GET /api/prospectus/curriculum.pdf", "GET /api/prospectus/programs"),
            Office("/pre-enrollment", "Pre-enrollment import", "Enrollment", [Registrar], "/api/pre-enrollment/**"),
            Office("/pre-authorization", "Pre-authorization", "Enrollment", [AdmissionOfficer, Registrar], "/api/pre-authorization/**"),

            Own("/enlistment", "Subject enlistment", "Enlistment", Student, "/api/enlistment/sections", "/api/enlistment/recommended", "/api/enlistment/requests/**") with { SchoolAdminHasIt = true },
            Own("/my-subjects", "My subjects", "Enlistment", Student, "/api/prospectus/me/**") with { SchoolAdminHasIt = true },
            Office("/approvals", "Enlistment approvals", "Enlistment", [Registrar], "/api/enlistment/approvals/**", "/api/enlistment/seat-counts/**"),

            new("/schedule", "My schedule", "Scheduling", [Student, FacultyMember], Student, FunctionScope.OwnRolesOnly, false, []),
            Office("/scheduling/board", "Schedule board", "Scheduling", [AcademicHead], "/api/scheduling/board/**"),
            Office("/scheduling/generate", "Generate schedule", "Scheduling", [AcademicHead], "/api/scheduling/generate", "GET /api/scheduling/schedule",
                "/api/scheduling/soft-constraints/**", "/api/scheduling/*/finalize", "/api/scheduling/*/reopen"),
            Office("/scheduling/review", "Review & overrides", "Scheduling", [AcademicHead], "GET /api/scheduling/schedule"),
            Office("/publishing", "Schedule publishing", "Scheduling", [Registrar], "/api/publishing/*/preview", "/api/publishing/*/publish", "GET /api/scheduling/schedule"),
            Office("/faculty-load", "Faculty load", "Scheduling", [AcademicHead], "/api/faculty-load/**"),

            Office("/school-years", "School years", "Academic setup", [], "/api/school-years/**"),
            Office("/semesters", "Semesters", "Academic setup", [], "/api/semesters/**", "GET /api/school-years", "GET /api/reports/semester-export"),
            Office("/buildings", "Buildings & rooms", "Academic setup", [], "/api/buildings/**", "/api/rooms/**"),
            Office("/class-sections", "Class sections", "Academic setup", [AcademicHead], "/api/class-sections/**"),
            Office("/subjects", "Subjects & curriculum", "Academic setup", [AcademicHead], "/api/subjects/**", "/api/curricula/**"),

            Office("/reports", "Reports & analytics", "Administration", [Registrar, AcademicHead],
                "/api/reports/registration", "/api/reports/document-completion", "/api/reports/enlistment", "/api/reports/faculty-load", "/api/reports/room-utilization",
                "/api/reports/semester-export", "/api/reports/grid-schedules", "GET /api/dashboard/metrics"),
            Office("/analytics/room-utilization", "Room utilization", "Administration", [Registrar, AcademicHead],
                "/api/analytics/room-utilization/**", "/api/reports/room-grid-schedule"),
            Office("/reports/faculty-load", "Faculty load reports", "Administration", [Registrar, AcademicHead], "/api/reports/faculty-loading/**", "/api/reports/grid-schedules",
                "GET /api/dashboard/metrics"),
            SuperAdminOnly("/users", "User management", "/api/users/**"),
            SuperAdminOnly("/survey-admin", "Rating survey", "/api/admin/survey/**"),
            SuperAdminOnly("/survey-recipients", "Survey recipients", "/api/admin/survey/**"),
            SuperAdminOnly("/parameters", "System parameters", "/api/parameters/**", "/api/reports/system-export"),
            Office("/outbox", "Email outbox", "Administration", [], "/api/admin/outbox/**"),
            Office("/feedback-admin", "Bug reports & feedback", "Administration", [], "/api/admin/feedback/**", "GET /api/feedback/*/screenshot"),
            Office("/audit", "Audit trail", "Administration", [], "/api/audit/**"),

            // Each subsystem's own overview (the user's decision, Dec 23 2026: OJT and clearance are not on the
            // main dashboard). Their cards come from /api/dashboard/subsystems, which every role may read.
            Own("/ojt/home", "OJT overview", "OJT Monitoring", AcademicHead, "GET /api/dashboard/subsystems"),
            Own("/ojt", "My OJT", "OJT Monitoring", Student, "/api/ojt/me/**", "/api/ojt/files/*"),
            Own("/ojt/monitoring", "OJT monitoring", "OJT Monitoring", AcademicHead, "/api/ojt/admin/students/**", "/api/ojt/admin/placements/**", "/api/ojt/admin/days/**",
                "/api/ojt/admin/attendance", "/api/ojt/admin/report", "/api/ojt/admin/notes/**", "/api/ojt/files/*"),
            Own("/ojt/setup", "OJT hours & subjects", "OJT Monitoring", AcademicHead, "/api/ojt/admin/setup", "/api/ojt/admin/coordinators/**", "/api/ojt/admin/papers", "/api/ojt/admin/requirements/**",
                "/api/ojt/admin/subjects/**", "/api/ojt/admin/templates/**"),
            Own("/file-backups", "File backups", "OJT Monitoring", AcademicHead, "/api/file-backups/**"),

            Office("/clearance/home", "Clearance overview", "Student Clearance", [Cashier, AdmissionOfficer, Registrar, AcademicHead], "GET /api/dashboard/subsystems"),
            Own("/clearance", "My clearance", "Student Clearance", Student, "/api/clearance/me/**", "/api/clearance/certificates/*/pdf"),
            Office("/clearance/requests", "Clearance requests", "Student Clearance", [AcademicHead], "/api/clearance/requests/**", "/api/clearance/holds/**"),
            Office("/clearance/queue", "Signing queue", "Student Clearance", [Cashier, AdmissionOfficer, Registrar, AcademicHead],
                "/api/clearance/staff/offices", "/api/clearance/staff/queue/**", "/api/clearance/staff/signing/**", "/api/clearance/staff/students",
                "/api/clearance/staff/deficiencies/**", "/api/clearance/staff/files/*", "/api/clearance/staff/templates/**"),
            Office("/clearance/overview", "Clearance status", "Student Clearance", [Cashier, AdmissionOfficer, Registrar, AcademicHead],
                "/api/clearance/staff/overview/**", "/api/clearance/admin/**", "/api/clearance/certificates/*/pdf"),
            Office("/clearance/setup", "Clearance setup", "Student Clearance", [], "/api/clearance/setup/**")
        ];

        /// <summary>
        /// Addresses the dashboard and the header use whatever pages a role has. Turning a page off never
        /// refuses them. A page may list one as well, so that a role given the page can read it.
        /// </summary>
        private static readonly string[] Shared =
            ["/api/dashboard/**", "/api/enrollment-stage/**", "/api/enlistment/mine", "/api/registration/link", "/api/role-access/**"];

        private static readonly ConcurrentDictionary<(string, string), IReadOnlyList<AppFunction>> Found = new();

        /// <summary>The functions an address belongs to; none when it is open to everyone signed in.</summary>
        public static IReadOnlyList<AppFunction> Behind(string method, string route) =>
            Found.GetOrAdd((method, route), x => All.Where(f => f.Api.Any(p => Matches(p, x.Item1, x.Item2))).ToList());

        public static bool IsShared(string route) => Shared.Any(p => Matches(p, "GET", route));

        private static bool Matches(string pattern, string method, string route)
        {
            var space = pattern.IndexOf(' ');
            if (space > 0 && !string.Equals(pattern[..space], method, StringComparison.OrdinalIgnoreCase)) return false;
            var want = pattern[(space + 1)..].Trim('/').Split('/');
            var have = route.Trim('/').Split('/');
            for (var i = 0; i < want.Length; i++)
            {
                if (want[i] == "**") return true;
                if (i >= have.Length || (want[i] != "*" && !string.Equals(want[i], have[i], StringComparison.OrdinalIgnoreCase))) return false;
            }
            return want.Length == have.Length;
        }
    }
}
