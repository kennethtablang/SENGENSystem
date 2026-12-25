using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Ojt;
using ClearanceEntity = SENGENSystem.Server.Domain.Clearance;

namespace SENGENSystem.Server.Features.Clearance
{
    public record DecideClearanceRequest(List<Guid>? ClearanceIds, string? Action, string? Remark);

    public record HoldRequest(string? Message, string? DueDate);

    public record BulkSignRequest(List<Guid>? RequestIds);

    public record FullyClearedRequest(bool Confirm);

    public record PostDeficiencyRequest(Guid OfficeId, Guid StudentRegistrationId, string? Category, string? Details,
        decimal? Amount, string? DueDate, string? HowToSettle);

    public record RemarksRequest(string? Remarks);

    public record PromissoryNoteRequest(decimal Amount, string? DueDate);

    public record NoteTemplateRequest(Guid OfficeId, string? Title, string? Message, string? Use = null);

    public record ReasonRequest(string? Reason);

    /// <summary>
    /// Vertical slice: the offices' side of the clearance — the Academic Head's request approvals
    /// (CLR-18/19), each signatory's digital queue (CLR-22/24/25), sign or hold with a note
    /// (CLR-07/08/26/27/28), deficiencies and promissory notes (CLR-04/05/16/23), saved notes
    /// (CLR-30), the School Admin's Fully Cleared approval (CLR-12/31/32), waivers, reversals and
    /// revocations (BR-C5/C6, CLR-15), and the status overview for enrollment staff (INT-06).
    /// </summary>
    public static class ClearanceStaffEndpoints
    {
        public static IEndpointRouteBuilder MapClearanceStaff(this IEndpointRouteBuilder app)
        {
            var requests = app.MapGroup("/api/clearance/requests")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.AcademicHead)));
            requests.MapGet("", ListRequestsAsync);
            requests.MapPost("decide", DecideAsync);

            var staff = app.MapGroup("/api/clearance/staff")
                .RequireAuthorization(policy => policy.RequireRole(ClearanceCommon.StaffRoles));
            staff.AddEndpointFilter(RefuseTakenAsync);
            staff.MapGet("offices", MyOfficesAsync);
            staff.MapGet("queue", QueueAsync);
            staff.MapPost("queue/{officeId:guid}/open-next", OpenNextAsync);
            staff.MapGet("signing/{requestId:guid}", GetSigningAsync);
            staff.MapPost("signing/{requestId:guid}/open", OpenAsync);
            staff.MapPost("signing/{requestId:guid}/release", ReleaseAsync);
            staff.MapPost("signing/{requestId:guid}/sign", SignAsync);
            staff.MapPost("signing/{requestId:guid}/hold", HoldAsync);
            staff.MapPost("signing/bulk-sign", BulkSignAsync);
            staff.MapPost("signing/{requestId:guid}/fully-cleared", FullyClearedAsync);
            staff.MapGet("students", SearchStudentsAsync);
            staff.MapGet("deficiencies", ListDeficienciesAsync);
            staff.MapPost("deficiencies", PostDeficiencyAsync);
            staff.MapPost("deficiencies/{id:guid}/accept", AcceptProofAsync);
            staff.MapPost("deficiencies/{id:guid}/return", ReturnProofAsync);
            staff.MapPost("deficiencies/{id:guid}/settle", SettleAsync);
            staff.MapPost("deficiencies/{id:guid}/promissory-note", PromissoryNoteAsync);
            staff.MapGet("templates", ListTemplatesAsync);
            staff.MapPost("templates", SaveTemplateAsync);
            staff.MapDelete("templates/{id:guid}", DeleteTemplateAsync);
            staff.MapGet("files/{fileId:guid}", FileAsync);

            var admin = app.MapGroup("/api/clearance/admin")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.SchoolAdmin)));
            admin.AddEndpointFilter(RefuseTakenAsync);
            admin.MapPost("items/{itemId:guid}/waive", WaiveAsync);
            admin.MapPost("items/{itemId:guid}/reverse", ReverseAsync);
            admin.MapPost("certificates/{id:guid}/revoke", RevokeAsync);
            return app;
        }

        /// <summary>Someone else changed the signing request between reading and saving it: nothing is saved.</summary>
        private static async ValueTask<object?> RefuseTakenAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
        {
            try
            {
                return await next(context);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Conflict("Someone else just worked on this student. Refresh the queue to see the latest.");
            }
        }

        private const string OwnClearance = "You cannot act on your own clearance.";

        private static IResult Bad(string message) => Results.BadRequest(new { message });

        private static IResult Conflict(string message) => Results.Conflict(new { message });

        private static Task<Semester?> ActiveSemesterAsync(AppDbContext db, CancellationToken ct) =>
            db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);

        private static string Link(IOptions<EmailOptions> options) => $"{options.Value.ClientBaseUrl.TrimEnd('/')}/clearance";

        private static async Task<string> ActorNameAsync(AppDbContext db, Guid userId, CancellationToken ct) =>
            await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync(ct) ?? "Unknown";

        // ================================================================== requests (Academic Head)

        // GET /api/clearance/requests?status=Requested
        private static async Task<IResult> ListRequestsAsync(string? status, AppDbContext db, CancellationToken ct)
        {
            var semester = await ActiveSemesterAsync(db, ct);
            if (semester is null) return Results.Ok(new { requests = Array.Empty<object>() });
            var periods = await ClearanceCommon.WorkingPeriodsAsync(db, semester.Id, ct);
            var periodIds = periods.Select(p => p.Id).ToList();
            var termOf = periods.ToDictionary(p => p.Id, p => p.SemesterId);
            if (periods.Count == 0) return Results.Ok(new { semester = semester.Name, periodSet = false, requests = Array.Empty<object>() });

            var wanted = Enum.TryParse<ClearanceStatus>(status, true, out var s) ? s : ClearanceStatus.Requested;
            var ojtIds = await OjtCommon.EnrolledRegistrationIds(db, semester.Id).ToListAsync(ct);
            var rows = await db.Clearances.AsNoTracking().Include(c => c.StudentRegistration)
                .Where(c => periodIds.Contains(c.PeriodId) && c.Status == wanted)
                .OrderBy(c => c.RequestedAtUtc)
                .ToListAsync(ct);
            var openDeficiencies = await db.Deficiencies.AsNoTracking()
                .Where(d => d.Status == DeficiencyStatus.Open || d.Status == DeficiencyStatus.ProofSubmitted)
                .GroupBy(d => new { d.StudentRegistrationId, d.SemesterId }).Select(g => new { g.Key.StudentRegistrationId, g.Key.SemesterId, Count = g.Count() })
                .ToDictionaryAsync(x => (x.StudentRegistrationId, x.SemesterId), x => x.Count, ct);

            return Results.Ok(new
            {
                semester = semester.Name,
                periodSet = periods.Any(p => p.SemesterId == semester.Id),
                unstaffedOffices = await ClearanceCommon.OfficesWithoutSignatoryAsync(db, ct),
                requests = rows.Select(c => new
                {
                    id = c.Id,
                    type = ClearanceCommon.TypeLabel(periods, c.PeriodId),
                    studentNumber = c.StudentRegistration!.OfficialStudentNumber ?? c.StudentRegistration.StudentNumber,
                    name = $"{c.StudentRegistration.LastName}, {c.StudentRegistration.FirstName}",
                    program = c.StudentRegistration.Program.ToString(),
                    yearLevel = c.StudentRegistration.YearLevel,
                    status = c.Status.ToString(),
                    requestedAtUtc = ClearanceCommon.Utc(c.RequestedAtUtc),
                    decidedAtUtc = ClearanceCommon.Utc(c.DecidedAtUtc),
                    declineReason = c.DeclineReason,
                    hasOjt = termOf[c.PeriodId] == semester.Id && ojtIds.Contains(c.StudentRegistrationId),
                    openDeficiencies = openDeficiencies.TryGetValue((c.StudentRegistrationId, termOf[c.PeriodId]), out var n) ? n : 0
                }).ToList()
            });
        }

        // POST /api/clearance/requests/decide — approve or decline, one or several (CLR-18/19).
        private static async Task<IResult> DecideAsync(
            DecideClearanceRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier,
            EmailOutbox outbox, IOptions<EmailOptions> emailOptions, CancellationToken ct)
        {
            var ids = request.ClearanceIds?.Distinct().ToList() ?? [];
            if (ids.Count == 0) return Bad("Choose at least one request.");
            var approve = string.Equals(request.Action, "approve", StringComparison.OrdinalIgnoreCase);
            var decline = string.Equals(request.Action, "decline", StringComparison.OrdinalIgnoreCase);
            if (!approve && !decline) return Bad("Choose approve or decline.");
            var remark = (request.Remark ?? string.Empty).Trim();
            if (decline && remark.Length < 3) return Bad("Give the student a reason for declining.");

            var semester = await ActiveSemesterAsync(db, ct);
            if (semester is null) return Conflict("There is no active term.");
            var actor = ClearanceCommon.UserId(principal)!.Value;
            var clearances = await db.Clearances.Include(c => c.Items).Include(c => c.Period)
                .Include(c => c.StudentRegistration).ThenInclude(r => r!.User)
                .Where(c => ids.Contains(c.Id) && c.Status == ClearanceStatus.Requested)
                .ToListAsync(ct);
            var own = clearances.RemoveAll(c => c.StudentRegistration!.UserId == actor); // BR-C4: never your own
            if (own > 0 && clearances.Count == 0) return Conflict(OwnClearance);

            if (approve)
            {
                foreach (var term in clearances.GroupBy(c => c.Period!.SemesterId))
                {
                    await ClearanceCommon.OpenAsync(db, term.ToList(), ct);
                }
            }
            foreach (var c in clearances)
            {
                c.DecidedByUserId = actor;
                c.DecidedAtUtc = DateTime.UtcNow;
                if (decline)
                {
                    c.Status = ClearanceStatus.Declined;
                    c.DeclineReason = remark.Length > 1000 ? remark[..1000] : remark;
                }
                var reg = c.StudentRegistration!;
                audit.Record(AuditAction.ClearanceRequestDecided,
                    $"{(approve ? "Approved" : "Declined")} {reg.FullName}'s clearance request: Requested → {c.Status}{(decline ? $" ({remark})" : string.Empty)}.",
                    nameof(ClearanceEntity), c.Id.ToString());
                if (reg.UserId is { } u)
                {
                    notifier.Notify(u, NotificationKind.Clearance, approve ? "Clearance request approved" : "Clearance request declined",
                        approve ? "Your clearance is open. Request your first signature from the Cashier." : $"Reason: {remark}", "/clearance");
                }
                var (subject, body) = ClearanceEmails.Decided(reg.FirstName, approve, remark, Link(emailOptions));
                outbox.Queue(ClearanceCommon.StudentEmail(reg), reg.FullName, subject, body, "ClearanceDecision");
            }

            await db.SaveChangesAsync(ct);
            var skipped = ids.Count - clearances.Count;
            return Results.Ok(new
            {
                message = $"{(approve ? "Approved" : "Declined")} {clearances.Count} request{(clearances.Count == 1 ? string.Empty : "s")}."
                    + (skipped > 0 ? $" {skipped} were no longer waiting." : string.Empty)
            });
        }

        // ================================================================== queue

        // GET /api/clearance/staff/offices — the offices the caller acts for today, with queue sizes.
        private static async Task<IResult> MyOfficesAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var offices = await ClearanceCommon.OfficesForAsync(db, userId, ct);
            var semester = await ActiveSemesterAsync(db, ct);
            var periods = semester is null ? [] : await ClearanceCommon.PeriodsAsync(db, semester.Id, ct);
            var period = periods.Count == 0 ? null : new ClearancePeriod { OpenDate = periods.Min(p => p.OpenDate), CloseDate = periods.Max(p => p.CloseDate) };
            var officeIds = offices.Select(o => o.Id).ToList();
            // Every term's: a clearance left unfinished last term is still work for the office.
            var counts = await db.SigningRequests.AsNoTracking()
                .Where(r => officeIds.Contains(r.OfficeId)
                    && (r.Status == SigningRequestStatus.Waiting || r.Status == SigningRequestStatus.BeingChecked))
                .GroupBy(r => r.OfficeId).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
            var proofs = await db.Deficiencies.AsNoTracking()
                .Where(d => officeIds.Contains(d.OfficeId) && d.Status == DeficiencyStatus.ProofSubmitted)
                .GroupBy(d => d.OfficeId).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

            return Results.Ok(new
            {
                semester = semester?.Name,
                period = period is null ? null : new
                {
                    openDate = period.OpenDate.ToString("yyyy-MM-dd"),
                    closeDate = period.CloseDate.ToString("yyyy-MM-dd"),
                    isOpen = period.IsOpenOn(ClearanceCommon.Today)
                },
                offices = offices.Select(o => new
                {
                    id = o.Id,
                    name = o.Name,
                    kind = o.Kind.ToString(),
                    signOrder = o.SignOrder,
                    waiting = counts.TryGetValue(o.Id, out var n) ? n : 0,
                    proofsToCheck = proofs.TryGetValue(o.Id, out var p) ? p : 0
                }).ToList()
            });
        }

        // GET /api/clearance/staff/queue?officeId= — the office's queue in order received (CLR-22/24).
        private static async Task<IResult> QueueAsync(Guid officeId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            if (!await ClearanceCommon.ActsForAsync(db, userId, officeId, ct)) return Results.Forbid();
            var semester = await ActiveSemesterAsync(db, ct);
            var periods = semester is null ? [] : await ClearanceCommon.WorkingPeriodsAsync(db, semester.Id, ct);
            var periodIds = periods.Select(p => p.Id).ToList();
            var current = periods.Where(p => p.SemesterId == semester!.Id).Select(p => p.Id).ToList();
            var termOf = periods.ToDictionary(p => p.Id, p => p.SemesterId);
            if (periods.Count == 0) return Results.Ok(new { waiting = Array.Empty<object>(), recent = Array.Empty<object>() });

            var rows = await db.SigningRequests.AsNoTracking()
                .Include(r => r.Item).ThenInclude(i => i!.Clearance).ThenInclude(c => c!.StudentRegistration)
                .Where(r => r.OfficeId == officeId && periodIds.Contains(r.PeriodId) && (current.Contains(r.PeriodId)
                    || r.Status == SigningRequestStatus.Waiting || r.Status == SigningRequestStatus.BeingChecked))
                // By arrival: each term numbers its own queue, so numbers alone cannot order two terms.
                .OrderBy(r => r.RequestedAtUtc).ThenBy(r => r.QueueNo)
                .ToListAsync(ct);
            var regIds = rows.Select(r => r.Item!.Clearance!.StudentRegistrationId).Distinct().ToList();
            var open = await db.Deficiencies.AsNoTracking()
                .Where(d => regIds.Contains(d.StudentRegistrationId)
                    && (d.Status == DeficiencyStatus.Open || d.Status == DeficiencyStatus.ProofSubmitted))
                .Select(d => new { d.StudentRegistrationId, d.SemesterId, d.OfficeId })
                .ToListAsync(ct);
            var emailIds = rows.Where(r => r.HoldEmailId is not null).Select(r => r.HoldEmailId!.Value).ToList();
            var emails = await db.OutboxEmails.AsNoTracking().Where(e => emailIds.Contains(e.Id))
                .ToDictionaryAsync(e => e.Id, e => new { e.Status, e.LastError }, ct);

            object Row(SigningRequest r)
            {
                var reg = r.Item!.Clearance!.StudentRegistration!;
                var email = r.HoldEmailId is { } eid && emails.TryGetValue(eid, out var e) ? e : null;
                return new
                {
                    id = r.Id,
                    type = ClearanceCommon.TypeLabel(periods, r.PeriodId),
                    queueNo = r.QueueNo,
                    status = r.Status.ToString(),
                    studentNumber = reg.OfficialStudentNumber ?? reg.StudentNumber,
                    name = $"{reg.LastName}, {reg.FirstName}",
                    program = reg.Program.ToString(),
                    requestedAtUtc = ClearanceCommon.Utc(r.RequestedAtUtc),
                    openedBy = r.OpenedByName,
                    openedByMe = r.OpenedByUserId == userId,
                    openedAtUtc = ClearanceCommon.Utc(r.OpenedAtUtc),
                    closedAtUtc = ClearanceCommon.Utc(r.ClosedAtUtc),
                    officeDeficiencies = open.Count(d => d.StudentRegistrationId == reg.Id && d.SemesterId == termOf[r.PeriodId] && d.OfficeId == officeId),
                    allDeficiencies = open.Count(d => d.StudentRegistrationId == reg.Id && d.SemesterId == termOf[r.PeriodId]),
                    holdMessage = r.HoldMessage,
                    holdEmailStatus = email?.Status.ToString(),
                    holdEmailError = email?.LastError
                };
            }

            return Results.Ok(new
            {
                waiting = rows.Where(r => r.Status is SigningRequestStatus.Waiting or SigningRequestStatus.BeingChecked).Select(Row).ToList(),
                recent = rows.Where(r => r.Status is SigningRequestStatus.Signed or SigningRequestStatus.OnHold)
                    .OrderByDescending(r => r.ClosedAtUtc).Take(50).Select(Row).ToList()
            });
        }

        private static async Task<SigningRequest?> LoadRequestAsync(AppDbContext db, Guid requestId, CancellationToken ct) =>
            await db.SigningRequests
                .Include(r => r.Item).ThenInclude(i => i!.Office)
                .Include(r => r.Item).ThenInclude(i => i!.Clearance).ThenInclude(c => c!.Items).ThenInclude(i => i.Office)
                .Include(r => r.Item).ThenInclude(i => i!.Clearance).ThenInclude(c => c!.Period)
                .Include(r => r.Item).ThenInclude(i => i!.Clearance).ThenInclude(c => c!.StudentRegistration).ThenInclude(s => s!.User)
                .AsSplitQuery()
                .FirstOrDefaultAsync(r => r.Id == requestId, ct);

        /// <summary>The checks before a signatory may act on a request (BR-C4, CLR-25).</summary>
        private static async Task<IResult?> GuardAsync(AppDbContext db, SigningRequest? r, Guid userId, bool mustHoldLock, CancellationToken ct)
        {
            if (r is null) return Results.NotFound(new { message = "Request not found." });
            if (!await ClearanceCommon.ActsForAsync(db, userId, r.OfficeId, ct)) return Results.Forbid();
            if (r.Item!.Clearance!.StudentRegistration!.UserId == userId) return Conflict(OwnClearance);
            if (r.Item.Clearance.Status != ClearanceStatus.Open) return Conflict("This clearance is not open.");
            if (r.Status is not (SigningRequestStatus.Waiting or SigningRequestStatus.BeingChecked)) return Conflict("This request is already closed.");
            if (r.Status == SigningRequestStatus.BeingChecked && r.OpenedByUserId != userId)
            {
                return Conflict($"{r.OpenedByName} is already checking this student.");
            }
            // BR-C9: the order holds even if an earlier signature was reversed while this one was waiting.
            if (mustHoldLock && r.Item.Clearance.Items.Any(i => i.SignOrder < r.Item.SignOrder && !i.IsDone))
            {
                return Conflict("An earlier office has not signed yet. Signing follows a fixed order.");
            }
            if (mustHoldLock && r.Status != SigningRequestStatus.BeingChecked)
            {
                // Signing a waiting request directly is allowed; it takes the lock in the same step.
                r.Status = SigningRequestStatus.BeingChecked;
                r.OpenedByUserId = userId;
                r.OpenedByName = await ActorNameAsync(db, userId, ct);
                r.OpenedAtUtc = DateTime.UtcNow;
            }
            return null;
        }

        // POST /api/clearance/staff/queue/{officeId}/open-next — CLR-25.
        private static async Task<IResult> OpenNextAsync(Guid officeId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            if (!await ClearanceCommon.ActsForAsync(db, userId, officeId, ct)) return Results.Forbid();
            var mine = await db.SigningRequests.AsNoTracking()
                .FirstOrDefaultAsync(r => r.OfficeId == officeId && r.Status == SigningRequestStatus.BeingChecked && r.OpenedByUserId == userId, ct);
            if (mine is not null) return Results.Ok(new { requestId = mine.Id, message = "You are still checking this student." });

            for (var attempt = 0; attempt < 3; attempt++)
            {
                var next = await db.SigningRequests
                    .Where(r => r.OfficeId == officeId && r.Status == SigningRequestStatus.Waiting
                        && r.Item!.Clearance!.StudentRegistration!.UserId != userId)
                    .OrderBy(r => r.RequestedAtUtc).ThenBy(r => r.QueueNo).FirstOrDefaultAsync(ct);
                if (next is null) return Results.Ok(new { requestId = (Guid?)null, message = "No one is waiting." });

                // Conditional update: only one signatory wins the lock even if two press at once.
                var name = await ActorNameAsync(db, userId, ct);
                var taken = await db.SigningRequests
                    .Where(r => r.Id == next.Id && r.Status == SigningRequestStatus.Waiting)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.Status, SigningRequestStatus.BeingChecked)
                        .SetProperty(r => r.OpenedByUserId, userId)
                        .SetProperty(r => r.OpenedByName, name)
                        .SetProperty(r => r.OpenedAtUtc, DateTime.UtcNow), ct);
                if (taken == 1)
                {
                    await db.ClearanceItems.Where(i => i.Id == next.ItemId)
                        .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, ClearanceItemStatus.BeingChecked), ct);
                    return Results.Ok(new { requestId = next.Id, message = $"Now checking no. {next.QueueNo}." });
                }
                db.ChangeTracker.Clear();
            }
            return Conflict("The queue is busy. Try again.");
        }

        // POST /api/clearance/staff/signing/{id}/open — check a specific waiting student (CLR-07).
        private static async Task<IResult> OpenAsync(Guid requestId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var r = await LoadRequestAsync(db, requestId, ct);
            if (await GuardAsync(db, r, userId, mustHoldLock: true, ct) is { } refusal) return refusal;
            r!.Item!.Status = ClearanceItemStatus.BeingChecked;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Opened." });
        }

        // POST /api/clearance/staff/signing/{id}/release — put the student back in line unchanged.
        private static async Task<IResult> ReleaseAsync(Guid requestId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var r = await LoadRequestAsync(db, requestId, ct);
            if (await GuardAsync(db, r, userId, mustHoldLock: false, ct) is { } refusal) return refusal;
            r!.Status = SigningRequestStatus.Waiting;
            r.OpenedByUserId = null;
            r.OpenedByName = null;
            r.OpenedAtUtc = null;
            r.Item!.Status = ClearanceItemStatus.Waiting;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Returned to the queue." });
        }

        // GET /api/clearance/staff/signing/{id} — the student's papers for this office, the whole
        // clearance's progress, and for the final office the summary beside the button (CLR-31).
        private static async Task<IResult> GetSigningAsync(Guid requestId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var r = await LoadRequestAsync(db, requestId, ct);
            if (r is null) return Results.NotFound(new { message = "Request not found." });
            if (!await ClearanceCommon.ActsForAsync(db, userId, r.OfficeId, ct)) return Results.Forbid();
            var c = r.Item!.Clearance!;
            var reg = c.StudentRegistration!;
            var semesterId = c.Period!.SemesterId;
            var deficiencies = await db.Deficiencies.AsNoTracking().Include(d => d.Office)
                .Where(d => d.StudentRegistrationId == reg.Id && d.SemesterId == semesterId)
                .OrderByDescending(d => d.CreatedAtUtc).ToListAsync(ct);
            var history = await db.SigningRequests.AsNoTracking()
                .Where(x => x.ItemId == r.ItemId).OrderByDescending(x => x.RequestedAtUtc).ToListAsync(ct);

            var isFinal = r.Item.Office!.Kind == ClearanceOfficeKind.SchoolAdmin;
            var others = c.Items.Where(i => i.Id != r.ItemId).OrderBy(i => i.SignOrder).ToList();
            var openAnywhere = deficiencies.Count(d => d.IsOpen);
            var openHere = deficiencies.Count(d => d.IsOpen && d.OfficeId == r.OfficeId);

            // Shown to the two offices that judge the whole student. It never holds the signature.
            var ojt = (isFinal || r.Item.Office.Kind == ClearanceOfficeKind.AcademicHead) && await ClearanceOjtNote.FindAsync(db, reg, semesterId, ct) is { } note
                ? new { status = note.Status, hours = note.Hours } : null;

            // The final office judges the whole student and sees every office's notes; any other office sees its
            // own in full and only that the others have an item (ClearanceCommon.NotesVisibleAsync).
            Func<Guid, bool> visible = isFinal ? _ => true : await ClearanceCommon.NotesVisibleAsync(db, principal, ct);
            var type = ClearanceCommon.TypeLabel(await ClearanceCommon.PeriodsAsync(db, semesterId, ct), c.PeriodId);
            return Results.Ok(new
            {
                id = r.Id,
                type,
                queueNo = r.QueueNo,
                status = r.Status.ToString(),
                openedByMe = r.OpenedByUserId == userId,
                openedBy = r.OpenedByName,
                office = new { id = r.OfficeId, name = r.Item.Office.Name, kind = r.Item.Office.Kind.ToString() },
                student = new
                {
                    id = reg.Id,
                    name = reg.FullName,
                    studentNumber = reg.OfficialStudentNumber ?? reg.StudentNumber,
                    program = reg.Program.ToString(),
                    yearLevel = reg.YearLevel,
                    email = ClearanceCommon.StudentEmail(reg)
                },
                ojt,
                isFinal,
                canSign = !isFinal && openHere == 0,
                canFullyClear = isFinal && others.All(i => i.IsDone) && openAnywhere == 0,
                fullyClearBlockers = isFinal
                    ? others.Where(i => !i.IsDone).Select(i => $"{i.Office!.Name} has not signed").Concat(
                        openAnywhere > 0 ? [$"{openAnywhere} deficiency(ies) still open"] : []).ToList()
                    : [],
                progress = c.Items.OrderBy(i => i.SignOrder).Select(i => new
                {
                    office = i.Office!.Name,
                    signOrder = i.SignOrder,
                    status = i.Status.ToString(),
                    signedBy = i.SignedByName,
                    signedAtUtc = ClearanceCommon.Utc(i.SignedAtUtc),
                    waiveReason = i.WaiveReason
                }).ToList(),
                deficiencies = deficiencies.Select(d => DeficiencyDto(d, full: visible(d.OfficeId))).ToList(),
                history = history.Select(h => new
                {
                    queueNo = h.QueueNo,
                    status = h.Status.ToString(),
                    requestedAtUtc = ClearanceCommon.Utc(h.RequestedAtUtc),
                    closedAtUtc = ClearanceCommon.Utc(h.ClosedAtUtc),
                    holdMessage = h.HoldMessage
                }).ToList()
            });
        }

        /// <summary>`full: false` keeps what the item is and where it stands, without its details, amount or proof.</summary>
        private static object DeficiencyDto(Deficiency d, StudentRegistration? reg = null, string? term = null, bool full = true) => new
        {
            id = d.Id,
            officeId = d.OfficeId,
            office = d.Office?.Name,
            officeKind = d.Office?.Kind.ToString(),
            term, // only when it is not the active one
            student = reg is null ? null : new { id = reg.Id, name = $"{reg.LastName}, {reg.FirstName}", studentNumber = reg.OfficialStudentNumber ?? reg.StudentNumber },
            category = d.Category,
            details = full ? d.Details : $"The details are with {d.Office?.Name}.",
            amount = full ? d.Amount : null,
            dueDate = d.DueDate?.ToString("yyyy-MM-dd"),
            howToSettle = full ? d.HowToSettle : null,
            status = d.Status.ToString(),
            source = d.Source.ToString(),
            proofFileId = full ? d.ProofFileId : null,
            proofNote = full ? d.ProofNote : null,
            proofSubmittedAtUtc = ClearanceCommon.Utc(d.ProofSubmittedAtUtc),
            reviewRemarks = full ? d.ReviewRemarks : null,
            createdAtUtc = ClearanceCommon.Utc(d.CreatedAtUtc),
            resolvedAtUtc = ClearanceCommon.Utc(d.ResolvedAtUtc)
        };

        // POST /api/clearance/staff/signing/{id}/sign — CLR-07, BR-C3.
        private static async Task<IResult> SignAsync(Guid requestId, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var r = await LoadRequestAsync(db, requestId, ct);
            if (await GuardAsync(db, r, userId, mustHoldLock: true, ct) is { } refusal) return refusal;
            if (r!.Item!.Office!.Kind == ClearanceOfficeKind.SchoolAdmin) return Conflict("The School Admin gives final approval with Fully Cleared.");
            var c = r.Item.Clearance!;
            var open = await ClearanceCommon.OpenDeficiencies(db, c.StudentRegistrationId, c.Period!.SemesterId)
                .CountAsync(d => d.OfficeId == r.OfficeId, ct);
            if (open > 0) return Conflict($"This student has {open} open deficiency(ies) with your office. Settle them or place a hold.");

            var name = await ActorNameAsync(db, userId, ct);
            Sign(r, userId, name);
            ClearanceCommon.Recompute(c);
            var reg = c.StudentRegistration!;
            audit.Record(AuditAction.ClearanceSigned, $"{r.Item.Office.Name} signed {reg.FullName}'s clearance: {ClearanceItemStatus.BeingChecked} → Signed.",
                nameof(ClearanceItem), r.ItemId.ToString());
            if (reg.UserId is { } u)
            {
                var next = c.Items.Where(i => !i.IsDone).OrderBy(i => i.SignOrder).FirstOrDefault();
                notifier.Notify(u, NotificationKind.Clearance, $"Signed by the {r.Item.Office.Name}",
                    next is null ? "All offices have signed." : $"Next: request signing from the {next.Office?.Name}.", "/clearance");
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Signed. The next signatory is now open to the student." });
        }

        private static void Sign(SigningRequest r, Guid userId, string name)
        {
            r.Status = SigningRequestStatus.Signed;
            r.ClosedAtUtc = DateTime.UtcNow;
            r.Item!.Status = ClearanceItemStatus.Signed;
            r.Item.SignedByUserId = userId;
            r.Item.SignedByName = name;
            r.Item.SignedAtUtc = DateTime.UtcNow;
        }

        // POST /api/clearance/staff/signing/bulk-sign — CLR-08: several waiting students with no
        // open deficiency in one action. Students with one are skipped and named.
        private static async Task<IResult> BulkSignAsync(BulkSignRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var ids = request.RequestIds?.Distinct().ToList() ?? [];
            if (ids.Count == 0) return Bad("Choose at least one student.");
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var name = await ActorNameAsync(db, userId, ct);
            var signed = 0;
            var skipped = new List<string>();
            foreach (var id in ids)
            {
                var r = await LoadRequestAsync(db, id, ct);
                if (r is null) continue;
                var label = r.Item?.Clearance?.StudentRegistration?.FullName ?? "a student";
                if (await GuardAsync(db, r, userId, mustHoldLock: true, ct) is not null || r.Item!.Office!.Kind == ClearanceOfficeKind.SchoolAdmin)
                {
                    skipped.Add($"{label} (not available)");
                    db.ChangeTracker.Clear();
                    continue;
                }
                var c = r.Item.Clearance!;
                var open = await ClearanceCommon.OpenDeficiencies(db, c.StudentRegistrationId, c.Period!.SemesterId).AnyAsync(d => d.OfficeId == r.OfficeId, ct);
                if (open)
                {
                    skipped.Add($"{label} (open deficiency)");
                    db.ChangeTracker.Clear();
                    continue;
                }
                Sign(r, userId, name);
                ClearanceCommon.Recompute(c);
                audit.Record(AuditAction.ClearanceSigned, $"{r.Item.Office.Name} signed {label}'s clearance (bulk): Waiting → Signed.",
                    nameof(ClearanceItem), r.ItemId.ToString());
                if (c.StudentRegistration!.UserId is { } u)
                {
                    notifier.Notify(u, NotificationKind.Clearance, $"Signed by the {r.Item.Office.Name}", "Request your next signature.", "/clearance");
                }
                try
                {
                    await db.SaveChangesAsync(ct);
                    signed++;
                }
                catch (DbUpdateConcurrencyException)
                {
                    skipped.Add($"{label} (not available)"); // another signatory took this student first
                }
                db.ChangeTracker.Clear();
            }
            var message = $"Signed {signed} clearance{(signed == 1 ? string.Empty : "s")}.";
            if (skipped.Count > 0) message += $" Skipped {skipped.Count}: {string.Join(", ", skipped.Take(8))}.";
            return Results.Ok(new { message, signed, skipped });
        }

        // POST /api/clearance/staff/signing/{id}/hold — a note is required and emailed (CLR-26/27/28, BR-C3/C13).
        private static async Task<IResult> HoldAsync(
            Guid requestId, HoldRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier,
            EmailOutbox outbox, IOptions<EmailOptions> emailOptions, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var message = (request.Message ?? string.Empty).Trim();
            if (message.Length < 5) return Bad("Write a note listing what the student must submit or accomplish.");
            if (message.Length > 2000) message = message[..2000];
            DateOnly? due = null;
            if (!string.IsNullOrWhiteSpace(request.DueDate))
            {
                if (!DateOnly.TryParseExact(request.DueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                {
                    return Bad("The due date is not a valid date.");
                }
                due = parsed;
            }

            var r = await LoadRequestAsync(db, requestId, ct);
            if (await GuardAsync(db, r, userId, mustHoldLock: true, ct) is { } refusal) return refusal;
            var c = r!.Item!.Clearance!;
            var reg = c.StudentRegistration!;
            var office = r.Item.Office!;

            // BR-C3: a hold needs an open deficiency behind it. If the office has not posted one,
            // the note itself becomes the deficiency.
            var hasOpen = await ClearanceCommon.OpenDeficiencies(db, reg.Id, c.Period!.SemesterId).AnyAsync(d => d.OfficeId == office.Id, ct);
            if (!hasOpen)
            {
                db.Deficiencies.Add(new Deficiency
                {
                    StudentRegistrationId = reg.Id,
                    OfficeId = office.Id,
                    SemesterId = c.Period.SemesterId,
                    Category = "Hold note",
                    Details = message,
                    DueDate = due,
                    HowToSettle = $"Submit or accomplish what is listed, then bring proof to the {office.Name}.",
                    Source = DeficiencySource.Hold,
                    CreatedByUserId = userId
                });
            }

            r.Status = SigningRequestStatus.OnHold;
            r.ClosedAtUtc = DateTime.UtcNow;
            r.HoldMessage = message;
            r.HoldDueDate = due;
            r.HoldWrittenByUserId = userId;
            r.Item.Status = ClearanceItemStatus.OnHold;

            var (subject, body) = ClearanceEmails.Hold(reg.FirstName, office.Name, message, due, Link(emailOptions));
            var dedupe = $"clearance-hold:{r.Id}";
            outbox.Queue(ClearanceCommon.StudentEmail(reg), reg.FullName, subject, body, "ClearanceHold", dedupe);
            r.HoldEmailId = db.ChangeTracker.Entries<OutboxEmail>()
                .Where(e => e.State == EntityState.Added && e.Entity.DedupeKey == dedupe)
                .Select(e => (Guid?)e.Entity.Id).FirstOrDefault();

            if (reg.UserId is { } u)
            {
                notifier.Notify(u, NotificationKind.Clearance, $"On hold at the {office.Name}", message, "/clearance");
            }
            audit.Record(AuditAction.ClearanceHeld, $"{office.Name} held {reg.FullName}'s clearance: BeingChecked → OnHold. Note: {message}",
                nameof(ClearanceItem), r.ItemId.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Hold saved. The note was emailed to the student." });
        }

        // POST /api/clearance/staff/signing/{id}/fully-cleared — the School Admin's final approval
        // (CLR-12/32, BR-C15), issuing the certificate (CLR-13).
        private static async Task<IResult> FullyClearedAsync(
            Guid requestId, FullyClearedRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier,
            EmailOutbox outbox, IOptions<EmailOptions> emailOptions, CancellationToken ct)
        {
            if (!request.Confirm) return Bad("Confirm the final approval.");
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var r = await LoadRequestAsync(db, requestId, ct);
            if (await GuardAsync(db, r, userId, mustHoldLock: true, ct) is { } refusal) return refusal;
            if (r!.Item!.Office!.Kind != ClearanceOfficeKind.SchoolAdmin) return Conflict("Only the School Admin office gives the final approval.");
            var c = r.Item.Clearance!;
            var notDone = c.Items.Where(i => i.Id != r.ItemId && !i.IsDone).Select(i => i.Office!.Name).ToList();
            if (notDone.Count > 0) return Conflict($"Still unsigned: {string.Join(", ", notDone)}.");
            var open = await ClearanceCommon.OpenDeficiencies(db, c.StudentRegistrationId, c.Period!.SemesterId).CountAsync(ct);
            if (open > 0) return Conflict($"{open} deficiency(ies) are still open.");

            var name = await ActorNameAsync(db, userId, ct);
            Sign(r, userId, name);
            c.Status = ClearanceStatus.FullyCleared;
            c.CompletedAtUtc = DateTime.UtcNow;
            c.CompletedByUserId = userId;
            c.IsLate = ClearanceCommon.Today > c.Period.CloseDate;

            var certificate = new ClearanceCertificate { ClearanceId = c.Id, ReferenceNo = await NewReferenceAsync(db, ct) };
            db.ClearanceCertificates.Add(certificate);

            var reg = c.StudentRegistration!;
            audit.Record(AuditAction.ClearanceFullyCleared,
                $"School Admin marked {reg.FullName} Fully Cleared: Open → FullyCleared. Certificate {certificate.ReferenceNo} issued.",
                nameof(ClearanceEntity), c.Id.ToString());
            if (reg.UserId is { } u)
            {
                notifier.Notify(u, NotificationKind.Clearance, "You are Fully Cleared", $"Certificate {certificate.ReferenceNo} is ready to download.", "/clearance");
            }
            var (subject, body) = ClearanceEmails.FullyCleared(reg.FirstName, certificate.ReferenceNo, Link(emailOptions));
            outbox.Queue(ClearanceCommon.StudentEmail(reg), reg.FullName, subject, body, "ClearanceFullyCleared", $"clearance-cleared:{c.Id}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = $"{reg.FullName} is Fully Cleared. Certificate {certificate.ReferenceNo} issued.", referenceNo = certificate.ReferenceNo });
        }

        private static async Task<string> NewReferenceAsync(AppDbContext db, CancellationToken ct)
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            while (true)
            {
                var chars = new char[8];
                for (var i = 0; i < chars.Length; i++) chars[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
                var reference = $"CLR-{Common.InstitutionClock.Now.Year}-{new string(chars)}";
                if (!await db.ClearanceCertificates.AnyAsync(c => c.ReferenceNo == reference, ct)) return reference;
            }
        }

        // ================================================================== deficiencies

        // GET /api/clearance/staff/students?q= — find a student of this term to post a deficiency against.
        private static async Task<IResult> SearchStudentsAsync(string? q, AppDbContext db, CancellationToken ct)
        {
            var semester = await ActiveSemesterAsync(db, ct);
            var term = (q ?? string.Empty).Trim();
            if (semester is null || term.Length < 2) return Results.Ok(new { students = Array.Empty<object>() });
            var rows = await db.StudentRegistrations.AsNoTracking()
                .Where(r => r.Status == RegistrationStatus.Confirmed
                    && (r.LastName.Contains(term) || r.FirstName.Contains(term) || r.StudentNumber.Contains(term)
                        || (r.OfficialStudentNumber != null && r.OfficialStudentNumber.Contains(term))))
                .OrderBy(r => r.LastName).ThenBy(r => r.FirstName)
                .Take(20)
                .Select(r => new { id = r.Id, name = r.LastName + ", " + r.FirstName, studentNumber = r.OfficialStudentNumber ?? r.StudentNumber, program = r.Program.ToString() })
                .ToListAsync(ct);
            return Results.Ok(new { students = rows });
        }

        // GET /api/clearance/staff/deficiencies?officeId=&status=
        private static async Task<IResult> ListDeficienciesAsync(Guid officeId, string? status, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            if (!await ClearanceCommon.ActsForAsync(db, userId, officeId, ct)) return Results.Forbid();
            var semester = await ActiveSemesterAsync(db, ct);
            if (semester is null) return Results.Ok(new { deficiencies = Array.Empty<object>() });
            var query = db.Deficiencies.AsNoTracking().Include(d => d.Office).Include(d => d.StudentRegistration)
                // This term's, and any of an earlier term that is still not settled.
                .Where(d => d.OfficeId == officeId && (d.SemesterId == semester.Id
                    || d.Status == DeficiencyStatus.Open || d.Status == DeficiencyStatus.ProofSubmitted));
            query = status switch
            {
                "Open" => query.Where(d => d.Status == DeficiencyStatus.Open || d.Status == DeficiencyStatus.ProofSubmitted),
                "ProofSubmitted" => query.Where(d => d.Status == DeficiencyStatus.ProofSubmitted),
                "Resolved" => query.Where(d => d.Status != DeficiencyStatus.Open && d.Status != DeficiencyStatus.ProofSubmitted),
                _ => query
            };
            var rows = await query.OrderByDescending(d => d.Status == DeficiencyStatus.ProofSubmitted).ThenByDescending(d => d.CreatedAtUtc)
                .Take(500).ToListAsync(ct);
            var noteIds = rows.Select(d => d.Id).ToList();
            var notes = await db.PromissoryNotes.AsNoTracking().Where(n => noteIds.Contains(n.DeficiencyId)).ToListAsync(ct);
            var earlierTerms = rows.All(d => d.SemesterId == semester.Id) ? [] : await db.Semesters.AsNoTracking()
                .Where(s => s.Id != semester.Id).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
            return Results.Ok(new
            {
                deficiencies = rows.Select(d => new
                {
                    deficiency = DeficiencyDto(d, d.StudentRegistration, earlierTerms.GetValueOrDefault(d.SemesterId)),
                    promissoryNote = notes.Where(n => n.DeficiencyId == d.Id).Select(n => new
                    {
                        amount = n.Amount,
                        dueDate = n.DueDate.ToString("yyyy-MM-dd"),
                        approvedBy = n.ApprovedByName,
                        createdAtUtc = ClearanceCommon.Utc(n.CreatedAtUtc)
                    }).FirstOrDefault()
                }).ToList()
            });
        }

        // POST /api/clearance/staff/deficiencies — CLR-04, CLR-23.
        private static async Task<IResult> PostDeficiencyAsync(PostDeficiencyRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            if (!await ClearanceCommon.ActsForAsync(db, userId, request.OfficeId, ct)) return Results.Forbid();
            var semester = await ActiveSemesterAsync(db, ct);
            if (semester is null) return Conflict("There is no active term.");
            var reg = await db.StudentRegistrations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.StudentRegistrationId, ct);
            if (reg is null) return Bad("Choose the student.");
            if (reg.UserId == userId) return Conflict("You cannot post a deficiency on your own record.");
            var category = (request.Category ?? string.Empty).Trim();
            var details = (request.Details ?? string.Empty).Trim();
            if (category.Length == 0) return Bad("Choose or type the deficiency type.");
            if (details.Length < 3) return Bad("Describe what is missing or owed.");
            if (request.Amount is < 0) return Bad("The amount cannot be negative.");
            DateOnly? due = null;
            if (!string.IsNullOrWhiteSpace(request.DueDate))
            {
                if (!DateOnly.TryParseExact(request.DueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return Bad("The due date is not valid.");
                due = d;
            }
            var office = await db.ClearanceOffices.AsNoTracking().FirstAsync(o => o.Id == request.OfficeId, ct);
            var deficiency = new Deficiency
            {
                StudentRegistrationId = reg.Id,
                OfficeId = office.Id,
                SemesterId = semester.Id,
                Category = category.Length > 100 ? category[..100] : category,
                Details = details.Length > 2000 ? details[..2000] : details,
                Amount = request.Amount,
                DueDate = due,
                HowToSettle = string.IsNullOrWhiteSpace(request.HowToSettle) ? null : request.HowToSettle.Trim(),
                CreatedByUserId = userId
            };
            db.Deficiencies.Add(deficiency);
            audit.Record(AuditAction.DeficiencyPosted,
                $"{office.Name} posted \"{deficiency.Category}\" for {reg.FullName}{(deficiency.Amount is { } a ? $" (₱{a:N2})" : string.Empty)}: {deficiency.Details}",
                nameof(Deficiency), deficiency.Id.ToString());
            if (reg.UserId is { } u)
            {
                notifier.Notify(u, NotificationKind.Clearance, $"Deficiency from the {office.Name}", $"{deficiency.Category}: {deficiency.Details}", "/clearance");
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Deficiency posted. The student can see it on their clearance." });
        }

        private static async Task<(Deficiency? Deficiency, IResult? Error)> LoadDeficiencyAsync(Guid id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var d = await db.Deficiencies.Include(x => x.Office).Include(x => x.StudentRegistration).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (d is null) return (null, Results.NotFound(new { message = "Deficiency not found." }));
            if (!await ClearanceCommon.ActsForAsync(db, userId, d.OfficeId, ct)) return (null, Results.Forbid());
            if (d.StudentRegistration!.UserId == userId) return (null, Conflict("You cannot act on your own record."));
            return (d, null);
        }

        private static void Resolve(Deficiency d, DeficiencyStatus status, Guid userId, string? remarks)
        {
            d.Status = status;
            d.ResolvedByUserId = userId;
            d.ResolvedAtUtc = DateTime.UtcNow;
            d.ReviewRemarks = remarks;
        }

        // POST .../deficiencies/{id}/accept — the proof settles it (CLR-05).
        private static async Task<IResult> AcceptProofAsync(Guid id, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var (d, error) = await LoadDeficiencyAsync(id, principal, db, ct);
            if (error is not null) return error;
            if (d!.Status != DeficiencyStatus.ProofSubmitted) return Conflict("There is no proof waiting to be checked.");
            Resolve(d, DeficiencyStatus.Settled, ClearanceCommon.UserId(principal)!.Value, "Proof accepted.");
            audit.Record(AuditAction.DeficiencyUpdated, $"{d.Office!.Name} accepted {d.StudentRegistration!.FullName}'s proof for \"{d.Category}\": ProofSubmitted → Settled.",
                nameof(Deficiency), d.Id.ToString());
            if (d.StudentRegistration.UserId is { } u) notifier.Notify(u, NotificationKind.Clearance, "Proof accepted", $"{d.Office.Name}: \"{d.Category}\" is settled.", "/clearance");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Proof accepted; the deficiency is settled." });
        }

        // POST .../deficiencies/{id}/return {remarks} — CLR-05.
        private static async Task<IResult> ReturnProofAsync(Guid id, RemarksRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var (d, error) = await LoadDeficiencyAsync(id, principal, db, ct);
            if (error is not null) return error;
            if (d!.Status != DeficiencyStatus.ProofSubmitted) return Conflict("There is no proof waiting to be checked.");
            var remarks = (request.Remarks ?? string.Empty).Trim();
            if (remarks.Length < 3) return Bad("Tell the student what is wrong with the proof.");
            d.Status = DeficiencyStatus.Open;
            d.ReviewRemarks = remarks;
            audit.Record(AuditAction.DeficiencyUpdated, $"{d.Office!.Name} returned {d.StudentRegistration!.FullName}'s proof for \"{d.Category}\": ProofSubmitted → Open. {remarks}",
                nameof(Deficiency), d.Id.ToString());
            if (d.StudentRegistration.UserId is { } u) notifier.Notify(u, NotificationKind.Clearance, "Proof returned", $"{d.Office.Name}: {remarks}", "/clearance");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Proof returned to the student." });
        }

        // POST .../deficiencies/{id}/settle {remarks} — settled at the window without uploaded proof.
        private static async Task<IResult> SettleAsync(Guid id, RemarksRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var (d, error) = await LoadDeficiencyAsync(id, principal, db, ct);
            if (error is not null) return error;
            if (!d!.IsOpen) return Conflict("This deficiency is already resolved.");
            var before = d.Status;
            var remarks = (request.Remarks ?? string.Empty).Trim();
            Resolve(d, DeficiencyStatus.Settled, ClearanceCommon.UserId(principal)!.Value, remarks.Length == 0 ? "Settled at the office." : remarks);
            audit.Record(AuditAction.DeficiencyUpdated, $"{d.Office!.Name} settled \"{d.Category}\" for {d.StudentRegistration!.FullName}: {before} → Settled.",
                nameof(Deficiency), d.Id.ToString());
            if (d.StudentRegistration.UserId is { } u) notifier.Notify(u, NotificationKind.Clearance, "Deficiency settled", $"{d.Office.Name}: \"{d.Category}\" is settled.", "/clearance");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Marked settled." });
        }

        // POST .../deficiencies/{id}/promissory-note — CLR-16, BR-C2 (Cashier office only).
        private static async Task<IResult> PromissoryNoteAsync(Guid id, PromissoryNoteRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (d, error) = await LoadDeficiencyAsync(id, principal, db, ct);
            if (error is not null) return error;
            if (d!.Office!.Kind != ClearanceOfficeKind.Cashier) return Conflict("Promissory notes are recorded by the Cashier.");
            if (!d.IsOpen) return Conflict("This deficiency is already resolved.");
            if (request.Amount <= 0) return Bad("Enter the promised amount.");
            if (d.Amount is { } owed && request.Amount > owed) return Bad($"The note cannot exceed the amount owed (₱{owed:N2}).");
            if (!DateOnly.TryParseExact(request.DueDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var due)) return Bad("Enter the payment due date.");
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var name = await ActorNameAsync(db, userId, ct);
            db.PromissoryNotes.Add(new PromissoryNote { DeficiencyId = d.Id, Amount = request.Amount, DueDate = due, ApprovedByUserId = userId, ApprovedByName = name });
            Resolve(d, DeficiencyStatus.PromissoryNote, userId, $"Covered by a promissory note of ₱{request.Amount:N2} due {due:MMM d, yyyy}.");
            audit.Record(AuditAction.PromissoryNoteRecorded,
                $"Cashier recorded a promissory note for {d.StudentRegistration!.FullName}: ₱{request.Amount:N2} due {due:yyyy-MM-dd}; \"{d.Category}\" Open → PromissoryNote.",
                nameof(Deficiency), d.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Promissory note recorded." });
        }

        // ================================================================== saved notes (CLR-30)

        private static async Task<IResult> ListTemplatesAsync(Guid officeId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            if (!await ClearanceCommon.ActsForAsync(db, ClearanceCommon.UserId(principal)!.Value, officeId, ct)) return Results.Forbid();
            var rows = await db.ClearanceNoteTemplates.AsNoTracking().Where(t => t.OfficeId == officeId).OrderBy(t => t.Title)
                .Select(t => new { id = t.Id, title = t.Title, message = t.Message, use = t.Use.ToString() }).ToListAsync(ct);
            return Results.Ok(new { templates = rows, recent = await OftenUsedAsync(db, officeId, rows.Select(r => r.message).ToHashSet(), ct) });
        }

        /// <summary>Students a text must have been written for before it is offered again: one-off notes about one student stay out.</summary>
        public const int OftenUsedMinStudents = 2;

        /// <summary>
        /// What this office has written for several students lately, offered as quick notes without anyone saving them.
        /// Read newest first and grouped here, not in SQL: the texts are long and LocalDB has little room to sort them.
        /// </summary>
        private static async Task<List<object>> OftenUsedAsync(AppDbContext db, Guid officeId, HashSet<string> saved, CancellationToken ct)
        {
            var since = DateTime.UtcNow.AddDays(-180);
            var holds = await db.SigningRequests.AsNoTracking()
                .Where(r => r.OfficeId == officeId && r.HoldMessage != null && r.ClosedAtUtc > since)
                .OrderByDescending(r => r.ClosedAtUtc).Take(300)
                .Select(r => new { r.HoldMessage, r.Item!.Clearance!.StudentRegistrationId }).ToListAsync(ct);
            var posted = await db.Deficiencies.AsNoTracking()
                .Where(d => d.OfficeId == officeId && d.Source == DeficiencySource.Manual && d.CreatedAtUtc > since)
                .OrderByDescending(d => d.CreatedAtUtc).Take(300)
                .Select(d => new { d.Category, d.Details, d.HowToSettle, d.StudentRegistrationId }).ToListAsync(ct);

            static string Short(string text) => text.Length <= 40 ? text : text[..40].TrimEnd() + "…";
            var notes = holds.GroupBy(h => h.HoldMessage!.Trim())
                .Select(g => new { use = nameof(ClearanceNoteUse.Hold), title = Short(g.Key), message = g.Key, howToSettle = (string?)null, students = g.Select(h => h.StudentRegistrationId).Distinct().Count() })
                .Concat(posted.GroupBy(d => (Category: d.Category.Trim(), Details: d.Details.Trim(), How: d.HowToSettle?.Trim()))
                    .Select(g => new { use = nameof(ClearanceNoteUse.Deficiency), title = g.Key.Category, message = g.Key.Details, howToSettle = g.Key.How, students = g.Select(d => d.StudentRegistrationId).Distinct().Count() }))
                .Where(n => n.students >= OftenUsedMinStudents && !saved.Contains(n.message))
                .GroupBy(n => n.use).SelectMany(g => g.OrderByDescending(n => n.students).Take(5));
            return notes.Select(n => (object)new { n.use, n.title, n.message, n.howToSettle, times = n.students }).ToList();
        }

        private static async Task<IResult> SaveTemplateAsync(NoteTemplateRequest request, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            if (!await ClearanceCommon.ActsForAsync(db, userId, request.OfficeId, ct)) return Results.Forbid();
            var title = (request.Title ?? string.Empty).Trim();
            var message = (request.Message ?? string.Empty).Trim();
            if (title.Length == 0 || message.Length < 5) return Bad("Give the note a title and a message.");
            var use = ClearanceNoteUse.Hold;
            if (request.Use is not null && (!Enum.TryParse(request.Use, true, out use) || !Enum.IsDefined(use))) return Bad("Choose what the note is for.");
            if (await db.ClearanceNoteTemplates.AnyAsync(t => t.OfficeId == request.OfficeId && t.Use == use && t.Title == title, ct))
            {
                return Bad("This office already has a quick note with that title. Give it another title, or delete the old one first.");
            }
            db.ClearanceNoteTemplates.Add(new ClearanceNoteTemplate
            {
                Use = use,
                OfficeId = request.OfficeId,
                Title = title.Length > 100 ? title[..100] : title,
                Message = message.Length > 2000 ? message[..2000] : message,
                CreatedByUserId = userId
            });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Quick note saved. Everyone signing for this office can use it." });
        }

        private static async Task<IResult> DeleteTemplateAsync(Guid id, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var template = await db.ClearanceNoteTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (template is null) return Results.NotFound();
            if (!await ClearanceCommon.ActsForAsync(db, ClearanceCommon.UserId(principal)!.Value, template.OfficeId, ct)) return Results.Forbid();
            db.ClearanceNoteTemplates.Remove(template);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }

        // GET /api/clearance/staff/files/{id} — a deficiency's proof, for the office that posted it.
        private static async Task<IResult> FileAsync(Guid fileId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            var officeId = await db.Deficiencies.AsNoTracking().Where(d => d.ProofFileId == fileId).Select(d => (Guid?)d.OfficeId).FirstOrDefaultAsync(ct);
            if (officeId is null || !await ClearanceCommon.ActsForAsync(db, userId, officeId.Value, ct)) return Results.NotFound();
            var file = await db.StoredFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fileId, ct);
            if (file is null) return Results.NotFound();
            if (file.ArchivedAtUtc is not null) return await FileBackups.ArchivedFile.AnswerAsync(db, fileId, withPath: principal.IsInRole(nameof(UserRole.AcademicHead)), ct);
            return Results.File(file.Content, file.ContentType, file.FileName);
        }

        // ================================================================== School Admin

        private static async Task<ClearanceItem?> LoadItemAsync(AppDbContext db, Guid itemId, CancellationToken ct) =>
            await db.ClearanceItems
                .Include(i => i.Office)
                .Include(i => i.Requests)
                .Include(i => i.Clearance).ThenInclude(c => c!.Items).ThenInclude(x => x.Requests)
                .Include(i => i.Clearance).ThenInclude(c => c!.Items).ThenInclude(x => x.Office)
                .Include(i => i.Clearance).ThenInclude(c => c!.StudentRegistration)
                .AsSplitQuery()
                .FirstOrDefaultAsync(i => i.Id == itemId, ct);

        // POST /api/clearance/admin/items/{id}/waive {reason} — BR-C5.
        private static async Task<IResult> WaiveAsync(Guid itemId, ReasonRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length < 5) return Bad("A written reason is required to waive an item.");
            var item = await LoadItemAsync(db, itemId, ct);
            if (item is null) return Results.NotFound(new { message = "Item not found." });
            if (item.Clearance!.StudentRegistration!.UserId == ClearanceCommon.UserId(principal)) return Conflict(OwnClearance);
            if (item.Clearance.Status != ClearanceStatus.Open) return Conflict("Only items of an open clearance can be waived.");
            if (item.Office!.Kind == ClearanceOfficeKind.SchoolAdmin) return Conflict("The final approval cannot be waived.");
            if (item.IsDone) return Conflict("This item is already signed or waived.");
            var before = item.Status;
            CancelOpenRequests(item);
            item.Status = ClearanceItemStatus.Waived;
            item.WaiveReason = reason.Length > 1000 ? reason[..1000] : reason;
            item.WaivedByUserId = ClearanceCommon.UserId(principal);
            ClearanceCommon.Recompute(item.Clearance);
            var reg = item.Clearance.StudentRegistration!;
            audit.Record(AuditAction.ClearanceItemWaived, $"Waived the {item.Office.Name} item of {reg.FullName}'s clearance: {before} → Waived. Reason: {reason}",
                nameof(ClearanceItem), item.Id.ToString());
            if (reg.UserId is { } u) notifier.Notify(u, NotificationKind.Clearance, $"{item.Office.Name} item waived", reason, "/clearance");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Item waived." });
        }

        /// <summary>Takes the student out of this office's queue.</summary>
        private static void CancelOpenRequests(ClearanceItem item)
        {
            foreach (var r in item.Requests.Where(r => r.Status is SigningRequestStatus.Waiting or SigningRequestStatus.BeingChecked))
            {
                r.Status = SigningRequestStatus.Cancelled;
                r.ClosedAtUtc = DateTime.UtcNow;
            }
        }

        // POST /api/clearance/admin/items/{id}/reverse {reason} — BR-C6: undo a sign-off and every
        // signature after it, until the final approval.
        private static async Task<IResult> ReverseAsync(Guid itemId, ReasonRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length < 5) return Bad("A reason is required to reverse a sign-off.");
            var item = await LoadItemAsync(db, itemId, ct);
            if (item is null) return Results.NotFound(new { message = "Item not found." });
            var c = item.Clearance!;
            if (c.StudentRegistration!.UserId == ClearanceCommon.UserId(principal)) return Conflict(OwnClearance);
            if (c.Status == ClearanceStatus.FullyCleared) return Conflict("After final approval only revocation of the certificate applies.");
            if (c.Status != ClearanceStatus.Open) return Conflict("This clearance is not open.");
            if (!item.IsDone) return Conflict("This item is not signed.");

            // A later office may have the student in its queue; that turn is over too.
            foreach (var later in c.Items.Where(i => i.SignOrder >= item.SignOrder)) CancelOpenRequests(later);
            var reversed = new List<string>();
            foreach (var later in c.Items.Where(i => i.SignOrder >= item.SignOrder && i.IsDone).OrderBy(i => i.SignOrder))
            {
                reversed.Add(later.Office?.Name ?? item.Office!.Name);
                later.Status = ClearanceItemStatus.Locked;
                later.SignedByUserId = null;
                later.SignedByName = null;
                later.SignedAtUtc = null;
                later.WaiveReason = null;
                later.WaivedByUserId = null;
            }
            ClearanceCommon.Recompute(c);
            var reg = c.StudentRegistration!;
            audit.Record(AuditAction.ClearanceSignOffReversed,
                $"Reversed {reg.FullName}'s sign-off(s) at {string.Join(", ", reversed)}: Signed → Locked/Ready. Reason: {reason}",
                nameof(ClearanceItem), item.Id.ToString());
            if (reg.UserId is { } u) notifier.Notify(u, NotificationKind.Clearance, "A clearance signature was reversed", reason, "/clearance");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = $"Reversed {reversed.Count} signature(s)." });
        }

        // POST /api/clearance/admin/certificates/{id}/revoke {reason} — CLR-15: the QR check then fails.
        private static async Task<IResult> RevokeAsync(Guid id, ReasonRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length < 5) return Bad("A reason is required to revoke a certificate.");
            var cert = await db.ClearanceCertificates.Include(x => x.Clearance).ThenInclude(c => c!.StudentRegistration)
                .FirstOrDefaultAsync(x => x.Id == id, ct);
            if (cert is null) return Results.NotFound(new { message = "Certificate not found." });
            if (cert.Clearance!.StudentRegistration!.UserId == ClearanceCommon.UserId(principal)) return Conflict(OwnClearance);
            if (cert.RevokedAtUtc is not null) return Conflict("Already revoked.");
            cert.RevokedAtUtc = DateTime.UtcNow;
            cert.RevokeReason = reason.Length > 1000 ? reason[..1000] : reason;
            cert.RevokedByUserId = ClearanceCommon.UserId(principal);
            var reg = cert.Clearance!.StudentRegistration!;
            audit.Record(AuditAction.ClearanceCertificateRevoked, $"Revoked certificate {cert.ReferenceNo} of {reg.FullName}: Valid → Revoked. Reason: {reason}",
                nameof(ClearanceCertificate), cert.Id.ToString());
            if (reg.UserId is { } u) notifier.Notify(u, NotificationKind.Clearance, "Clearance certificate revoked", reason, "/clearance");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = $"Certificate {cert.ReferenceNo} revoked." });
        }
    }
}
