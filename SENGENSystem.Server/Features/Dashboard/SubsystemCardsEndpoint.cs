using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Clearance;
using SENGENSystem.Server.Features.Ojt;

namespace SENGENSystem.Server.Features.Dashboard
{
    /// <summary>One card of the dashboard's "OJT and clearance" row. <c>NeedsYou</c> marks work waiting for the reader.</summary>
    public record SubsystemCardDto(string Title, string Value, string Detail, string To, bool NeedsYou, double? Percent = null);

    /// <summary>
    /// Vertical slice: what OJT Monitoring and Student Clearance have for the person signed in, as a
    /// few cards. Each role gets only its own; someone with nothing there gets an empty list.
    /// <c>?subsystem=ojt</c> or <c>?subsystem=clearance</c> keeps one subsystem's cards: the two are
    /// separate subsystems, each with its own overview page (the user's decision, Dec 23 2026).
    /// </summary>
    public static class SubsystemCardsEndpoint
    {
        public static IEndpointRouteBuilder MapSubsystemCards(this IEndpointRouteBuilder app)
        {
            app.MapGet("/api/dashboard/subsystems", HandleAsync).RequireAuthorization();
            return app;
        }

        private static async Task<IResult> HandleAsync(string? subsystem, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            if (OjtCommon.UserId(principal) is not { } userId) return Results.Unauthorized();
            var cards = await CardsAsync(principal, userId, db, ct);
            if (subsystem is "ojt" or "clearance") cards = cards.Where(c => SubsystemOf(c) == subsystem).ToList();
            return Results.Ok(new { cards });
        }

        /// <summary>Clearance cards lead to a /clearance page; the rest (OJT, File backups) are OJT Monitoring's.</summary>
        private static string SubsystemOf(SubsystemCardDto card) => card.To.StartsWith("/clearance", StringComparison.Ordinal) ? "clearance" : "ojt";

        private static async Task<List<SubsystemCardDto>> CardsAsync(ClaimsPrincipal principal, Guid userId, AppDbContext db, CancellationToken ct)
        {
            // Asked of the account, not the token: a School Admin's token carries every role.
            var role = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => (UserRole?)u.Role).FirstOrDefaultAsync(ct);
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            var cards = new List<SubsystemCardDto>();
            if (role is null || semester is null) return cards;

            if (role == UserRole.Student)
            {
                await AddStudentAsync(cards, principal, userId, semester, db, ct);
                return cards;
            }

            var isAdmin = role is UserRole.SchoolAdmin or UserRole.SuperAdmin;
            // OJT is the Academic Head's, the Super Admin's and the coordinators'; never the School Admin's.
            if (role is UserRole.AcademicHead or UserRole.SuperAdmin) await AddOjtAsync(cards, role == UserRole.AcademicHead, db, ct);
            if (role == UserRole.FacultyMember && await OjtCoordinators.ProgramsAsync(db, userId, ct) is { Count: > 0 } programs)
            {
                var days = await db.DutyDays.AsNoTracking().CountAsync(d => d.Status == DutyDayStatus.Submitted && programs.Contains(d.Placement!.StudentOjt!.StudentRegistration!.Program), ct);
                var agencies = await db.OjtPlacements.AsNoTracking().CountAsync(p => (p.Status == PlacementStatus.Preparing || p.Status == PlacementStatus.Ready)
                    && p.EstablishmentStatus == EstablishmentReview.Submitted && programs.Contains(p.StudentOjt!.StudentRegistration!.Program), ct);
                cards.Add(new("OJT monitoring", $"{days + agencies} to review",
                    $"{List((days, "day", null), (agencies, "agency", "agencies")) ?? "Nothing is waiting"}. You coordinate {string.Join(", ", programs.Order())}.", OjtCoordinators.Page, days + agencies > 0));
            }
            if (role == UserRole.AcademicHead) await AddRequestsAsync(cards, semester, db, ct);
            await AddQueueAsync(cards, userId, db, ct);
            if (isAdmin) await AddProgressAsync(cards, semester, db, ct);
            return cards;
        }

        private static string Count(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";

        /// <summary>"2 days, 1 agency MOA", leaving out what is zero; null when all are.</summary>
        private static string? List(params (int N, string One, string? Many)[] parts) =>
            string.Join(", ", parts.Where(p => p.N > 0).Select(p => Count(p.N, p.One, p.Many))) is { Length: > 0 } text ? text : null;

        private static async Task AddOjtAsync(List<SubsystemCardDto> cards, bool reviews, AppDbContext db, CancellationToken ct)
        {
            var live = db.OjtPlacements.AsNoTracking().Where(p => p.Status == PlacementStatus.Preparing || p.Status == PlacementStatus.Ready);
            var onDuty = await live.CountAsync(p => p.Status == PlacementStatus.Ready && p.StudentOjt!.Status != OjtStatus.Completed, ct);
            var days = await db.DutyDays.AsNoTracking().CountAsync(d => d.Status == DutyDayStatus.Submitted, ct);
            var agencies = await live.CountAsync(p => p.EstablishmentStatus == EstablishmentReview.Submitted, ct);
            var moas = await live.CountAsync(p => p.MoaStatus == MoaStatus.AgencySubmitted || p.MoaStatus == MoaStatus.AgencyTermsSubmitted, ct);
            var ends = await live.CountAsync(p => p.TerminationRequestedAtUtc != null && p.TerminationRequestRemarks == null, ct);
            var total = days + agencies + moas + ends;
            if (total == 0 && onDuty == 0) return;
            var waiting = List((days, "day", null), (agencies, "agency", "agencies"), (moas, "agency MOA", null), (ends, "termination request", null));
            cards.Add(new("OJT monitoring", reviews ? $"{total} to review" : Count(onDuty, "student") + " on OJT",
                reviews ? (waiting ?? "Nothing is waiting") + $". {Count(onDuty, "student")} on OJT."
                    : waiting is null ? "Nothing is waiting for the Academic Head." : $"Waiting for the Academic Head: {waiting}.",
                "/ojt/monitoring", reviews && total > 0));
        }

        private static async Task AddRequestsAsync(List<SubsystemCardDto> cards, Semester semester, AppDbContext db, CancellationToken ct)
        {
            var requests = await db.Clearances.AsNoTracking().CountAsync(c => c.Status == ClearanceStatus.Requested, ct);
            if (requests > 0) cards.Add(new("Clearance requests", $"{requests} to decide", "A student can ask for signatures only after you approve the request.", "/clearance/requests", true));

            var unfinished = (await ClearanceHolds.FindAsync(db, semester, null, ct)).Select(u => u.RegistrationId).ToHashSet();
            if (unfinished.Count > 0)
            {
                unfinished.ExceptWith(await db.ClearanceOverrides.AsNoTracking().Where(o => o.SemesterId == semester.Id).Select(o => o.StudentRegistrationId).ToListAsync(ct));
            }
            if (unfinished.Count > 0)
            {
                cards.Add(new("Cannot enroll yet", Count(unfinished.Count, "student"), $"An earlier clearance is not finished. You can allow a student for {semester.Name}.",
                    "/clearance/requests?tab=holds", false));
            }

            var backups = await db.FileBackups.AsNoTracking().Where(b => b.Status == FileBackupStatus.Ready).Select(b => b.FileCount).ToListAsync(ct);
            if (backups.Count > 0)
            {
                cards.Add(new("File backups", Count(backups.Count, "ZIP") + " to download", $"{Count(backups.Sum(), "file")} to keep outside the system. They are removed only after you download them.",
                    "/file-backups", true));
            }
        }

        private static async Task AddQueueAsync(List<SubsystemCardDto> cards, Guid userId, AppDbContext db, CancellationToken ct)
        {
            var offices = await ClearanceCommon.OfficesForAsync(db, userId, ct);
            if (offices.Count == 0) return;
            var ids = offices.Select(o => o.Id).ToList();
            var waiting = await db.SigningRequests.AsNoTracking().CountAsync(r => ids.Contains(r.OfficeId) && r.Status == SigningRequestStatus.Waiting, ct);
            var proofs = await db.Deficiencies.AsNoTracking().CountAsync(d => ids.Contains(d.OfficeId) && d.Status == DeficiencyStatus.ProofSubmitted, ct);
            cards.Add(new("Signing queue", $"{waiting} waiting",
                $"You sign for: {string.Join(", ", offices.Select(o => o.Name))}.{(proofs > 0 ? $" {Count(proofs, "proof")} to check." : string.Empty)}",
                "/clearance/queue", waiting + proofs > 0));
        }

        private static async Task AddProgressAsync(List<SubsystemCardDto> cards, Semester semester, AppDbContext db, CancellationToken ct)
        {
            var byStatus = await db.Clearances.AsNoTracking().Where(c => c.Period!.SemesterId == semester.Id)
                .GroupBy(c => c.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
            var total = byStatus.Sum(x => x.N);
            var cleared = byStatus.Where(x => x.Key == ClearanceStatus.FullyCleared).Sum(x => x.N);
            var unstaffed = await ClearanceCommon.OfficesWithoutSignatoryAsync(db, ct);
            if (unstaffed.Count > 0)
            {
                cards.Add(new("Clearance setup", $"{Count(unstaffed.Count, "office")} with no signatory",
                    $"{string.Join(", ", unstaffed)}. Students cannot get past an office nobody signs for.", "/clearance/setup", true));
            }
            if (total > 0)
            {
                cards.Add(new("Student clearance", $"{cleared} of {total} cleared", $"Clearances of {semester.Name}.", "/clearance/overview", false,
                    Math.Round(100.0 * cleared / total, 1)));
            }
        }

        private static async Task AddStudentAsync(List<SubsystemCardDto> cards, ClaimsPrincipal principal, Guid userId, Semester semester, AppDbContext db, CancellationToken ct)
        {
            var (mine, _) = await OjtStudentEndpoints.ResolveAsync(principal, db, ct, requireEnrolled: false);
            if (mine is { NotEnrolled: false })
            {
                var hours = OjtCommon.Hours(mine.Ojt, mine.Cap);
                var (next, needsYou) = NextOjtStep(mine.Ojt);
                cards.Add(new("My OJT", $"{hours.ApprovedHours:0.##} of {hours.RequiredHours} hours", next, "/ojt", needsYou, hours.ProgressPercent));
            }

            var registrationId = await db.StudentRegistrations.AsNoTracking().Where(r => r.UserId == userId)
                .OrderByDescending(r => r.CreatedAtUtc).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);
            if (registrationId is not { } id) return;
            var (periods, clearances) = await ClearanceStudentEndpoints.PeriodsForAsync(db, id, semester.Id, ct);
            if (ClearanceStudentEndpoints.Choose(periods, clearances, null) is not { } period) return;
            var clearance = clearances.FirstOrDefault(c => c.PeriodId == period.Id);
            var title = ClearanceCommon.TypeLabel(periods, period.Id) is { } label ? $"My clearance: {label}" : "My clearance";

            if (period.SemesterId != semester.Id && await ClearanceHolds.BlockerForStudentAsync(db, semester, id, ct) is not null)
            {
                title = $"Finish before you enroll: {ClearanceCommon.TypeLabel(periods, period.Id)}";
            }

            if (clearance is null || clearance.Status == ClearanceStatus.Declined)
            {
                if (period.SemesterId != semester.Id)
                {
                    cards.Add(new(title, period.Semester!.Name, "Request it late under My clearance, or see the Academic Head.", "/clearance", true));
                    return;
                }
                if (period.IsOpenOn(ClearanceCommon.Today) && period.SemesterId == semester.Id)
                {
                    cards.Add(new(title, clearance is null ? "Open" : "Declined",
                        $"Request it on or before {period.CloseDate:MMMM d, yyyy}.", "/clearance", true));
                }
                return;
            }
            var items = await db.ClearanceItems.AsNoTracking().Where(i => i.ClearanceId == clearance.Id)
                .OrderBy(i => i.SignOrder).Select(i => new { i.Status, i.Office!.Name }).ToListAsync(ct);
            var signed = items.Count(i => i.Status is ClearanceItemStatus.Signed or ClearanceItemStatus.Waived);
            var current = items.FirstOrDefault(i => i.Status is not (ClearanceItemStatus.Signed or ClearanceItemStatus.Waived));
            var (value, detail, act) = clearance.Status switch
            {
                ClearanceStatus.Requested => ("Requested", "The Academic Head has not decided yet.", false),
                ClearanceStatus.FullyCleared => ("Fully Cleared", "Your certificate is ready to download.", false),
                _ when current is null => ($"{signed} of {items.Count} signed", "Every office has signed.", false),
                _ when current.Status == ClearanceItemStatus.OnHold => ($"{signed} of {items.Count} signed", $"On hold at the {current.Name}. Open it to see what is needed.", true),
                _ when current.Status is ClearanceItemStatus.Waiting or ClearanceItemStatus.BeingChecked => ($"{signed} of {items.Count} signed", $"You are in the queue of the {current.Name}.", false),
                _ => ($"{signed} of {items.Count} signed", $"Next: request the signature of the {current.Name}.", true)
            };
            cards.Add(new(title, value, detail, "/clearance", act, items.Count == 0 ? null : Math.Round(100.0 * signed / items.Count, 1)));
        }

        /// <summary>What happens next on an OJT, and whether it is the student who must act.</summary>
        private static (string Text, bool NeedsYou) NextOjtStep(StudentOjt ojt)
        {
            if (ojt.Status == OjtStatus.Completed) return ("Completed.", false);
            var returned = ojt.Placements.SelectMany(p => p.DutyDays).Count(d => d.Status == DutyDayStatus.Returned);
            if (returned > 0) return ($"{Count(returned, "day")} returned for you to correct.", true);
            var p = OjtCommon.Live(ojt);
            if (p is null) return ("Enter the details of your agency.", true);
            return p switch
            {
                { EstablishmentStatus: EstablishmentReview.Draft } => ("Submit the details of your agency.", true),
                { EstablishmentStatus: EstablishmentReview.Returned } => ("Your agency's details were returned for you to correct.", true),
                { EstablishmentStatus: EstablishmentReview.Submitted } => ("The Academic Head is checking your agency's details.", false),
                { MoaStatus: MoaStatus.AgencyTermsSubmitted } => ("The school is reading your agency's terms.", false),
                { MoaStatus: MoaStatus.AgencyTermsAccepted, MoaRemarks: not null } => ("The signed MOA was returned for you to upload again.", true),
                { MoaStatus: MoaStatus.AgencyTermsAccepted } => ("The school accepted your agency's terms. Have the MOA signed by both sides, then upload it.", true),
                { MoaStatus: MoaStatus.AgencySubmitted } => ("The Academic Head is checking your agency's MOA.", false),
                { MoaRemarks: not null } => ("Your agency's terms were returned. See My OJT.", true),
                { MoaStatus: MoaStatus.ReleasedAtAdminOffice } => ("Pick up your MOA at the admin office and have it signed.", true),
                { MoaStatus: not MoaStatus.Signed } => ("Your MOA is being prepared.", false),
                { Status: PlacementStatus.Ready } => ("On OJT. Submit each day for review.", false),
                _ => ("Waiting for the Academic Head to mark you ready.", false)
            };
        }
    }
}
