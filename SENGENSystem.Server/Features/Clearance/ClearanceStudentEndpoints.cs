using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Files;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using ClearanceEntity = SENGENSystem.Server.Domain.Clearance;

namespace SENGENSystem.Server.Features.Clearance
{
    /// <summary>
    /// Vertical slice: the student's clearance — request it while the period is open (CLR-03), then
    /// request each signature in the fixed order (CLR-20), follow the queue (CLR-24), read hold notes
    /// (CLR-10/27), settle deficiencies with proof (CLR-05), and download the certificate (CLR-13).
    /// </summary>
    public static class ClearanceStudentEndpoints
    {
        public static IEndpointRouteBuilder MapClearanceStudent(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/clearance/me")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)));
            group.MapGet("", GetAsync);
            group.MapPost("request", RequestAsync);
            group.MapPost("items/{itemId:guid}/request-signing", RequestSigningAsync);
            group.MapPost("deficiencies/{id:guid}/proof", UploadProofAsync).DisableAntiforgery();
            return app;
        }

        private static IResult Conflict(string message) => Results.Conflict(new { message });

        private static async Task<(StudentRegistration? Registration, Semester? Semester, IResult? Error)> ResolveAsync(
            ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            if (ClearanceCommon.UserId(principal) is not { } userId) return (null, null, Results.Unauthorized());
            var registration = await db.StudentRegistrations.Include(r => r.User)
                .OrderByDescending(r => r.CreatedAtUtc)
                .FirstOrDefaultAsync(r => r.UserId == userId, ct);
            if (registration is null) return (null, null, Results.NotFound(new { message = "Your account is not linked to a student record." }));
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            if (semester is null) return (null, null, Results.NotFound(new { message = "There is no active term." }));
            return (registration, semester, null);
        }

        /// <summary>
        /// The period the student is looking at: the type they chose, or else the one they are in the
        /// middle of, or else the first that is open.
        /// </summary>
        internal static ClearancePeriod? Choose(List<ClearancePeriod> periods, List<ClearanceEntity> mine, Guid? type, Guid? period = null)
        {
            if (period is { } chosen) return periods.FirstOrDefault(p => p.Id == chosen);
            if (type is { } wanted) return periods.FirstOrDefault(p => p.ClearanceTypeId == wanted && p.Semester!.IsActive);
            return periods.FirstOrDefault(p => mine.Any(c => c.PeriodId == p.Id && c.Status is ClearanceStatus.Open or ClearanceStatus.Requested))
                ?? periods.FirstOrDefault(p => p.IsOpenOn(ClearanceCommon.Today) && mine.All(c => c.PeriodId != p.Id))
                ?? periods.FirstOrDefault();
        }

        /// <summary>
        /// The periods this student can use: the term's active types, any type they already have a
        /// clearance of, and earlier terms' clearances that are unfinished or have a certificate.
        /// </summary>
        internal static async Task<(List<ClearancePeriod> Periods, List<ClearanceEntity> Mine)> PeriodsForAsync(
            AppDbContext db, Guid registrationId, Guid semesterId, CancellationToken ct)
        {
            var periods = await ClearanceCommon.PeriodsAsync(db, semesterId, ct);
            var mine = await db.Clearances.AsNoTracking().Where(c => c.StudentRegistrationId == registrationId).ToListAsync(ct);
            periods.RemoveAll(p => !p.ClearanceType!.IsActive && mine.All(c => c.PeriodId != p.Id));
            var earlier = mine.Where(c => c.Status is ClearanceStatus.Open or ClearanceStatus.Requested or ClearanceStatus.FullyCleared)
                .Select(c => c.PeriodId).ToList();
            // One never requested, or declined, keeps the student out of this term: let them ask late.
            earlier.AddRange((await LateAsync(db, registrationId, ct)).Except(earlier));
            periods.AddRange(await db.ClearancePeriods.AsNoTracking().Include(p => p.ClearanceType).Include(p => p.Semester)
                .Where(p => p.SemesterId != semesterId && earlier.Contains(p.Id)).OrderByDescending(p => p.CloseDate).ToListAsync(ct));
            return (periods, mine);
        }

        /// <summary>Earlier terms' periods whose clearance this student must still request, after the period closed.</summary>
        private static async Task<List<Guid>> LateAsync(AppDbContext db, Guid registrationId, CancellationToken ct)
        {
            var term = await db.Semesters.AsNoTracking().FirstAsync(s => s.IsActive, ct);
            return (await ClearanceHolds.FindAsync(db, term, [registrationId], ct))
                .Where(u => u.Status is null or ClearanceStatus.Declined).Select(u => u.PeriodId).ToList();
        }

        // GET /api/clearance/me?period=&type= - `period` also reaches an earlier term's clearance.
        private static async Task<IResult> GetAsync(Guid? type, Guid? period, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (registration, semester, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var (periods, mine) = await PeriodsForAsync(db, registration!.Id, semester!.Id, ct);
            // Nothing in progress: the one that keeps the student out of this term comes first.
            if (type is null && period is null && !mine.Any(c => c.Status is ClearanceStatus.Open or ClearanceStatus.Requested))
            {
                period = (await LateAsync(db, registration.Id, ct)).Cast<Guid?>().FirstOrDefault();
            }
            var chosen = Choose(periods, mine, type, period);
            var today = ClearanceCommon.Today;
            var term = chosen?.Semester ?? semester;

            var clearance = chosen is null ? null : await db.Clearances.AsNoTracking()
                .Include(c => c.Items).ThenInclude(i => i.Office)
                .Include(c => c.Items).ThenInclude(i => i.Requests)
                .FirstOrDefaultAsync(c => c.StudentRegistrationId == registration!.Id && c.PeriodId == chosen.Id, ct);

            var deficiencies = await db.Deficiencies.AsNoTracking().Include(d => d.Office)
                .Where(d => d.StudentRegistrationId == registration!.Id && d.SemesterId == term.Id)
                .OrderBy(d => d.Office!.SignOrder).ThenByDescending(d => d.CreatedAtUtc)
                .ToListAsync(ct);

            object? items = null;
            object? certificate = null;
            if (clearance is not null)
            {
                var openRequests = clearance.Items.SelectMany(i => i.Requests)
                    .Where(r => r.Status is SigningRequestStatus.Waiting or SigningRequestStatus.BeingChecked).ToList();
                var aheadCounts = new Dictionary<Guid, int>();
                foreach (var r in openRequests)
                {
                    aheadCounts[r.Id] = await db.SigningRequests.CountAsync(x => x.OfficeId == r.OfficeId
                        && (x.RequestedAtUtc < r.RequestedAtUtc || (x.RequestedAtUtc == r.RequestedAtUtc && x.QueueNo < r.QueueNo)) && (x.Status == SigningRequestStatus.Waiting || x.Status == SigningRequestStatus.BeingChecked), ct);
                }
                var holds = clearance.Items.Select(i => i.Requests.Where(r => r.Status == SigningRequestStatus.OnHold)
                    .OrderByDescending(r => r.ClosedAtUtc).FirstOrDefault()).Where(r => r is not null).ToList();
                var emailIds = holds.Where(h => h!.HoldEmailId is not null).Select(h => h!.HoldEmailId!.Value).ToList();
                var emailStatus = await db.OutboxEmails.AsNoTracking().Where(e => emailIds.Contains(e.Id))
                    .ToDictionaryAsync(e => e.Id, e => e.Status, ct);

                items = clearance.Items.OrderBy(i => i.SignOrder).Select(i =>
                {
                    var open = openRequests.FirstOrDefault(r => r.ItemId == i.Id);
                    var hold = holds.FirstOrDefault(h => h!.ItemId == i.Id);
                    return ClearanceCommon.ItemDto(i, i.Office!, open, hold, open is null ? 0 : aheadCounts[open.Id],
                        hold?.HoldEmailId is { } eid && emailStatus.TryGetValue(eid, out var st) ? st : null);
                }).ToList();

                var cert = await db.ClearanceCertificates.AsNoTracking().FirstOrDefaultAsync(c => c.ClearanceId == clearance.Id, ct);
                if (cert is not null)
                {
                    certificate = new
                    {
                        id = cert.Id,
                        referenceNo = cert.ReferenceNo,
                        issuedAtUtc = ClearanceCommon.Utc(cert.IssuedAtUtc),
                        revoked = cert.RevokedAtUtc is not null,
                        revokeReason = cert.RevokeReason
                    };
                }
            }

            var isLate = term.Id != semester.Id && chosen is not null && (await LateAsync(db, registration!.Id, ct)).Contains(chosen.Id);
            var isOpen = isLate || (term.Id == semester.Id && (chosen?.IsOpenOn(today) ?? false));
            return Results.Ok(new
            {
                semester = new { id = term.Id, name = term.Name },
                isEarlierTerm = term.Id != semester.Id,
                isLateRequest = isLate,
                enrollmentBlock = await ClearanceHolds.BlockerForStudentAsync(db, semester, registration!.Id, ct),
                periodId = chosen?.Id,
                typeId = chosen?.ClearanceTypeId,
                types = periods.Select(p => new
                {
                    id = p.ClearanceTypeId,
                    periodId = p.Id,
                    name = p.ClearanceType!.Name,
                    term = p.SemesterId == semester.Id ? null : p.Semester!.Name,
                    status = mine.FirstOrDefault(c => c.PeriodId == p.Id)?.Status.ToString()
                }).ToList(),
                period = chosen is null ? null : new
                {
                    openDate = chosen.OpenDate.ToString("yyyy-MM-dd"),
                    closeDate = chosen.CloseDate.ToString("yyyy-MM-dd"),
                    isOpen,
                    hasClosed = today > chosen.CloseDate
                },
                canRequest = isOpen && registration!.Status == RegistrationStatus.Confirmed
                    && (clearance is null || clearance.Status == ClearanceStatus.Declined),
                requestBlocker = chosen is null ? "The clearance period for this term has not been set yet."
                    : !isOpen ? (today < chosen.OpenDate ? $"Clearance opens on {chosen.OpenDate:MMMM d, yyyy}." : "The clearance period has closed.")
                    : registration!.Status != RegistrationStatus.Confirmed ? "Your registration for this term is not confirmed yet."
                    : null,
                clearance = clearance is null ? null : new
                {
                    id = clearance.Id,
                    status = clearance.Status.ToString(),
                    requestedAtUtc = ClearanceCommon.Utc(clearance.RequestedAtUtc),
                    decidedAtUtc = ClearanceCommon.Utc(clearance.DecidedAtUtc),
                    declineReason = clearance.DeclineReason,
                    completedAtUtc = ClearanceCommon.Utc(clearance.CompletedAtUtc),
                    isLate = clearance.Status != ClearanceStatus.FullyCleared && chosen is not null && today > chosen.CloseDate,
                    items
                },
                certificate,
                deficiencies = deficiencies.Select(d => new
                {
                    id = d.Id,
                    office = d.Office!.Name,
                    category = d.Category,
                    details = d.Details,
                    amount = d.Amount,
                    dueDate = d.DueDate?.ToString("yyyy-MM-dd"),
                    howToSettle = d.HowToSettle,
                    status = d.Status.ToString(),
                    source = d.Source.ToString(),
                    hasProof = d.ProofFileId is not null,
                    proofFileId = d.ProofFileId,
                    proofNote = d.ProofNote,
                    reviewRemarks = d.ReviewRemarks,
                    createdAtUtc = ClearanceCommon.Utc(d.CreatedAtUtc),
                    canUploadProof = d.Status == DeficiencyStatus.Open && d.Source != DeficiencySource.Ojt
                }).ToList()
            });
        }

        // POST /api/clearance/me/request?type=&period= — CLR-03, BR-C10. `period` is for an earlier term's.
        private static async Task<IResult> RequestAsync(Guid? type, Guid? earlierPeriod, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var (registration, semester, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var (periods, mine) = await PeriodsForAsync(db, registration!.Id, semester!.Id, ct);
            var period = Choose(periods, mine, type, earlierPeriod);
            var isLate = period is not null && period.SemesterId != semester.Id && (await LateAsync(db, registration.Id, ct)).Contains(period.Id);
            if (period is null || !(isLate || (period.SemesterId == semester.Id && period.IsOpenOn(ClearanceCommon.Today)))) return Conflict("The clearance period is not open.");
            if (registration.Status != RegistrationStatus.Confirmed) return Conflict("Your registration for this term is not confirmed yet.");
            if (!period.ClearanceType!.IsActive) return Conflict("This clearance is no longer offered.");
            var what = ClearanceCommon.TypeLabel(periods, period.Id) is { } label ? $"a clearance ({label})" : "a clearance";

            var clearance = await db.Clearances.FirstOrDefaultAsync(c => c.StudentRegistrationId == registration.Id && c.PeriodId == period.Id, ct);
            if (clearance is not null && clearance.Status != ClearanceStatus.Declined) return Conflict("You have already requested your clearance.");
            var termName = period.Semester?.Name ?? semester.Name;
            if (clearance is null)
            {
                clearance = new ClearanceEntity { StudentRegistrationId = registration.Id, PeriodId = period.Id };
                db.Clearances.Add(clearance);
            }
            clearance.Status = ClearanceStatus.Requested;
            clearance.RequestedAtUtc = DateTime.UtcNow;
            clearance.DeclineReason = null;
            clearance.DecidedAtUtc = null;
            clearance.DecidedByUserId = null;

            var heads = await db.Users.AsNoTracking().Where(u => u.IsActive && u.Role == UserRole.AcademicHead).Select(u => u.Id).ToListAsync(ct);
            notifier.NotifyMany(heads, NotificationKind.Clearance, "Clearance request to approve",
                $"{registration.FullName} requested {(isLate ? "late: clearance" : what)} for {termName}.", "/clearance/requests");
            audit.Record(AuditAction.ClearanceRequested, $"{registration.FullName} ({registration.StudentNumber}) requested {(isLate ? "late: clearance" : what)} for {termName}.",
                nameof(ClearanceEntity), clearance.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Clearance requested. The Academic Head will review your request." });
        }

        // POST /api/clearance/me/items/{id}/request-signing — one signatory at a time, in order
        // (CLR-20/21/22, BR-C11/C14).
        private static async Task<IResult> RequestSigningAsync(Guid itemId, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (registration, _, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;

            var item = await db.ClearanceItems.Include(i => i.Office).Include(i => i.Clearance).ThenInclude(c => c!.Period)
                .FirstOrDefaultAsync(i => i.Id == itemId && i.Clearance!.StudentRegistrationId == registration!.Id, ct);
            if (item is null) return Results.NotFound(new { message = "Clearance item not found." });
            var clearance = item.Clearance!;
            if (clearance.Status != ClearanceStatus.Open) return Conflict("Your clearance is not open.");
            if (item.Status is not (ClearanceItemStatus.Ready or ClearanceItemStatus.OnHold))
            {
                return Conflict(item.Status switch
                {
                    ClearanceItemStatus.Locked => "Request the earlier signatures first. Signing follows a fixed order.",
                    ClearanceItemStatus.Waiting or ClearanceItemStatus.BeingChecked => "You are already in this office's queue.",
                    _ => "This item is already signed."
                });
            }

            await using var queueLock = await SqlAppLock.AcquireAsync(db, $"clearance-queue:{item.OfficeId}:{clearance.Period!.SemesterId}",
                "The queue is busy. Try again in a moment.", ct);
            var queueNo = await ClearanceCommon.NextQueueNoAsync(db, item.OfficeId, clearance.PeriodId, ct);
            db.SigningRequests.Add(new SigningRequest
            {
                ItemId = item.Id,
                OfficeId = item.OfficeId,
                PeriodId = clearance.PeriodId,
                QueueNo = queueNo
            });
            item.Status = ClearanceItemStatus.Waiting;
            audit.Record(AuditAction.ClearanceSigningRequested,
                $"{registration!.FullName} requested signing from the {item.Office!.Name} (queue no. {queueNo}).",
                nameof(ClearanceItem), item.Id.ToString());
            await db.SaveChangesAsync(ct);
            await queueLock.DisposeAsync();
            return Results.Ok(new { message = $"You are number {queueNo} in the {item.Office.Name} queue.", queueNo });
        }

        // POST /api/clearance/me/deficiencies/{id}/proof — multipart: file, note (CLR-05).
        private static async Task<IResult> UploadProofAsync(
            Guid id, IFormFile? file, [FromForm] string? note, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (registration, _, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var deficiency = await db.Deficiencies.Include(d => d.Office)
                .FirstOrDefaultAsync(d => d.Id == id && d.StudentRegistrationId == registration!.Id, ct);
            if (deficiency is null) return Results.NotFound(new { message = "Deficiency not found." });
            if (deficiency.Source == DeficiencySource.Ojt) return Conflict("This is resolved automatically when your OJT is marked Completed.");
            if (deficiency.Status != DeficiencyStatus.Open) return Conflict("This deficiency is not waiting for proof.");

            var (stored, refusal) = await FileUploads.ReadAsync(file, ClearanceCommon.UserId(principal)!.Value, ct);
            if (refusal is not null) return Results.BadRequest(new { message = refusal });
            db.StoredFiles.Add(stored!);
            var replaced = deficiency.ProofFileId;
            deficiency.ProofFileId = stored!.Id;
            var text = (note ?? string.Empty).Trim();
            deficiency.ProofNote = text.Length == 0 ? null : (text.Length > 1000 ? text[..1000] : text);
            deficiency.ProofSubmittedAtUtc = DateTime.UtcNow;
            deficiency.Status = DeficiencyStatus.ProofSubmitted;
            deficiency.ReviewRemarks = null;
            audit.Record(AuditAction.DeficiencyUpdated,
                $"{registration!.FullName} uploaded proof of settlement for \"{deficiency.Category}\" at the {deficiency.Office!.Name}: Open → ProofSubmitted.",
                nameof(Deficiency), deficiency.Id.ToString());
            await db.SaveChangesAsync(ct);
            // The returned proof it replaces can no longer be opened by anyone, so it only takes space.
            if (replaced is { } old) await db.StoredFiles.Where(f => f.Id == old).ExecuteDeleteAsync(ct);
            return Results.Ok(new { message = "Proof uploaded. The office will check it." });
        }
    }
}
