using System.Globalization;
using System.Security.Claims;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Clearance
{
    public record ImportRejectedRow(int Row, string StudentNumber, string Reason);

    /// <summary>
    /// Vertical slice: an office posts many deficiencies at once from an Excel file and sees which rows
    /// were rejected and why (CLR-06). A preview runs every check without saving; the import then posts
    /// the good rows exactly as one-by-one posting would (audit entry and notice per deficiency).
    /// <para>Columns: Student No. · Type · Details · Amount · Due date · How to settle.</para>
    /// </summary>
    public static class ClearanceDeficiencyImport
    {
        public const int MaxRows = 2000;
        private static readonly string[] Headers = ["Student No.", "Type", "Details", "Amount", "Due date", "How to settle"];

        public static IEndpointRouteBuilder MapClearanceDeficiencyImport(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/clearance/staff/deficiencies")
                .RequireAuthorization(policy => policy.RequireRole(ClearanceCommon.StaffRoles));
            group.MapGet("import-template", Template);
            group.MapPost("import", ImportAsync).DisableAntiforgery();
            return app;
        }

        // GET .../import-template — an empty workbook with the expected columns and one example row.
        private static IResult Template()
        {
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("Deficiencies");
            for (var i = 0; i < Headers.Length; i++) sheet.Cell(1, i + 1).Value = Headers[i];
            sheet.Cell(2, 1).Value = "2026-000123";
            sheet.Cell(2, 2).Value = "Unpaid balance";
            sheet.Cell(2, 3).Value = "Remaining tuition for this term";
            sheet.Cell(2, 4).Value = 1500;
            sheet.Cell(2, 5).Value = InstitutionClock.Today.AddDays(7).ToDateTime(TimeOnly.MinValue);
            sheet.Cell(2, 5).Style.DateFormat.Format = "yyyy-mm-dd";
            sheet.Cell(2, 6).Value = "Pay at the Cashier's window";
            var head = sheet.Range(1, 1, 1, Headers.Length);
            head.Style.Font.Bold = true;
            head.Style.Fill.BackgroundColor = XLColor.FromHtml("#003399");
            head.Style.Font.FontColor = XLColor.White;
            sheet.Columns().AdjustToContents();
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return Results.File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "deficiency-import-template.xlsx");
        }

        private sealed record Parsed(int Row, string StudentNumber, string Category, string Details, decimal? Amount, DateOnly? Due, string? HowToSettle);

        // POST .../import (multipart: officeId, file, preview) — CLR-06.
        private static async Task<IResult> ImportAsync(
            [FromForm] Guid officeId, IFormFile? file, [FromForm] bool preview,
            ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var userId = ClearanceCommon.UserId(principal)!.Value;
            if (!await ClearanceCommon.ActsForAsync(db, userId, officeId, ct)) return Results.Forbid();
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            if (semester is null) return Results.Conflict(new { message = "There is no active term." });
            if (file is null || file.Length == 0) return Results.BadRequest(new { message = "Choose the Excel file to import." });
            if (file.Length > 5 * 1024 * 1024) return Results.BadRequest(new { message = "The file is larger than 5 MB." });

            List<Parsed> rows;
            var rejected = new List<ImportRejectedRow>();
            try
            {
                await using var stream = file.OpenReadStream();
                using var book = new XLWorkbook(stream);
                rows = Read(book.Worksheets.First(), rejected);
            }
            catch (Exception)
            {
                return Results.BadRequest(new { message = "That file could not be read as an Excel workbook (.xlsx)." });
            }
            if (rows.Count + rejected.Count == 0) return Results.BadRequest(new { message = "The file has no rows under the header." });
            if (rows.Count + rejected.Count > MaxRows) return Results.BadRequest(new { message = $"Import at most {MaxRows} rows at a time." });

            // Student numbers → confirmed registrations, preferring the active term's record.
            var numbers = rows.Select(r => r.StudentNumber).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var candidates = await db.StudentRegistrations.AsNoTracking()
                .Where(r => r.Status == RegistrationStatus.Confirmed
                    && (numbers.Contains(r.StudentNumber) || (r.OfficialStudentNumber != null && numbers.Contains(r.OfficialStudentNumber))))
                .ToListAsync(ct);
            StudentRegistration? Find(string number) => candidates
                .Where(r => string.Equals(r.OfficialStudentNumber, number, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(r.StudentNumber, number, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.SemesterId == semester.Id).ThenByDescending(r => r.CreatedAtUtc)
                .FirstOrDefault();

            var regIds = candidates.Select(r => r.Id).ToList();
            var alreadyOpen = await db.Deficiencies.AsNoTracking()
                .Where(d => d.OfficeId == officeId && d.SemesterId == semester.Id && regIds.Contains(d.StudentRegistrationId)
                    && (d.Status == DeficiencyStatus.Open || d.Status == DeficiencyStatus.ProofSubmitted))
                .Select(d => new { d.StudentRegistrationId, d.Category })
                .ToListAsync(ct);
            var seen = alreadyOpen.Select(d => (d.StudentRegistrationId, d.Category.ToUpperInvariant())).ToHashSet();

            var accepted = new List<(Parsed Row, StudentRegistration Reg)>();
            foreach (var row in rows)
            {
                var reg = Find(row.StudentNumber);
                if (reg is null) { rejected.Add(new(row.Row, row.StudentNumber, "No confirmed student has this number.")); continue; }
                if (reg.UserId == userId) { rejected.Add(new(row.Row, row.StudentNumber, "You cannot post a deficiency on your own record.")); continue; }
                if (!seen.Add((reg.Id, row.Category.ToUpperInvariant())))
                {
                    rejected.Add(new(row.Row, row.StudentNumber, $"This student already has an open \"{row.Category}\" at this office (or it appears twice in the file)."));
                    continue;
                }
                accepted.Add((row, reg));
            }
            rejected.Sort((a, b) => a.Row.CompareTo(b.Row));

            if (preview || accepted.Count == 0)
            {
                return Results.Ok(new
                {
                    preview = true,
                    accepted = accepted.Count,
                    rejected,
                    message = accepted.Count == 0 ? "No row can be imported." : $"{accepted.Count} row(s) ready to import, {rejected.Count} rejected."
                });
            }

            var office = await db.ClearanceOffices.AsNoTracking().FirstAsync(o => o.Id == officeId, ct);
            foreach (var (row, reg) in accepted)
            {
                var deficiency = new Deficiency
                {
                    StudentRegistrationId = reg.Id,
                    OfficeId = office.Id,
                    SemesterId = semester.Id,
                    Category = row.Category,
                    Details = row.Details,
                    Amount = row.Amount,
                    DueDate = row.Due,
                    HowToSettle = row.HowToSettle,
                    CreatedByUserId = userId
                };
                db.Deficiencies.Add(deficiency);
                audit.Record(AuditAction.DeficiencyPosted,
                    $"{office.Name} imported \"{deficiency.Category}\" for {reg.FullName}{(deficiency.Amount is { } a ? $" (₱{a:N2})" : string.Empty)}: {deficiency.Details}",
                    nameof(Deficiency), deficiency.Id.ToString());
                if (reg.UserId is { } u)
                {
                    notifier.Notify(u, NotificationKind.Clearance, $"Deficiency from the {office.Name}", $"{deficiency.Category}: {deficiency.Details}", "/clearance");
                }
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new
            {
                preview = false,
                accepted = accepted.Count,
                rejected,
                message = $"Imported {accepted.Count} deficiency(ies)." + (rejected.Count > 0 ? $" {rejected.Count} row(s) rejected." : string.Empty)
            });
        }

        /// <summary>Reads the sheet under its header row; rows with an unusable value go to <paramref name="rejected"/>.</summary>
        private static List<Parsed> Read(IXLWorksheet sheet, List<ImportRejectedRow> rejected)
        {
            var used = sheet.RangeUsed();
            if (used is null) return [];

            // Find columns by header name, so extra or reordered columns still work.
            var headerRow = used.FirstRow();
            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var cell in headerRow.Cells())
            {
                var name = cell.GetString().Trim().TrimEnd('.').Replace(".", string.Empty);
                if (name.Length > 0) columns.TryAdd(name, cell.Address.ColumnNumber);
            }
            int? Col(params string[] names) => names.Select(n => columns.TryGetValue(n, out var c) ? c : (int?)null).FirstOrDefault(c => c is not null);
            var number = Col("Student No", "Student Number", "Student ID");
            var type = Col("Type", "Category", "Deficiency");
            var details = Col("Details", "Description");
            var amount = Col("Amount");
            var due = Col("Due date", "Due");
            var how = Col("How to settle", "Settle");
            if (number is null || type is null || details is null)
            {
                rejected.Add(new(1, string.Empty, "The header must include Student No., Type and Details."));
                return [];
            }

            var result = new List<Parsed>();
            foreach (var row in used.RowsUsed().Skip(1))
            {
                var r = row.RowNumber();
                string Text(int? c) => c is null ? string.Empty : sheet.Cell(r, c.Value).GetFormattedString().Trim();
                var studentNumber = Text(number);
                var category = Text(type);
                var text = Text(details);
                if (studentNumber.Length == 0 && category.Length == 0 && text.Length == 0) continue;
                if (studentNumber.Length == 0) { rejected.Add(new(r, studentNumber, "Student No. is empty.")); continue; }
                if (category.Length == 0) { rejected.Add(new(r, studentNumber, "Type is empty.")); continue; }
                if (text.Length < 3) { rejected.Add(new(r, studentNumber, "Details are empty or too short.")); continue; }

                decimal? money = null;
                if (amount is not null && !sheet.Cell(r, amount.Value).IsEmpty())
                {
                    var cell = sheet.Cell(r, amount.Value);
                    if (cell.DataType == XLDataType.Number) money = (decimal)cell.GetDouble();
                    else if (decimal.TryParse(cell.GetString().Replace("₱", "").Replace("PHP", "", StringComparison.OrdinalIgnoreCase).Replace(",", "").Trim(),
                                 NumberStyles.Number, CultureInfo.InvariantCulture, out var m)) money = m;
                    else { rejected.Add(new(r, studentNumber, "Amount is not a number.")); continue; }
                    if (money < 0) { rejected.Add(new(r, studentNumber, "Amount cannot be negative.")); continue; }
                }

                DateOnly? dueDate = null;
                if (due is not null && !sheet.Cell(r, due.Value).IsEmpty())
                {
                    var cell = sheet.Cell(r, due.Value);
                    if (cell.DataType == XLDataType.DateTime) dueDate = DateOnly.FromDateTime(cell.GetDateTime());
                    else if (DateOnly.TryParseExact(cell.GetString().Trim(), ["yyyy-MM-dd", "M/d/yyyy", "MM/dd/yyyy"],
                                 CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) dueDate = d;
                    else { rejected.Add(new(r, studentNumber, "Due date is not a date (use yyyy-mm-dd).")); continue; }
                }

                var settle = Text(how);
                result.Add(new Parsed(r, studentNumber,
                    category.Length > 100 ? category[..100] : category,
                    text.Length > 2000 ? text[..2000] : text,
                    money, dueDate, settle.Length == 0 ? null : settle));
            }
            return result;
        }
    }
}
