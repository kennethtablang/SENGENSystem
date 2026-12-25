using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Ojt;

namespace SENGENSystem.Server.Features.Clearance
{
    /// <summary>
    /// Rules every clearance endpoint shares: who acts for which office today, the fixed signing
    /// order (BR-C9), what counts as an open deficiency (BR-C3), and how a queue number is drawn.
    /// </summary>
    internal static class ClearanceCommon
    {
        /// <summary>Roles that can sit in a signatory office. Students never do (BR-C4).</summary>
        public static readonly string[] StaffRoles =
        [
            nameof(UserRole.Cashier), nameof(UserRole.AdmissionOfficer), nameof(UserRole.Registrar),
            nameof(UserRole.AcademicHead), nameof(UserRole.SchoolAdmin)
        ];

        public static Guid? UserId(ClaimsPrincipal principal)
        {
            var value = principal.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            return Guid.TryParse(value, out var id) ? id : null;
        }

        public static string? Utc(DateTime? value) =>
            value is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Utc).ToString("o") : null;

        public static DateOnly Today => InstitutionClock.Today;

        /// <summary>The active offices this user may act for today (CLR-02, CLR-09).</summary>
        public static async Task<List<ClearanceOffice>> OfficesForAsync(AppDbContext db, Guid userId, CancellationToken ct)
        {
            var today = Today;
            var rows = await db.ClearanceSignatories.AsNoTracking()
                .Include(s => s.Office)
                .Where(s => s.UserId == userId && s.Office!.IsActive)
                .ToListAsync(ct);
            return rows.Where(s => s.IsValidOn(today)).Select(s => s.Office!)
                .DistinctBy(o => o.Id).OrderBy(o => o.SignOrder).ToList();
        }

        public static async Task<bool> ActsForAsync(AppDbContext db, Guid userId, Guid officeId, CancellationToken ct) =>
            (await OfficesForAsync(db, userId, ct)).Any(o => o.Id == officeId);

        /// <summary>
        /// Whose clearance notes this person may read: the Academic Head, School Admin and Super Admin every office's;
        /// a signatory only the offices they sign for. The rest see that an item exists, not its details, amount or proof.
        /// Used by every page that shows notes (Clearance status, its export, the Signing queue).
        /// </summary>
        public static async Task<Func<Guid, bool>> NotesVisibleAsync(AppDbContext db, ClaimsPrincipal principal, CancellationToken ct)
        {
            if (principal.IsInRole(nameof(UserRole.AcademicHead)) || principal.IsInRole(nameof(UserRole.SchoolAdmin))
                || principal.IsInRole(nameof(UserRole.SuperAdmin)))
            {
                return _ => true;
            }
            var mine = UserId(principal) is { } me
                ? (await OfficesForAsync(db, me, ct)).Select(o => o.Id).ToHashSet()
                : [];
            return mine.Contains;
        }

        /// <summary>The term's periods, one per clearance type: the semester clearance first, then by name.</summary>
        public static async Task<List<ClearancePeriod>> PeriodsAsync(AppDbContext db, Guid semesterId, CancellationToken ct) =>
            (await db.ClearancePeriods.AsNoTracking().Include(p => p.ClearanceType).Include(p => p.Semester).Where(p => p.SemesterId == semesterId).ToListAsync(ct))
                .OrderBy(p => p.ClearanceTypeId == ClearanceType.DefaultId ? 0 : 1).ThenBy(p => p.ClearanceType!.Name).ToList();

        /// <summary>
        /// The term's periods, then those of earlier terms that still have unfinished clearances. A
        /// clearance left unsigned stays open (BR-C7), so it must not vanish when the next term starts.
        /// </summary>
        public static async Task<List<ClearancePeriod>> WorkingPeriodsAsync(AppDbContext db, Guid semesterId, CancellationToken ct)
        {
            var earlier = await db.ClearancePeriods.AsNoTracking().Include(p => p.ClearanceType).Include(p => p.Semester)
                .Where(p => p.SemesterId != semesterId && db.Clearances.Any(c => c.PeriodId == p.Id
                    && (c.Status == ClearanceStatus.Open || c.Status == ClearanceStatus.Requested)))
                .OrderByDescending(p => p.CloseDate).ToListAsync(ct);
            return [.. await PeriodsAsync(db, semesterId, ct), .. earlier];
        }

        /// <summary>
        /// What sets a clearance apart from the term's usual one: its type when the term has several,
        /// and its term when that is not the active one. Null for the usual one, so a school with only
        /// the semester clearance never sees the word "type".
        /// </summary>
        public static string? TypeLabel(IReadOnlyCollection<ClearancePeriod> periods, Guid periodId)
        {
            if (periods.FirstOrDefault(p => p.Id == periodId) is not { } period) return null;
            var earlier = period.Semester is { IsActive: false };
            var several = periods.Count(p => p.SemesterId == period.SemesterId) > 1;
            var type = several || (earlier && period.ClearanceTypeId != ClearanceType.DefaultId) ? period.ClearanceType?.Name : null;
            var term = earlier ? period.Semester!.Name : null;
            return type is null ? term : term is null ? type : $"{type}, {term}";
        }

        /// <summary>Open = not yet settled. Proof waiting to be checked still counts as open (BR-C3).</summary>
        public static IQueryable<Deficiency> OpenDeficiencies(AppDbContext db, Guid registrationId, Guid semesterId) =>
            db.Deficiencies.Where(d => d.StudentRegistrationId == registrationId && d.SemesterId == semesterId
                && (d.Status == DeficiencyStatus.Open || d.Status == DeficiencyStatus.ProofSubmitted));

        /// <summary>
        /// Re-derives which item is next (BR-C9): the first unfinished item becomes Ready if it was
        /// Locked, and every later unfinished item is Locked. Queue states are left alone.
        /// </summary>
        public static void Recompute(Domain.Clearance clearance)
        {
            var current = true;
            foreach (var item in clearance.Items.OrderBy(i => i.SignOrder))
            {
                if (item.IsDone) continue;
                if (current)
                {
                    if (item.Status == ClearanceItemStatus.Locked) item.Status = ClearanceItemStatus.Ready;
                    current = false;
                }
                else if (item.Status is not ClearanceItemStatus.Locked)
                {
                    item.Status = ClearanceItemStatus.Locked;
                }
            }
        }

        /// <summary>
        /// Draws the next queue number for an office in a period (CLR-22) under an application lock,
        /// so two students requesting at the same instant cannot get the same number.
        /// </summary>
        public static async Task<int> NextQueueNoAsync(AppDbContext db, Guid officeId, Guid periodId, CancellationToken ct)
        {
            // Numbered across the term's clearance types: an office has one line, whatever it signs.
            var semesterId = await db.ClearancePeriods.Where(p => p.Id == periodId).Select(p => p.SemesterId).SingleAsync(ct);
            var max = await db.SigningRequests
                .Where(r => r.OfficeId == officeId && db.ClearancePeriods.Any(p => p.Id == r.PeriodId && p.SemesterId == semesterId))
                .Select(r => (int?)r.QueueNo).MaxAsync(ct) ?? 0;
            var staged = db.ChangeTracker.Entries<SigningRequest>()
                .Where(e => e.State == EntityState.Added && e.Entity.OfficeId == officeId && e.Entity.PeriodId == periodId)
                .Select(e => e.Entity.QueueNo).DefaultIfEmpty(0).Max();
            return Math.Max(max, staged) + 1;
        }

        /// <summary>Offices students must pass that nobody can sign for today: everyone stops there.</summary>
        public static Task<List<string>> OfficesWithoutSignatoryAsync(AppDbContext db, CancellationToken ct)
        {
            var today = Today;
            return db.ClearanceOffices.AsNoTracking()
                .Where(o => o.IsActive && db.ClearanceTypeOffices.Any(l => l.OfficeId == o.Id && l.ClearanceType!.IsActive)
                    && !db.ClearanceSignatories.Any(s => s.OfficeId == o.Id && s.User!.IsActive
                        && (s.ValidFrom == null || s.ValidFrom <= today) && (s.ValidTo == null || s.ValidTo >= today)))
                .OrderBy(o => o.SignOrder).Select(o => o.Name).ToListAsync(ct);
        }

        public static string StudentEmail(StudentRegistration r) =>
            !string.IsNullOrWhiteSpace(r.User?.Email) ? r.User!.Email : r.Email;

        /// <summary>
        /// Builds the items for approved clearances (BR-C10). Takes the whole batch, so approving 200 at
        /// once reads the offices once, not 200 times (NFR-03).
        /// </summary>
        public static async Task OpenAsync(AppDbContext db, IReadOnlyCollection<Domain.Clearance> clearances, CancellationToken ct)
        {
            var offices = await db.ClearanceOffices.AsNoTracking().Where(o => o.IsActive).OrderBy(o => o.SignOrder).ToListAsync(ct);
            var periodIds = clearances.Select(c => c.PeriodId).Distinct().ToList();
            var signs = (await db.ClearancePeriods.Where(p => periodIds.Contains(p.Id))
                .SelectMany(p => p.ClearanceType!.Offices, (p, o) => new { p.Id, o.OfficeId }).ToListAsync(ct)).ToLookup(x => x.Id, x => x.OfficeId);
            foreach (var clearance in clearances)
            {
                // Numbered within this clearance, so a type with three offices reads 1, 2, 3.
                var order = 0;
                foreach (var office in offices.Where(o => signs[clearance.PeriodId].Contains(o.Id)))
                {
                    order++;
                    if (clearance.Items.Any(i => i.OfficeId == office.Id)) continue;
                    var item = new ClearanceItem { ClearanceId = clearance.Id, OfficeId = office.Id, SignOrder = order };
                    clearance.Items.Add(item);
                    db.ClearanceItems.Add(item);
                }
                clearance.Status = ClearanceStatus.Open;
                Recompute(clearance);
            }
        }

        public static object ItemDto(ClearanceItem i, ClearanceOffice office, SigningRequest? openRequest, SigningRequest? lastHold, int ahead,
            OutboxEmailStatus? holdEmailStatus) => new
        {
            id = i.Id,
            officeId = office.Id,
            office = office.Name,
            kind = office.Kind.ToString(),
            location = office.Location,
            officeHours = office.OfficeHours,
            signOrder = i.SignOrder,
            status = i.Status.ToString(),
            signedBy = i.SignedByName,
            signedAtUtc = Utc(i.SignedAtUtc),
            waiveReason = i.WaiveReason,
            queueNo = openRequest?.QueueNo,
            ahead = openRequest is null ? (int?)null : ahead,
            hold = i.Status == ClearanceItemStatus.OnHold && lastHold is not null ? new
            {
                message = lastHold.HoldMessage,
                dueDate = lastHold.HoldDueDate?.ToString("yyyy-MM-dd"),
                heldAtUtc = Utc(lastHold.ClosedAtUtc),
                emailStatus = holdEmailStatus?.ToString()
            } : null
        };
    }

    /// <summary>
    /// What a clearance says about an OJT (INT-05, INT-07). An unfinished OJT is a note and holds nothing:
    /// its hours may run past the term, and a held clearance would keep the student from enrolling to finish them.
    /// </summary>
    internal static class ClearanceOjtNote
    {
        /// <summary>The student's OJT if they took an OJT subject in that term, with its hours; null if they did not.</summary>
        public static async Task<(string Status, OjtHoursDto? Hours)?> FindAsync(AppDbContext db, StudentRegistration student, Guid semesterId, CancellationToken ct)
        {
            if (!await OjtCommon.IsEnrolledAsync(db, student.Id, semesterId, ct)) return null;
            if ((await OjtCommon.OneEachAsync(db, [student.Id], ct)).GetValueOrDefault(student.Id) is not { } ojt) return (nameof(OjtStatus.NotStarted), null);
            var cap = (await OjtCommon.RequirementAsync(db, student.Program, semesterId, ct))?.MaxHoursPerDay ?? OjtCommon.FallbackMaxHoursPerDay;
            return (ojt.Status.ToString(), OjtCommon.Hours(ojt, cap));
        }

        /// <summary>The note on the student's own clearance page; null when there is nothing left to finish.</summary>
        public static async Task<string?> ForStudentAsync(AppDbContext db, StudentRegistration student, Guid semesterId, CancellationToken ct)
        {
            if (await FindAsync(db, student, semesterId, ct) is not { } ojt || ojt.Status == nameof(OjtStatus.Completed)) return null;
            var progress = ojt.Hours is { RequiredHours: > 0 } h
                ? $"Your OJT is not finished: {h.ApprovedHours:0.##} of {h.RequiredHours} hours approved, {h.RemainingHours:0.##} remaining."
                : "Your OJT is not finished.";
            return progress + " This does not hold your clearance, but you must finish it before you graduate.";
        }
    }

    /// <summary>Emails of the clearance (CLR-27, CLR-32), queued through the outbox.</summary>
    internal static class ClearanceEmails
    {
        public static (string Subject, string Body) Hold(string studentName, string office, string message, DateOnly? due, string link) =>
            ($"Clearance on hold at the {office}",
             EmailLayout.Wrap(
                 $"<h2>Your clearance is on hold at the {EmailLayout.Escape(office)}</h2>" +
                 $"<p>Hi {EmailLayout.Escape(studentName)},</p>" +
                 "<p>The office checked your papers and needs the following before it can sign:</p>" +
                 $"<blockquote style=\"border-left:3px solid #FFD700;padding-left:10px;white-space:pre-wrap\">{EmailLayout.Escape(message)}</blockquote>" +
                 (due is { } d ? $"<p><strong>Due:</strong> {d:MMMM d, yyyy}</p>" : string.Empty) +
                 "<p>Once settled, request this signature again from your clearance page. You will join the end of the queue.</p>" +
                 $"<p><a href=\"{EmailLayout.Escape(link)}\">Open my clearance</a></p>"));

        public static (string Subject, string Body) Decided(string studentName, bool approved, string? reason, string link) =>
            (approved ? "Your clearance request was approved" : "Your clearance request was declined",
             EmailLayout.Wrap(
                 $"<h2>Clearance request {(approved ? "approved" : "declined")}</h2>" +
                 $"<p>Hi {EmailLayout.Escape(studentName)},</p>" +
                 (approved
                     ? "<p>The Academic Head approved your clearance request. You can now request each signature in order, starting with the Cashier.</p>"
                     : $"<p>The Academic Head declined your clearance request: {EmailLayout.Escape(reason ?? string.Empty)}</p>") +
                 $"<p><a href=\"{EmailLayout.Escape(link)}\">Open my clearance</a></p>"));

        public static (string Subject, string Body) FullyCleared(string studentName, string referenceNo, string link) =>
            ("You are Fully Cleared",
             EmailLayout.Wrap(
                 "<h2>Congratulations — you are Fully Cleared</h2>" +
                 $"<p>Hi {EmailLayout.Escape(studentName)},</p>" +
                 $"<p>The School Admin gave the final approval of your clearance. Certificate reference: <strong>{EmailLayout.Escape(referenceNo)}</strong>.</p>" +
                 $"<p>You can download the certificate from <a href=\"{EmailLayout.Escape(link)}\">your clearance page</a>.</p>"));
    }
}
