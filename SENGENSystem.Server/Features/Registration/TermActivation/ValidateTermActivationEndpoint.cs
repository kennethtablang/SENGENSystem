using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.AcademicRecords;

namespace SENGENSystem.Server.Features.Registration.TermActivation
{
    // Vertical slice: the Admission Officer validates (approves) or rejects a returning student's
    // term-activation request. Approval emails the student a confirmation (FR-NOTIF-01) and is also
    // where the student's year level for the coming term is settled (FR-SIS-09): a returning student
    // moves up a year when the school year turns over, and stays put within it. `YearLevel` on the
    // request overrides that derivation when the officer knows better — a repeating student, or one
    // returning after a leave.
    public record ValidateTermActivationRequest(bool Approve, string? Remarks, int? YearLevel = null);

    public static class ValidateTermActivationEndpoint
    {
        public static IEndpointRouteBuilder MapValidateTermActivation(this IEndpointRouteBuilder app)
        {
            app.MapPost("/api/registration/term-activation/{id:guid}/validate", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.AdmissionOfficer)));
            return app;
        }

        private static async Task<IResult> HandleAsync(
            Guid id,
            ValidateTermActivationRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            AuditLog audit,
            IEmailSender email,
            Notifier notifier,
            Microsoft.AspNetCore.Identity.IPasswordHasher<Domain.User> passwordHasher,
            CancellationToken cancellationToken)
        {
            var activation = await db.TermActivations
                .Include(a => a.StudentRegistration).ThenInclude(r => r!.Semester)
                .Include(a => a.Semester)
                .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

            if (activation is null)
            {
                return Results.NotFound(new { message = "Term activation request not found." });
            }

            if (activation.Status != TermActivationStatus.Pending)
            {
                return Results.Conflict(new { message = $"This request has already been {activation.Status.ToString().ToLowerInvariant()}." });
            }

            if (request.Approve && activation.Semester is { } entering
                && (await Clearance.ClearanceHolds.BlockedAsync(db, entering, [activation.StudentRegistrationId], cancellationToken))
                    .TryGetValue(activation.StudentRegistrationId, out var clearanceBlock))
            {
                return Results.Conflict(new { message = clearanceBlock });
            }

            if (request.YearLevel is { } requestedYear && !YearLevelPolicy.IsValid(requestedYear))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["yearLevel"] =
                        [$"Year level must be between {YearLevelPolicy.MinYearLevel} and {YearLevelPolicy.MaxYearLevel}."]
                });
            }

            var officerId = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedOfficer) && parsedOfficer != Guid.Empty
                ? parsedOfficer : (Guid?)null;
            var registration = activation.StudentRegistration!;
            var semesterName = activation.Semester?.Name ?? "the active term";
            activation.Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();

            if (request.Approve)
            {
                var assigned = request.YearLevel
                    ?? await YearLevelOnApprovalAsync(db, registration, activation.Semester, cancellationToken);
                Approve(activation, assigned, officerId, audit, notifier, setByOfficer: request.YearLevel is not null);
            }
            else
            {
                activation.Status = TermActivationStatus.Rejected;
                activation.ValidatedByUserId = officerId;
                activation.ValidatedAtUtc = DateTime.UtcNow;
                audit.Record(AuditAction.TermActivationValidated,
                    $"Rejected {registration.FullName}'s term activation for {semesterName}" +
                    (activation.Remarks is null ? "." : $" — {activation.Remarks}"),
                    "TermActivation", activation.Id.ToString());
                if (registration.UserId is { } rejectedUserId)
                {
                    notifier.Notify(rejectedUserId, NotificationKind.TermActivation, "Term activation not approved",
                        $"Your activation for {semesterName} was not approved" +
                        (activation.Remarks is null ? "." : $": {activation.Remarks}"),
                        "/schedule");
                }
            }

            // Announce the decision on the back-office bells in the same transaction (FR-NOTIF).
            var verb = request.Approve ? "validated" : "rejected";
            var staffIds = await NotificationRecipients.StaffUserIdsAsync(db, cancellationToken);
            notifier.NotifyMany(staffIds, NotificationKind.TermActivation,
                $"Term activation {verb}",
                $"{registration.FullName} ({registration.StudentNumber})'s activation for {semesterName} was {verb}.",
                "/term-activations");

            await db.SaveChangesAsync(cancellationToken);

            var emailSent = false;
            if (request.Approve)
            {
                var (subject, body) = RegistrationEmails.TermActivationConfirmation(registration, semesterName);
                var result = await email.SendAsync(registration.Email, registration.FullName, subject, body, cancellationToken);
                emailSent = result.Sent;
                if (result.Sent)
                {
                    audit.Record(AuditAction.NotificationDispatched,
                        $"Sent term activation confirmation to {registration.Email}.",
                        "TermActivation", activation.Id.ToString());
                    await db.SaveChangesAsync(cancellationToken);
                }

                await EnsureLoginAsync(registration, semesterName, db, audit, email, passwordHasher, cancellationToken);
            }

            return Results.Ok(new
            {
                id = activation.Id,
                status = activation.Status.ToString(),
                yearLevel = registration.YearLevel,
                yearLevelLabel = YearLevelPolicy.Label(registration.YearLevel),
                emailSent
            });
        }

        /// <summary>
        /// The year level approving would give the student (FR-SIS-09). Advancing turns on the school year
        /// changing, not the semester: a student activating for the 2nd semester of the year they are already in
        /// stays in that year.
        /// <para>
        /// Where there is academic history, the units the student actually earned decide the year, not the number
        /// of school years that have gone by. The calendar rule alone promoted on time served, so a student who
        /// failed half of last year moved up with everyone else. It is only consulted when the school year turns
        /// over: re-deriving mid-year could demote a student between their first and second semester.
        /// </para>
        /// </summary>
        internal static async Task<int> YearLevelOnApprovalAsync(
            AppDbContext db, StudentRegistration registration, Semester? target, CancellationToken cancellationToken)
        {
            var isNewSchoolYear = target is not null
                && await TermActivationIdentity.IsNewSchoolYearAsync(db, registration, target, cancellationToken);
            var derived = (int?)null;
            if (isNewSchoolYear)
            {
                var history = await AcademicHistory.LoadAsync(db, registration.Id, cancellationToken);
                derived = await history.DeriveYearLevelAsync(db, registration, cancellationToken);
            }
            return derived ?? YearLevelPolicy.OnTermActivation(registration.YearLevel, isNewSchoolYear);
        }

        /// <summary>
        /// Approves one request: the decision, the year level and the student's notice. Shared with the bulk
        /// approval. The caller checks it may be approved, announces it to the staff and saves.
        /// </summary>
        internal static void Approve(Domain.TermActivation activation, int yearLevel, Guid? officerId,
            AuditLog audit, Notifier notifier, bool setByOfficer = false)
        {
            var registration = activation.StudentRegistration!;
            var semesterName = activation.Semester?.Name ?? "the active term";
            activation.Status = TermActivationStatus.Validated;
            activation.ValidatedByUserId = officerId;
            activation.ValidatedAtUtc = DateTime.UtcNow;
            audit.Record(AuditAction.TermActivationValidated,
                $"Validated {registration.FullName}'s term activation for {semesterName}" +
                (activation.Remarks is null ? "." : $" — {activation.Remarks}"),
                "TermActivation", activation.Id.ToString());

            if (yearLevel != registration.YearLevel || setByOfficer)
            {
                var previousYearLevel = registration.YearLevel;
                registration.YearLevel = yearLevel;
                registration.YearLevelSetAtUtc = DateTime.UtcNow;
                registration.YearLevelSetByUserId = officerId;

                audit.Record(AuditAction.YearLevelAssigned,
                    $"Set {registration.FullName} ({registration.StudentNumber}) to " +
                    $"{YearLevelPolicy.Label(yearLevel)} on term activation for {semesterName}" +
                    (previousYearLevel == yearLevel
                        ? " (unchanged)."
                        : $" (was {YearLevelPolicy.Label(previousYearLevel)})") +
                    (setByOfficer ? " — set by the Admission Officer." : string.Empty),
                    "StudentRegistration", registration.Id.ToString());
            }

            if (registration.UserId is { } studentUserId)
            {
                notifier.Notify(studentUserId, NotificationKind.TermActivation, "You're activated for the term",
                    $"Your activation for {semesterName} is confirmed — you are enrolled as "
                        + $"{YearLevelPolicy.Label(yearLevel)}. You may proceed with enrollment.",
                    "/schedule");
            }
        }

        /// <summary>
        /// Makes sure the returning student has a usable login. New SIS submissions are provisioned an account
        /// up front, but records that predate that (or were seeded) may have none: create one now from their SIS
        /// details, forcing a first-login password change, and mail the credentials.
        /// </summary>
        internal static async Task EnsureLoginAsync(StudentRegistration registration, string semesterName, AppDbContext db,
            AuditLog audit, IEmailSender email, Microsoft.AspNetCore.Identity.IPasswordHasher<Domain.User> passwordHasher,
            CancellationToken cancellationToken)
        {
            var provision = await Common.Auth.StudentAccountProvisioner.EnsureAsync(
                registration, db, passwordHasher, cancellationToken);
            if (provision.Created)
            {
                audit.Record(AuditAction.StudentAccountProvisioned,
                    $"Provisioned a student login ({provision.User.Email}) on term activation for {semesterName}.",
                    "User", provision.User.Id.ToString());
            }
            await db.SaveChangesAsync(cancellationToken); // also keeps the link to an account that already existed

            if (provision is { Created: true, TemporaryPassword: { } temporaryPassword })
            {
                var (subject, body) =
                    RegistrationEmails.AccountCredentials(registration, provision.User.Email, temporaryPassword);
                await email.SendAsync(registration.Email, registration.FullName, subject, body, cancellationToken);
            }
        }
    }
}
