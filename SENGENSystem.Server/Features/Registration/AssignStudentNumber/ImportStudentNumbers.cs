using System.Security.Claims;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Documents.Transfer;

namespace SENGENSystem.Server.Features.Registration.AssignStudentNumber
{
    /// <summary>
    /// The records system's own list, loaded instead of typed (FR-SIS-21). A row is tied to a student by SEN-GEN
    /// registration number, or by an exact name only one student has, with the same matching as the checklist import.
    /// <para>
    /// A number is an identity, so nothing is guessed: a similar name, a shared name and a number that disagrees
    /// with the one on file are listed for the officer to settle by hand, and a number on file is never changed.
    /// </para>
    /// </summary>
    public static class ImportStudentNumbers
    {
        private const int MaxNumberLength = 30;
        private const string Ready = "Ready", OnFile = "OnFile", Skipped = "Skipped";

        private sealed record Row(int Number, string Name, string StudentNumber, string? Student, string? RegistrationNumber, string Result, string? Reason);

        private sealed record Accepted(int Index, Guid StudentId, string Number);

        public static IEndpointRouteBuilder MapImportStudentNumbers(this IEndpointRouteBuilder app, string role)
        {
            app.MapGet("/api/registration/student-number/template", Template)
                .RequireAuthorization(p => p.RequireRole(role));
            app.MapPost("/api/registration/student-number/import", ImportAsync).DisableAntiforgery()
                .RequireAuthorization(p => p.RequireRole(role));
            return app;
        }

        private static IResult Template()
        {
            string[] headers = ["Registration No.", "Student Number", "Last Name", "First Name", "Middle Name", "Program"];
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("Student numbers");
            for (var i = 0; i < headers.Length; i++) sheet.Cell(1, i + 1).Value = headers[i];
            var head = sheet.Range(1, 1, 1, headers.Length);
            head.Style.Font.Bold = true;
            head.Style.Fill.BackgroundColor = XLColor.FromHtml("#003399");
            head.Style.Font.FontColor = XLColor.White;
            // Text, or Excel drops the zero a student number starts with.
            sheet.Columns(1, 2).Style.NumberFormat.Format = "@";
            sheet.Columns(1, headers.Length).Width = 20;
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return Results.File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "sengen-student-numbers-template.xlsx");
        }

        // POST /api/registration/student-number/import (multipart: file, preview)
        private static async Task<IResult> ImportAsync(
            IFormFile? file, [FromForm] bool preview, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            if (file is null || file.Length == 0) return Bad("Choose the .xlsx or .csv file to import.");
            if (!ChecklistWorkbookReader.IsSupported(file.FileName))
            {
                return Bad("Only .xlsx workbooks and .csv files are supported. Save older .xls files as .xlsx first.");
            }
            if (file.Length > ChecklistWorkbookReader.MaxFileBytes) return Bad("The file is too large (5 MB max).");

            List<SheetTable> tables;
            try
            {
                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer, ct);
                buffer.Position = 0;
                tables = ChecklistWorkbookReader.Read(buffer, file.FileName);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Bad("The file could not be read. Save it as .xlsx and try again.");
            }

            // The first visible sheet with a student number column and something to match it by.
            var (table, columns) = tables.Where(t => t.IsVisible && t.Rows.Count > 0)
                .Select(t => (Table: t, Columns: ChecklistColumns.Bind(t.Headers, [])))
                .FirstOrDefault(x => Has(x.Columns, ColumnRole.StudentId)
                    && (Has(x.Columns, ColumnRole.RegistrationNumber) || Has(x.Columns, ColumnRole.FullName)
                        || (Has(x.Columns, ColumnRole.LastName) && Has(x.Columns, ColumnRole.FirstName))));
            if (table is null)
            {
                return Bad("No sheet has a Student Number column beside a registration number or a name. Download the template to see the layout.");
            }
            if (table.Rows.Count > ChecklistWorkbookReader.MaxDataRows)
            {
                return Bad($"Import at most {ChecklistWorkbookReader.MaxDataRows} rows at a time.");
            }

            var (matcher, taken) = await ChecklistImportPlanner.LoadStudentsAsync(db, await db.GetActiveSemesterIdAsync(ct), ct);
            var rows = new List<Row>();
            var ready = new List<Accepted>();
            foreach (var line in table.Rows)
            {
                string Value(ColumnRole role) => columns.FirstOrDefault(c => c.Role == role) is { } c ? line.At(c.Index).Text.Trim() : string.Empty;
                var structured = string.Join(' ', new[] { Value(ColumnRole.LastName), Value(ColumnRole.FirstName), Value(ColumnRole.MiddleName) }
                    .Where(s => s.Length > 0));
                var name = structured.Length > 0 ? structured : Value(ColumnRole.FullName);
                var registrationNumber = Value(ColumnRole.RegistrationNumber);
                var number = Value(ColumnRole.StudentId);
                if (name.Length == 0 && registrationNumber.Length == 0 && number.Length == 0) continue;
                if (number.Length == 0)
                {
                    rows.Add(new(line.Number, name, number, null, registrationNumber, Skipped, "The row has no student number."));
                    continue;
                }

                var programs = columns.Where(c => c.Role == ColumnRole.Program)
                    .Select(c => ChecklistColumns.ParseProgram(line.At(c.Index).Text.Trim())).OfType<ProgramTrack>().Distinct().ToList();
                var match = ChecklistImportPlanner.Resolve(matcher, name, registrationNumber, number, programs,
                    ChecklistColumns.ParseStudentType(Value(ColumnRole.StudentType)), null, taken);
                var student = match.Student;
                var (result, reason) = Judge(match, student, number);
                if (result == Ready) ready.Add(new(rows.Count, student!.Id, number));
                rows.Add(new(line.Number, name, number, student?.FullName, student?.StudentNumber ?? registrationNumber, result, reason));
            }
            if (rows.Count == 0) return Bad("The file has no rows under the header.");

            // One number for two students, or two numbers for one: neither row can be trusted. The same row
            // written twice is simply one row.
            void Refuse(IEnumerable<Accepted> these, string reason)
            {
                foreach (var r in these) rows[r.Index] = rows[r.Index] with { Result = Skipped, Reason = reason };
            }
            foreach (var g in ready.GroupBy(r => StudentMatcher.IdKey(r.Number), StringComparer.OrdinalIgnoreCase)
                         .Where(g => g.Select(r => r.StudentId).Distinct().Count() > 1))
            {
                Refuse(g, "The file gives this number to more than one student.");
            }
            foreach (var g in ready.GroupBy(r => r.StudentId)
                         .Where(g => g.Select(r => StudentMatcher.IdKey(r.Number)).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1))
            {
                Refuse(g, "The file gives this student more than one number.");
            }
            var accepted = ready.Where(r => rows[r.Index].Result == Ready).DistinctBy(r => r.StudentId).ToList();

            if (!preview && accepted.Count > 0)
            {
                var ids = accepted.Select(a => a.StudentId).ToList();
                var registrations = await db.StudentRegistrations.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
                var officerId = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (Guid?)null;
                foreach (var one in accepted)
                {
                    AssignStudentNumberEndpoints.Assign(registrations[one.StudentId], one.Number, officerId, audit);
                }
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    return Results.Conflict(new { message = "Student numbers were being recorded at the same time, so nothing was saved. Try again." });
                }
            }

            var skipped = rows.Count(r => r.Result == Skipped);
            return Results.Ok(new
            {
                preview,
                ready = accepted.Count,
                onFile = rows.Count(r => r.Result == OnFile),
                skipped,
                rows,
                message = preview
                    ? $"{accepted.Count} number(s) ready to record, {skipped} row(s) need checking."
                    : $"Recorded {accepted.Count} student number(s)." + (skipped > 0 ? $" {skipped} row(s) were skipped." : string.Empty)
            });
        }

        private static (string Result, string? Reason) Judge(ChecklistImportPlanner.Resolution match, MatchCandidate? student, string number)
        {
            switch (match.Status)
            {
                case MatchStatus.Unmatched:
                    return (Skipped, "No open registration matches this row.");
                case MatchStatus.Ambiguous:
                    return (Skipped, "More than one student fits this name. Add the registration number to the row, or record it by hand.");
                case MatchStatus.Probable:
                    return (Skipped, "The name is similar but not the same. Record it by hand if it is this student.");
                case MatchStatus.Conflict:
                    return (Skipped, string.Join(" ", match.Notes));
            }
            if (student?.OfficialStudentNumber is { Length: > 0 } onFile)
            {
                return string.Equals(StudentMatcher.IdKey(onFile), StudentMatcher.IdKey(number), StringComparison.OrdinalIgnoreCase)
                    ? (OnFile, null)
                    : (Skipped, $"Their student number on file is {onFile}. Correct it by hand if it is wrong.");
            }
            if (number.Length > MaxNumberLength) return (Skipped, $"The student number is too long ({MaxNumberLength} characters max).");
            return match.StudentIdToRecord is null
                ? (Skipped, $"Student number {number} is already recorded on another registration.")
                : (Ready, null);
        }

        private static IResult Bad(string message) => Results.BadRequest(new { message });

        private static bool Has(List<ColumnBinding> columns, ColumnRole role) => columns.Any(c => c.Role == role);
    }
}
