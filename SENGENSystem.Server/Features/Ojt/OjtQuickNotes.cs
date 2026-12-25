using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    public record OjtNoteRequest(string? Use, string? Title, string? Message);

    /// <summary>
    /// Quick notes for OJT reviewers: notes the Academic Head and the OJT Coordinators saved for one box of OJT
    /// monitoring, shared by all of them, and what they wrote for several students lately. The ready-made notes
    /// are in the client (features/ojt/ojtNoteTexts.js). Separate from the clearance's office notes.
    /// </summary>
    public static class OjtQuickNotes
    {
        /// <summary>The boxes a note can fill. Names match the client's.</summary>
        public static readonly string[] Uses =
            ["ReturnDay", "ReopenDay", "ReturnAgency", "ReturnTerms", "ReturnMoa", "CancelMoa", "DeclineEnd", "Terminate"];

        public const int OftenUsedMinStudents = 2;

        public static IEndpointRouteBuilder MapOjtQuickNotes(this IEndpointRouteBuilder app)
        {
            // The note's key is not "...id": the coordinators' gate reads those as a student's record.
            var group = app.MapGroup("/api/ojt/admin/notes").RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.AcademicHead)));
            group.MapGet("", ListAsync).CoordinatorsToo();
            group.MapPost("", SaveAsync).CoordinatorsToo();
            group.MapDelete("{note:guid}", DeleteAsync).CoordinatorsToo();
            return app;
        }

        // GET /api/ojt/admin/notes — saved notes, and what reviewers wrote for two or more students in 180 days.
        private static async Task<IResult> ListAsync(OjtScope scope, AppDbContext db, CancellationToken ct)
        {
            var saved = await db.OjtNoteTemplates.AsNoTracking().OrderBy(n => n.Title)
                .Select(n => new { id = n.Id, use = n.Use, title = n.Title, message = n.Message, createdBy = n.CreatedByUserId }).ToListAsync(ct);
            var texts = saved.Select(n => n.message).ToHashSet();
            var since = DateTime.UtcNow.AddDays(-180);

            // Newest first, grouped here: the texts are long and LocalDB has little room to sort them.
            // A coordinator is offered only what was written for the programs they coordinate (OjtScope), as on
            // every other OJT page: remarks about another program's students are not theirs to read.
            var programs = scope.Programs;
            var dayRows = db.DutyDays.AsNoTracking()
                .Where(d => d.Status == DutyDayStatus.Returned && d.Remarks != null && d.ReviewedAtUtc > since);
            if (programs is not null) dayRows = dayRows.Where(d => programs.Contains(d.Placement!.StudentOjt!.StudentRegistration!.Program));
            var days = await dayRows
                .OrderByDescending(d => d.ReviewedAtUtc).Take(300)
                .Select(d => new { d.Remarks, Student = d.Placement!.StudentOjt!.StudentRegistrationId }).ToListAsync(ct);
            var agencyRows = db.OjtPlacements.AsNoTracking()
                .Where(p => p.EstablishmentStatus == EstablishmentReview.Returned && p.EstablishmentRemarks != null && p.EstablishmentSubmittedAtUtc > since);
            if (programs is not null) agencyRows = agencyRows.Where(p => programs.Contains(p.StudentOjt!.StudentRegistration!.Program));
            var agencies = await agencyRows
                .OrderByDescending(p => p.EstablishmentSubmittedAtUtc).Take(300)
                .Select(p => new { Remarks = p.EstablishmentRemarks, Student = p.StudentOjt!.StudentRegistrationId }).ToListAsync(ct);

            static IEnumerable<object> Often(string use, IEnumerable<(string Text, Guid Student)> rows, HashSet<string> saved) =>
                rows.GroupBy(r => r.Text.Trim())
                    .Select(g => (Text: g.Key, Students: g.Select(r => r.Student).Distinct().Count()))
                    .Where(g => g.Students >= OftenUsedMinStudents && !saved.Contains(g.Text))
                    .OrderByDescending(g => g.Students).Take(5)
                    .Select(g => (object)new { use, title = g.Text.Length <= 40 ? g.Text : g.Text[..40].TrimEnd() + "…", message = g.Text, times = g.Students });

            return Results.Ok(new
            {
                notes = saved,
                recent = Often("ReturnDay", days.Select(d => (d.Remarks!, d.Student)), texts)
                    .Concat(Often("ReturnAgency", agencies.Select(a => (a.Remarks!, a.Student)), texts))
            });
        }

        // POST /api/ojt/admin/notes {use, title, message}
        private static async Task<IResult> SaveAsync(OjtNoteRequest request, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var use = Uses.FirstOrDefault(u => string.Equals(u, request.Use, StringComparison.OrdinalIgnoreCase));
            var title = (request.Title ?? string.Empty).Trim();
            var message = (request.Message ?? string.Empty).Trim();
            if (use is null) return Results.BadRequest(new { message = "Choose what the note is for." });
            if (title.Length == 0 || message.Length < 5) return Results.BadRequest(new { message = "Give the note a title and a message." });
            if (await db.OjtNoteTemplates.AnyAsync(n => n.Use == use && n.Title == title, ct))
            {
                return Results.BadRequest(new { message = "There is already a quick note with that title for this box. Give it another title." });
            }
            db.OjtNoteTemplates.Add(new OjtNoteTemplate
            {
                Use = use,
                Title = title.Length > 100 ? title[..100] : title,
                Message = message.Length > 2000 ? message[..2000] : message,
                CreatedByUserId = OjtCommon.UserId(principal)!.Value
            });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Quick note saved. The Academic Head and the OJT Coordinators can all use it." });
        }

        // DELETE /api/ojt/admin/notes/{note} — a coordinator removes only their own; the Academic Head any.
        private static async Task<IResult> DeleteAsync(Guid note, ClaimsPrincipal principal, OjtScope scope, AppDbContext db, CancellationToken ct)
        {
            var row = await db.OjtNoteTemplates.FirstOrDefaultAsync(n => n.Id == note, ct);
            if (row is null) return Results.NotFound();
            if (scope.IsCoordinator && row.CreatedByUserId != OjtCommon.UserId(principal))
            {
                return Results.BadRequest(new { message = "Only the person who saved it, or the Academic Head, can delete this note." });
            }
            db.OjtNoteTemplates.Remove(row);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }
    }
}
