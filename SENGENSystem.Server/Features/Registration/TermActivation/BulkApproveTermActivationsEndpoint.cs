using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Registration.Manage;

namespace SENGENSystem.Server.Features.Registration.TermActivation
{
    public record BulkApproveTermActivationsRequest(Guid[]? ActivationIds);

    /// <summary>
    /// The Admission Officer approves several term activations in one action (FR-SIS-20), where there is
    /// nothing to decide: the year level the student confirmed is the one their record gives them for the term.
    /// A request where the two differ is skipped and stays one by one, and so does one an unfinished clearance
    /// blocks. Rejecting is always one by one, because it needs a reason.
    /// </summary>
    public static class BulkApproveTermActivationsEndpoint
    {
        public const int MaxBulkSize = 200;

        public static IEndpointRouteBuilder MapBulkApproveTermActivations(this IEndpointRouteBuilder app)
        {
            app.MapPost("/api/registration/term-activation/bulk-approve", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.AdmissionOfficer)));
            return app;
        }

        /// <summary>Why a request needs the officer's own decision on the year level; null when it does not.</summary>
        internal static string? YearLevelProblem(Domain.TermActivation activation, int assigned) =>
            activation.DeclaredYearLevel is not { } declared
                ? "The student has not confirmed a year level. Approve or reject it one by one."
                : declared != assigned
                    ? $"The student confirmed {YearLevelPolicy.Label(declared)}, but the record gives {YearLevelPolicy.Label(assigned)}. Approve or reject it one by one."
                    : null;

        private static async Task<IResult> HandleAsync(
            BulkApproveTermActivationsRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit,
            IEmailSender email, EmailOutbox outbox, Notifier notifier, IPasswordHasher<User> passwordHasher, CancellationToken ct)
        {
            var ids = (request.ActivationIds ?? []).Distinct().ToList();
            if (ids.Count == 0) return Results.BadRequest(new { message = "Select at least one request to approve." });
            if (ids.Count > MaxBulkSize)
            {
                return Results.BadRequest(new { message = $"Approve at most {MaxBulkSize} requests at a time." });
            }

            var byId = await db.TermActivations
                .Include(a => a.StudentRegistration).ThenInclude(r => r!.Semester)
                .Include(a => a.Semester)
                .Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            var clearanceBlocks = new Dictionary<Guid, string>();
            foreach (var term in byId.Values.Where(a => a.Semester is not null).GroupBy(a => a.SemesterId))
            {
                var blocked = await Clearance.ClearanceHolds.BlockedAsync(
                    db, term.First().Semester!, term.Select(a => a.StudentRegistrationId).Distinct().ToList(), ct);
                foreach (var a in term.Where(a => blocked.ContainsKey(a.StudentRegistrationId)))
                {
                    clearanceBlocks[a.Id] = blocked[a.StudentRegistrationId];
                }
            }

            var officerId = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : (Guid?)null;
            var outcomes = new List<BulkOutcome>();
            var approved = new List<Domain.TermActivation>();
            foreach (var id in ids)
            {
                if (!byId.TryGetValue(id, out var activation) || activation.StudentRegistration is not { } registration)
                {
                    outcomes.Add(new(id, string.Empty, "Unknown request", false, "Term activation request not found."));
                    continue;
                }

                string? reason;
                if (activation.Status != TermActivationStatus.Pending)
                {
                    reason = $"Already {activation.Status.ToString().ToLowerInvariant()}.";
                }
                else if (!clearanceBlocks.TryGetValue(id, out reason))
                {
                    var assigned = await ValidateTermActivationEndpoint.YearLevelOnApprovalAsync(db, registration, activation.Semester, ct);
                    reason = YearLevelProblem(activation, assigned);
                    if (reason is null)
                    {
                        ValidateTermActivationEndpoint.Approve(activation, assigned, officerId, audit, notifier);
                        var (subject, body) = RegistrationEmails.TermActivationConfirmation(registration, TermName(activation));
                        outbox.Queue(registration.Email, registration.FullName, subject, body, "TermActivationConfirmed", $"term-activation:{activation.Id}");
                        approved.Add(activation);
                    }
                }
                outcomes.Add(new(id, registration.OfficialStudentNumber ?? registration.StudentNumber, registration.FullName, reason is null, reason));
            }

            if (approved.Count > 0)
            {
                var students = approved.Select(a => a.StudentRegistration!).ToList();
                notifier.NotifyMany(await NotificationRecipients.StaffUserIdsAsync(db, ct), NotificationKind.TermActivation,
                    approved.Count == 1 ? "Term activation validated" : $"{approved.Count} term activations validated",
                    $"The term activation of {BulkConfirmEndpoint.Names(students)} was validated.",
                    "/term-activations");
                await db.SaveChangesAsync(ct);

                // Only for old records that have no login yet. A temporary password is sent at once and never
                // queued, so it is not kept in the outbox.
                foreach (var activation in approved.Where(a => a.StudentRegistration!.UserId is null))
                {
                    await ValidateTermActivationEndpoint.EnsureLoginAsync(
                        activation.StudentRegistration!, TermName(activation), db, audit, email, passwordHasher, ct);
                }
            }

            return Results.Ok(new { doneCount = approved.Count, outcomes });
        }

        private static string TermName(Domain.TermActivation activation) => activation.Semester?.Name ?? "the active term";
    }
}
