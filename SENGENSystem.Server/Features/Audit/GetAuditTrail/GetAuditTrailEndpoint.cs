using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Paging;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Audit.GetAuditTrail
{
    // Vertical slice: the School Admin reviews the accountability log (FR-AUD-01).
    // Read-only, newest-first, filtered by action, dates and text, with a bounded page size. The same
    // view exports to Excel, which is the access log a privacy request asks for (by date and student).
    public static class GetAuditTrailEndpoint
    {
        // The trail is read newest-first and scanned, not browsed, so its page is larger than the
        // 25-row default the work queues use.
        private const int DefaultPageSize = 50;

        /// <summary>The most rows one export holds; past it, the dates must be narrowed.</summary>
        private const int MaxExportRows = 20_000;

        public static IEndpointRouteBuilder MapGetAuditTrail(this IEndpointRouteBuilder app)
        {
            app.MapGet("/api/audit", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.SchoolAdmin)));
            app.MapGet("/api/audit/export", ExportAsync)
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.SchoolAdmin)));
            return app;
        }

        private static DateOnly? Day(string? text) =>
            DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

        /// <summary>The trail narrowed to an action, whole days in Philippine time, and a text or student number.</summary>
        private static async Task<IQueryable<AuditEntry>> FilterAsync(
            AppDbContext db, string? action, string? search, string? from, string? to, CancellationToken ct)
        {
            var query = db.AuditEntries.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(action) && Enum.TryParse<AuditAction>(action, out var parsed))
            {
                query = query.Where(e => e.Action == parsed);
            }
            if (Day(from) is { } first)
            {
                var start = InstitutionClock.ToUtc(first.ToDateTime(TimeOnly.MinValue));
                query = query.Where(e => e.OccurredAtUtc >= start);
            }
            if (Day(to) is { } last)
            {
                var end = InstitutionClock.ToUtc(last.AddDays(1).ToDateTime(TimeOnly.MinValue));
                query = query.Where(e => e.OccurredAtUtc < end);
            }

            // Search moved to the server with the paging. The trail is the one list that grows
            // without bound, so it is where filtering only the rows the browser happened to receive
            // was most misleading — the further back an event was, the less findable it became.
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();

                // A student number finds what the student did and what was done to their record. Most
                // entries name the student rather than the number.
                var student = await db.StudentRegistrations.AsNoTracking()
                    .Where(r => r.StudentNumber == term || r.OfficialStudentNumber == term)
                    .OrderByDescending(r => r.CreatedAtUtc).FirstOrDefaultAsync(ct);
                if (student is not null)
                {
                    var (id, userId, name, listed) = (student.Id.ToString(), student.UserId, student.FullName, $"{student.LastName}, {student.FirstName}");
                    return query.Where(e => e.EntityId == id || (userId != null && e.ActorUserId == userId)
                        || e.Summary.Contains(name) || e.Summary.Contains(listed) || e.Summary.Contains(term));
                }
                query = query.Where(e => e.ActorName.Contains(term) || e.Summary.Contains(term)
                    || (e.IpAddress != null && e.IpAddress.Contains(term)));
            }
            return query;
        }

        // GET /api/audit/export — the filtered trail as a workbook, newest first.
        private static async Task<IResult> ExportAsync(
            string? action, string? search, string? from, string? to, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var query = await FilterAsync(db, action, search, from, to, ct);
            // The ids first, then the rows in batches: the rows are wide, and sorting them whole asks
            // the database for far more memory than a small server has.
            var ids = await query.OrderByDescending(e => e.OccurredAtUtc).ThenByDescending(e => e.Id)
                .Select(e => e.Id).Take(MaxExportRows + 1).ToListAsync(ct);
            if (ids.Count > MaxExportRows)
            {
                return Results.Conflict(new { message = $"More than {MaxExportRows:N0} entries match. Choose a shorter range of dates." });
            }

            using var book = new XLWorkbook();
            var sheet = book.Worksheets.Add("Audit trail");
            string[] headings = ["When (Philippine time)", "Actor", "Role", "Action", "Detail", "Before", "After", "Source"];
            for (var i = 0; i < headings.Length; i++) sheet.Cell(1, i + 1).Value = headings[i];
            sheet.Row(1).Style.Font.Bold = true;
            sheet.SheetView.FreezeRows(1);
            sheet.Column(1).Style.DateFormat.Format = "yyyy-mm-dd hh:mm:ss";
            var row = 2;
            foreach (var batch in ids.Chunk(500))
            {
                var wanted = batch.ToList();
                var found = await db.AuditEntries.AsNoTracking().Where(e => wanted.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);
                foreach (var id in wanted)
                {
                    if (!found.TryGetValue(id, out var e)) continue;
                    sheet.Cell(row, 1).Value = InstitutionClock.ToLocal(e.OccurredAtUtc);
                    sheet.Cell(row, 2).Value = e.ActorName;
                    sheet.Cell(row, 3).Value = e.ActorRole;
                    sheet.Cell(row, 4).Value = e.Action.ToString();
                    sheet.Cell(row, 5).Value = e.Summary;
                    sheet.Cell(row, 6).Value = e.OldValue ?? string.Empty;
                    sheet.Cell(row, 7).Value = e.NewValue ?? string.Empty;
                    sheet.Cell(row, 8).Value = e.IpAddress ?? string.Empty;
                    row++;
                }
            }
            double[] widths = [20, 26, 16, 26, 70, 40, 40, 18];
            for (var i = 0; i < widths.Length; i++) sheet.Column(i + 1).Width = widths[i];

            var range = (Day(from), Day(to)) switch
            {
                ({ } a, { } b) => $" from {a:yyyy-MM-dd} to {b:yyyy-MM-dd}",
                ({ } a, null) => $" from {a:yyyy-MM-dd}",
                (null, { } b) => $" up to {b:yyyy-MM-dd}",
                _ => string.Empty
            };
            var looked = string.IsNullOrWhiteSpace(search) ? string.Empty : $", matching \"{(search.Trim().Length > 60 ? search.Trim()[..60] : search.Trim())}\"";
            audit.Record(AuditAction.AuditTrailExported, $"Exported {ids.Count} audit trail entries{range}{looked}.");
            await db.SaveChangesAsync(ct);

            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return Results.File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"audit-trail-{InstitutionClock.Today:yyyy-MM-dd}.xlsx");
        }

        private static async Task<IResult> HandleAsync(
            string? action,
            string? search,
            int? page,
            int? pageSize,
            string? sort,
            string? dir,
            string? from,
            string? to,
            AppDbContext db,
            CancellationToken cancellationToken)
        {
            var query = await FilterAsync(db, action, search, from, to, cancellationToken);

            var desc = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);
            var ordered = (sort?.ToLowerInvariant()) switch
            {
                "actorname" => desc ? query.OrderByDescending(e => e.ActorName) : query.OrderBy(e => e.ActorName),
                "action" => desc ? query.OrderByDescending(e => e.Action) : query.OrderBy(e => e.Action),
                "summary" => desc ? query.OrderByDescending(e => e.Summary) : query.OrderBy(e => e.Summary),
                "ipaddress" => desc ? query.OrderByDescending(e => e.IpAddress) : query.OrderBy(e => e.IpAddress),
                "occurredatutc" => desc
                    ? query.OrderByDescending(e => e.OccurredAtUtc)
                    : query.OrderBy(e => e.OccurredAtUtc),
                _ => query.OrderByDescending(e => e.OccurredAtUtc)
            };

            // Ties follow the same direction as the dates, so the index on the date gives the order
            // without any sorting. The rows are wide, so only the page's own are read (ToPagedByIdAsync).
            var newestFirst = desc || sort is null;
            var result = await (newestFirst ? ordered.ThenByDescending(e => e.Id) : ordered.ThenBy(e => e.Id))
                .ToPagedByIdAsync(e => e.Id, ids => db.AuditEntries.AsNoTracking().Where(e => ids.Contains(e.Id)),
                    PageSpec.From(page, pageSize, DefaultPageSize), cancellationToken);

            // The action filter's options, taken from the whole trail rather than the page. The
            // client used to derive them from the rows it had, which paging would have reduced to
            // "the actions visible right now" — so filtering to anything not on the current page
            // would have become impossible, and the dropdown would reshuffle as you paged.
            var actions = await db.AuditEntries.AsNoTracking()
                .Select(e => e.Action)
                .Distinct()
                .ToListAsync(cancellationToken);

            var body = result.Select(AuditEntryDto.From).ToResponse("entries");
            body["actions"] = actions.Select(a => a.ToString()).OrderBy(a => a).ToList();
            return Results.Ok(body);
        }
    }
}
