using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Enlistment
{
    /// <summary>One block a student can request whole.</summary>
    /// <param name="Subjects">How many of the subjects they still have to request it offers with a seat left.</param>
    /// <param name="Full">How many it offers only in full sections.</param>
    public sealed record BlockOptionDto(string Block, string Label, int Subjects, int Full);

    /// <param name="Own">The block they already hold seats in this term, if any. Then it is the only option.</param>
    /// <param name="Suggested">What the page selects first.</param>
    /// <param name="Remaining">Subjects of the plan they have not requested yet.</param>
    public sealed record StudentBlocksDto(string? Own, string? Suggested, int Remaining, IReadOnlyList<BlockOptionDto> Options);

    /// <summary>
    /// The blocks of a student's program and year level. A student record names no block: it is read from the
    /// seats they hold, the way OJT monitoring reads it. With no seat yet they choose one, starting from the
    /// block they were in last term.
    /// </summary>
    internal static class EnlistmentBlocks
    {
        /// <summary>The published sections of the plan's subjects, in blocks of the student's own program and year.</summary>
        public static async Task<List<Section>> PublishedAsync(AppDbContext db, EnlistmentPlan plan, Guid semesterId, CancellationToken ct)
        {
            var subjectIds = plan.SubjectIds.ToList();
            return await db.Sections.AsNoTracking()
                .Where(s => s.SemesterId == semesterId && s.ProgramCode == plan.ProgramCode && s.YearLevel == plan.YearLevel && s.Block != ""
                    && subjectIds.Contains(s.SubjectId)
                    && db.ScheduleAssignments.Any(a => a.SectionId == s.Id && a.IsPublished))
                .ToListAsync(ct);
        }

        public static async Task<StudentBlocksDto?> ForStudentAsync(
            AppDbContext db, StudentRegistration registration, EnlistmentPlan plan, Semester semester, CancellationToken ct)
        {
            if (!plan.IsResolved) return null;
            var sections = await PublishedAsync(db, plan, semester.Id, ct);

            var seats = await db.SlotRequests.AsNoTracking()
                .Where(r => r.StudentRegistrationId == registration.Id
                    && (r.Status == SlotRequestStatus.Approved || (r.Status == SlotRequestStatus.Requested && r.Section!.SemesterId == semester.Id)))
                .Select(r => new
                {
                    r.Section!.SemesterId, r.Section.Semester!.StartDate, r.Section.SubjectId,
                    r.Section.ProgramCode, r.Section.YearLevel, r.Section.Block
                })
                .ToListAsync(ct);
            static string? Most(IEnumerable<string> blocks) =>
                blocks.Where(b => b.Length > 0).GroupBy(b => b).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault()?.Key;

            var thisTerm = seats.Where(s => s.SemesterId == semester.Id).ToList();
            var own = Most(thisTerm.Where(s => s.ProgramCode == plan.ProgramCode && s.YearLevel == plan.YearLevel).Select(s => s.Block));
            var requested = thisTerm.Select(s => s.SubjectId).ToHashSet();
            var remaining = plan.Subjects.Count(s => !requested.Contains(s.SubjectId));

            var options = sections
                .Where(s => !requested.Contains(s.SubjectId) && (own is null || s.Block == own))
                .GroupBy(s => s.Block)
                .Select(g =>
                {
                    var hasSeat = g.GroupBy(s => s.SubjectId).Select(x => x.Any(s => s.EnrolledCount < s.Capacity)).ToList();
                    return new BlockOptionDto(g.Key, $"{plan.ProgramCode} {plan.YearLevel}-{g.Key}", hasSeat.Count(open => open), hasSeat.Count(open => !open));
                })
                .OrderBy(o => o.Block)
                .ToList();

            var lastTerm = seats.Where(s => s.SemesterId != semester.Id && s.ProgramCode == plan.ProgramCode)
                .GroupBy(s => s.StartDate).OrderByDescending(g => g.Key).FirstOrDefault();
            var before = lastTerm is null ? null : Most(lastTerm.Select(s => s.Block));
            var suggested = own ?? (options.Any(o => o.Block == before) ? before
                : options.OrderByDescending(o => o.Subjects).ThenBy(o => o.Block).FirstOrDefault()?.Block);
            return new StudentBlocksDto(own, suggested, remaining, options);
        }

        /// <summary>
        /// The subjects in an order where a co-requisite is asked for before the subject that needs it. Asked for
        /// the other way round, the second would be refused for a seat the student is about to have.
        /// </summary>
        public static async Task<List<PlannedSubject>> CoRequisitesFirstAsync(
            AppDbContext db, IReadOnlyCollection<PlannedSubject> subjects, CancellationToken ct)
        {
            var ids = subjects.Select(s => s.SubjectId).ToList();
            var needs = (await db.SubjectPrerequisites.AsNoTracking()
                    .Where(p => ids.Contains(p.SubjectId) && ids.Contains(p.PrerequisiteSubjectId))
                    .Select(p => new { p.SubjectId, p.PrerequisiteSubjectId })
                    .ToListAsync(ct))
                .ToLookup(p => p.SubjectId, p => p.PrerequisiteSubjectId);

            var left = subjects.ToList();
            var ordered = new List<PlannedSubject>();
            while (left.Count > 0)
            {
                // Two that name each other never become free, so take the rest as they are.
                var free = left.Where(s => !needs[s.SubjectId].Any(n => left.Any(l => l.SubjectId == n))).ToList();
                if (free.Count == 0) free = [.. left];
                ordered.AddRange(free);
                left.RemoveAll(free.Contains);
            }
            return ordered;
        }
    }
}
