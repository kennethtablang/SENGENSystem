using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Enlistment.Recommended;
using SENGENSystem.Server.Features.EnrollmentCycle;

namespace SENGENSystem.Server.Features.Enlistment.RequestSlot
{
    // Vertical slice: an eligible student requests a seat in a published section (FR-ENL-04
    // request leg), or every class recommended to them (FR-ENL-24). Gates: pre-authorized + confirmed
    // registration (FR-ENL-05), the enlistment window, and then SeatRequests for each seat: no
    // duplicate subject, seats still available (FR-ENL-03), and no time overlap (FR-ENL-07).
    public record RequestSlotRequest(Guid SectionId, bool AcceptOjtOverlap = false);

    public record RequestRecommendedRequest(IReadOnlyList<Guid>? SectionIds);

    /// <summary>One subject of a request for several: Approved, Requested (waiting for the Registrar), or NotRequested.</summary>
    public record SubjectOutcomeDto(string SubjectCode, string SectionCode, string Status, string Message);

    public static class RequestSlotEndpoint
    {
        /// <summary>More classes than any term has for one student.</summary>
        private const int MaxRecommended = 30;

        public static IEndpointRouteBuilder MapRequestSlot(this IEndpointRouteBuilder app)
        {
            app.MapPost("/api/enlistment/requests", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)));
            app.MapPost("/api/enlistment/requests/recommended", HandleRecommendedAsync)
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
        /// POST /api/enlistment/requests/recommended {sectionIds} — asks for the recommended classes the student was
        /// shown, all at once. The classes are sent back rather than worked out again, so a student never gets one
        /// they did not see. Each seat is asked for on its own with every check of a single request, so one full
        /// class does not cost the student the rest, and the answer says what happened to every subject.
        /// </summary>
        private static async Task<IResult> HandleRecommendedAsync(
            RequestRecommendedRequest request,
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

            var ids = (request.SectionIds ?? []).Distinct().ToList();
            var sections = ids.Count is 0 or > MaxRecommended
                ? []
                : await db.Sections.AsNoTracking()
                    .Where(s => ids.Contains(s.Id) && s.SemesterId == semester!.Id)
                    .Select(s => new { s.Id, s.SubjectId, s.SectionCode, s.Subject!.Code })
                    .ToListAsync(cancellationToken);
            if (sections.Count == 0 || sections.Count != ids.Count)
            {
                return Results.BadRequest(new { message = "Your recommended classes have changed. Reload the page and try again." });
            }

            var results = new List<SubjectOutcomeDto>();
            var approved = new List<SlotRequest>();
            var waiting = new List<SlotRequest>();
            var order = await SubjectRecommender.CoRequisitesFirstAsync(db, sections.Select(s => s.SubjectId).ToList(), cancellationToken);
            foreach (var section in sections.OrderBy(s => order.IndexOf(s.SubjectId)))
            {
                var outcome = await SeatRequests.RequestAsync(
                    registration!, semester!, plan!, section.Id, acceptOjtOverlap: false, db, audit, notifier, cancellationToken);
                if (outcome.Request is { } made) (outcome.Approved ? approved : waiting).Add(made);
                results.Add(new(section.Code, section.SectionCode,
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
                message = $"Your subjects: {string.Join(", ", parts)}.",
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
