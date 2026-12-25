using System.Security.Claims;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Clearance
{
    public record OverviewItemDto(Guid Id, string Office, string Status, string? SignedBy, string? WaiveReason);

    public record OverviewDeficiencyDto(string Office, string Category, decimal? Amount);

    public record OverviewCertificateDto(Guid Id, string ReferenceNo, string? IssuedAtUtc, bool Revoked, string? RevokeReason);

    public record OverviewRowDto(
        Guid Id, string StudentNumber, string Name, string Program, string? Type, string Status, bool IsLate, int Signed, int Total,
        string? CurrentOffice, string? CurrentStatus, List<OverviewDeficiencyDto> OpenDeficiencies,
        List<OverviewItemDto> Items, OverviewCertificateDto? Certificate);

    /// <summary>
    /// Vertical slice: every clearance of a term with where it stands and what is still open
    /// (CLR-16/17), for the signatory offices and enrollment staff. Any term can be chosen, not only
    /// the active one, so enrollment staff still see last term's clearances after the next term
    /// starts (INT-06). Exports to Excel (SH-08).
    /// </summary>
    public static class ClearanceOverviewEndpoints
    {
        public static IEndpointRouteBuilder MapClearanceOverview(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/clearance/staff/overview")
                .RequireAuthorization(policy => policy.RequireRole(ClearanceCommon.StaffRoles));
            group.MapGet("", OverviewAsync);
            group.MapGet("export", ExportAsync);
            return app;
        }

        private sealed record Overview(Semester? Semester, List<ClearancePeriod> Periods, List<OverviewRowDto> Rows, List<Domain.Clearance> Clearances,
            List<Deficiency> OpenDeficiencies);

        /// <summary>The chosen term (or the active one), its clearances, filtered.</summary>
        private static async Task<Overview> LoadAsync(Guid? semesterId, string? status, string? q, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var semester = semesterId is { } id
                ? await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct)
                : await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            if (semester is null) return new Overview(null, [], [], [], []);
            // An amount is one office's business: other offices see the open item, not what is owed.
            var visible = await ClearanceCommon.NotesVisibleAsync(db, principal, ct);

            var periods = await ClearanceCommon.PeriodsAsync(db, semester.Id, ct);
            var periodIds = periods.Select(p => p.Id).ToList();
            var closes = periods.ToDictionary(p => p.Id, p => p.CloseDate);
            var today = ClearanceCommon.Today;
            var clearances = periods.Count == 0 ? [] : await db.Clearances.AsNoTracking()
                .Include(c => c.StudentRegistration)
                .Include(c => c.Items).ThenInclude(i => i.Office)
                .Where(c => periodIds.Contains(c.PeriodId))
                .AsSplitQuery()
                .ToListAsync(ct);
            var clearanceIds = clearances.Select(c => c.Id).ToList();
            var certs = await db.ClearanceCertificates.AsNoTracking()
                .Where(x => clearanceIds.Contains(x.ClearanceId)).ToDictionaryAsync(x => x.ClearanceId, ct);
            var open = await db.Deficiencies.AsNoTracking().Include(d => d.Office)
                .Where(d => d.SemesterId == semester.Id && (d.Status == DeficiencyStatus.Open || d.Status == DeficiencyStatus.ProofSubmitted))
                .ToListAsync(ct);

            var term = (q ?? string.Empty).Trim();
            var rows = clearances.Select(c =>
            {
                var reg = c.StudentRegistration!;
                var next = c.Items.Where(i => !i.IsDone).OrderBy(i => i.SignOrder).FirstOrDefault();
                certs.TryGetValue(c.Id, out var cert);
                return new OverviewRowDto(
                    c.Id,
                    reg.OfficialStudentNumber ?? reg.StudentNumber,
                    $"{reg.LastName}, {reg.FirstName}",
                    reg.Program.ToString(),
                    ClearanceCommon.TypeLabel(periods, c.PeriodId),
                    c.Status.ToString(),
                    c.Status != ClearanceStatus.FullyCleared && today > closes[c.PeriodId],
                    c.Items.Count(i => i.IsDone),
                    c.Items.Count,
                    c.Status == ClearanceStatus.Open ? next?.Office?.Name : null,
                    c.Status == ClearanceStatus.Open ? next?.Status.ToString() : null,
                    open.Where(d => d.StudentRegistrationId == reg.Id)
                        .Select(d => new OverviewDeficiencyDto(d.Office!.Name, d.Category, visible(d.OfficeId) ? d.Amount : null)).ToList(),
                    c.Items.OrderBy(i => i.SignOrder)
                        .Select(i => new OverviewItemDto(i.Id, i.Office!.Name, i.Status.ToString(), i.SignedByName, i.WaiveReason)).ToList(),
                    cert is null ? null : new OverviewCertificateDto(cert.Id, cert.ReferenceNo, ClearanceCommon.Utc(cert.IssuedAtUtc),
                        cert.RevokedAtUtc is not null, cert.RevokeReason));
            })
            .Where(r => string.IsNullOrEmpty(status) || status == "All" || r.Status == status
                || (status == "Late" && r.IsLate) || (status == "WithDeficiencies" && r.OpenDeficiencies.Count > 0))
            .Where(r => term.Length == 0 || r.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || r.StudentNumber.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.Name).ThenBy(r => r.Type)
            .ToList();

            return new Overview(semester, periods, rows, clearances, open);
        }

        // GET /api/clearance/staff/overview?semesterId=&status=&q=
        private static async Task<IResult> OverviewAsync(Guid? semesterId, string? status, string? q, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var o = await LoadAsync(semesterId, status, q, principal, db, ct);
            var semesters = await db.Semesters.AsNoTracking()
                .Where(s => s.IsActive || db.ClearancePeriods.Any(p => p.SemesterId == s.Id))
                .OrderByDescending(s => s.StartDate)
                .Select(s => new { id = s.Id, name = s.Name, isActive = s.IsActive })
                .ToListAsync(ct);
            if (o.Semester is null) return Results.Ok(new { semesters, rows = Array.Empty<object>() });

            // CLR-17: pending items by office and the most common deficiencies.
            var pendingByOffice = o.Clearances.Where(c => c.Status == ClearanceStatus.Open)
                .Select(c => c.Items.Where(i => !i.IsDone).OrderBy(i => i.SignOrder).FirstOrDefault())
                .Where(i => i is not null).GroupBy(i => i!.Office!.Name)
                .Select(g => new { office = g.Key, count = g.Count() }).OrderByDescending(x => x.count).ToList();
            var common = o.OpenDeficiencies.GroupBy(d => d.Category).Select(g => new { category = g.Key, count = g.Count() })
                .OrderByDescending(x => x.count).Take(5).ToList();

            return Results.Ok(new
            {
                semesterId = o.Semester.Id,
                semester = o.Semester.Name,
                isActiveTerm = o.Semester.IsActive,
                semesters,
                periodSet = o.Periods.Count > 0,
                counts = new
                {
                    requested = o.Clearances.Count(c => c.Status == ClearanceStatus.Requested),
                    open = o.Clearances.Count(c => c.Status == ClearanceStatus.Open),
                    fullyCleared = o.Clearances.Count(c => c.Status == ClearanceStatus.FullyCleared),
                    declined = o.Clearances.Count(c => c.Status == ClearanceStatus.Declined)
                },
                pendingByOffice,
                commonDeficiencies = common,
                averageDaysToClear = AverageDaysToClear(o.Clearances),
                rows = o.Rows
            });
        }

        private static double? AverageDaysToClear(List<Domain.Clearance> clearances)
        {
            var cleared = clearances.Where(c => c.Status == ClearanceStatus.FullyCleared && c.CompletedAtUtc is not null && c.DecidedAtUtc is not null).ToList();
            return cleared.Count == 0 ? null : Math.Round(cleared.Average(c => (c.CompletedAtUtc!.Value - c.DecidedAtUtc!.Value).TotalDays), 1);
        }

        // GET /api/clearance/staff/overview/export?semesterId=&status=&q= — the same rows as Excel (SH-08).
        private static async Task<IResult> ExportAsync(Guid? semesterId, string? status, string? q, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var o = await LoadAsync(semesterId, status, q, principal, db, ct);
            if (o.Semester is null) return Results.Conflict(new { message = "There is no term to export." });

            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("Clearances");
            string[] head = ["Student no.", "Name", "Program", "Status", "Late", "Signed", "Now at", "Open deficiencies", "Certificate", "Clearance"];
            for (var i = 0; i < head.Length; i++) sheet.Cell(1, i + 1).Value = head[i];
            var r = 2;
            foreach (var row in o.Rows)
            {
                sheet.Cell(r, 1).Value = row.StudentNumber;
                sheet.Cell(r, 2).Value = row.Name;
                sheet.Cell(r, 3).Value = row.Program;
                sheet.Cell(r, 4).Value = row.Status == nameof(ClearanceStatus.FullyCleared) ? "Fully Cleared" : row.Status;
                sheet.Cell(r, 5).Value = row.IsLate ? "Yes" : "";
                sheet.Cell(r, 6).Value = row.Total == 0 ? "" : $"{row.Signed} / {row.Total}";
                sheet.Cell(r, 7).Value = row.CurrentOffice ?? "";
                sheet.Cell(r, 8).Value = string.Join("; ", row.OpenDeficiencies.Select(d =>
                    $"{d.Office}: {d.Category}{(d.Amount is { } a ? $" (PHP {a:N2})" : "")}"));
                sheet.Cell(r, 9).Value = row.Certificate is null ? "" : row.Certificate.Revoked ? $"{row.Certificate.ReferenceNo} (revoked)" : row.Certificate.ReferenceNo;
                sheet.Cell(r, 10).Value = row.Type ?? o.Periods[0].ClearanceType!.Name;
                r++;
            }
            Style(sheet, head.Length);

            var summary = book.AddWorksheet("Summary");
            summary.Cell(1, 1).Value = "Term";
            summary.Cell(1, 2).Value = o.Semester.Name;
            summary.Cell(2, 1).Value = "Clearance period";
            summary.Cell(2, 2).Value = o.Periods.Count == 0 ? "Not set" : string.Join("; ", o.Periods.Select(p =>
                $"{(o.Periods.Count > 1 ? $"{p.ClearanceType!.Name}: " : "")}{p.OpenDate:MMM d, yyyy} – {p.CloseDate:MMM d, yyyy}"));
            summary.Cell(3, 1).Value = "Average days to clear";
            summary.Cell(3, 2).Value = AverageDaysToClear(o.Clearances)?.ToString("0.0") ?? "—";
            summary.Cell(5, 1).Value = "Waiting at office";
            summary.Cell(5, 2).Value = "Students";
            var line = 6;
            foreach (var g in o.Clearances.Where(c => c.Status == ClearanceStatus.Open)
                .Select(c => c.Items.Where(i => !i.IsDone).OrderBy(i => i.SignOrder).FirstOrDefault())
                .Where(i => i is not null).GroupBy(i => i!.Office!.Name).OrderByDescending(g => g.Count()))
            {
                summary.Cell(line, 1).Value = g.Key;
                summary.Cell(line, 2).Value = g.Count();
                line++;
            }
            line++;
            summary.Cell(line, 1).Value = "Deficiency";
            summary.Cell(line, 2).Value = "Open";
            foreach (var g in o.OpenDeficiencies.GroupBy(d => d.Category).OrderByDescending(g => g.Count()))
            {
                line++;
                summary.Cell(line, 1).Value = g.Key;
                summary.Cell(line, 2).Value = g.Count();
            }
            summary.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            book.SaveAs(stream);
            var name = $"clearance-{o.Semester.Name.Replace(' ', '-')}-{InstitutionClock.Today:yyyyMMdd}.xlsx";
            return Results.File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
        }

        private static void Style(IXLWorksheet sheet, int columns)
        {
            var header = sheet.Range(1, 1, 1, columns);
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#003399");
            header.Style.Font.FontColor = XLColor.White;
            sheet.SheetView.FreezeRows(1);
            sheet.Columns().AdjustToContents();
        }
    }
}
