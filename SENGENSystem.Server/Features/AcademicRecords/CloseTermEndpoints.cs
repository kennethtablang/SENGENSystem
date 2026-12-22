using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.AcademicRecords
{
    public record CloseTermRequest(Guid SemesterId);

    /// <summary>
    /// Fills in a term's results from its enlistment: every approved subject with no result yet becomes Passed,
    /// so the Registrar records only the failures and drops, on the sheet or by Excel import. A result already
    /// on file is never changed, which also makes it safe to run again after a late enrollee is added.
    /// <para>
    /// OJT subjects are left out. An OJT runs past its term and is Passed when the Academic Head marks it
    /// completed (OJT-32); passing it here would finish an OJT that is still going on.
    /// </para>
    /// <para>
    /// The school chooses whether results may be filled in this way (<see cref="SystemSettings.CloseTermEnabled"/>,
    /// off until turned on). While it is off, every result is recorded by hand or by Excel import.
    /// </para>
    /// </summary>
    public static class CloseTermEndpoints
    {
        public static RouteGroupBuilder MapCloseTerm(this RouteGroupBuilder group)
        {
            group.MapGet("close-term", PreviewAsync);
            group.MapPost("close-term", CloseAsync);
            return group;
        }

        // GET /api/academic-records/close-term?semesterId= — what closing would do, before it is done.
        private static async Task<IResult> PreviewAsync(Guid? semesterId, AppDbContext db, CancellationToken ct)
        {
            if (!(await db.GetSettingsAsync(ct)).CloseTermEnabled) return Results.Ok(new { enabled = false });

            var terms = await db.Semesters.AsNoTracking().OrderByDescending(s => s.StartDate).ToListAsync(ct);
            var term = terms.FirstOrDefault(s => s.Id == semesterId) ?? terms.FirstOrDefault(s => s.IsActive) ?? terms.FirstOrDefault();
            if (term is null) return Results.Ok(new { enabled = true, terms = Array.Empty<object>(), term = (object?)null });

            var missing = await MissingIn(db, term.Id).ToListAsync(ct);
            var pending = await db.SlotRequests.AsNoTracking()
                .CountAsync(r => r.Status == SlotRequestStatus.Requested && r.Section!.SemesterId == term.Id, ct);
            return Results.Ok(new
            {
                enabled = true,
                terms = terms.Select(s => new { id = s.Id, name = s.Name, isActive = s.IsActive }),
                term = new
                {
                    id = term.Id,
                    name = term.Name,
                    endDate = term.EndDate.ToString("yyyy-MM-dd"),
                    hasEnded = term.EndDate < InstitutionClock.Today,
                    blocked = Blocked(term),
                    toPass = missing.Count(m => !m.IsInternship),
                    students = missing.Where(m => !m.IsInternship).Select(m => m.StudentRegistrationId).Distinct().Count(),
                    alreadyRecorded = await db.StudentSubjectRecords.AsNoTracking().CountAsync(r => r.SemesterId == term.Id, ct),
                    ojtLeftOut = missing.Count(m => m.IsInternship),
                    pendingRequests = pending
                }
            });
        }

        // POST /api/academic-records/close-term {semesterId}
        private static async Task<IResult> CloseAsync(
            CloseTermRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            if (AcademicRecordEndpoints.RegistrarOnly(principal) is { } refused) return refused;
            if (!(await db.GetSettingsAsync(ct)).CloseTermEnabled)
            {
                return Results.Conflict(new { message = "Closing a term is turned off in System parameters. Record the results by hand or by Excel import." });
            }
            var term = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.SemesterId, ct);
            if (term is null) return Results.BadRequest(new { message = "Pick the term to close." });
            if (Blocked(term) is { } reason) return Results.Conflict(new { message = reason });

            var recordedBy = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (Guid?)null;
            var toPass = (await MissingIn(db, term.Id).ToListAsync(ct)).Where(m => !m.IsInternship).ToList();
            if (toPass.Count == 0)
            {
                return Results.Ok(new { passed = 0, students = 0, message = $"Every approved subject in {term.Name} already has a result." });
            }

            var now = DateTime.UtcNow;
            db.StudentSubjectRecords.AddRange(toPass.Select(m => new StudentSubjectRecord
            {
                StudentRegistrationId = m.StudentRegistrationId,
                SubjectId = m.SubjectId,
                SemesterId = term.Id,
                Verdict = SubjectVerdict.Passed,
                RecordedByUserId = recordedBy,
                RecordedAtUtc = now
            }));
            var students = toPass.Select(m => m.StudentRegistrationId).Distinct().Count();
            audit.Record(AuditAction.AcademicRecordSaved,
                $"Closed {term.Name}: recorded {toPass.Count} approved subject(s) of {students} student(s) as Passed by default.",
                "Semester", term.Id.ToString());
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // One result per student, subject and term: someone recorded one, or closed the term, meanwhile.
                return Results.Conflict(new { message = "Results were being recorded at the same time, so nothing was saved. Try again." });
            }

            return Results.Ok(new
            {
                passed = toPass.Count,
                students,
                message = $"Recorded {toPass.Count} subject(s) as Passed for {students} student(s) in {term.Name}. Now change the failures and drops."
            });
        }

        /// <summary>While seats can still change, the list of who took what is not final.</summary>
        private static string? Blocked(Semester term) =>
            term.IsActive && term.EnrollmentStage != EnrollmentStage.Closed
                ? $"Enrollment for {term.Name} is still open. Move the term to Enrollment closed first."
                : null;

        private sealed record Missing(Guid StudentRegistrationId, Guid SubjectId, bool IsInternship);

        /// <summary>The approved subjects of a term with no result on file for that term.</summary>
        private static IQueryable<Missing> MissingIn(AppDbContext db, Guid semesterId) =>
            db.SlotRequests.AsNoTracking()
                .Where(r => r.Status == SlotRequestStatus.Approved && r.Section!.SemesterId == semesterId
                    && !db.StudentSubjectRecords.Any(x => x.StudentRegistrationId == r.StudentRegistrationId
                        && x.SubjectId == r.Section.SubjectId && x.SemesterId == semesterId))
                .Select(r => new { r.StudentRegistrationId, r.Section!.SubjectId, r.Section.Subject!.IsInternship })
                .Distinct()
                .Select(x => new Missing(x.StudentRegistrationId, x.SubjectId, x.IsInternship));
    }
}
