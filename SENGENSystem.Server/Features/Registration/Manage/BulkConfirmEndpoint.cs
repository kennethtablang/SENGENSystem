using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.PreEnrollment.PreAuthorize;

namespace SENGENSystem.Server.Features.Registration.Manage
{
    public record BulkConfirmRequest(Guid[]? RegistrationIds);

    /// <summary>One student's result in a bulk run: done, or skipped with the reason why.</summary>
    public record BulkOutcome(Guid Id, string StudentNumber, string FullName, bool Done, string? Reason);

    /// <summary>
    /// The Registrar confirms several SIS records in one action (FR-SIS-19). Each student gets exactly what a
    /// single confirmation gives them; a record that cannot be confirmed is skipped with its reason and the
    /// rest go through.
    /// <para>
    /// A record with the same name and date of birth as another is always skipped. Nobody opens the records of
    /// a bulk run, so this is the one chance to notice that a person registered twice.
    /// </para>
    /// </summary>
    public static class BulkConfirmEndpoint
    {
        public const int MaxBulkSize = 500;

        public static IEndpointRouteBuilder MapBulkConfirm(this IEndpointRouteBuilder app)
        {
            // The Admission Officer shares the page but does not decide a registration: refused below, as in
            // UpdateRegistrationEndpoint.
            app.MapPost("/api/registration/bulk-confirm", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(
                    nameof(UserRole.Registrar), nameof(UserRole.AdmissionOfficer)));
            return app;
        }

        private static async Task<IResult> HandleAsync(
            BulkConfirmRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier,
            EmailOutbox outbox, CancellationToken ct)
        {
            if (!principal.IsInRole(nameof(UserRole.Registrar)))
            {
                return Results.Json(new { message = "Only the Registrar can confirm or reject a registration." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var ids = (request.RegistrationIds ?? []).Distinct().ToList();
            if (ids.Count == 0) return Results.BadRequest(new { message = "Select at least one registration to confirm." });
            if (ids.Count > MaxBulkSize)
            {
                return Results.BadRequest(new { message = $"Confirm at most {MaxBulkSize} registrations at a time." });
            }

            var byId = await db.StudentRegistrations.Include(r => r.Documents)
                .Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
            var duplicates = await LikelyDuplicates.FindAsync(db, ids, ct);

            var outcomes = new List<BulkOutcome>();
            var confirmed = new List<StudentRegistration>();
            foreach (var id in ids)
            {
                if (!byId.TryGetValue(id, out var registration))
                {
                    outcomes.Add(new(id, string.Empty, "Unknown student", false, "Registration not found."));
                    continue;
                }

                var reason = registration.Status switch
                {
                    RegistrationStatus.Confirmed => "Already confirmed.",
                    RegistrationStatus.Rejected => "This registration was rejected. Restore it to the queue first.",
                    _ => duplicates.TryGetValue(id, out var same)
                        ? $"Same name and date of birth as {string.Join(", ", same.Select(d => d.StudentNumber))}. Open the record to compare, then confirm it there."
                        : null
                };
                if (reason is null)
                {
                    UpdateRegistrationEndpoint.Confirm(registration, audit, notifier, outbox);
                    confirmed.Add(registration);
                }
                outcomes.Add(new(id, registration.StudentNumber, registration.FullName, reason is null, reason));
            }

            if (confirmed.Count > 0)
            {
                // One notice for the run. A bell per student would bury everything else.
                notifier.NotifyMany(await NotificationRecipients.StaffUserIdsAsync(db, ct), NotificationKind.Registration,
                    confirmed.Count == 1 ? "Registration confirmed" : $"{confirmed.Count} registrations confirmed",
                    $"The SIS registration of {Names(confirmed)} was confirmed.",
                    "/registrations");
                await PreAuthorizeEndpoints.GrantReadyAsync(db, audit, confirmed, ct);
                await db.SaveChangesAsync(ct);
            }

            return Results.Ok(new { doneCount = confirmed.Count, outcomes });
        }

        internal static string Names(IReadOnlyList<StudentRegistration> students) =>
            string.Join(", ", students.Take(3).Select(r => r.FullName))
            + (students.Count > 3 ? $" and {students.Count - 3} more" : string.Empty);
    }
}
