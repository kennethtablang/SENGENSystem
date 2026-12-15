using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Common.Validation;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Registration
{
    /// <summary>
    /// The personal details of a Student Information Sheet that may change after it is submitted:
    /// by the student on My SIS, and by the Registrar or Admission Officer on the registration
    /// record. Only the properties supplied are changed.
    /// <para>
    /// Not here on purpose: the email (the student's sign-in, changed only by staff), and the
    /// program and student type (they decide the requirements checklist, the curriculum, and a
    /// transferee's credit evaluation, so changing them is an admission decision, not an edit).
    /// </para>
    /// </summary>
    public record SisDetailsInput
    {
        public string? LastName { get; init; }
        public string? FirstName { get; init; }
        public string? MiddleName { get; init; }
        public string? DateOfBirth { get; init; }
        public string? Birthplace { get; init; }
        public string? Citizenship { get; init; }
        public string? CivilStatus { get; init; }
        public string? Gender { get; init; }
        public string? MobileNumber { get; init; }
        public string? AddressLine { get; init; }
        public string? Barangay { get; init; }
        public string? CityMunicipality { get; init; }
        public string? Province { get; init; }
        public string? ZipCode { get; init; }
        public string? LastSchoolLevel { get; init; }
        public string? SchoolName { get; init; }
        public string? SchoolProgram { get; init; }
        public string? SchoolYear { get; init; }
        public string? YearGradeLastAttended { get; init; }
        public string? LastTerm { get; init; }
        public string? FatherName { get; init; }
        public string? FatherMobile { get; init; }
        public string? MotherName { get; init; }
        public string? MotherMobile { get; init; }
        public string? GuardianRelationship { get; init; }
        public string? GuardianName { get; init; }
        public string? GuardianMobile { get; init; }
        public string? ReferredBy { get; init; }
    }

    /// <summary>One changed field, with its value before and after, for the audit trail.</summary>
    public sealed record SisChange(string Label, string Before, string After);

    /// <summary>
    /// Validates and applies a <see cref="SisDetailsInput"/> with the rules of the public SIS form
    /// (RegisterStudent): the same required fields, the same option lists, the same column limits,
    /// and the same ALL-CAPS storage (FR-SIS-07). One implementation for the student's edit and the
    /// staff edit, so the two can never drift apart on what a valid SIS is.
    /// </summary>
    public static class SisDetails
    {
        public static void Validate(AppDbContext db, SisDetailsInput input, Dictionary<string, string[]> errors)
        {
            // A supplied field may not be blanked when the public form requires it.
            void Required(string key, string? value)
            {
                if (value is not null && string.IsNullOrWhiteSpace(value)) errors[key] = ["This field is required."];
            }
            Required("lastName", input.LastName);
            Required("firstName", input.FirstName);
            Required("birthplace", input.Birthplace);
            Required("citizenship", input.Citizenship);
            Required("mobileNumber", input.MobileNumber);
            Required("addressLine", input.AddressLine);
            Required("barangay", input.Barangay);
            Required("cityMunicipality", input.CityMunicipality);
            Required("province", input.Province);
            Required("schoolName", input.SchoolName);
            Required("guardianName", input.GuardianName);
            Required("guardianMobile", input.GuardianMobile);

            if (input.DateOfBirth is not null && !DateOnly.TryParse(input.DateOfBirth, out _))
            {
                errors["dateOfBirth"] = ["A valid date of birth is required."];
            }

            CheckEnum<CivilStatus>(errors, "civilStatus", input.CivilStatus);
            CheckEnum<Gender>(errors, "gender", input.Gender);
            CheckEnum<LastSchoolLevel>(errors, "lastSchoolLevel", input.LastSchoolLevel);
            CheckEnum<YearGradeLevel>(errors, "yearGradeLastAttended", input.YearGradeLastAttended);
            CheckEnum<AcademicTerm>(errors, "lastTerm", input.LastTerm);
            CheckEnum<GuardianRelationship>(errors, "guardianRelationship", input.GuardianRelationship);

            FieldLength.Check<StudentRegistration>(db, errors,
                ("lastName", nameof(StudentRegistration.LastName), input.LastName),
                ("firstName", nameof(StudentRegistration.FirstName), input.FirstName),
                ("middleName", nameof(StudentRegistration.MiddleName), input.MiddleName),
                ("birthplace", nameof(StudentRegistration.Birthplace), input.Birthplace),
                ("citizenship", nameof(StudentRegistration.Citizenship), input.Citizenship),
                ("mobileNumber", nameof(StudentRegistration.MobileNumber), input.MobileNumber),
                ("addressLine", nameof(StudentRegistration.AddressLine), input.AddressLine),
                ("barangay", nameof(StudentRegistration.Barangay), input.Barangay),
                ("cityMunicipality", nameof(StudentRegistration.CityMunicipality), input.CityMunicipality),
                ("province", nameof(StudentRegistration.Province), input.Province),
                ("zipCode", nameof(StudentRegistration.ZipCode), input.ZipCode),
                ("schoolName", nameof(StudentRegistration.SchoolName), input.SchoolName),
                ("schoolProgram", nameof(StudentRegistration.SchoolProgram), input.SchoolProgram),
                ("schoolYear", nameof(StudentRegistration.SchoolYear), input.SchoolYear),
                ("fatherName", nameof(StudentRegistration.FatherName), input.FatherName),
                ("fatherMobile", nameof(StudentRegistration.FatherMobile), input.FatherMobile),
                ("motherName", nameof(StudentRegistration.MotherName), input.MotherName),
                ("motherMobile", nameof(StudentRegistration.MotherMobile), input.MotherMobile),
                ("guardianName", nameof(StudentRegistration.GuardianName), input.GuardianName),
                ("guardianMobile", nameof(StudentRegistration.GuardianMobile), input.GuardianMobile),
                ("referredBy", nameof(StudentRegistration.ReferredBy), input.ReferredBy));
        }

        /// <summary>
        /// Applies an already validated input and returns what actually changed. A value equal to
        /// the stored one (after the CAPS normalisation) is not a change.
        /// </summary>
        public static List<SisChange> Apply(StudentRegistration r, SisDetailsInput input)
        {
            var changes = new List<SisChange>();

            void Text(string label, string? value, Func<string> get, Action<string> set, bool caps = true)
            {
                if (value is null) return;
                var next = caps ? SisText.Caps(value) : value.Trim();
                var before = get();
                if (next == before) return;
                set(next);
                changes.Add(new SisChange(label, before, next));
            }

            void Option<T>(string label, string? value, Func<T> get, Action<T> set) where T : struct, Enum
            {
                if (value is null || !Enum.TryParse<T>(value, ignoreCase: true, out var next)) return;
                var before = get();
                if (EqualityComparer<T>.Default.Equals(next, before)) return;
                set(next);
                changes.Add(new SisChange(label, before.ToString(), next.ToString()));
            }

            Text("last name", input.LastName, () => r.LastName, v => r.LastName = v);
            Text("first name", input.FirstName, () => r.FirstName, v => r.FirstName = v);
            Text("middle name", input.MiddleName, () => r.MiddleName, v => r.MiddleName = v);
            if (input.DateOfBirth is not null && DateOnly.TryParse(input.DateOfBirth, out var dob) && dob != r.DateOfBirth)
            {
                changes.Add(new SisChange("date of birth", r.DateOfBirth.ToString("yyyy-MM-dd"), dob.ToString("yyyy-MM-dd")));
                r.DateOfBirth = dob;
            }
            Text("birthplace", input.Birthplace, () => r.Birthplace, v => r.Birthplace = v);
            Text("citizenship", input.Citizenship, () => r.Citizenship, v => r.Citizenship = v);
            Option<CivilStatus>("civil status", input.CivilStatus, () => r.CivilStatus, v => r.CivilStatus = v);
            Option<Gender>("gender", input.Gender, () => r.Gender, v => r.Gender = v);
            Text("mobile number", input.MobileNumber, () => r.MobileNumber, v => r.MobileNumber = v, caps: false);
            Text("address", input.AddressLine, () => r.AddressLine, v => r.AddressLine = v);
            Text("barangay", input.Barangay, () => r.Barangay, v => r.Barangay = v);
            Text("city/municipality", input.CityMunicipality, () => r.CityMunicipality, v => r.CityMunicipality = v);
            Text("province", input.Province, () => r.Province, v => r.Province = v);
            Text("ZIP code", input.ZipCode, () => r.ZipCode, v => r.ZipCode = v, caps: false);
            Option<LastSchoolLevel>("last school level", input.LastSchoolLevel, () => r.LastSchoolLevel, v => r.LastSchoolLevel = v);
            Text("last school", input.SchoolName, () => r.SchoolName, v => r.SchoolName = v);
            Text("school program", input.SchoolProgram, () => r.SchoolProgram, v => r.SchoolProgram = v);
            Text("school year", input.SchoolYear, () => r.SchoolYear, v => r.SchoolYear = v);
            Option<YearGradeLevel>("year/grade last attended", input.YearGradeLastAttended, () => r.YearGradeLastAttended, v => r.YearGradeLastAttended = v);
            Option<AcademicTerm>("last term", input.LastTerm, () => r.LastTerm, v => r.LastTerm = v);
            Text("father's name", input.FatherName, () => r.FatherName, v => r.FatherName = v);
            Text("father's mobile", input.FatherMobile, () => r.FatherMobile, v => r.FatherMobile = v, caps: false);
            Text("mother's name", input.MotherName, () => r.MotherName, v => r.MotherName = v);
            Text("mother's mobile", input.MotherMobile, () => r.MotherMobile, v => r.MotherMobile = v, caps: false);
            Option<GuardianRelationship>("guardian relationship", input.GuardianRelationship, () => r.GuardianRelationship, v => r.GuardianRelationship = v);
            Text("guardian name", input.GuardianName, () => r.GuardianName, v => r.GuardianName = v);
            Text("guardian mobile", input.GuardianMobile, () => r.GuardianMobile, v => r.GuardianMobile = v, caps: false);
            // Optional and stored as null when empty, as on the public form.
            if (input.ReferredBy is not null)
            {
                var next = string.IsNullOrWhiteSpace(input.ReferredBy) ? null : SisText.Caps(input.ReferredBy);
                if (next != r.ReferredBy)
                {
                    changes.Add(new SisChange("referred by", r.ReferredBy ?? string.Empty, next ?? string.Empty));
                    r.ReferredBy = next;
                }
            }

            return changes;
        }

        /// <summary>
        /// The student's account was provisioned from the SIS name (StudentAccountProvisioner), so a
        /// corrected name is carried onto it; otherwise the old spelling greets them on every screen.
        /// </summary>
        public static async Task SyncAccountNameAsync(
            AppDbContext db, StudentRegistration r, IReadOnlyCollection<SisChange> changes, CancellationToken ct)
        {
            if (r.UserId is not { } userId) return;
            if (!changes.Any(c => c.Label is "first name" or "last name")) return;
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null) return;
            user.FirstName = NameFormatter.ToProperCase(r.FirstName);
            user.LastName = NameFormatter.ToProperCase(r.LastName);
        }

        /// <summary>
        /// "first name, mobile number" for notices: which fields, not their values. Kept within
        /// <paramref name="max"/> characters (the notice body is a 500-character column).
        /// </summary>
        public static string FieldList(IReadOnlyCollection<SisChange> changes, int max = 300)
        {
            var all = string.Join(", ", changes.Select(c => c.Label));
            if (all.Length <= max) return all;
            var shown = new List<string>();
            foreach (var c in changes)
            {
                if (string.Join(", ", shown.Append(c.Label)).Length > max - 20) break;
                shown.Add(c.Label);
            }
            return $"{string.Join(", ", shown)} and {changes.Count - shown.Count} more";
        }

        /// <summary>
        /// Audit summaries reading "{prefix}: first name: JUAN -> JUAN CARLOS; mobile number: ...", so
        /// a reviewer sees exactly what was replaced and can restore it if the change was wrong. The
        /// summary column holds 500 characters, so a large edit is split across as many entries as it
        /// needs, and a single very long value is shortened rather than lost with the whole save.
        /// </summary>
        public static List<string> AuditSummaries(string prefix, IEnumerable<SisChange> changes)
        {
            const int Max = 500;
            static string Shown(string v) => v.Length == 0 ? "(blank)" : v.Length > 120 ? v[..117] + "..." : v;

            var parts = changes.Select(c => $"{c.Label}: {Shown(c.Before)} -> {Shown(c.After)}").ToList();
            var summaries = new List<string>();
            var current = new List<string>();
            foreach (var part in parts)
            {
                var candidate = $"{prefix}: {string.Join("; ", current.Append(part))}.";
                if (current.Count > 0 && candidate.Length > Max)
                {
                    summaries.Add($"{prefix}: {string.Join("; ", current)}.");
                    current.Clear();
                }
                current.Add(part);
            }
            if (current.Count > 0) summaries.Add($"{prefix}: {string.Join("; ", current)}.");
            // The prefix carries a name and a number, both short; clip anyway so no entry can fail the save.
            return summaries.Select(s => s.Length <= Max ? s : s[..(Max - 3)] + "...").ToList();
        }

        private static void CheckEnum<T>(Dictionary<string, string[]> errors, string key, string? value) where T : struct, Enum
        {
            if (value is null) return;
            if (string.IsNullOrWhiteSpace(value) || !Enum.TryParse<T>(value, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                errors[key] = ["Please choose a valid option."];
            }
        }
    }
}
