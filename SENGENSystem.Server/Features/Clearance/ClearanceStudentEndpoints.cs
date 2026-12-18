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

        // GET /api/clearance/me
        private static async Task<IResult> GetAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (registration, semester, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var period = await ClearanceCommon.PeriodAsync(db, semester!.Id, ct);
            var today = ClearanceCommon.Today;

            var clearance = period is null ? null : await db.Clearances.AsNoTracking()
                .Include(c => c.Items).ThenInclude(i => i.Office)
                .Include(c => c.Items).ThenInclude(i => i.Requests)
                .FirstOrDefaultAsync(c => c.StudentRegistrationId == registration!.Id && c.PeriodId == period.Id, ct);

            var deficiencies = await db.Deficiencies.AsNoTracking().Include(d => d.Office)
                .Where(d => d.StudentRegistrationId == registration!.Id && d.SemesterId == semester.Id)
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
                    aheadCounts[r.Id] = await db.SigningRequests.CountAsync(x => x.OfficeId == r.OfficeId && x.PeriodId == r.PeriodId
                        && x.QueueNo < r.QueueNo && (x.Status == SigningRequestStatus.Waiting || x.Status == SigningRequestStatus.BeingChecked), ct);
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

            var isOpen = period?.IsOpenOn(today) ?? false;
            return Results.Ok(new
            {
                semester = new { id = semester.Id, name = semester.Name },
                period = period is null ? null : new
                {
                    openDate = period.OpenDate.ToString("yyyy-MM-dd"),
                    closeDate = period.CloseDate.ToString("yyyy-MM-dd"),
                    isOpen,
                    hasClosed = today > period.CloseDate
                },
                canRequest = isOpen && registration!.Status == RegistrationStatus.Confirmed
                    && (clearance is null || clearance.Status == ClearanceStatus.Declined),
                requestBlocker = period is null ? "The clearance period for this term has not been set yet."
                    : !isOpen ? (today < period.OpenDate ? $"Clearance opens on {period.OpenDate:MMMM d, yyyy}." : "The clearance period has closed.")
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
                    isLate = clearance.Status != ClearanceStatus.FullyCleared && period is not null && today > period.CloseDate,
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

        // POST /api/clearance/me/request — CLR-03, BR-C10.
        private static async Task<IResult> RequestAsync(ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var (registration, semester, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var period = await ClearanceCommon.PeriodAsync(db, semester!.Id, ct);
            if (period is null || !period.IsOpenOn(ClearanceCommon.Today)) return Conflict("The clearance period is not open.");
            if (registration!.Status != RegistrationStatus.Confirmed) return Conflict("Your registration for this term is not confirmed yet.");

            var clearance = await db.Clearances.FirstOrDefaultAsync(c => c.StudentRegistrationId == registration.Id && c.PeriodId == period.Id, ct);
            if (clearance is not null && clearance.Status != ClearanceStatus.Declined) return Conflict("You have already requested your clearance.");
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
                $"{registration.FullName} requested a clearance for {semester.Name}.", "/clearance/requests");
            audit.Record(AuditAction.ClearanceRequested, $"{registration.FullName} ({registration.StudentNumber}) requested a clearance for {semester.Name}.",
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

            await using var queueLock = await SqlAppLock.AcquireAsync(db, $"clearance-queue:{item.OfficeId}:{clearance.PeriodId}",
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
            return Results.Ok(new { message = "Proof uploaded. The office will check it." });
        }
    }
}
