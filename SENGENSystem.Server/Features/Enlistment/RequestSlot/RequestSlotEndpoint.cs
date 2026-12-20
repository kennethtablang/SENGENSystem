using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.EnrollmentCycle;

namespace SENGENSystem.Server.Features.Enlistment.RequestSlot
{
    // Vertical slice: an eligible student requests a seat in a published section (FR-ENL-04
    // request leg), or every subject of their plan in one block. Gates: pre-authorized + confirmed
    // registration (FR-ENL-05), the enlistment window, and then SeatRequests for each seat: no
    // duplicate subject, seats still available (FR-ENL-03), and no time overlap (FR-ENL-07).
    public record RequestSlotRequest(Guid SectionId, bool AcceptOjtOverlap = false);

    public record RequestBlockRequest(string? Block);

    /// <summary>One subject of a block request: Approved, Requested (waiting for the Registrar), or NotRequested.</summary>
    public record BlockSubjectOutcomeDto(string SubjectCode, string? SectionCode, string Status, string Message);

    public static class RequestSlotEndpoint
    {
        public static IEndpointRouteBuilder MapRequestSlot(this IEndpointRouteBuilder app)
        {
            app.MapPost("/api/enlistment/requests", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)));
            app.MapPost("/api/enlistment/requests/block", HandleBlockAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)));
            return app;
        }

        private static async Task<IResult> HandleAsync(
            RequestSlotRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            AuditLog audit,
            Notifier notifier,
            Features.Reports.Live.ReportsBroadcaster broadcaster,
            EmailOutbox outbox,
            CancellationToken cancellationToken)
        {
            var (registration, semester, plan, refusal) = await OpenAsync(principal, db, cancellationToken);
            if (refusal is not null) return refusal;

            var outcome = await SeatRequests.RequestAsync(
                registration!, semester!, plan!, request.SectionId, request.AcceptOjtOverlap, db, audit, notifier, cancellationToken);
            if (outcome.Request is not { } made)
            {
                return Results.Json(new
                {
                    message = outcome.Message,
                    reasons = outcome.Reasons.Count > 0 ? outcome.Reasons : null,
                    requiresConfirmation = outcome.RequiresConfirmation
                }, statusCode: outcome.StatusCode);
            }

            await SeatRequests.AnnounceAsync(db, registration!, outcome.Approved ? [] : [made], outcome.Approved ? [made] : [],
                notifier, outbox, audit, broadcaster, cancellationToken);
            return Results.Created($"/api/enlistment/requests/{made.Id}", new
            {
                requestId = made.Id,
                sectionId = made.SectionId,
                status = made.Status.ToString(),
                message = outcome.Message
            });
        }

        /// <summary>
        /// POST /api/enlistment/requests/block {block} — asks for every subject the student still has to take, in
        /// the sections of one block of their program and year level. Each seat is asked for on its own, so one full
        /// section does not cost the student the rest, and the answer says what happened to every subject.
        /// </summary>
        private static async Task<IResult> HandleBlockAsync(
            RequestBlockRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            AuditLog audit,
            Notifier notifier,
            Features.Reports.Live.ReportsBroadcaster broadcaster,
            EmailOutbox outbox,
            CancellationToken cancellationToken)
        {
            var (registration, semester, plan, refusal) = await OpenAsync(principal, db, cancellationToken);
            if (refusal is not null) return refusal;

            var block = request.Block?.Trim();
            var sections = plan!.IsResolved && !string.IsNullOrEmpty(block)
                ? (await EnlistmentBlocks.PublishedAsync(db, plan, semester!.Id, cancellationToken)).Where(s => s.Block == block).ToList()
                : [];
            if (sections.Count == 0)
            {
                return Results.BadRequest(new { message = "That block has no published classes for your subjects. Reload the page and choose a block." });
            }

            var held = (await db.SlotRequests.AsNoTracking()
                .Where(r => r.StudentRegistrationId == registration!.Id && r.Section!.SemesterId == semester!.Id
                    && (r.Status == SlotRequestStatus.Requested || r.Status == SlotRequestStatus.Approved))
                .Select(r => r.Section!.SubjectId)
                .ToListAsync(cancellationToken)).ToHashSet();

            var results = new List<BlockSubjectOutcomeDto>();
            var approved = new List<SlotRequest>();
            var waiting = new List<SlotRequest>();
            foreach (var subject in await EnlistmentBlocks.CoRequisitesFirstAsync(
                         db, plan.Subjects.Where(s => !held.Contains(s.SubjectId)).ToList(), cancellationToken))
            {
                var section = sections.Where(s => s.SubjectId == subject.SubjectId)
                    .OrderByDescending(s => s.EnrolledCount < s.Capacity).ThenBy(s => s.SectionCode).FirstOrDefault();
                if (section is null)
                {
                    results.Add(new(subject.Code, null, "NotRequested", $"Block {block} has no published class for it. If another section is listed below, request it there."));
                    continue;
                }

                var outcome = await SeatRequests.RequestAsync(
                    registration!, semester!, plan, section.Id, acceptOjtOverlap: false, db, audit, notifier, cancellationToken);
                if (outcome.Request is { } made) (outcome.Approved ? approved : waiting).Add(made);
                results.Add(new(subject.Code, section.SectionCode,
                    outcome.Request is null ? "NotRequested" : outcome.Approved ? "Approved" : "Requested",
                    outcome.RequiresConfirmation ? outcome.Message + " Request it below if your agency releases you for it." : outcome.Message));
            }

            await SeatRequests.AnnounceAsync(db, registration!, waiting, approved, notifier, outbox, audit, broadcaster, cancellationToken);

            var notRequested = results.Count - approved.Count - waiting.Count;
            var parts = new List<string>();
            if (approved.Count > 0) parts.Add($"{approved.Count} approved");
            if (waiting.Count > 0) parts.Add($"{waiting.Count} waiting for the Registrar");
            if (notRequested > 0) parts.Add($"{notRequested} not requested");
            return Results.Ok(new
            {
                approved = approved.Count,
                requested = waiting.Count,
                notRequested,
                message = results.Count == 0 ? "You have already requested every subject you need this term." : $"Block {block}: {string.Join(", ", parts)}.",
                subjects = results.OrderBy(r => r.SubjectCode)
            });
        }

        /// <summary>Who is asking and whether they may enlist now; a refusal otherwise.</summary>
        private static async Task<(StudentRegistration? Registration, Semester? Semester, EnlistmentPlan? Plan, IResult? Refusal)> OpenAsync(
            ClaimsPrincipal principal, AppDbContext db, CancellationToken cancellationToken)
        {
            var eligibility = await EnlistmentEligibility.ResolveAsync(principal, db, cancellationToken);
            if (!eligibility.IsEligible)
            {
                return (null, null, null, Results.Json(new
                {
                    message = "You are not yet cleared to enlist.",
                    reasons = eligibility.Blockers
                }, statusCode: StatusCodes.Status403Forbidden));
            }

            // Institution-wide gate (FR-CYC-01, FR-ENL-08): the term must actually be in the
            // enlistment stage, and the Registrar's pause switch must be off. Previously only the
            // switch was checked, so a term sitting in "Enrollment closed" still accepted seat
            // requests — the ticker said one thing and the API did another.
            var window = await EnrollmentCyclePolicy.CheckEnlistmentAsync(db, cancellationToken);
            if (!window.Open)
            {
                return (null, null, null, Results.Json(new { message = window.Reason },
                    statusCode: StatusCodes.Status403Forbidden));
            }

            var semester = await db.Semesters.AsNoTracking()
                .FirstOrDefaultAsync(s => s.IsActive, cancellationToken);
            if (semester is null)
            {
                return (null, null, null, Results.BadRequest(new { message = "No active semester has been set up yet." }));
            }

            return (eligibility.Registration, semester,
                await EnlistmentPlanner.ResolveAsync(db, eligibility.Registration, semester, cancellationToken), null);
        }
    }
}
