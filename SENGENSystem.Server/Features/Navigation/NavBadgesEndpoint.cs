using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Navigation
{
    // Vertical slice: the numbered counts the sidebar renders next to a function, so a role sees
    // its outstanding work at a glance (unread notices, pending approvals, registrations awaiting
    // confirmation, term activations awaiting validation). Every count is role-scoped — a role only
    // gets a number for a function it can actually open — so the payload never leaks other queues.
    public record NavBadgesDto(
        int Notifications, int Approvals, int Registrations, int TermActivations, int Survey, int Evaluations,
        int Feedback, int Ojt, int OjtReview, int ClearanceRequests, int ClearanceQueue, int FileBackups, object RoleAccess,
        // Queues the sidebar shows no number for, listed only on the dashboard's "Your work today" (FR-DASH-04).
        int ReadyToAuthorize, int StudentNumbers);

    public static class NavBadgesEndpoint
    {
        public static IEndpointRouteBuilder MapNavBadges(this IEndpointRouteBuilder app)
        {
            app.MapGet("/api/nav/badges", HandleAsync).RequireAuthorization();
            return app;
        }

        private static async Task<IResult> HandleAsync(
            ClaimsPrincipal principal, AppDbContext db, Common.Auth.RoleAccess access, CancellationToken cancellationToken)
        {
            var notifications = 0;
            var survey = 0;
            if (Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            {
                notifications = await db.Notifications.AsNoTracking()
                    .CountAsync(n => n.UserId == userId && !n.IsRead, cancellationToken);

                // The evaluation survey is only worth pointing at while this user actually owes a
                // response and collection is still open — the sidebar hides the entry otherwise.
                var collectionOpen = await db.SurveyCampaigns.AsNoTracking()
                    .Where(c => c.Id == SurveyCampaign.SingletonId)
                    .Select(c => c.IsOpen)
                    .FirstOrDefaultAsync(cancellationToken);
                if (collectionOpen)
                {
                    survey = await db.SurveyInvitations.AsNoTracking()
                        .CountAsync(i => i.UserId == userId && i.CompletedAtUtc == null, cancellationToken);
                }
            }

            var isRegistrar = principal.IsInRole(nameof(UserRole.Registrar));
            var isAdmission = principal.IsInRole(nameof(UserRole.AdmissionOfficer));
            var isAcademicHead = principal.IsInRole(nameof(UserRole.AcademicHead));
            var isAdmin = principal.IsInRole(nameof(UserRole.SchoolAdmin));
            // OJT work is the Academic Head's and the Super Admin's (and a coordinator's, below). Asked of the
            // account's own role: an admin's token carries the Academic Head's role too.
            var seesOjt = Common.Auth.RoleAccess.RoleOf(principal) is UserRole.AcademicHead or UserRole.SuperAdmin;

            // Counts follow the active term so a badge matches its (semester-scoped) queue and
            // doesn't carry a past term's outstanding work into the new one.
            var activeSemesterId = await db.GetActiveSemesterIdAsync(cancellationToken);

            var approvals = isRegistrar || isAdmin
                ? await db.SlotRequests.AsNoTracking()
                    .CountAsync(r => r.Status == SlotRequestStatus.Requested
                        && (activeSemesterId == null || r.Section!.SemesterId == activeSemesterId), cancellationToken)
                : 0;

            var registrations = isRegistrar || isAdmin
                ? await db.StudentRegistrations.AsNoTracking()
                    .CountAsync(r => r.Status == RegistrationStatus.Submitted
                        && (activeSemesterId == null || r.SemesterId == activeSemesterId), cancellationToken)
                : 0;

            var termActivations = isAdmission || isAdmin
                ? await db.TermActivations.AsNoTracking()
                    .CountAsync(a => a.Status == TermActivationStatus.Pending
                        && (activeSemesterId == null || a.SemesterId == activeSemesterId), cancellationToken)
                : 0;

            var readyToAuthorize = isRegistrar || isAdmission || isAdmin
                ? await PreEnrollment.PreAuthorize.PreAuthorizeEndpoints.ReadyCountAsync(db, activeSemesterId, cancellationToken)
                : 0;

            // Every term, as the Assign student number page counts them: a number is owed until it is recorded.
            var studentNumbers = isAdmission || isAdmin
                ? await db.StudentRegistrations.AsNoTracking().CountAsync(r => r.OfficialStudentNumber == null, cancellationToken)
                : 0;

            // Transferees still waiting on a completed credit evaluation — they cannot enlist until
            // it is signed off, so this is the queue that holds their whole term up (FR-EVAL).
            var evaluations = isRegistrar || isAdmission || isAcademicHead || isAdmin
                ? await db.StudentRegistrations.AsNoTracking()
                    .CountAsync(r => (r.StudentType == StudentType.Transferee || r.ShiftedFromProgram != null)
                        && r.Status != RegistrationStatus.Rejected
                        && (activeSemesterId == null || r.SemesterId == activeSemesterId || r.ProgramEntrySemesterId == activeSemesterId)
                        && !db.TransfereeEvaluations.Any(e =>
                            e.StudentRegistrationId == r.Id
                            && e.Status == TransfereeEvaluationStatus.Completed), cancellationToken)
                : 0;

            // Bug reports and feedback nobody has opened yet — for the admins who triage them.
            var feedback = isAdmin || principal.IsInRole(nameof(UserRole.SuperAdmin))
                ? await db.FeedbackReports.AsNoTracking()
                    .CountAsync(r => r.Status == FeedbackStatus.New, cancellationToken)
                : 0;

            // Unlike the counts above, OJT and clearance work carries over: an OJT or clearance left
            // unfinished last term stays open until it is finished.
            //
            // OJT Monitoring (SH-03): a student sees the entry while enrolled in an OJT subject this
            // term, or once they have an OJT on record — `ojt` is that 0/1 gate, not a count. The Academic Head's number is the work
            // waiting on them: days to review, establishment details to confirm, termination requests.
            var ojt = 0;
            var ojtReview = 0;
            var clearanceRequests = 0;
            var clearanceQueue = 0;
            var fileBackups = seesOjt
                ? await db.FileBackups.AsNoTracking().CountAsync(b => b.Status == FileBackupStatus.Ready, cancellationToken) : 0;
            if (activeSemesterId is { } semesterId)
            {
                if (principal.IsInRole(nameof(UserRole.Student)) && userId != Guid.Empty)
                {
                    ojt = await db.SlotRequests.AsNoTracking().AnyAsync(r => r.Status == SlotRequestStatus.Approved
                        && r.Section!.SemesterId == semesterId && r.Section.Subject!.IsInternship
                        && r.StudentRegistration!.UserId == userId, cancellationToken)
                        || await db.OjtPlacements.AsNoTracking().AnyAsync(p => p.StudentOjt!.StudentRegistration!.UserId == userId, cancellationToken) ? 1 : 0;
                }

                // An OJT Coordinator counts their own programs' days and agencies, the part they decide.
                if (principal.IsInRole(nameof(UserRole.FacultyMember)) && !isAdmin && await Ojt.OjtCoordinators.ProgramsAsync(db, userId, cancellationToken) is { Count: > 0 } programs)
                {
                    ojtReview = await db.DutyDays.AsNoTracking().CountAsync(d => d.Status == DutyDayStatus.Submitted
                            && programs.Contains(d.Placement!.StudentOjt!.StudentRegistration!.Program), cancellationToken)
                        + await db.OjtPlacements.AsNoTracking().CountAsync(p => (p.Status == PlacementStatus.Preparing || p.Status == PlacementStatus.Ready)
                            && p.EstablishmentStatus == EstablishmentReview.Submitted && programs.Contains(p.StudentOjt!.StudentRegistration!.Program), cancellationToken);
                }

                if (seesOjt)
                {
                    ojtReview = await db.DutyDays.AsNoTracking().CountAsync(d => d.Status == DutyDayStatus.Submitted, cancellationToken)
                        + await db.OjtPlacements.AsNoTracking().CountAsync(p =>
                            (p.Status == PlacementStatus.Preparing || p.Status == PlacementStatus.Ready)
                            && (p.EstablishmentStatus == EstablishmentReview.Submitted || p.MoaStatus == MoaStatus.AgencySubmitted || p.MoaStatus == MoaStatus.AgencyTermsSubmitted
                                || (p.TerminationRequestedAtUtc != null && p.TerminationRequestRemarks == null)), cancellationToken);
                }

                if (isAcademicHead || isAdmin)
                {
                    clearanceRequests = await db.Clearances.AsNoTracking().CountAsync(c => c.Status == ClearanceStatus.Requested, cancellationToken);
                }

                if (userId != Guid.Empty && (isAdmin || !principal.IsInRole(nameof(UserRole.Student))))
                {
                    var today = Common.InstitutionClock.Today;
                    var offices = (await db.ClearanceSignatories.AsNoTracking()
                            .Where(s => s.UserId == userId && s.Office!.IsActive).ToListAsync(cancellationToken))
                        .Where(s => s.IsValidOn(today)).Select(s => s.OfficeId).Distinct().ToList();
                    if (offices.Count > 0)
                    {
                        clearanceQueue = await db.SigningRequests.AsNoTracking().CountAsync(r => offices.Contains(r.OfficeId)
                            && r.Status == SigningRequestStatus.Waiting, cancellationToken);
                    }
                }
            }

            return Results.Ok(new NavBadgesDto(
                notifications, approvals, registrations, termActivations, survey, evaluations, feedback,
                ojt, ojtReview, clearanceRequests, clearanceQueue, fileBackups,
                await access.ForUserAsync(principal, db, cancellationToken),
                readyToAuthorize, studentNumbers));
        }
    }
}
