using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Paging;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Clearance
{
    /// <summary>
    /// Vertical slice: the students who cannot enter the active term because an earlier clearance is
    /// unfinished, and the Academic Head's override, for one student or several, always with a reason.
    /// </summary>
    public static class ClearanceHoldEndpoints
    {
        public record AllowRequest(List<Guid>? RegistrationIds, string? Reason);

        private const int MaxBulk = 500;

        public static IEndpointRouteBuilder MapClearanceHolds(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/clearance/holds")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.AcademicHead)));
            group.MapGet("", ListAsync);
            group.MapPost("allow", AllowAsync);
            group.MapPost("{registrationId:guid}/withdraw", WithdrawAsync);
            return app;
        }

        private static IResult Bad(string message) => Results.BadRequest(new { message });

        // GET /api/clearance/holds?view=blocked|allowed&search=&page=
        private static async Task<IResult> ListAsync(string? view, string? search, int? page, int? pageSize, AppDbContext db, CancellationToken ct)
        {
            var term = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            if (term is null) return Results.Ok(new { semester = (string?)null, blockedCount = 0, allowedCount = 0, students = Array.Empty<object>(), total = 0, page = 1, pageSize = 50 });

            var found = (await ClearanceHolds.FindAsync(db, term, null, ct)).ToLookup(u => u.RegistrationId);
            var overrides = await db.ClearanceOverrides.AsNoTracking().Where(o => o.SemesterId == term.Id).ToDictionaryAsync(o => o.StudentRegistrationId, ct);
            var ids = found.Select(g => g.Key).ToList();
            var allowedView = string.Equals(view, "allowed", StringComparison.OrdinalIgnoreCase);
            var blocked = ids.Where(id => !overrides.ContainsKey(id)).ToList();
            // An allowed student stays listed even after finishing, so the decision can be looked up.
            var shown = allowedView ? overrides.Keys.ToList() : blocked;

            var students = db.StudentRegistrations.AsNoTracking().Where(r => shown.Contains(r.Id));
            var text = (search ?? string.Empty).Trim();
            if (text.Length > 0)
            {
                students = students.Where(r => r.LastName.Contains(text) || r.FirstName.Contains(text) || r.StudentNumber.Contains(text)
                    || (r.OfficialStudentNumber != null && r.OfficialStudentNumber.Contains(text)));
            }
            var rows = await students.OrderBy(r => r.LastName).ThenBy(r => r.FirstName).ThenBy(r => r.Id)
                .ToPagedByIdAsync(r => r.Id, wanted => db.StudentRegistrations.AsNoTracking().Where(r => wanted.Contains(r.Id)), PageSpec.From(page, pageSize), ct);
            var onPage = rows.Items.Select(r => r.Id).ToList();
            var waiting = (await db.TermActivations.AsNoTracking()
                .Where(a => a.SemesterId == term.Id && a.Status == TermActivationStatus.Pending && onPage.Contains(a.StudentRegistrationId))
                .Select(a => a.StudentRegistrationId).ToListAsync(ct)).ToHashSet();

            var body = rows.ToResponse("students");
            body["students"] = rows.Items.Select(r => new
            {
                id = r.Id,
                name = $"{r.LastName}, {r.FirstName}",
                studentNumber = r.OfficialStudentNumber ?? r.StudentNumber,
                program = r.Program.ToString(),
                yearLevel = r.YearLevel,
                activationWaiting = waiting.Contains(r.Id),
                unfinished = found[r.Id].Select(u => new { what = u.What, progress = u.Progress }).ToList(),
                allowed = overrides.TryGetValue(r.Id, out var o)
                    ? new { reason = o.Reason, by = o.GrantedByName, atUtc = ClearanceCommon.Utc(o.GrantedAtUtc) } : null
            }).ToList();
            body["semester"] = term.Name;
            body["blockedCount"] = blocked.Count;
            body["allowedCount"] = overrides.Count;
            return Results.Ok(body);
        }

        // POST /api/clearance/holds/allow {registrationIds, reason}
        private static async Task<IResult> AllowAsync(AllowRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit,
            Notifier notifier, EmailOutbox outbox, IOptions<EmailOptions> emailOptions, CancellationToken ct)
        {
            var ids = request.RegistrationIds?.Distinct().ToList() ?? [];
            if (ids.Count == 0) return Bad("Choose at least one student.");
            if (ids.Count > MaxBulk) return Bad($"Choose up to {MaxBulk} students at a time.");
            var reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length < 5) return Bad("Write the reason for letting them enroll. It is kept on record.");
            if (reason.Length > 500) reason = reason[..500];
            var term = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            if (term is null) return Results.Conflict(new { message = "There is no active term." });

            var found = (await ClearanceHolds.FindAsync(db, term, ids, ct)).ToLookup(u => u.RegistrationId);
            var already = await db.ClearanceOverrides.Where(o => o.SemesterId == term.Id && ids.Contains(o.StudentRegistrationId))
                .Select(o => o.StudentRegistrationId).ToListAsync(ct);
            var students = await db.StudentRegistrations.Include(r => r.User).Where(r => ids.Contains(r.Id)).ToListAsync(ct);
            students.RemoveAll(r => already.Contains(r.Id) || !found.Contains(r.Id));
            if (students.Count == 0) return Results.Conflict(new { message = "None of these students is blocked any more." });

            var actor = ClearanceCommon.UserId(principal)!.Value;
            var name = await db.Users.AsNoTracking().Where(u => u.Id == actor).Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync(ct) ?? "Unknown";
            foreach (var r in students)
            {
                var what = string.Join("; ", found[r.Id].Select(u => $"{u.What} ({u.Progress})"));
                db.ClearanceOverrides.Add(new ClearanceOverride
                {
                    StudentRegistrationId = r.Id, SemesterId = term.Id, Reason = reason, GrantedByUserId = actor, GrantedByName = name
                });
                audit.Record(AuditAction.ClearanceOverrideChanged,
                    $"Allowed {r.FullName} ({r.StudentNumber}) to enroll for {term.Name} with an unfinished clearance for {what}. Reason: {reason}",
                    nameof(StudentRegistration), r.Id.ToString());
                if (r.UserId is { } user)
                {
                    notifier.Notify(user, NotificationKind.Clearance, $"You may enroll for {term.Name}",
                        "The Academic Head allowed it although your clearance is not finished. You still have to finish the clearance.", "/clearance");
                }
                outbox.Queue(ClearanceCommon.StudentEmail(r), r.FullName, $"You may enroll for {term.Name}",
                    EmailLayout.Wrap($"<h2>You may enroll for {EmailLayout.Escape(term.Name)}</h2><p>Hi {EmailLayout.Escape(r.FirstName)},</p>" +
                        "<p>The Academic Head allowed you to continue although your earlier clearance is not finished. This is for this term only: " +
                        "finish the clearance before the next one.</p>" +
                        $"<p><a href=\"{EmailLayout.Escape(emailOptions.Value.ClientBaseUrl.TrimEnd('/'))}/clearance\">Open my clearance</a></p>"), "ClearanceOverride");
            }
            await db.SaveChangesAsync(ct);
            var skipped = ids.Count - students.Count;
            return Results.Ok(new
            {
                message = $"{students.Count} student{(students.Count == 1 ? string.Empty : "s")} may now enroll for {term.Name}."
                    + (skipped > 0 ? $" {skipped} skipped: no longer blocked." : string.Empty)
            });
        }

        // POST /api/clearance/holds/{registrationId}/withdraw - seats already taken are kept.
        private static async Task<IResult> WithdrawAsync(Guid registrationId, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var row = await db.ClearanceOverrides.Include(o => o.StudentRegistration)
                .FirstOrDefaultAsync(o => o.StudentRegistrationId == registrationId && db.Semesters.Any(s => s.Id == o.SemesterId && s.IsActive), ct);
            if (row is null) return Results.NotFound(new { message = "This student has no permission to withdraw." });
            var r = row.StudentRegistration!;
            db.ClearanceOverrides.Remove(row);
            audit.Record(AuditAction.ClearanceOverrideChanged, $"Withdrew the permission of {r.FullName} ({r.StudentNumber}) to enroll with an unfinished clearance.",
                nameof(StudentRegistration), r.Id.ToString());
            if (r.UserId is { } user && await ClearanceHolds.FindAsync(db, await db.Semesters.AsNoTracking().SingleAsync(s => s.Id == row.SemesterId, ct), [r.Id], ct) is { Count: > 0 })
            {
                notifier.Notify(user, NotificationKind.Clearance, "Finish your clearance to enroll",
                    "The Academic Head withdrew the permission to enroll before your clearance is finished.", "/clearance");
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Permission withdrawn. Subjects the student already has are kept." });
        }
    }
}
