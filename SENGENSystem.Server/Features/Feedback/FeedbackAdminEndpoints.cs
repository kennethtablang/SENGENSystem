using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Paging;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Feedback
{
    // Vertical slice: the admins work through bug reports and feedback. Every status change reaches
    // the reporter's bell; moving a report to Resolved or Closed also emails them — "your bug has been
    // fixed" is the message the whole loop exists to deliver. School Admin and Super Admin.

    /// <param name="Status">The new status. Required.</param>
    /// <param name="ResponseToReporter">Shown to the reporter and quoted in the outcome email. Required to close.</param>
    /// <param name="InternalNote">Kept between admins; never shown to the reporter.</param>
    /// <param name="RowVersion">The version the admin was looking at, so a stale save is refused rather than emailing twice.</param>
    public record UpdateFeedbackRequest(
        string? Status,
        string? ResponseToReporter,
        string? InternalNote,
        string? RowVersion);

    public record FeedbackRowDto(
        Guid Id,
        string Reference,
        string Kind,
        string? Severity,
        string Status,
        string Title,
        string ReporterName,
        string ReporterRole,
        bool HasScreenshot,
        DateTime CreatedAtUtc,
        DateTime UpdatedAtUtc);

    public static class FeedbackAdminEndpoints
    {
        public const int ResponseMax = 2000;
        public const int NoteMax = 2000;

        public static IEndpointRouteBuilder MapFeedbackAdmin(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/admin/feedback")
                .RequireAuthorization(policy => policy.RequireRole(
                    nameof(UserRole.SchoolAdmin), nameof(UserRole.SuperAdmin)));

            group.MapGet("", ListAsync);
            group.MapGet("{id:guid}", DetailAsync);
            group.MapPut("{id:guid}", UpdateAsync);
            return app;
        }

        private static async Task<IResult> ListAsync(
            string? status, string? kind, string? search, int? page, int? pageSize, string? sort, string? dir,
            AppDbContext db, CancellationToken ct)
        {
            var query = db.FeedbackReports.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(r => r.Reference.Contains(term)
                    || r.Title.Contains(term)
                    || r.Description.Contains(term)
                    || r.ReporterName.Contains(term)
                    || r.ReporterEmail.Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(kind)
                && !string.Equals(kind, "All", StringComparison.OrdinalIgnoreCase)
                && Enum.TryParse<FeedbackKind>(kind, ignoreCase: true, out var wantedKind))
            {
                query = query.Where(r => r.Kind == wantedKind);
            }

            // Counted before the status filter narrows it, so the chips always show the whole backlog.
            var baseQuery = query;

            if (string.Equals(status, "Open", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(r => r.Status != FeedbackStatus.Resolved && r.Status != FeedbackStatus.Closed);
            }
            else if (!string.IsNullOrWhiteSpace(status)
                && !string.Equals(status, "All", StringComparison.OrdinalIgnoreCase)
                && Enum.TryParse<FeedbackStatus>(status, ignoreCase: true, out var wanted))
            {
                query = query.Where(r => r.Status == wanted);
            }

            var desc = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);
            var ordered = (sort?.ToLowerInvariant()) switch
            {
                "reference" => desc ? query.OrderByDescending(r => r.Reference) : query.OrderBy(r => r.Reference),
                "title" => desc ? query.OrderByDescending(r => r.Title) : query.OrderBy(r => r.Title),
                "kind" => desc ? query.OrderByDescending(r => r.Kind) : query.OrderBy(r => r.Kind),
                "severity" => desc ? query.OrderByDescending(r => r.Severity) : query.OrderBy(r => r.Severity),
                "status" => desc ? query.OrderByDescending(r => r.Status) : query.OrderBy(r => r.Status),
                "reportername" => desc ? query.OrderByDescending(r => r.ReporterName) : query.OrderBy(r => r.ReporterName),
                "updatedatutc" => desc ? query.OrderByDescending(r => r.UpdatedAtUtc) : query.OrderBy(r => r.UpdatedAtUtc),
                "createdatutc" => desc ? query.OrderByDescending(r => r.CreatedAtUtc) : query.OrderBy(r => r.CreatedAtUtc),
                // Newest first when no sort is asked for.
                _ => query.OrderByDescending(r => r.CreatedAtUtc)
            };

            var paged = await ordered.ThenBy(r => r.Id).ToPagedAsync(PageSpec.From(page, pageSize), ct);

            // Which rows on this page carry a picture — asked for the page only, never the bytes.
            var pageIds = paged.Items.Select(r => r.Id).ToList();
            var withShots = (await db.FeedbackScreenshots.AsNoTracking()
                    .Where(s => pageIds.Contains(s.FeedbackReportId))
                    .Select(s => s.FeedbackReportId)
                    .ToListAsync(ct))
                .ToHashSet();

            var body = paged
                .Select(r => new FeedbackRowDto(
                    r.Id, r.Reference, r.Kind.ToString(), r.Severity?.ToString(),
                    r.Status.ToString(), r.Title, r.ReporterName, r.ReporterRole,
                    withShots.Contains(r.Id), FeedbackEndpoints.Utc(r.CreatedAtUtc), FeedbackEndpoints.Utc(r.UpdatedAtUtc)))
                .ToResponse("reports");
            var counts = await baseQuery
                .GroupBy(r => r.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(ct);
            body["counts"] = Enum.GetValues<FeedbackStatus>()
                .ToDictionary(s => s.ToString(), s => counts.FirstOrDefault(c => c.Status == s)?.Count ?? 0);
            return Results.Ok(body);
        }

        private static async Task<IResult> DetailAsync(Guid id, AppDbContext db, CancellationToken ct)
        {
            var r = await db.FeedbackReports.AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new
                {
                    x.Id,
                    x.Reference,
                    Kind = x.Kind.ToString(),
                    Severity = x.Severity == null ? null : x.Severity.ToString(),
                    Status = x.Status.ToString(),
                    x.Title,
                    x.Description,
                    x.PagePath,
                    x.BrowserInfo,
                    x.ReporterName,
                    x.ReporterEmail,
                    x.ReporterRole,
                    x.ResponseToReporter,
                    x.InternalNote,
                    x.HandledBy,
                    HasScreenshot = x.Screenshot != null,
                    x.CreatedAtUtc,
                    x.UpdatedAtUtc,
                    x.ClosedAtUtc,
                    x.RowVersion
                })
                .SingleOrDefaultAsync(ct);

            return r is null
                ? Results.NotFound(new { message = "That report no longer exists." })
                : Results.Ok(new
                {
                    r.Id, r.Reference, r.Kind, r.Severity, r.Status, r.Title, r.Description, r.PagePath,
                    r.BrowserInfo, r.ReporterName, r.ReporterEmail, r.ReporterRole, r.ResponseToReporter,
                    r.InternalNote, r.HandledBy, r.HasScreenshot,
                    CreatedAtUtc = FeedbackEndpoints.Utc(r.CreatedAtUtc),
                    UpdatedAtUtc = FeedbackEndpoints.Utc(r.UpdatedAtUtc),
                    ClosedAtUtc = FeedbackEndpoints.Utc(r.ClosedAtUtc),
                    rowVersion = Convert.ToBase64String(r.RowVersion)
                });
        }

        // PUT /api/admin/feedback/{id} — change status, reply to the reporter, keep a note.
        private static async Task<IResult> UpdateAsync(
            Guid id,
            UpdateFeedbackRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            AuditLog audit,
            Notifier notifier,
            EmailOutbox outbox,
            IOptions<EmailOptions> emailOptions,
            CancellationToken ct)
        {
            if (!Enum.TryParse<FeedbackStatus>(request.Status, ignoreCase: true, out var newStatus)
                || !Enum.IsDefined(newStatus))
            {
                return Results.BadRequest(new { message = "Choose a status." });
            }

            var response = string.IsNullOrWhiteSpace(request.ResponseToReporter) ? null : request.ResponseToReporter.Trim();
            var note = string.IsNullOrWhiteSpace(request.InternalNote) ? null : request.InternalNote.Trim();
            if (response?.Length > ResponseMax)
            {
                return Results.BadRequest(new { message = $"Keep the reply to the reporter to {ResponseMax} characters or fewer." });
            }
            if (note?.Length > NoteMax)
            {
                return Results.BadRequest(new { message = $"Keep the internal note to {NoteMax} characters or fewer." });
            }
            // Closing without acting on a report owes the reporter a reason.
            if (newStatus == FeedbackStatus.Closed && response is null)
            {
                return Results.BadRequest(new { message = "Tell the reporter why it is being closed. They will receive this note by email." });
            }

            var report = await db.FeedbackReports.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (report is null)
            {
                return Results.NotFound(new { message = "That report no longer exists." });
            }

            if (!string.IsNullOrEmpty(request.RowVersion))
            {
                byte[] expected;
                try { expected = Convert.FromBase64String(request.RowVersion); }
                catch (FormatException) { return Results.BadRequest(new { message = "Reload the report and try again." }); }
                // Compare against what the admin saw, so the save is refused if someone else got there first.
                db.Entry(report).Property(r => r.RowVersion).OriginalValue = expected;
            }

            var oldStatus = report.Status;
            var statusChanged = oldStatus != newStatus;
            var responseChanged = !string.Equals(report.ResponseToReporter, response, StringComparison.Ordinal);
            var noteChanged = !string.Equals(report.InternalNote, note, StringComparison.Ordinal);
            if (!statusChanged && !responseChanged && !noteChanged)
            {
                return Results.Ok(new { message = "Nothing changed.", emailed = false });
            }

            var actor = "Administrator";
            if (FeedbackEndpoints.TryUserId(principal, out var actorId))
            {
                actor = await db.Users.AsNoTracking().Where(u => u.Id == actorId)
                    .Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync(ct) ?? actor;
            }
            var now = DateTime.UtcNow;

            report.Status = newStatus;
            report.ResponseToReporter = response;
            report.InternalNote = note;
            report.UpdatedAtUtc = now;
            if (statusChanged)
            {
                report.HandledBy = actor;
                report.ClosedAtUtc = newStatus is FeedbackStatus.Resolved or FeedbackStatus.Closed ? now : null;
            }

            var label = FeedbackEmails.KindLabel(report.Kind);
            var emailed = false;

            // The reporter hears about every change they can see: a new status or a new reply.
            // Internal notes are not news to them.
            if (statusChanged || responseChanged)
            {
                var (title, bodyText) = newStatus switch
                {
                    FeedbackStatus.Resolved when report.Kind == FeedbackKind.Bug =>
                        ("Fixed: the problem you reported", $"{report.Reference} has been fixed. Thank you for reporting it!"),
                    FeedbackStatus.Resolved =>
                        ($"Done: your {label}", $"{report.Reference} has been acted on. Thank you for the feedback!"),
                    FeedbackStatus.Closed =>
                        ($"Your {label} was reviewed", $"{report.Reference} was closed. Open it to read why."),
                    FeedbackStatus.InProgress =>
                        ($"We're working on your {label}", $"{report.Reference} is being worked on."),
                    FeedbackStatus.InReview =>
                        ($"We're looking at your {label}", $"{report.Reference} is being reviewed."),
                    _ => ($"Update on your {label}", $"{report.Reference} was updated.")
                };
                if (!statusChanged)
                {
                    title = $"New reply on your {label}";
                    bodyText = $"The SEN-GEN team replied on {report.Reference}.";
                }
                notifier.Notify(report.ReporterUserId, NotificationKind.Feedback, title, bodyText, "/feedback");
            }

            // The email is for the outcome — the moment a report reaches Resolved or Closed.
            if (statusChanged && (newStatus is FeedbackStatus.Resolved or FeedbackStatus.Closed))
            {
                var link = $"{emailOptions.Value.ClientBaseUrl.TrimEnd('/')}/feedback";
                var (subject, body) = FeedbackEmails.Outcome(report, link);
                emailed = outbox.Queue(report.ReporterEmail, report.ReporterName, subject, body,
                    "FeedbackOutcome", $"feedback-outcome:{report.Id}:{newStatus}");
            }

            var change = statusChanged ? $"{oldStatus} → {newStatus}" : "reply/notes updated";
            audit.Record(AuditAction.FeedbackUpdated,
                $"Updated {label} {report.Reference} ({change}){(emailed ? "; reporter emailed" : "")}.",
                nameof(FeedbackReport), report.Id.ToString());

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict(new
                {
                    message = "Another administrator updated this report while you were editing it. Reload it and try again."
                });
            }

            return Results.Ok(new
            {
                message = emailed
                    ? $"Saved. {report.ReporterName} will be emailed that {report.Reference} is {newStatus.ToString().ToLowerInvariant()}."
                    : "Saved.",
                emailed,
                rowVersion = Convert.ToBase64String(report.RowVersion)
            });
        }
    }
}
