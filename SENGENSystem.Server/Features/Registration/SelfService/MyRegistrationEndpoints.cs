using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Registration.SelfService
{
    // Only the fields supplied are changed. Which fields a student may change: see SisDetailsInput.
    public record MyRegistrationUpdateRequest : SisDetailsInput;

    /// <summary>
    /// Vertical slice (F-04, FR-SIS-13): a student reads and updates their own SIS. Before this a
    /// typo in a name or address needed a staff visit, the exact counter-queue friction the digital
    /// SIS exists to remove.
    /// <para>
    /// <b>Editable while Submitted or Confirmed; locked only once Rejected.</b> A confirmed
    /// registration stays confirmed after an edit, so a student mid-enrollment is never held up.
    /// What replaces the old "locked once confirmed" rule is oversight (FR-SIS-16): every edit
    /// notifies the Admission Officers, Registrars and Super Admins, naming the fields, and the
    /// audit trail keeps each field's value before and after, so a wrong change can be seen and
    /// put back by the office.
    /// </para>
    /// <para>
    /// <b>The editable set is the SIS's personal details</b> (<see cref="SisDetailsInput"/>): not the
    /// email, which is the account's sign-in, and not program or student type, which are
    /// admission decisions rather than corrections.
    /// </para>
    /// </summary>
    public static class MyRegistrationEndpoints
    {
        public static IEndpointRouteBuilder MapMyRegistration(this IEndpointRouteBuilder app)
        {
            app.MapGet("/api/registration/mine", GetAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)));
            app.MapPut("/api/registration/mine", UpdateAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)));
            return app;
        }

        private static Guid? UserId(ClaimsPrincipal principal) =>
            Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

        private static string? LockedReason(StudentRegistration r) => r.Status switch
        {
            RegistrationStatus.Submitted or RegistrationStatus.Confirmed => null,
            _ => "This registration was not approved, so it can no longer be edited here. " +
                 "Please contact the Registrar's office or the Admission Office."
        };

        private static object ToDto(StudentRegistration r) => new
        {
            id = r.Id,
            studentNumber = r.StudentNumber,
            status = r.Status.ToString(),
            canEdit = LockedReason(r) is null,
            lockedReason = LockedReason(r),
            program = r.Program.ToString(),
            studentType = r.StudentType.ToString(),
            email = r.Email,
            firstName = r.FirstName,
            lastName = r.LastName,
            middleName = r.MiddleName,
            dateOfBirth = r.DateOfBirth.ToString("yyyy-MM-dd"),
            birthplace = r.Birthplace,
            citizenship = r.Citizenship,
            civilStatus = r.CivilStatus.ToString(),
            gender = r.Gender.ToString(),
            mobileNumber = r.MobileNumber,
            addressLine = r.AddressLine,
            barangay = r.Barangay,
            cityMunicipality = r.CityMunicipality,
            province = r.Province,
            zipCode = r.ZipCode,
            lastSchoolLevel = r.LastSchoolLevel.ToString(),
            schoolName = r.SchoolName,
            schoolProgram = r.SchoolProgram,
            schoolYear = r.SchoolYear,
            yearGradeLastAttended = r.YearGradeLastAttended.ToString(),
            lastTerm = r.LastTerm.ToString(),
            fatherName = r.FatherName,
            fatherMobile = r.FatherMobile,
            motherName = r.MotherName,
            motherMobile = r.MotherMobile,
            guardianRelationship = r.GuardianRelationship.ToString(),
            guardianName = r.GuardianName,
            guardianMobile = r.GuardianMobile,
            referredBy = r.ReferredBy ?? string.Empty
        };

        private static Task<StudentRegistration?> FindAsync(AppDbContext db, Guid userId, CancellationToken ct) =>
            db.StudentRegistrations
                .OrderByDescending(r => r.CreatedAtUtc)
                .FirstOrDefaultAsync(r => r.UserId == userId, ct);

        private static async Task<IResult> GetAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            if (UserId(principal) is not { } userId) return Results.Unauthorized();
            var registration = await FindAsync(db, userId, ct);
            return registration is null
                ? Results.NotFound(new { message = "No registration is linked to your account." })
                : Results.Ok(ToDto(registration));
        }

        private static async Task<IResult> UpdateAsync(
            MyRegistrationUpdateRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            AuditLog audit,
            Notifier notifier,
            CancellationToken ct)
        {
            if (UserId(principal) is not { } userId) return Results.Unauthorized();
            var registration = await FindAsync(db, userId, ct);
            if (registration is null)
            {
                return Results.NotFound(new { message = "No registration is linked to your account." });
            }
            if (LockedReason(registration) is { } locked)
            {
                return Results.Conflict(new { message = locked });
            }

            var errors = new Dictionary<string, string[]>();
            SisDetails.Validate(db, request, errors);
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var changes = SisDetails.Apply(registration, request);
            if (changes.Count == 0) return Results.Ok(ToDto(registration));

            await SisDetails.SyncAccountNameAsync(db, registration, changes, ct);

            foreach (var summary in SisDetails.AuditSummaries(
                         $"{registration.StudentNumber} updated their own SIS", changes))
            {
                audit.Record(AuditAction.RegistrationSelfCorrected, summary,
                    "StudentRegistration", registration.Id.ToString());
            }

            // FR-SIS-16: the offices that keep the record, and the system owner, hear about every
            // student edit. The notice names the fields, not their values; the values are in the
            // audit trail, which is where a reviewer compares before and after.
            var watchers = await NotificationRecipients.SisWatcherUserIdsAsync(db, ct);
            notifier.NotifyMany(watchers, NotificationKind.Registration,
                "Student updated their SIS",
                $"{registration.FullName} ({registration.StudentNumber}) changed: {SisDetails.FieldList(changes)}.",
                $"/registrations?open={registration.Id}");

            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(registration));
        }
    }
}
