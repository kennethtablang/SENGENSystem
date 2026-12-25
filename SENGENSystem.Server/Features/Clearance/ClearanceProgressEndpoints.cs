using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Clearance
{
    public record ProgressHoldDto(string Message, string? DueDate, string? HeldBy, string? HeldAtUtc);

    public record ProgressStepDto(
        Guid ItemId, int Order, string Office, string Status, string? SignedBy, string? SignedAtUtc,
        string? WaiveReason, int? QueueNo, ProgressHoldDto? Hold);

    public record ProgressDeficiencyDto(
        Guid Id, string Office, string Category, string Details, decimal? Amount, string? DueDate,
        string? HowToSettle, string Status, string? ProofNote, string? ReviewRemarks, string PostedAtUtc,
        string? ResolvedAtUtc, bool IsOpen, bool FromHold);

    /// <summary>One thing the student still has to do, in the order it has to happen.</summary>
    public record ProgressToDoDto(string Kind, string? Office, string Text, string? DueDate);

    /// <summary>
    /// Vertical slice: one student's clearance in full, for the School Admin, Academic Head, Super
    /// Admin and the signatory offices on Clearance status. Says what the student still has to do,
    /// each office's step with its hold note, and every deficiency an office posted with its notes
    /// (how to settle it, the student's proof note, the office's review remarks).
    /// The Academic Head, School Admin and Super Admin see every office's notes. A signatory office sees the
    /// steps and the open items of every office, but the notes, amounts and proof only of the offices they
    /// sign for: one office's hold reasons are not another office's business.
    /// </summary>
    public static class ClearanceProgressEndpoints
    {
        public static IEndpointRouteBuilder MapClearanceProgress(this IEndpointRouteBuilder app)
        {
            // Under Clearance status's own address, so the same role access covers it.
            app.MapGet("/api/clearance/staff/overview/{clearanceId:guid}/progress", ProgressAsync)
                .RequireAuthorization(policy => policy.RequireRole(ClearanceCommon.StaffRoles));
            return app;
        }

        private static string Day(DateOnly? d) => d?.ToString("yyyy-MM-dd")!;

        private static async Task<IResult> ProgressAsync(Guid clearanceId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var seesAll = principal.IsInRole(nameof(UserRole.AcademicHead)) || principal.IsInRole(nameof(UserRole.SchoolAdmin))
                || principal.IsInRole(nameof(UserRole.SuperAdmin));
            var mine = seesAll || ClearanceCommon.UserId(principal) is not { } me
                ? new HashSet<Guid>()
                : (await ClearanceCommon.OfficesForAsync(db, me, ct)).Select(o => o.Id).ToHashSet();
            bool Sees(Guid officeId) => seesAll || mine.Contains(officeId);

            var clearance = await db.Clearances.AsNoTracking()
                .Include(c => c.StudentRegistration)
                .Include(c => c.Period)
                .Include(c => c.Items).ThenInclude(i => i.Office)
                .Include(c => c.Items).ThenInclude(i => i.Requests)
                .AsSplitQuery()
                .FirstOrDefaultAsync(c => c.Id == clearanceId, ct);
            if (clearance is null) return Results.NotFound(new { message = "That clearance was not found." });

            var reg = clearance.StudentRegistration!;
            var semesterId = clearance.Period!.SemesterId;

            // Who wrote each hold note.
            var holderIds = clearance.Items.SelectMany(i => i.Requests)
                .Select(r => r.HoldWrittenByUserId).OfType<Guid>().Distinct().ToList();
            var holders = await db.Users.AsNoTracking().Where(u => holderIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FirstName + " " + u.LastName, ct);

            var steps = clearance.Items.OrderBy(i => i.SignOrder).Select(i =>
            {
                var latest = i.Requests.OrderByDescending(r => r.RequestedAtUtc).FirstOrDefault();
                // The note shown is the one behind the current hold; once the office signs, it is history.
                var held = i.Status == ClearanceItemStatus.OnHold
                    ? i.Requests.Where(r => r.HoldMessage != null).OrderByDescending(r => r.ClosedAtUtc ?? r.RequestedAtUtc).FirstOrDefault()
                    : null;
                return new ProgressStepDto(
                    i.Id, i.SignOrder, i.Office!.Name, i.Status.ToString(), i.SignedByName, ClearanceCommon.Utc(i.SignedAtUtc),
                    i.WaiveReason,
                    i.Status is ClearanceItemStatus.Waiting or ClearanceItemStatus.BeingChecked ? latest?.QueueNo : null,
                    held is null ? null : new ProgressHoldDto(
                        Sees(i.OfficeId) ? held.HoldMessage! : $"The reason is with {i.Office!.Name}.", Day(held.HoldDueDate),
                        held.HoldWrittenByUserId is { } by && holders.TryGetValue(by, out var name) ? name : held.OpenedByName,
                        ClearanceCommon.Utc(held.ClosedAtUtc)));
            }).ToList();

            var posted = await db.Deficiencies.AsNoTracking().Include(d => d.Office)
                .Where(d => d.StudentRegistrationId == reg.Id && d.SemesterId == semesterId)
                .ToListAsync(ct);
            var deficiencies = posted
                .OrderByDescending(d => d.IsOpen).ThenBy(d => d.DueDate ?? DateOnly.MaxValue).ThenBy(d => d.CreatedAtUtc)
                .Select(d => Sees(d.OfficeId)
                    ? new ProgressDeficiencyDto(
                        d.Id, d.Office!.Name, d.Category, d.Details, d.Amount, Day(d.DueDate), d.HowToSettle,
                        d.Status.ToString(), d.ProofNote, d.ReviewRemarks, ClearanceCommon.Utc(d.CreatedAtUtc)!,
                        ClearanceCommon.Utc(d.ResolvedAtUtc), d.IsOpen, d.Source == DeficiencySource.Hold)
                    : new ProgressDeficiencyDto(
                        d.Id, d.Office!.Name, d.Category, $"The details are with {d.Office.Name}.", null, Day(d.DueDate), null,
                        d.Status.ToString(), null, null, ClearanceCommon.Utc(d.CreatedAtUtc)!,
                        ClearanceCommon.Utc(d.ResolvedAtUtc), d.IsOpen, d.Source == DeficiencySource.Hold))
                .ToList();

            var certificate = await db.ClearanceCertificates.AsNoTracking()
                .Where(x => x.ClearanceId == clearance.Id)
                .Select(x => new { x.Id, x.ReferenceNo, x.IssuedAtUtc, revoked = x.RevokedAtUtc != null, x.RevokeReason })
                .FirstOrDefaultAsync(ct);

            return Results.Ok(new
            {
                clearanceId = clearance.Id,
                student = new
                {
                    name = $"{reg.LastName}, {reg.FirstName}",
                    studentNumber = reg.OfficialStudentNumber ?? reg.StudentNumber,
                    program = reg.Program.ToString(),
                    yearLevel = reg.YearLevel
                },
                status = clearance.Status.ToString(),
                // True when some office's notes were left out for this viewer.
                notesLimited = clearance.Items.Any(i => !Sees(i.OfficeId)) || posted.Any(d => !Sees(d.OfficeId)),
                isLate = clearance.IsLate || (clearance.Status != ClearanceStatus.FullyCleared && ClearanceCommon.Today > clearance.Period.CloseDate),
                requestedAtUtc = ClearanceCommon.Utc(clearance.RequestedAtUtc),
                completedAtUtc = ClearanceCommon.Utc(clearance.CompletedAtUtc),
                declineReason = clearance.DeclineReason,
                closeDate = clearance.Period.CloseDate.ToString("yyyy-MM-dd"),
                signed = clearance.Items.Count(i => i.IsDone),
                total = clearance.Items.Count,
                toDo = ToDo(clearance, steps, deficiencies),
                steps,
                deficiencies,
                certificate = certificate is null ? null : new
                {
                    certificate.Id, certificate.ReferenceNo, issuedAtUtc = ClearanceCommon.Utc(certificate.IssuedAtUtc),
                    certificate.revoked, certificate.RevokeReason
                }
            });
        }

        /// <summary>
        /// What is left, in order: the request itself, each unsigned office in signing order (a hold
        /// first says what to settle), then each open deficiency with where and how to settle it.
        /// </summary>
        private static List<ProgressToDoDto> ToDo(
            Domain.Clearance clearance, List<ProgressStepDto> steps, List<ProgressDeficiencyDto> deficiencies)
        {
            var list = new List<ProgressToDoDto>();
            switch (clearance.Status)
            {
                case ClearanceStatus.Requested:
                    list.Add(new("request", null, "Wait for the Academic Head to approve the clearance request.", null));
                    break;
                case ClearanceStatus.Declined:
                    list.Add(new("declined", null,
                        "The clearance request was declined" + (string.IsNullOrWhiteSpace(clearance.DeclineReason) ? "." : $": {clearance.DeclineReason}")
                        + " The student can request again.", null));
                    return list;
                case ClearanceStatus.FullyCleared:
                    return list;
            }

            if (clearance.Status == ClearanceStatus.Open)
            {
                string? previous = null;
                foreach (var s in steps)
                {
                    if (s.Status is nameof(ClearanceItemStatus.Signed) or nameof(ClearanceItemStatus.Waived))
                    {
                        previous = s.Office;
                        continue;
                    }
                    list.Add(s.Status switch
                    {
                        nameof(ClearanceItemStatus.OnHold) => new("held", s.Office,
                            $"Settle what {s.Office} held" + (s.Hold is null ? "." : $": {Sentence(s.Hold.Message)}") + " Then request the signature again.",
                            s.Hold?.DueDate),
                        nameof(ClearanceItemStatus.Waiting) => new("waiting", s.Office,
                            $"Wait for {s.Office} to sign" + (s.QueueNo is { } q ? $" (queue number {q})." : "."), null),
                        nameof(ClearanceItemStatus.BeingChecked) => new("checking", s.Office,
                            $"{s.Office} is checking the clearance now.", null),
                        nameof(ClearanceItemStatus.Ready) => new("request", s.Office,
                            $"Request {s.Office}'s signature.", null),
                        _ => new("locked", s.Office,
                            $"Get {s.Office}'s signature" + (previous is null ? "." : $" after {previous} signs."), null)
                    });
                    previous = s.Office;
                }
            }

            // A held office's step already says what to settle; the deficiency its hold raised is not repeated.
            var heldOffices = steps.Where(s => s.Status == nameof(ClearanceItemStatus.OnHold)).Select(s => s.Office).ToHashSet();
            foreach (var d in deficiencies.Where(d => d.IsOpen && !(d.FromHold && heldOffices.Contains(d.Office))))
            {
                var amount = d.Amount is { } a ? $" ₱{a:N2}" : "";
                list.Add(d.Status == nameof(DeficiencyStatus.ProofSubmitted)
                    ? new("proof", d.Office, $"{d.Office} is checking the proof sent for {d.Category}{amount}.", d.DueDate)
                    : d.FromHold
                        // Raised from a hold note: the note itself says what to settle.
                        ? new("deficiency", d.Office,
                            $"Settle what {d.Office} held: {Sentence(string.IsNullOrWhiteSpace(d.Details) ? d.Category : d.Details)}"
                            + (string.IsNullOrWhiteSpace(d.HowToSettle) ? "" : $" {Sentence(d.HowToSettle)}"),
                            d.DueDate)
                        : new("deficiency", d.Office,
                            $"Settle {d.Category}{amount} at {d.Office}" + (string.IsNullOrWhiteSpace(d.HowToSettle) ? "." : $": {Sentence(d.HowToSettle)}"),
                            d.DueDate));
            }
            return list;
        }

        /// <summary>Office text, trimmed and ending in a full stop, so joined notes read as sentences.</summary>
        private static string Sentence(string text)
        {
            var t = text.Trim();
            return t.Length == 0 || ".!?".Contains(t[^1]) ? t : t + ".";
        }
    }
}
