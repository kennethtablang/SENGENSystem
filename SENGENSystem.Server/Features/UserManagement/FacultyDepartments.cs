using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.UserManagement
{
    /// <summary>What the User management dialog sends for a Faculty member. A null field keeps what the profile has.</summary>
    public record TeachingProfileInput(string? Department, string? EmployeeId, int? MaxLoadUnits);

    /// <summary>A Faculty member's teaching profile as the account list shows it.</summary>
    public record TeachingProfileView(string Department, string EmployeeId, int MaxLoadUnits);

    /// <summary>
    /// A faculty account's teaching profile (<see cref="FacultyProfile"/>), kept in step with User
    /// management: the department they teach in, their Employee ID and their unit-load ceiling.
    /// Faculty load, the timetable engine and the faculty reports only know teachers who have one,
    /// so creating a Faculty member — or giving an account that role — creates it. Changing the
    /// role away from Faculty member keeps the profile: its teaching load and published classes
    /// still point at it.
    /// </summary>
    public static class FacultyDepartments
    {
        /// <summary>The teaching-load ceiling a new profile starts with (the seeders use the same).</summary>
        public const int DefaultMaxLoadUnits = 24;

        /// <summary>The highest ceiling allowed; the Parameters page's load limits use the same 60.</summary>
        public const int MaxLoadUnitsCeiling = 60;

        /// <summary>The Employee ID column's length (AppDbContext).</summary>
        public const int EmployeeIdMaxLength = 20;

        /// <summary>
        /// The departments a teacher can belong to: every program with a curriculum, plus any
        /// department a teacher already has (so an older code such as BSCS stays choosable).
        /// </summary>
        public static async Task<List<string>> ListAsync(AppDbContext db, CancellationToken ct)
        {
            var codes = await db.Curricula.AsNoTracking().Select(c => c.ProgramCode).ToListAsync(ct);
            codes.AddRange(await db.FacultyProfiles.AsNoTracking().Select(f => f.ProgramCode).ToListAsync(ct));
            return codes
                .Select(Normalize)
                .OfType<string>()
                .Distinct()
                .OrderBy(c => c, StringComparer.Ordinal)
                .ToList();
        }

        public static string? Normalize(string? code) =>
            string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

        /// <summary>Employee IDs are kept upper-case and trimmed; an empty one means "none".</summary>
        private static string? NormalizeEmployeeId(string? id) => id?.Trim().ToUpperInvariant();

        /// <summary>
        /// Checks what was sent for a Faculty member and adds any problem to <paramref name="errors"/>
        /// under department, employeeId or maxLoadUnits. <paramref name="userId"/> is the account being
        /// edited (null when creating): a department is required only when it has no profile yet,
        /// and the ceiling cannot drop below the load already assigned this semester.
        /// </summary>
        public static async Task ValidateAsync(
            AppDbContext db, Guid? userId, TeachingProfileInput input, Dictionary<string, string[]> errors, CancellationToken ct)
        {
            var profile = userId is { } uid
                ? await db.FacultyProfiles.AsNoTracking().FirstOrDefaultAsync(f => f.UserId == uid, ct)
                : null;

            var code = Normalize(input.Department);
            if (code is null)
            {
                if (profile is null) errors["department"] = ["Choose the department this faculty member teaches in."];
            }
            else if (code.Length > 20 || !(await ListAsync(db, ct)).Contains(code))
            {
                errors["department"] = ["Choose a department from the list."];
            }

            var employeeId = NormalizeEmployeeId(input.EmployeeId);
            if (!string.IsNullOrEmpty(employeeId))
            {
                if (employeeId.Length > EmployeeIdMaxLength)
                {
                    errors["employeeId"] = [$"The Employee ID can be at most {EmployeeIdMaxLength} characters."];
                }
                else if (await db.FacultyProfiles.AnyAsync(f => f.EmployeeId == employeeId && f.UserId != (userId ?? Guid.Empty), ct))
                {
                    errors["employeeId"] = ["Another faculty member already has this Employee ID."];
                }
            }

            if (input.MaxLoadUnits is { } units)
            {
                if (units < 1 || units > MaxLoadUnitsCeiling)
                {
                    errors["maxLoadUnits"] = [$"The load ceiling must be between 1 and {MaxLoadUnitsCeiling} units."];
                }
                else if (profile is not null && units < profile.MaxLoadUnits)
                {
                    // FR-FAC-03 is enforced when a load is saved: a ceiling under the load already
                    // assigned would leave the teacher over the line with no way to save it again.
                    var assigned = await AssignedThisSemesterAsync(db, profile.Id, ct);
                    if (units < assigned)
                    {
                        errors["maxLoadUnits"] = [$"They already have {assigned} units assigned this semester. Lower their load in Faculty load first."];
                    }
                }
            }
        }

        private static async Task<int> AssignedThisSemesterAsync(AppDbContext db, Guid profileId, CancellationToken ct)
        {
            var semesterId = await db.Semesters.AsNoTracking().Where(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
            return semesterId is null
                ? 0
                : await db.FacultyLoadAssignments.AsNoTracking()
                    .Where(l => l.FacultyProfileId == profileId && l.SemesterId == semesterId)
                    .SumAsync(l => l.Subject!.Units, ct);
        }

        /// <summary>
        /// Gives a Faculty member their teaching profile, or applies what changed to the one they
        /// have. Returns a short phrase for the audit trail ("teaching profile created in ITP,
        /// Employee ID 2024-001, ceiling 24 units"), or null when nothing changed. The caller has
        /// validated <paramref name="input"/> and saves.
        /// </summary>
        public static async Task<string?> EnsureProfileAsync(
            AppDbContext db, User user, TeachingProfileInput input, CancellationToken ct)
        {
            var code = Normalize(input.Department);
            var employeeId = NormalizeEmployeeId(input.EmployeeId);
            var profile = await db.FacultyProfiles.FirstOrDefaultAsync(f => f.UserId == user.Id, ct);
            if (profile is null)
            {
                if (code is null) return null;   // ValidateAsync has already refused this
                profile = new FacultyProfile
                {
                    UserId = user.Id,
                    ProgramCode = code,
                    EmployeeId = employeeId ?? string.Empty,
                    MaxLoadUnits = input.MaxLoadUnits ?? DefaultMaxLoadUnits
                };
                db.FacultyProfiles.Add(profile);
                return $"teaching profile created in {code}"
                    + (profile.EmployeeId.Length > 0 ? $", Employee ID {profile.EmployeeId}" : "")
                    + $", ceiling {profile.MaxLoadUnits} units";
            }

            var changes = new List<string>();
            if (code is not null && !string.Equals(profile.ProgramCode, code, StringComparison.Ordinal))
            {
                changes.Add($"department changed from {profile.ProgramCode} to {code}");
                profile.ProgramCode = code;
            }
            if (employeeId is not null && !string.Equals(profile.EmployeeId, employeeId, StringComparison.Ordinal))
            {
                changes.Add(employeeId.Length == 0
                    ? $"Employee ID {profile.EmployeeId} removed"
                    : profile.EmployeeId.Length == 0 ? $"Employee ID set to {employeeId}" : $"Employee ID changed from {profile.EmployeeId} to {employeeId}");
                profile.EmployeeId = employeeId;
            }
            if (input.MaxLoadUnits is { } units && units != profile.MaxLoadUnits)
            {
                changes.Add($"load ceiling changed from {profile.MaxLoadUnits} to {units} units");
                profile.MaxLoadUnits = units;
            }
            return changes.Count == 0 ? null : string.Join(", ", changes);
        }

        /// <summary>Teaching profile per account, for the accounts on one page of the list.</summary>
        public static async Task<Dictionary<Guid, TeachingProfileView>> ForUsersAsync(
            AppDbContext db, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
            await db.FacultyProfiles.AsNoTracking()
                .Where(f => userIds.Contains(f.UserId))
                .ToDictionaryAsync(f => f.UserId, f => new TeachingProfileView(f.ProgramCode, f.EmployeeId, f.MaxLoadUnits), ct);
    }
}
