using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Profile.Avatar;

namespace SENGENSystem.Server.Features.Feedback
{
    // Vertical slice: any signed-in user reports a bug or sends a suggestion from inside SEN-GEN.
    // The report is acknowledged three ways in the same transaction that saves it — the reference on
    // screen, a bell notice, and a queued thank-you email — and the admins are told a report is waiting.
    // The reporter follows its status on the same page; the outcome email comes from the admin slice.

    public record FeedbackMineDto(
        Guid Id,
        string Reference,
        string Kind,
        string? Severity,
        string Status,
        string Title,
        string Description,
        string? PagePath,
        string? ResponseToReporter,
        bool HasScreenshot,
        DateTime CreatedAtUtc,
        DateTime UpdatedAtUtc,
        DateTime? ClosedAtUtc);

    public static class FeedbackEndpoints
    {
        /// <summary>The client sends a downscaled JPEG; the cap leaves room for a PNG of a large screen.</summary>
        public const int MaxScreenshotBytes = 3 * 1024 * 1024;

        public const int TitleMax = 150;
        public const int DescriptionMax = 4000;

        /// <summary>
        /// Per-user ceiling on new reports. Far above what a person with something to say needs, and
        /// low enough that a stuck script cannot flood the admins' queue and the outbox.
        /// </summary>
        public const int MaxReportsPerHour = 10;

        internal static readonly UserRole[] TriageRoles = [UserRole.SchoolAdmin, UserRole.SuperAdmin];

        public static IEndpointRouteBuilder MapFeedback(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/feedback").RequireAuthorization();
            group.MapPost("", SubmitAsync).DisableAntiforgery();
            group.MapGet("mine", MineAsync);
            group.MapGet("{id:guid}/screenshot", ScreenshotAsync);
            return app;
        }

        // POST /api/feedback — multipart: kind, title, description, severity?, pagePath?,
        // browserInfo?, and an optional "screenshot" file.
        private static async Task<IResult> SubmitAsync(
            [FromForm] string? kind,
            [FromForm] string? title,
            [FromForm] string? description,
            [FromForm] string? severity,
            [FromForm] string? pagePath,
            [FromForm] string? browserInfo,
            IFormFile? screenshot,
            ClaimsPrincipal principal,
            AppDbContext db,
            AuditLog audit,
            Notifier notifier,
            EmailOutbox outbox,
            IOptions<EmailOptions> emailOptions,
            CancellationToken ct)
        {
            if (!TryUserId(principal, out var userId)) return Results.Unauthorized();

            var errors = new Dictionary<string, string[]>();
            if (!Enum.TryParse<FeedbackKind>(kind, ignoreCase: true, out var parsedKind)
                || !Enum.IsDefined(parsedKind))
            {
                errors["kind"] = ["Choose whether this is a bug, a suggestion, or other feedback."];
            }

            var cleanTitle = title?.Trim() ?? string.Empty;
            if (cleanTitle.Length == 0) errors["title"] = ["Give your report a short title."];
            else if (cleanTitle.Length > TitleMax) errors["title"] = [$"Keep the title to {TitleMax} characters or fewer."];

            var cleanDescription = description?.Trim() ?? string.Empty;
            if (cleanDescription.Length < 10) errors["description"] = ["Describe what happened in a sentence or two."];
            else if (cleanDescription.Length > DescriptionMax) errors["description"] = [$"Keep the description to {DescriptionMax} characters or fewer."];

            FeedbackSeverity? parsedSeverity = null;
            if (parsedKind == FeedbackKind.Bug)
            {
                if (!Enum.TryParse<FeedbackSeverity>(severity, ignoreCase: true, out var s) || !Enum.IsDefined(s))
                {
                    errors["severity"] = ["Say how much the problem affects your work."];
                }
                else
                {
                    parsedSeverity = s;
                }
            }

            if (errors.Count > 0)
            {
                return Results.BadRequest(new { message = errors.Values.First()[0], errors });
            }

            byte[]? shotBytes = null;
            string? shotType = null;
            if (screenshot is { Length: > 0 })
            {
                if (screenshot.Length > MaxScreenshotBytes)
                {
                    return Results.BadRequest(new { message = "That screenshot is too large (3 MB max)." });
                }
                await using var stream = screenshot.OpenReadStream();
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct);
                shotBytes = buffer.ToArray();
                // What the bytes are, not what the upload claims to be.
                shotType = ProfileAvatarEndpoints.SniffImageType(shotBytes);
                if (shotType is null)
                {
                    return Results.BadRequest(new { message = "Screenshots must be a JPEG, PNG, or WebP picture." });
                }
            }

            var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId && u.IsActive, ct);
            if (user is null) return Results.Unauthorized();

            var since = DateTime.UtcNow.AddHours(-1);
            var recent = await db.FeedbackReports.CountAsync(r => r.ReporterUserId == userId && r.CreatedAtUtc >= since, ct);
            if (recent >= MaxReportsPerHour)
            {
                return Results.Json(
                    new { message = "You've sent several reports in the past hour. Thank you! Please wait a while before sending another." },
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            var report = new FeedbackReport
            {
                Kind = parsedKind,
                Severity = parsedSeverity,
                Title = cleanTitle,
                Description = cleanDescription,
                PagePath = Trim(pagePath, 200),
                BrowserInfo = Trim(browserInfo, 300),
                ReporterUserId = user.Id,
                ReporterName = user.FullName,
                ReporterEmail = user.Email,
                ReporterRole = user.Role.ToString()
            };
            report.Reference = FeedbackReport.ReferenceFor(report.Id);
            if (shotBytes is not null)
            {
                report.Screenshot = new FeedbackScreenshot { Content = shotBytes, ContentType = shotType! };
            }
            db.FeedbackReports.Add(report);

            var label = FeedbackEmails.KindLabel(report.Kind);

            // Thank the reporter — on the bell now, and by email through the outbox, so neither goes
            // out unless the report itself is saved.
            notifier.Notify(user.Id, NotificationKind.Feedback,
                $"Thank you for your {label}!",
                $"We received {report.Reference}: \"{Clip(report.Title, 80)}\". "
                    + (report.Kind == FeedbackKind.Bug
                        ? "We'll let you know as soon as it's fixed."
                        : "We'll let you know once it has been reviewed."),
                "/feedback");

            var link = $"{emailOptions.Value.ClientBaseUrl.TrimEnd('/')}/feedback";
            var (subject, body) = FeedbackEmails.ThankYou(report, link);
            outbox.Queue(user.Email, user.FullName, subject, body, "FeedbackThankYou", $"feedback-thanks:{report.Id}");

            // Tell the people who triage that something is waiting.
            var triagers = await db.Users.AsNoTracking()
                .Where(u => u.IsActive && TriageRoles.Contains(u.Role) && u.Id != user.Id)
                .Select(u => u.Id)
                .ToListAsync(ct);
            var severityNote = report.Severity is { } sev ? $" ({sev})" : string.Empty;
            notifier.NotifyMany(triagers, NotificationKind.Feedback,
                $"New {label}{severityNote}: {report.Reference}",
                $"{user.FullName} ({user.Role}): \"{Clip(report.Title, 120)}\"",
                "/feedback-admin");

            audit.RecordFor(user, AuditAction.FeedbackSubmitted,
                $"Submitted {label} {report.Reference}: \"{Clip(report.Title, 120)}\".",
                nameof(FeedbackReport), report.Id.ToString());

            await db.SaveChangesAsync(ct);

            return Results.Ok(new
            {
                id = report.Id,
                reference = report.Reference,
                kind = report.Kind.ToString(),
                message = $"Thank you! Your {label} was received as {report.Reference}."
            });
        }

        // GET /api/feedback/mine — the signed-in user's own reports, newest first.
        private static async Task<IResult> MineAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            if (!TryUserId(principal, out var userId)) return Results.Unauthorized();

            var reports = await db.FeedbackReports.AsNoTracking()
                .Where(r => r.ReporterUserId == userId)
                .OrderByDescending(r => r.CreatedAtUtc)
                .Take(100)
                .Select(r => new FeedbackMineDto(
                    r.Id, r.Reference, r.Kind.ToString(),
                    r.Severity == null ? null : r.Severity.ToString(),
                    r.Status.ToString(), r.Title, r.Description, r.PagePath, r.ResponseToReporter,
                    r.Screenshot != null, Utc(r.CreatedAtUtc), Utc(r.UpdatedAtUtc), Utc(r.ClosedAtUtc)))
                .ToListAsync(ct);

            return Results.Ok(new { reports });
        }

        // GET /api/feedback/{id}/screenshot — for the reporter and the admins who triage, nobody else.
        private static async Task<IResult> ScreenshotAsync(
            Guid id, ClaimsPrincipal principal, HttpContext http, AppDbContext db, CancellationToken ct)
        {
            if (!TryUserId(principal, out var userId)) return Results.Unauthorized();

            var canTriage = TriageRoles.Any(role => principal.IsInRole(role.ToString()));
            var shot = await db.FeedbackScreenshots.AsNoTracking()
                .Where(s => s.FeedbackReportId == id
                    && (canTriage || s.FeedbackReport!.ReporterUserId == userId))
                .Select(s => new { s.Content, s.ContentType })
                .SingleOrDefaultAsync(ct);
            if (shot is null) return Results.NotFound();

            var headers = http.Response.Headers;
            headers.CacheControl = "private, max-age=3600";
            headers.XContentTypeOptions = "nosniff";
            headers.ContentDisposition = "inline";
            return Results.File(shot.Content, shot.ContentType);
        }

        // SQL Server hands DateTimes back without a kind; marking them UTC makes the JSON carry the
        // "Z", so the browser converts to Philippine time instead of reading them as local.
        internal static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

        internal static DateTime? Utc(DateTime? value) => value is { } v ? Utc(v) : null;

        internal static string Clip(string text, int max) =>
            text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";

        private static string? Trim(string? value, int max)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            var trimmed = value.Trim();
            return trimmed.Length <= max ? trimmed : trimmed[..max];
        }

        internal static bool TryUserId(ClaimsPrincipal principal, out Guid userId) =>
            Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out userId) && userId != Guid.Empty;
    }
}
