using SENGENSystem.Server.Common.Formatting;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Scheduling.Engine;

namespace SENGENSystem.Server.Features.Scheduling.GenerateSchedule
{
    // Vertical slice: the Academic Head triggers CSP schedule generation for a semester
    // and reviews the result before publishing (FR-SCHED-01/06, FR-FAC-04).
    // Seed is optional: omit it for a fresh random arrangement each run, or pass a specific one
    // to reproduce a previous timetable exactly (the value is returned on every response).
    //
    // `ReplacePublished` is the answer to "yes, really rewrite it". Generation replaces the
    // semester's whole timetable — it is not additive, and it never was meant to be. It used to
    // clear only the unpublished draft, which meant regenerating a term whose schedule had already
    // been published left every published row in place and stacked a second timetable on top of
    // it: the board showed two classes in the same seat, and the counts double-read. Regenerating
    // over published rows is now a deliberate, confirmed act (they are a promise already emailed to
    // faculty and enrolled students), and anything less than confirmation is refused with a
    // preflight describing exactly what would be discarded.
    public record GenerateScheduleRequest(Guid? SemesterId, int? Seed = null, bool ReplacePublished = false);

    public record GenerateScheduleResponse(
        Guid SemesterId,
        string SemesterName,
        int SectionCount,
        // Meetings, not sections: a lecture-laboratory subject is placed as two separate
        // meetings, so this is the number the "placed" count is measured against.
        int MeetingCount,
        int AssignedCount,
        int Steps,
        int Seed,
        // What this run swept away, so the page can say so rather than leave the Academic Head to
        // infer it from a board that suddenly looks different.
        int ReplacedCount,
        int ReplacedPublishedCount,
        IReadOnlyList<ScheduleRowDto> Schedule,
        OptimizationSummaryDto Optimization);

    /// <summary>
    /// What the run achieved on the soft constraints. Zero hard violations is guaranteed;
    /// this is how good the result is <i>within</i> that guarantee, so the Academic Head can
    /// judge the timetable rather than take it on trust (FR-DASH-03).
    /// </summary>
    public record OptimizationSummaryDto(
        int PreferencesHonored,
        int PreferencesApplicable,
        double PreferenceHonorRatePct,
        double CohortIdleHours,
        double FacultyIdleHours,
        double LoadSpread,
        int MinLoadUnits,
        int MaxLoadUnits,
        bool LoadLooksUneven,
        double AverageRoomFitPct);

    public static class GenerateScheduleEndpoint
    {
        public static IEndpointRouteBuilder MapGenerateSchedule(this IEndpointRouteBuilder app)
        {
            app.MapPost("/api/scheduling/generate", HandleAsync)
                .RequireAuthorization(policy => policy.RequireRole(
                    nameof(UserRole.AcademicHead), nameof(UserRole.SchoolAdmin)));
            return app;
        }

        private static async Task<IResult> HandleAsync(
            GenerateScheduleRequest request,
            AppDbContext db,
            CspScheduler scheduler,
            AuditLog audit,
            Features.Reports.Live.ReportsBroadcaster broadcaster,
            ILoggerFactory loggerFactory,
            HttpContext http,
            CancellationToken cancellationToken)
        {
            var logger = loggerFactory.CreateLogger("ScheduleGeneration");
            var semester = request.SemesterId is { } id
                ? await db.Semesters.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
                : await db.Semesters.FirstOrDefaultAsync(s => s.IsActive, cancellationToken);

            if (semester is null)
            {
                return Results.BadRequest(new { message = "No target semester found. Activate a semester or pass a valid semesterId." });
            }

            if (semester.IsArchived)
            {
                return Results.Conflict(new { message = $"“{semester.Name}” is archived — its schedule is read-only." });
            }

            // A finalized draft is a deliberate sign-off; regenerating would silently discard it.
            // Require an explicit reopen first (FR-SCHED-06).
            var finalizedDraftExists = await db.ScheduleAssignments
                .AnyAsync(a => a.SemesterId == semester.Id && a.IsFinalized && !a.IsPublished, cancellationToken);
            if (finalizedDraftExists)
            {
                return Results.Conflict(new
                {
                    message = $"The {semester.Name} schedule is finalized and locked. Reopen it before regenerating."
                });
            }

            // The published-rewrite gate. Generation always replaces the semester's whole timetable;
            // when part of that timetable is already published, say so and make them mean it.
            var publishedCount = await db.ScheduleAssignments
                .CountAsync(a => a.SemesterId == semester.Id && a.IsPublished, cancellationToken);
            if (publishedCount > 0 && !request.ReplacePublished)
            {
                var publishedSections = await db.ScheduleAssignments.AsNoTracking()
                    .Where(a => a.SemesterId == semester.Id && a.IsPublished)
                    .Select(a => a.SectionId)
                    .Distinct()
                    .CountAsync(cancellationToken);
                // Students holding an approved seat are the people this actually lands on — their
                // class times move under them and have to be re-published and re-notified.
                var affectedStudents = await db.SlotRequests.AsNoTracking()
                    .CountAsync(r => r.Status == SlotRequestStatus.Approved
                        && r.Section!.SemesterId == semester.Id, cancellationToken);

                return Results.Conflict(new
                {
                    message = $"{semester.Name} already has a published schedule. Regenerating discards it "
                        + "and builds a completely new timetable — it does not add to what is there.",
                    requiresConfirmation = true,
                    publishedCount,
                    publishedSections,
                    affectedStudents,
                    reasons = new[]
                    {
                        $"{publishedCount} published class placement(s) across {publishedSections} section(s) will be deleted.",
                        affectedStudents > 0
                            ? $"{affectedStudents} approved student enlistment(s) will have their class times replaced."
                            : "No students hold an approved seat in this term yet.",
                        "The new timetable comes back as an unpublished draft — you must publish it again "
                            + "before students and faculty see it."
                    }
                });
            }

            // The timetable this run will replace, read now — the state the two gates above just
            // judged — and tracked, so each row carries the version it had at this moment. The engine
            // takes seconds; anything a board edit, finalize or publish does to these rows meanwhile
            // makes the delete at the end fail on its row version instead of discarding that change.
            // (Read after the engine, as it used to be, the rows came back already carrying any such
            // change, and the token had nothing left to catch.)
            var replaced = await db.ScheduleAssignments
                .Where(a => a.SemesterId == semester.Id)
                .ToListAsync(cancellationToken);

            // A new term starts with no section rows at all — they only ever came into existence
            // when someone dropped a class onto the board by hand, so a freshly activated semester
            // with a complete faculty load allocation still failed here with "no sections are
            // configured" and no way forward short of manual placement. The allocation already says
            // exactly which subject is delivered to which cohort, which is the same thing a section
            // is; derive the missing ones from it so activate → allocate → generate carries a term
            // over on its own (FR-SCHED-01, FR-FAC-01).
            var created = await EnsureSectionsFromLoadAsync(db, semester.Id, cancellationToken);
            if (created > 0)
            {
                audit.Record(AuditAction.ScheduleGenerated,
                    $"Created {created} section(s) for {semester.Name} from the faculty load allocation "
                    + "before generating its first schedule.",
                    "Semester", semester.Id.ToString());
                await db.SaveChangesAsync(cancellationToken);
            }

            // Ordering is not cosmetic here. The engine breaks scoring ties by input order, so
            // an unordered query would let SQL Server's row order decide the timetable — two
            // runs over identical data could differ, contradicting FR-SCHED-08. Every input the
            // engine sees is given a total order.
            var sections = await db.Sections
                .Include(s => s.Subject)
                .Where(s => s.SemesterId == semester.Id)
                .OrderBy(s => s.SectionCode).ThenBy(s => s.Id)
                .ToListAsync(cancellationToken);

            if (sections.Count == 0)
            {
                return Results.BadRequest(new
                {
                    message = $"No sections are configured for {semester.Name}, and none could be derived "
                        + "because nothing is allocated yet. Assign subjects to faculty on the Faculty load "
                        + "page for this term, then generate."
                });
            }

            // FR-SCHED-04: curriculum awareness — the offered sections must respect the
            // prerequisite/co-requisite structure before any timetable is attempted.
            var curriculumIssues = await ValidateCurriculumAsync(db, sections, cancellationToken);
            if (curriculumIssues.Count > 0)
            {
                return Results.UnprocessableEntity(new
                {
                    message = "The offered sections violate the curriculum's prerequisite/co-requisite structure.",
                    reasons = curriculumIssues,
                    steps = 0
                });
            }

            // Sections with a dangling subject would enter the engine with 0 units and no lab
            // flag — surface them instead of silently producing a wrong timetable.
            var orphaned = sections.Where(s => s.Subject is null).Select(s => s.SectionCode).ToList();
            if (orphaned.Count > 0)
            {
                return Results.UnprocessableEntity(new
                {
                    message = "Some sections reference a subject that no longer exists. Remove or fix them first.",
                    reasons = orphaned.Select(code => $"{code}: its subject was deleted.").ToList(),
                    steps = 0
                });
            }

            // Curriculum-aware archived check (FR-SCHED-04). An archived subject is legitimate when it
            // belongs to the curriculum its cohort is assigned to — that's exactly the "old cohort on
            // the retired catalog" case. It's only a data error when the archived subject is NOT part
            // of the cohort's curriculum (or the cohort has no curriculum to vouch for it): then the
            // Academic Head must drop the section or restore/repoint the subject.
            var cohorts = await db.ClassSections.AsNoTracking()
                .Where(c => c.SemesterId == semester.Id)
                .ToListAsync(cancellationToken);
            Guid? CohortCurriculumId(Section s) => cohorts.FirstOrDefault(c =>
                string.Equals(c.ProgramCode, s.ProgramCode, StringComparison.OrdinalIgnoreCase)
                && c.YearLevel == s.YearLevel
                && string.Equals(c.SectionName, s.Block, StringComparison.OrdinalIgnoreCase))?.CurriculumId;

            var retired = sections
                .Where(s => s.Subject!.IsArchived && CohortCurriculumId(s) != s.Subject!.CurriculumId)
                .ToList();
            if (retired.Count > 0)
            {
                return Results.UnprocessableEntity(new
                {
                    message = "Some sections offer archived subjects that aren't part of their cohort's curriculum. "
                        + "Point the class section at the matching curriculum, drop the section, or restore the subject.",
                    reasons = retired
                        .Select(s => $"{s.SectionCode}: {s.Subject!.Code} is archived and not in this cohort's curriculum" +
                            (s.Subject.ArchiveReason is null ? "." : $" ({s.Subject.ArchiveReason})."))
                        .ToList(),
                    steps = 0
                });
            }

            var rooms = await db.Rooms
                .OrderBy(r => r.Name).ThenBy(r => r.Id)
                .ToListAsync(cancellationToken);
            // Only the admin-configured allowable slots form the engine's grid (FR-SCHED-05) —
            // synthetic placement periods from earlier runs are excluded so they can't dilute it.
            // The configured class start time trims the front of that grid: periods that begin
            // before the teaching day opens are simply not offered to the engine, so the
            // institution moves its first class without editing the period grid itself.
            var generationSettings = await db.GetSettingsAsync(cancellationToken);
            var classDayStart = generationSettings.ClassDayStartMinutes;
            var allowableSlots = await db.TimeSlots
                .Where(t => t.IsAllowable)
                .OrderBy(t => t.Day).ThenBy(t => t.StartMinutes).ThenBy(t => t.Id)
                .ToListAsync(cancellationToken);
            var timeSlots = allowableSlots.Where(t => t.StartMinutes >= classDayStart).ToList();

            if (allowableSlots.Count > 0 && timeSlots.Count == 0)
            {
                return Results.BadRequest(new
                {
                    message = $"No time slots start at or after the configured class start time " +
                        $"({ClockText.Hhmm(classDayStart)}). Move the start time earlier, or add later periods."
                });
            }
            var faculty = await db.FacultyProfiles
                .Include(f => f.User)
                .OrderBy(f => f.EmployeeId).ThenBy(f => f.Id)
                .ToListAsync(cancellationToken);

            // Clear 400s for empty resource pools — friendlier than a doomed solver run.
            var missing = new List<string>();
            if (rooms.Count == 0) missing.Add("no rooms are configured (Academic setup → Rooms)");
            if (timeSlots.Count == 0) missing.Add("no time slots exist yet");
            if (faculty.Count == 0) missing.Add("no faculty profiles exist (User management)");
            if (missing.Count > 0)
            {
                return Results.BadRequest(new
                {
                    message = $"Cannot generate a schedule: {string.Join("; ", missing)}."
                });
            }

            // FR-SCHED-03: faculty time-slot preferences feed the engine's soft scoring.
            var preferences = (await db.FacultyTimePreferences.AsNoTracking().ToListAsync(cancellationToken))
                .GroupBy(p => p.FacultyProfileId)
                .ToDictionary(
                    g => g.Key,
                    g => (IReadOnlyList<PreferredWindow>)g
                        .Select(p => new PreferredWindow(p.Day, p.StartMinutes, p.EndMinutes))
                        .ToList());

            // H5 — faculty are only ever placed on subjects they were allocated. The engine does
            // not choose who teaches: it reads the Academic Head's load allocation (FR-FAC-01)
            // and places those decisions into rooms and time slots. A load assignment and a
            // section are linked through the cohort the subject is delivered to — Section
            // carries (SubjectId, ProgramCode, YearLevel, Block), ClassSection the matching
            // (ProgramCode, YearLevel, SectionName).
            var allocations = await db.FacultyLoadAssignments.AsNoTracking()
                .Where(l => l.SemesterId == semester.Id)
                .Include(l => l.ClassSection)
                .ToListAsync(cancellationToken);

            var facultyBySection = new Dictionary<Guid, Guid>();
            var unallocated = new List<string>();
            foreach (var s in sections)
            {
                var match = allocations.FirstOrDefault(l =>
                    l.SubjectId == s.SubjectId
                    && l.ClassSection != null
                    && string.Equals(l.ClassSection.ProgramCode, s.ProgramCode, StringComparison.OrdinalIgnoreCase)
                    && l.ClassSection.YearLevel == s.YearLevel
                    && string.Equals(l.ClassSection.SectionName, s.Block, StringComparison.OrdinalIgnoreCase));

                if (match is null)
                {
                    unallocated.Add(
                        $"{s.SectionCode}: no faculty member is allocated to teach {s.Subject!.Code} " +
                        $"to {s.ProgramCode} {s.YearLevel}-{s.Block}.");
                    continue;
                }

                facultyBySection[s.Id] = match.FacultyProfileId;
            }

            if (unallocated.Count > 0)
            {
                // Allocation is now a precondition of generation, not something the engine
                // improvises. Failing here — with the exact sections named — is far more
                // actionable than a dead end deep in the search.
                return Results.UnprocessableEntity(new
                {
                    message = "Every section needs a faculty allocation before a schedule can be generated. "
                        + "Assign the missing subjects on the Faculty load page, then regenerate.",
                    reasons = unallocated,
                    steps = 0
                });
            }

            // A fresh seed per run makes each generation a different valid arrangement; a caller
            // can pin one to reproduce an earlier timetable. Non-negative so it reads cleanly in
            // the audit trail and can be re-entered by hand.
            var seed = request.Seed ?? Random.Shared.Next(1, int.MaxValue);

            // Each section becomes one variable per delivery component: a lecture-laboratory
            // subject is two meetings (lecture hours in a lecture room, laboratory hours in the
            // laboratory it requires), everything else is one. Units are attached to the first
            // component only so faculty load is not counted twice for a split subject.
            var meetings = new List<SectionVar>();
            var malformed = new List<string>();
            foreach (var s in sections)
            {
                var subject = s.Subject!;
                var first = true;
                foreach (var component in subject.Components())
                {
                    var hours = subject.HoursFor(component);
                    if (hours <= 0)
                    {
                        malformed.Add(
                            $"{s.SectionCode}: {subject.Code} is {subject.Delivery.Label().ToLowerInvariant()} " +
                            $"but has no {component.ToString().ToLowerInvariant()} hours set — fix it on the Subjects page.");
                        continue;
                    }

                    meetings.Add(new SectionVar(
                        s.Id,
                        s.SectionCode,
                        s.ProgramCode,
                        s.CohortKey,
                        s.Capacity,
                        first ? subject.Units : 0,
                        component,
                        subject.RoomKindFor(component),
                        facultyBySection[s.Id],
                        RequiredMinutes: hours * 60));
                    first = false;
                }
            }

            if (malformed.Count > 0)
            {
                return Results.UnprocessableEntity(new
                {
                    message = "Some subjects have an incomplete lecture/laboratory hour split.",
                    reasons = malformed,
                    steps = 0
                });
            }

            // FR-SCHED-05: the soft-constraint weights are institution-tunable (the Academic Head
            // adjusts them on the soft-constraints panel). Fall back to the engine defaults for a
            // database seeded before they existed.
            var settings = generationSettings;
            var weights = new SoftWeights(
                settings.WeightPreference,
                settings.WeightIdleGap,
                settings.WeightRoomFit)
            {
                GapSaturationHours = settings.GapSaturationHours
            };

            var problem = new ScheduleProblem
            {
                Seed = seed,
                Weights = weights,
                // Engine safety budgets are institution-tunable (System Parameters, FR-SCHED-07).
                TimeBudget = TimeSpan.FromSeconds(Math.Clamp(settings.ScheduleTimeBudgetSeconds, 5, 120)),
                MaxSteps = Math.Clamp(settings.ScheduleMaxStepsThousands, 50, 5000) * 1000,
                Sections = meetings,
                Rooms = rooms.Select(r => new RoomOption(r.Id, r.Capacity, r.Kind)).ToList(),
                TimeSlots = timeSlots,
                Faculty = faculty.Select(f => new FacultyOption(
                    f.Id,
                    f.ProgramCode,
                    f.MaxLoadUnits,
                    preferences.GetValueOrDefault(f.Id),
                    // Name + employee ID so a failure message identifies a person, not a GUID.
                    string.IsNullOrWhiteSpace(f.EmployeeId)
                        ? f.User?.FullName ?? "(unknown)"
                        : $"{f.User?.FullName ?? "(unknown)"} ({f.EmployeeId})")).ToList()
            };

            ScheduleGenerationResult result;
            try
            {
                // CPU-bound search — run off the request thread so the 20s worst case
                // doesn't pin a request-processing thread.
                result = await Task.Run(() => scheduler.Solve(problem), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw; // client went away — let the pipeline handle it
            }
            catch (Exception ex)
            {
                // An engine bug must never bubble up as a bare 500 with no context. Give whoever
                // hit this a lead they can act on: a trace id that ties the message they see to
                // the full stack trace in the logs. The exception's own type and message stay
                // server-side (log + audit trail) — decided against showing them to the user, since
                // they can name internals (tables, paths, query text) and the id is enough to find them.
                var traceId = http.TraceIdentifier;
                logger.LogError(ex,
                    "Schedule generation for {Semester} ({SemesterId}) crashed [trace {TraceId}]",
                    semester.Name, semester.Id, traceId);
                audit.Record(AuditAction.ScheduleGenerationFailed,
                    $"Schedule generation for {semester.Name} crashed [trace {traceId}]: " +
                    $"{ex.GetType().Name}: {ex.Message}",
                    "Semester", semester.Id.ToString());
                await db.SaveChangesAsync(cancellationToken);
                return Results.Problem(
                    title: "Schedule generation failed unexpectedly.",
                    detail: "The scheduling engine hit an internal error. " +
                        $"Quote reference {traceId} when reporting this — it points to the full diagnostics in the server log.",
                    statusCode: StatusCodes.Status500InternalServerError,
                    extensions: new Dictionary<string, object?>
                    {
                        ["reference"] = traceId,
                        ["reasons"] = new[]
                        {
                            "The scheduling engine hit an internal error.",
                            $"Diagnostic reference: {traceId} (find the full stack trace in the server log by this id)."
                        }
                    });
            }

            if (!result.Success)
            {
                // 422: inputs are valid but no conflict-free schedule could be produced.
                audit.Record(AuditAction.ScheduleGenerationFailed,
                    $"Schedule generation for {semester.Name} found no conflict-free timetable after {result.Steps:N0} steps.",
                    "Semester", semester.Id.ToString());
                await db.SaveChangesAsync(cancellationToken);
                return Results.UnprocessableEntity(new
                {
                    message = $"Could not generate a conflict-free schedule for {semester.Name}.",
                    reasons = result.UnplacedReasons,
                    steps = result.Steps
                });
            }

            // Generation produces *the* timetable for the semester, so clear the semester's existing
            // one entirely — published rows included, which the gate above already made the caller
            // confirm. Clearing only the draft (the old behaviour) left published rows behind and
            // stacked the new timetable on top of them, double-booking every room and cohort on the
            // board. The replacement comes back as a fresh unpublished draft: publishing is the
            // Registrar's act, and a regenerated timetable has not had it yet.
            //
            // `replaced` was read before the engine ran. A row *changed* since then fails the delete
            // on its version (below); a row *added* since then — a class placed on the board during
            // the run — is in no list to delete, and the new timetable would be stacked on top of it,
            // double-booking its room and cohort. That case is refused here.
            var replacedIds = replaced.Select(a => a.Id).ToHashSet();
            var addedMeanwhile = await db.ScheduleAssignments.AsNoTracking()
                .AnyAsync(a => a.SemesterId == semester.Id && !replacedIds.Contains(a.Id), cancellationToken);
            if (addedMeanwhile)
            {
                return Results.Conflict(new
                {
                    message = $"Someone placed a class on the {semester.Name} schedule while it was generating. "
                        + "Nothing was saved — reload the schedule and generate again.",
                    reference = "schedule-concurrency"
                });
            }
            db.ScheduleAssignments.RemoveRange(replaced);

            // The engine returns each section as one contiguous block covering its weekly hours,
            // which may span several base periods (e.g. a 3-hour subject over two 90-minute slots).
            // The grid stores only atomic periods, so persist (find-or-create) a TimeSlot for the
            // whole block — the same on-demand period pattern the manual board uses. A cache keeps
            // blocks with identical (day, start, end) mapped to a single row.
            // Seed the cache from every existing period — allowable grid slots AND synthetic ones
            // persisted by earlier runs — so a block reuses an existing row instead of piling up
            // duplicate non-allowable periods across regenerations.
            var slotCache = new Dictionary<(DayOfWeek, int, int), TimeSlot>();
            var existingSlots = await db.TimeSlots
                .Where(t => t.IsAllowable || db.ScheduleAssignments.Any(a => a.TimeSlotId == t.Id))
                .ToListAsync(cancellationToken);
            foreach (var t in existingSlots) slotCache.TryAdd((t.Day, t.StartMinutes, t.EndMinutes), t);

            TimeSlot ResolveSlot(TimeSlot block)
            {
                var key = (block.Day, block.StartMinutes, block.EndMinutes);
                if (slotCache.TryGetValue(key, out var existing)) return existing;
                // A synthetic period persisting one placement — not part of the allowable grid.
                var created = new TimeSlot { Day = block.Day, StartMinutes = block.StartMinutes, EndMinutes = block.EndMinutes, IsAllowable = false };
                db.TimeSlots.Add(created);
                slotCache[key] = created;
                return created;
            }

            foreach (var a in result.Assignments)
            {
                var slot = ResolveSlot(a.Slot);
                db.ScheduleAssignments.Add(new ScheduleAssignment
                {
                    SemesterId = semester.Id,
                    SectionId = a.SectionId,
                    RoomId = a.RoomId,
                    TimeSlotId = slot.Id,
                    FacultyProfileId = a.FacultyProfileId
                });
            }

            var opt = result.Optimization;
            audit.Record(AuditAction.ScheduleGenerated,
                $"Generated a conflict-free schedule for {semester.Name} (seed {seed}): " +
                $"{result.Assignments.Count} of {meetings.Count} class meetings across {sections.Count} sections " +
                $"placed in {result.Steps:N0} search steps " +
                $"({opt.PreferenceHonorRatePct}% of time preferences honored, " +
                $"{opt.CohortIdleHours}h cohort idle time)." +
                // What it cost is part of the record: a regeneration that discarded a published
                // timetable must be traceable to whoever confirmed it.
                (replaced.Count == 0
                    ? " No previous timetable existed."
                    : $" Replaced {replaced.Count} existing placement(s)" +
                      (publishedCount > 0
                        ? $", {publishedCount} of them published — the term must be published again."
                        : " (all unpublished draft).")),
                "Semester", semester.Id.ToString());

            // Regeneration is the operation the other three race against: it deletes the existing
            // placements and inserts a fresh set. If a board edit, a finalize, or a publish touched
            // one of the rows being replaced while the engine was running — and the engine takes
            // seconds, so the window is real — the delete now fails rather than discarding a decision
            // somebody made in the meantime. The engine's own work is unaffected; only the write is
            // refused, and the Academic Head can rerun it against the current state.
            if (await ScheduleConcurrency.TrySaveAsync(db, "generate this schedule", cancellationToken)
                is { } conflict)
            {
                return conflict;
            }
            broadcaster.Announce("scheduling");

            var schedule = await LoadScheduleAsync(db, semester.Id, cancellationToken);

            return Results.Ok(new GenerateScheduleResponse(
                semester.Id,
                semester.Name,
                sections.Count,
                meetings.Count,
                result.Assignments.Count,
                result.Steps,
                seed,
                replaced.Count,
                publishedCount,
                schedule,
                new OptimizationSummaryDto(
                    opt.PreferencesHonored,
                    opt.PreferencesApplicable,
                    opt.PreferenceHonorRatePct,
                    opt.CohortIdleHours,
                    opt.FacultyIdleHours,
                    opt.LoadSpread,
                    opt.MinLoadUnits,
                    opt.MaxLoadUnits,
                    opt.LoadLooksUneven,
                    opt.AverageRoomFitPct)));
        }


        /// <summary>
        /// Creates a <see cref="Section"/> for every (subject, cohort) the semester's faculty load
        /// allocation names but that has no section row yet, and returns how many were added.
        /// Mirrors the board's own find-or-create — the two must agree on what a section is, or the
        /// generator and the board would build different offerings from the same allocation.
        /// Idempotent: a run where every allocation already has its section adds nothing.
        /// </summary>
        private static async Task<int> EnsureSectionsFromLoadAsync(
            AppDbContext db, Guid semesterId, CancellationToken cancellationToken)
        {
            var allocations = await db.FacultyLoadAssignments.AsNoTracking()
                .Where(l => l.SemesterId == semesterId)
                .Include(l => l.Subject)
                .Include(l => l.ClassSection)
                .ToListAsync(cancellationToken);
            if (allocations.Count == 0) return 0;

            var existing = await db.Sections.AsNoTracking()
                .Where(s => s.SemesterId == semesterId)
                .Select(s => new { s.SubjectId, s.ProgramCode, s.YearLevel, s.Block })
                .ToListAsync(cancellationToken);
            var have = existing
                .Select(s => (s.SubjectId, s.ProgramCode.ToUpperInvariant(), s.YearLevel, s.Block.ToUpperInvariant()))
                .ToHashSet();

            var capacity = await db.GetSectionCapacityCapAsync(cancellationToken);
            var added = 0;

            foreach (var load in allocations)
            {
                // An allocation with no cohort or a deleted subject cannot describe a section; the
                // existing validation downstream reports those far better than a silent skip would.
                if (load.ClassSection is not { } cohort || load.Subject is null) continue;

                var key = (load.SubjectId, cohort.ProgramCode.ToUpperInvariant(), cohort.YearLevel,
                    cohort.SectionName.ToUpperInvariant());
                if (!have.Add(key)) continue;

                db.Sections.Add(new Section
                {
                    SubjectId = load.SubjectId,
                    SemesterId = semesterId,
                    SectionCode = $"{cohort.ProgramCode}-{cohort.YearLevel}{cohort.SectionName}-{load.Subject.Code}",
                    ProgramCode = cohort.ProgramCode,
                    YearLevel = cohort.YearLevel,
                    Block = cohort.SectionName,
                    Capacity = capacity
                });
                added++;
            }

            return added;
        }

        /// <summary>
        /// FR-SCHED-04: validates the semester's offerings against `SubjectPrerequisite` edges.
        /// A prerequisite placed *later* in the curriculum than its dependent is a sequencing
        /// error; a prerequisite in the *same* year/term is a co-requisite, so every cohort
        /// offered the dependent must be offered the co-requisite too.
        /// </summary>
        private static async Task<List<string>> ValidateCurriculumAsync(
            AppDbContext db, List<Section> sections, CancellationToken cancellationToken)
        {
            var issues = new List<string>();
            var edges = await db.SubjectPrerequisites.AsNoTracking()
                .Include(p => p.Subject)
                .Include(p => p.PrerequisiteSubject)
                .ToListAsync(cancellationToken);

            static int CurriculumOrder(Subject s) =>
                s.YearLevel * 2 + (s.Term == SemesterTerm.SecondSemester ? 1 : 0);
            static string Where(Subject s) =>
                $"Year {s.YearLevel} {(s.Term == SemesterTerm.SecondSemester ? "2nd" : "1st")} Sem";

            foreach (var edge in edges)
            {
                if (edge.Subject is null || edge.PrerequisiteSubject is null) continue;
                var dependent = edge.Subject;
                var prerequisite = edge.PrerequisiteSubject;

                if (CurriculumOrder(prerequisite) > CurriculumOrder(dependent))
                {
                    issues.Add(
                        $"{dependent.Code} requires {prerequisite.Code}, but the curriculum places " +
                        $"{prerequisite.Code} later ({Where(prerequisite)}) than {dependent.Code} ({Where(dependent)}).");
                    continue;
                }

                if (SubjectPrerequisite.IsCoRequisitePair(dependent, prerequisite))
                {
                    // Same year/term — a co-requisite pair: each cohort taking the dependent
                    // this semester must be offered the co-requisite alongside it.
                    var dependentCohorts = sections
                        .Where(s => s.SubjectId == dependent.Id)
                        .Select(s => s.CohortKey);
                    var prerequisiteCohorts = sections
                        .Where(s => s.SubjectId == prerequisite.Id)
                        .Select(s => s.CohortKey)
                        .ToHashSet();
                    foreach (var cohort in dependentCohorts.Where(c => !prerequisiteCohorts.Contains(c)))
                    {
                        issues.Add(
                            $"Block {cohort} is offered {dependent.Code} but not its same-term " +
                            $"co-requisite {prerequisite.Code} — add a {prerequisite.Code} section for that block.");
                    }
                }
            }

            return issues;
        }

        private static async Task<List<ScheduleRowDto>> LoadScheduleAsync(
            AppDbContext db, Guid semesterId, CancellationToken cancellationToken)
        {
            var rows = await db.ScheduleAssignments
                .Where(a => a.SemesterId == semesterId)
                .Include(a => a.Section).ThenInclude(s => s!.Subject)
                .Include(a => a.Room)
                .Include(a => a.TimeSlot)
                .Include(a => a.FacultyProfile).ThenInclude(f => f!.User)
                .ToListAsync(cancellationToken);

            return rows
                .OrderBy(a => a.Section!.CohortKey)
                .ThenBy(a => a.TimeSlot!.Day)
                .ThenBy(a => a.TimeSlot!.StartMinutes)
                .Select(ScheduleRowDto.From)
                .ToList();
        }
    }
}
