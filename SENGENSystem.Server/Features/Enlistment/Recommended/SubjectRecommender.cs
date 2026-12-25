using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.AcademicRecords;
using SENGENSystem.Server.Features.Ojt;
using SENGENSystem.Server.Features.Registration;

namespace SENGENSystem.Server.Features.Enlistment.Recommended
{
    public sealed record RecommendedMeetingDto(string Day, int StartMinutes, int EndMinutes, string Room, string Faculty);

    public sealed record RecommendedClassDto(
        Guid SectionId, string SectionCode, string Block, bool OtherBlock, int SeatsLeft, IReadOnlyList<RecommendedMeetingDto> Meetings);

    /// <param name="Reason">Why the subject is on the list, in words for the student.</param>
    /// <param name="Status">
    /// Approved or Requested (the student has a seat or asked for one), Ready (<paramref name="Class"/> is the one to
    /// ask for), or why not: Locked, NoClass, Full, Conflict, OverUnits. <paramref name="Note"/> explains those.
    /// </param>
    public sealed record RecommendedSubjectDto(
        Guid SubjectId, string Code, string Title, int Units, int YearLevel, bool IsBackSubject, bool IsRepeat,
        string Reason, string Status, string? Note, RecommendedClassDto? Class);

    public sealed record BlockOptionDto(string Block, string Label);

    /// <param name="Irregular">See <see cref="StudentStanding"/>.</param>
    /// <param name="WaitingForEvaluation">A transferee the Registrar has not finished evaluating: there is no list yet.</param>
    /// <param name="NoResult">Earlier subjects of the curriculum with no result on the student's record.</param>
    public sealed record RecommendationDto(
        bool Irregular, bool WaitingForEvaluation, int CreditedSubjects, int CreditedUnits,
        string? Block, IReadOnlyList<BlockOptionDto> Blocks,
        IReadOnlyList<RecommendedSubjectDto> Subjects, IReadOnlyList<string> NoResult,
        // FR-ENL-09/26: the student's unit limit this term (null = none), whether it is the Registrar's
        // overload, and the units they already hold.
        int? UnitLimit = null, bool UnitOverload = false, int HeldUnits = 0);

    /// <summary>
    /// FR-ENL-24: what a student should enroll in this term, and in which class. The subjects are the
    /// <see cref="EnlistmentPlan"/>, which is the rule for what may be requested at all; this adds which of them
    /// can be taken now and one class for each, chosen so the whole list fits together. It only proposes: every
    /// seat is still asked for through <c>SeatRequests</c>, which checks it again.
    /// </summary>
    internal static class SubjectRecommender
    {
        /// <summary>Null when the student's program has no curriculum, so there is nothing to recommend from.</summary>
        public static async Task<RecommendationDto?> ForStudentAsync(
            AppDbContext db, StudentRegistration student, EnlistmentPlan plan, Semester semester, string? wantedBlock, CancellationToken ct)
        {
            if (!plan.IsResolved) return null;

            var irregular = StudentStanding.IsIrregular(student);
            var credited = new List<int>();
            if (irregular)
            {
                var done = await db.TransfereeEvaluations.AsNoTracking()
                    .AnyAsync(e => e.StudentRegistrationId == student.Id && e.Status == TransfereeEvaluationStatus.Completed, ct);
                if (!done) return new(true, true, 0, 0, null, [], [], []);
                credited = await db.TransfereeEvaluations.AsNoTracking()
                    .Where(e => e.StudentRegistrationId == student.Id)
                    .SelectMany(e => e.Items)
                    .Where(i => i.Decision == SubjectCreditDecision.Credited)
                    .Select(i => i.Subject!.Units)
                    .ToListAsync(ct);
            }

            var settings = await db.GetSettingsAsync(ct);
            var history = plan.History ?? await AcademicHistory.LoadAsync(db, student.Id, ct);
            var seats = await db.SlotRequests.AsNoTracking()
                .Where(r => r.StudentRegistrationId == student.Id
                    && (r.Status == SlotRequestStatus.Approved || (r.Status == SlotRequestStatus.Requested && r.Section!.SemesterId == semester.Id)))
                .Select(r => new HeldSeat(r.SectionId, r.Status, r.Section!.SemesterId, r.Section.Semester!.StartDate, r.Section.SubjectId,
                    r.Section.Subject!.Units, r.Section.ProgramCode, r.Section.YearLevel, r.Section.Block))
                .ToListAsync(ct);
            var held = seats.Where(s => s.SemesterId == semester.Id).ToList();
            var heldSubjects = held.Select(s => s.SubjectId).ToHashSet();

            // Every published class of the plan's subjects, and the classes already held.
            var subjectIds = plan.SubjectIds.ToList();
            var heldSections = held.Select(s => s.SectionId).ToList();
            var published = (await db.ScheduleAssignments.AsNoTracking()
                    .Where(a => a.SemesterId == semester.Id && a.IsPublished
                        && (subjectIds.Contains(a.Section!.SubjectId) || heldSections.Contains(a.SectionId)))
                    .Include(a => a.Section).ThenInclude(s => s!.Subject)
                    .Include(a => a.Room).Include(a => a.TimeSlot)
                    .Include(a => a.FacultyProfile).ThenInclude(f => f!.User)
                    .ToListAsync(ct))
                .Where(a => a.TimeSlot is not null)
                .GroupBy(a => a.SectionId)
                .ToDictionary(g => g.Key, g => new PublishedClass(
                    g.First().Section!, g.OrderBy(a => a.TimeSlot!.Day).ThenBy(a => a.TimeSlot!.StartMinutes).ToList()));
            var classes = published.Values.ToLookup(c => c.Section.SubjectId);

            bool InYear(string program, int year) => program == plan.ProgramCode && year == plan.YearLevel;
            var own = Most(held.Where(s => InYear(s.ProgramCode, s.YearLevel)).Select(s => s.Block));
            var blocks = published.Values.Select(c => c.Section)
                .Where(s => s.Block.Length > 0 && InYear(s.ProgramCode, s.YearLevel) && subjectIds.Contains(s.SubjectId))
                .GroupBy(s => s.Block)
                .OrderByDescending(g => g.Where(s => s.EnrolledCount < s.Capacity).Select(s => s.SubjectId).Distinct().Count()).ThenBy(g => g.Key)
                .Select(g => g.Key)
                .ToList();
            var lastTerm = seats.Where(s => s.SemesterId != semester.Id && s.ProgramCode == plan.ProgramCode)
                .GroupBy(s => s.StartDate).OrderByDescending(g => g.Key).FirstOrDefault();
            // A student record names no block. It is the one their seats are in, else the one they chose, else last
            // term's, else the one with the most open subjects.
            var block = new[] { own, wantedBlock?.Trim(), lastTerm is null ? null : Most(lastTerm.Select(s => s.Block)) }
                .FirstOrDefault(b => b is not null && blocks.Contains(b)) ?? blocks.FirstOrDefault();
            bool InBlock(Section s) => s.Block == block && InYear(s.ProgramCode, s.YearLevel);

            // What must come first. A student with no record on file is not locked out (AcademicHistory.IsEnforceable).
            var needs = (history.IsEnforceable
                    ? await db.SubjectPrerequisites.AsNoTracking()
                        .Where(p => subjectIds.Contains(p.SubjectId))
                        .Include(p => p.Subject).Include(p => p.PrerequisiteSubject)
                        .ToListAsync(ct)
                    : [])
                .Where(p => !history.HasPassed(p.PrerequisiteSubjectId))
                .Select(p => new Need(p.SubjectId, p.PrerequisiteSubject!, SubjectPrerequisite.IsCoRequisitePair(p.Subject!, p.PrerequisiteSubject!)))
                .ToLookup(n => n.SubjectId);

            var duty = (await OjtDutySchedule.ForStudentsAsync(db, [student.Id], semester.Id, ct))[student.Id].ToList();
            bool DuringDuty(PublishedClass c) =>
                c.Section.Subject?.IsInternship != true && OjtDutySchedule.Overlaps(duty, c.Meetings).Count > 0;

            var wanted = plan.Subjects
                .Where(s => !heldSubjects.Contains(s.SubjectId) && needs[s.SubjectId].All(n => n.Together))
                .Select(s => new WantedSubject(s.SubjectId, s.Units, s.IsBackSubject || s.IsRepeat,
                    classes[s.SubjectId].Where(c => c.Open && !DuringDuty(c))
                        .OrderByDescending(c => InBlock(c.Section))
                        .ThenByDescending(c => c.Section.Capacity - c.Section.EnrolledCount)
                        .ThenBy(c => c.Section.SectionCode)
                        .Select(c => new ClassChoice(c.Section.Id, InBlock(c.Section), c.Meetings)).ToList()))
                .ToList();
            var heldClasses = held.Where(s => published.ContainsKey(s.SectionId)).Select(s => published[s.SectionId]).ToList();
            var heldMeetings = heldClasses.SelectMany(c => c.Meetings).ToList();
            var limit = await UnitLimits.ForStudentAsync(db, settings, student.Id, semester.Id, ct);
            var heldUnits = held.Sum(s => s.Units);
            int? unitsLeft = limit.MaxUnits is { } max ? Math.Max(0, max - heldUnits) : null;

            // A subject taken together with one that could not be placed has to go as well, which may free a time
            // for another. Each round drops at least one subject, so this ends.
            var alone = new HashSet<Guid>();
            IReadOnlyDictionary<Guid, Guid> picked;
            while (true)
            {
                picked = TimetablePicker.Pick(wanted.Where(w => !alone.Contains(w.SubjectId)).ToList(), heldMeetings, unitsLeft);
                var without = picked.Keys
                    .Where(id => needs[id].Any(n => !heldSubjects.Contains(n.Needed.Id) && !picked.ContainsKey(n.Needed.Id)))
                    .ToList();
                if (without.Count == 0) break;
                alone.UnionWith(without);
            }

            var chosen = heldClasses.Concat(picked.Values.Select(id => published[id])).ToList();
            var taken = chosen.SelectMany(c => c.Meetings).ToList();

            (string Status, string Note) Explain(PlannedSubject s)
            {
                var first = needs[s.SubjectId].Where(n => !n.Together).Select(n => n.Needed.Code).Order().ToList();
                if (first.Count > 0) return ("Locked", $"Pass {string.Join(" and ", first)} first.");
                if (alone.Contains(s.SubjectId))
                {
                    var partners = needs[s.SubjectId].Select(n => n.Needed.Code).Order();
                    return ("Locked", $"Taken together with {string.Join(" and ", partners)}, which has no class for you yet.");
                }

                if (!classes[s.SubjectId].Any()) return ("NoClass", "No class is published yet.");
                var open = classes[s.SubjectId].Where(c => c.Open).ToList();
                if (open.Count == 0) return ("Full", "Every class is full. Ask the Registrar for a seat.");
                var free = open.Where(c => !DuringDuty(c)).ToList();
                if (free.Count == 0) return ("Conflict", "It is during your OJT duty. Request it below if your agency releases you for it.");
                if (free.Any(c => !TimetablePicker.Clashes(c.Meetings, taken)))
                {
                    return ("OverUnits", $"It would put you over your {limit.MaxUnits}-unit limit. The Registrar can allow an overload.");
                }
                var with = chosen.Where(c => free.Any(f => TimetablePicker.Clashes(f.Meetings, c.Meetings)))
                    .Select(c => c.Section.Subject!.Code).Distinct().Order();
                return ("Conflict", $"Every class with a seat is at the same time as {string.Join(" or ", with)}. Ask the Registrar for another class.");
            }

            RecommendedClassDto ToDto(PublishedClass c) => new(
                c.Section.Id, c.Section.SectionCode, $"{c.Section.ProgramCode} {c.Section.YearLevel}-{c.Section.Block}", !InBlock(c.Section),
                Math.Max(0, c.Section.Capacity - c.Section.EnrolledCount),
                c.Rows.Select(a => new RecommendedMeetingDto(a.TimeSlot!.Day.ToString(), a.TimeSlot.StartMinutes, a.TimeSlot.EndMinutes,
                    a.Room?.Name ?? string.Empty, a.FacultyProfile?.User?.FullName ?? string.Empty)).ToList());

            var subjects = plan.Subjects.Select(s =>
            {
                var seat = held.FirstOrDefault(h => h.SubjectId == s.SubjectId);
                Guid? section = seat?.SectionId ?? (picked.TryGetValue(s.SubjectId, out var id) ? id : null);
                (string status, string? note) = seat is not null ? (seat.Status.ToString(), null)
                    : section is not null ? ("Ready", null)
                    : Explain(s);
                return new RecommendedSubjectDto(s.SubjectId, s.Code, s.Title, s.Units, s.YearLevel, s.IsBackSubject, s.IsRepeat,
                    Reason(s, plan, irregular), status, note,
                    section is { } at && published.TryGetValue(at, out var c) ? ToDto(c) : null);
            }).ToList();

            // A regular student stays in the block their seats are in. An irregular one belongs to none.
            var options = blocks.Where(b => own is null || irregular || b == own).Order()
                .Select(b => new BlockOptionDto(b, $"{plan.ProgramCode} {plan.YearLevel}-{b}")).ToList();
            return new(irregular, false, credited.Count, credited.Sum(), block, options, subjects,
                irregular || history.RecordCount == 0 ? [] : await NoResultAsync(db, plan, history, heldSubjects, ct),
                limit.MaxUnits, limit.IsOverload, heldUnits);
        }

        private static string Reason(PlannedSubject subject, EnlistmentPlan plan, bool irregular) =>
            subject.IsRepeat ? "You have not passed it yet, so you take it again."
            : subject.IsBackSubject && irregular ? $"{YearLevelPolicy.Label(subject.YearLevel)} subject that was not credited in your evaluation."
            : $"{YearLevelPolicy.Label(subject.YearLevel)}, {plan.TermLabel} of your curriculum.";

        /// <summary>
        /// Subjects the curriculum placed before this term that the student has no result for: never taken, or not
        /// recorded yet. The plan cannot tell which, so it does not offer them. Without this line a subject missed in
        /// an earlier term (its class was full) would never be mentioned again.
        /// </summary>
        private static async Task<List<string>> NoResultAsync(
            AppDbContext db, EnlistmentPlan plan, AcademicHistory history, HashSet<Guid> held, CancellationToken ct)
        {
            var curriculumId = plan.Curriculum!.Id;
            var upTo = await db.Subjects.AsNoTracking()
                .Where(s => s.CurriculumId == curriculumId && !s.IsArchived && s.YearLevel <= plan.YearLevel)
                .Select(s => new { s.Id, s.Code, s.YearLevel, s.Term })
                .ToListAsync(ct);
            return upTo
                .Where(s => (s.YearLevel < plan.YearLevel || s.Term < plan.Term)
                    && !history.HasPassed(s.Id) && !history.OwedSubjectIds.Contains(s.Id) && !held.Contains(s.Id))
                .OrderBy(s => s.YearLevel).ThenBy(s => s.Term).ThenBy(s => s.Code)
                .Select(s => s.Code)
                .ToList();
        }

        /// <summary>
        /// The subjects in an order where a co-requisite is asked for before the subject that needs it. Asked for
        /// the other way round, the second would be refused for a seat the student is about to have.
        /// </summary>
        public static async Task<List<Guid>> CoRequisitesFirstAsync(AppDbContext db, List<Guid> subjects, CancellationToken ct)
        {
            var needs = (await db.SubjectPrerequisites.AsNoTracking()
                    .Where(p => subjects.Contains(p.SubjectId) && subjects.Contains(p.PrerequisiteSubjectId))
                    .Select(p => new { p.SubjectId, p.PrerequisiteSubjectId })
                    .ToListAsync(ct))
                .ToLookup(p => p.SubjectId, p => p.PrerequisiteSubjectId);

            var left = subjects.Distinct().ToList();
            var ordered = new List<Guid>();
            while (left.Count > 0)
            {
                // Two that name each other never become free, so take the rest as they are.
                var free = left.Where(s => !needs[s].Any(left.Contains)).ToList();
                if (free.Count == 0) free = [.. left];
                ordered.AddRange(free);
                left.RemoveAll(free.Contains);
            }
            return ordered;
        }

        private static string? Most(IEnumerable<string> blocks) =>
            blocks.Where(b => b.Length > 0).GroupBy(b => b).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault()?.Key;

        private sealed record HeldSeat(
            Guid SectionId, SlotRequestStatus Status, Guid SemesterId, DateOnly StartDate, Guid SubjectId,
            int Units, string ProgramCode, int YearLevel, string Block);

        /// <param name="Together">A co-requisite: taking it this term is enough. Otherwise it must be passed first.</param>
        private sealed record Need(Guid SubjectId, Subject Needed, bool Together);

        private sealed record PublishedClass(Section Section, List<ScheduleAssignment> Rows)
        {
            public List<TimeSlot> Meetings { get; } = Rows.Select(a => a.TimeSlot!).ToList();
            public bool Open => Section.EnrolledCount < Section.Capacity;
        }
    }
}
