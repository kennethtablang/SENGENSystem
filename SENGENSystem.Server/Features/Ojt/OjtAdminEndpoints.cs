using System.Globalization;
using System.Security.Claims;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Files;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Clearance;

namespace SENGENSystem.Server.Features.Ojt
{
    public record OjtRequirementRequest(int RequiredHours, int MaxHoursPerDay, bool ApplyToExisting);

    public record OjtSubjectFlagRequest(bool IsInternship);

    public record EstablishmentDecisionRequest(string? Action, string? Remarks);

    public record MoaSignedRequest(string? SignedOn);

    public record MoaCancelRequest(string? Remarks);

    public record MarkReadyRequest(string? StartDate);

    public record DayReviewRequest(List<Guid>? DayIds, string? Action, string? Remarks);

    public record ReopenDayRequest(string? Reason);

    public record CompleteOjtRequest(string? FinalGrade);

    public record DeclineTerminationRequest(string? Remarks);

    /// <summary>
    /// Vertical slice: the Academic Head's side of OJT Monitoring — required hours per program,
    /// which subjects are OJT subjects, the monitoring roster, establishment confirmation, the MOA
    /// (generate → released → signed), marking students ready, reviewing duty days, completion,
    /// terminations, and the term report.
    /// </summary>
    public static class OjtAdminEndpoints
    {
        /// <summary>CMO 25 s. 2015 Sec. 8.3: a BSIT internship cannot be set below this (BR-O3).</summary>
        public const int BsitMinimumHours = 486;

        public static IEndpointRouteBuilder MapOjtAdmin(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/ojt/admin")
                // The Super Admin (and School Admin) pass too: SchoolAdminClaimsTransformation gives
                // the admins every role. The Super Admin's sidebar shows these pages; the School Admin's does not.
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.AcademicHead)));

            group.MapGet("setup", GetSetupAsync);
            group.MapPut("requirements/{program}", SaveRequirementAsync);
            group.MapPut("subjects/{subjectId:guid}", FlagSubjectAsync);
            group.MapGet("templates/moa", GetMoaTemplateAsync);
            group.MapPut("templates/moa", SaveMoaTemplateAsync);
            group.MapPost("templates/moa/preview", PreviewMoaTemplateAsync);
            group.MapGet("papers", GetPaperDetailsAsync);
            group.MapPut("papers", SavePaperDetailsAsync);
            group.MapGet("placements/{id:guid}/endorsement/pdf", EndorsementPdfAsync).CoordinatorsToo();
            group.MapGet("students/{ojtId:guid}/consent/pdf", ConsentPdfAsync).CoordinatorsToo();
            group.MapGet("students/{ojtId:guid}/resume/pdf", ResumePdfAsync).CoordinatorsToo();
            group.MapGet("students", ListStudentsAsync).CoordinatorsToo();
            group.MapGet("students/{ojtId:guid}", GetStudentAsync).CoordinatorsToo();
            group.MapGet("attendance", AttendanceAsync).CoordinatorsToo();
            group.MapGet("days/{dayId:guid}", GetDayAsync).CoordinatorsToo();
            group.MapPost("days/review", ReviewDaysAsync).CoordinatorsToo();
            group.MapPost("days/{dayId:guid}/reopen", ReopenDayAsync).CoordinatorsToo();
            group.MapPost("placements/{id:guid}/establishment", DecideEstablishmentAsync).CoordinatorsToo();
            group.MapPost("placements/{id:guid}/moa/generate", GenerateMoaAsync);
            group.MapGet("placements/{id:guid}/moa/pdf", MoaPdfAsync).CoordinatorsToo();
            group.MapPost("placements/{id:guid}/moa/released", MoaReleasedAsync);
            group.MapPost("placements/{id:guid}/moa/signed", MoaSignedAsync);
            group.MapPost("placements/{id:guid}/moa/scan", MoaScanAsync).DisableAntiforgery();
            group.MapPost("placements/{id:guid}/moa/cancel", MoaCancelAsync);
            group.MapPut("placements/{id:guid}/duty-schedule", SaveDutyScheduleAsync).CoordinatorsToo();
            group.MapPost("placements/{id:guid}/ready", MarkReadyAsync);
            group.MapPost("placements/{id:guid}/terminate", TerminateAsync).DisableAntiforgery();
            group.MapPost("placements/{id:guid}/termination-request/decline", DeclineTerminationAsync);
            group.MapPost("students/{ojtId:guid}/complete", CompleteAsync);
            group.MapGet("report", ReportAsync).CoordinatorsToo();
            group.MapGet("students/{ojtId:guid}/journal/pdf", JournalPdfAsync).CoordinatorsToo();
            return app;
        }

        private static IResult Bad(string message) => Results.BadRequest(new { message });

        private static IResult Conflict(string message) => Results.Conflict(new { message });

        private static async Task<Semester?> ActiveSemesterAsync(AppDbContext db, CancellationToken ct) =>
            await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);

        /// <summary>The term asked for, or the active one.</summary>
        private static Task<Semester?> TermAsync(AppDbContext db, Guid? semesterId, CancellationToken ct) =>
            semesterId is { } id ? db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct) : ActiveSemesterAsync(db, ct);

        /// <summary>Each term's daily limit per program: a carried-over OJT keeps its own term's.</summary>
        private static async Task<Dictionary<(Guid, ProgramTrack), int>> CapsAsync(AppDbContext db, CancellationToken ct) =>
            await db.OjtRequirements.AsNoTracking().ToDictionaryAsync(r => (r.SemesterId, r.Program), r => r.MaxHoursPerDay, ct);

        private static int Cap(Dictionary<(Guid, ProgramTrack), int> caps, Guid semesterId, ProgramTrack program) =>
            caps.TryGetValue((semesterId, program), out var cap) ? cap : OjtCommon.FallbackMaxHoursPerDay;

        // ------------------------------------------------------------------ setup

        // GET /api/ojt/admin/setup — required hours per program and the OJT subject flags.
        private static async Task<IResult> GetSetupAsync(AppDbContext db, CancellationToken ct)
        {
            var semester = await ActiveSemesterAsync(db, ct);
            if (semester is null) return Results.Ok(new { semester = (object?)null, programs = Array.Empty<object>(), subjects = Array.Empty<object>() });

            var requirements = await db.OjtRequirements.AsNoTracking().Where(r => r.SemesterId == semester.Id).ToListAsync(ct);
            var activeOjts = await db.StudentOjts.AsNoTracking()
                .Where(o => o.SemesterId == semester.Id && o.Status != OjtStatus.Completed)
                .Select(o => o.StudentRegistration!.Program)
                .ToListAsync(ct);

            var programs = Enum.GetValues<ProgramTrack>().Select(p =>
            {
                var req = requirements.FirstOrDefault(r => r.Program == p);
                return new
                {
                    program = p.ToString(),
                    label = OjtCommon.ProgramLabel(p),
                    requiredHours = req?.RequiredHours,
                    maxHoursPerDay = req?.MaxHoursPerDay,
                    updatedAtUtc = OjtCommon.Utc(req?.UpdatedAtUtc),
                    studentsOnOjt = activeOjts.Count(x => x == p)
                };
            }).ToList();

            // The live catalog, plus anything actually offered this term (a section of an archived
            // curriculum's subject still enrolls students) and anything already flagged.
            var semesterId = semester.Id;
            var subjects = await db.Subjects.AsNoTracking()
                .Where(s => s.IsInternship
                    || (!s.IsArchived && s.Curriculum != null && !s.Curriculum.IsArchived)
                    || db.Sections.Any(x => x.SubjectId == s.Id && x.SemesterId == semesterId))
                .OrderBy(s => s.ProgramCode).ThenBy(s => s.YearLevel).ThenBy(s => s.Code)
                .Select(s => new
                {
                    id = s.Id, code = s.Code, title = s.Title, programCode = s.ProgramCode, yearLevel = s.YearLevel,
                    isInternship = s.IsInternship,
                    offeredThisTerm = db.Sections.Any(x => x.SubjectId == s.Id && x.SemesterId == semesterId)
                })
                .ToListAsync(ct);

            // What still stops students, or leaves gaps on their papers, in plain words.
            var todo = new List<string>();
            if (!subjects.Any(s => s.isInternship && s.offeredThisTerm))
            {
                todo.Add("No subject offered this term is marked as an OJT subject, so no student sees My OJT. Tick it under OJT subjects.");
            }
            var enrolled = OjtCommon.EnrolledRegistrationIds(db, semester.Id);
            var onOjt = await db.StudentRegistrations.Where(r => enrolled.Contains(r.Id)).Select(r => r.Program).Distinct().ToListAsync(ct);
            todo.AddRange(onOjt.Where(p => requirements.All(r => r.Program != p)).OrderBy(p => p)
                .Select(p => $"{p}: set the required hours for this term. Its students cannot start until then."));
            var paper = await db.OjtPaperDetails.AsNoTracking().FirstOrDefaultAsync(ct);
            if (string.IsNullOrWhiteSpace(paper?.SchoolAdministrator) || string.IsNullOrWhiteSpace(paper?.AcademicHead))
            {
                todo.Add("Enter the School Administrator's and Academic Head's names under Names on the papers. Until then the MOA prints blank lines.");
            }

            return Results.Ok(new
            {
                todo,
                semester = new { id = semester.Id, name = semester.Name },
                bsitMinimumHours = BsitMinimumHours,
                programs,
                subjects
            });
        }

        // PUT /api/ojt/admin/requirements/{program} — OJT-01/02/04.
        private static async Task<IResult> SaveRequirementAsync(
            string program, OjtRequirementRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            if (!Enum.TryParse<ProgramTrack>(program, true, out var track)) return Results.NotFound(new { message = "Unknown program." });
            if (request.RequiredHours <= 0 || request.RequiredHours > 2000) return Bad("Required hours must be between 1 and 2000.");
            if (request.MaxHoursPerDay is < 1 or > 24) return Bad("The daily limit must be between 1 and 24 hours.");
            var semester = await ActiveSemesterAsync(db, ct);
            if (semester is null) return Conflict("There is no active term.");

            var req = await db.OjtRequirements.FirstOrDefaultAsync(r => r.Program == track && r.SemesterId == semester.Id, ct);
            var before = req is null ? "unset" : $"{req.RequiredHours} h, {req.MaxHoursPerDay} h/day";
            if (req is null)
            {
                req = new OjtRequirement { Program = track, SemesterId = semester.Id };
                db.OjtRequirements.Add(req);
            }
            req.RequiredHours = request.RequiredHours;
            req.MaxHoursPerDay = request.MaxHoursPerDay;
            req.SetByUserId = OjtCommon.UserId(principal)!.Value;
            req.UpdatedAtUtc = DateTime.UtcNow;

            // OJT-04: students already on OJT keep their hours unless the Academic Head says otherwise.
            var ojts = await db.StudentOjts
                .Where(o => o.SemesterId == semester.Id && o.StudentRegistration!.Program == track && o.Status != OjtStatus.Completed)
                .ToListAsync(ct);
            var updated = 0;
            foreach (var ojt in ojts)
            {
                if (ojt.RequiredHours == 0 || request.ApplyToExisting)
                {
                    if (ojt.RequiredHours != request.RequiredHours) updated++;
                    ojt.RequiredHours = request.RequiredHours;
                }
            }

            audit.Record(AuditAction.OjtRequirementSaved,
                $"OJT hours for {track} in {semester.Name} changed from {before} to {req.RequiredHours} h, {req.MaxHoursPerDay} h/day"
                    + (updated > 0 ? $"; applied to {updated} student(s) already on OJT." : "."),
                nameof(OjtRequirement), req.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = $"Saved. {track} requires {req.RequiredHours} hours." + (updated > 0 ? $" Updated {updated} student(s) already on OJT." : string.Empty) });
        }

        // PUT /api/ojt/admin/subjects/{id} — mark a subject as the program's OJT subject.
        private static async Task<IResult> FlagSubjectAsync(Guid subjectId, OjtSubjectFlagRequest request, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Id == subjectId, ct);
            if (subject is null) return Results.NotFound(new { message = "Subject not found." });
            if (subject.IsInternship == request.IsInternship) return Results.Ok(new { message = "No change." });
            subject.IsInternship = request.IsInternship;
            audit.Record(AuditAction.OjtSubjectFlagged,
                $"{subject.Code} {subject.Title} {(request.IsInternship ? "marked as" : "no longer")} an OJT subject.",
                nameof(Subject), subject.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = request.IsInternship ? $"{subject.Code} is now an OJT subject." : $"{subject.Code} is no longer an OJT subject." });
        }

        // ------------------------------------------------------------------ monitoring

        // GET /api/ojt/admin/students?program=&block=&status=&semesterId= — OJT-05/28/30. The active term
        // also lists earlier terms' OJTs that are not finished: their hours and reviews go on.
        private static async Task<IResult> ListStudentsAsync(string? program, string? block, string? status, Guid? semesterId, OjtScope scope, AppDbContext db, CancellationToken ct)
        {
            var semester = await TermAsync(db, semesterId, ct);
            if (semester is null) return Results.Ok(new { semester = (object?)null, students = Array.Empty<object>() });

            if (semester.IsActive) await OjtCommon.EnsureStudentOjtsAsync(db, semester.Id, ct);
            var caps = await CapsAsync(db, ct);
            var blocks = await OjtCommon.OjtBlocksAsync(db, semester.Id, ct);
            // Students still enrolled in an OJT subject, plus anyone who already has OJT activity (a
            // dropped subject or a changed flag must not hide recorded hours from the Academic Head).
            var enrolled = await OjtCommon.EnrolledRegistrationIds(db, semester.Id).ToListAsync(ct);
            var active = semester.IsActive;
            var ojts = await OjtCommon.SummariesAsync(db,
                o => (o.SemesterId == semester.Id && (enrolled.Contains(o.StudentRegistrationId) || o.Placements.Any()))
                    || (active && o.SemesterId != semester.Id && o.Status != OjtStatus.Completed
                        && o.Placements.Any(p => p.Status == PlacementStatus.Preparing || p.Status == PlacementStatus.Ready
                            || p.DutyDays.Any(d => d.Status == DutyDayStatus.Submitted))), ct);
            ojts = ojts.Where(o => scope.Covers(o.StudentRegistration!)).ToList();
            var terms = await db.Semesters.AsNoTracking()
                .Where(s => s.IsActive || s.Id == semester.Id || db.StudentOjts.Any(o => o.SemesterId == s.Id && o.Placements.Any()))
                .OrderByDescending(s => s.StartDate).Select(s => new { id = s.Id, name = s.Name, isActive = s.IsActive }).ToListAsync(ct);
            var overlaps = await OjtDutySchedule.ClassOverlapsAsync(db, ojts.Select(o => o.StudentRegistrationId).ToList(), semester.Id, ct);
            var today = OjtCommon.Today;

            var rows = ojts.Select(o =>
            {
                var reg = o.StudentRegistration!;
                var cap = Cap(caps, o.SemesterId, reg.Program);
                var hours = OjtCommon.Hours(o, cap);
                var live = OjtCommon.Live(o);
                var current = live ?? o.Placements.OrderByDescending(p => p.PlacementNo).FirstOrDefault();
                var flags = OjtCommon.Flags(o, live, hours, cap, today, semester.EndDate);
                if (!caps.ContainsKey((o.SemesterId, reg.Program))) flags.Insert(0, "Required hours not set");
                if (overlaps.ContainsKey(reg.Id)) flags.Add("Duty overlaps a class");
                return new
                {
                    id = o.Id,
                    studentNumber = reg.OfficialStudentNumber ?? reg.StudentNumber,
                    name = $"{reg.LastName}, {reg.FirstName}",
                    program = reg.Program.ToString(),
                    block = blocks.TryGetValue(reg.Id, out var b) ? b : string.Empty,
                    status = o.Status.ToString(),
                    hours,
                    agency = current?.HostEstablishment?.Name,
                    placementNo = current?.PlacementNo,
                    placementStatus = current?.Status.ToString(),
                    establishmentStatus = current?.EstablishmentStatus.ToString(),
                    moaStatus = current?.MoaStatus.ToString(),
                    startDate = current?.StartDate?.ToString("yyyy-MM-dd"),
                    pendingDays = o.Placements.SelectMany(p => p.DutyDays).Count(d => d.Status == DutyDayStatus.Submitted),
                    terminationRequested = live?.TerminationRequestedAtUtc is not null && live.TerminationRequestRemarks is null,
                    // Not a flag: nothing is wrong, the OJT is only from an earlier term.
                    carriedOverFrom = o.SemesterId == semester.Id ? null : terms.First(t => t.id == o.SemesterId).name,
                    flags
                };
            })
            .Where(r => string.IsNullOrEmpty(program) || program == "All" || r.program == program)
            .Where(r => string.IsNullOrEmpty(block) || block == "All" || r.block == block)
            .Where(r => string.IsNullOrEmpty(status) || status == "All" || r.status == status
                || (status == "NeedsAction" && (r.pendingDays > 0 || r.moaStatus is nameof(MoaStatus.AgencySubmitted) or nameof(MoaStatus.AgencyTermsSubmitted) || r.establishmentStatus == nameof(EstablishmentReview.Submitted) || r.terminationRequested))
                || (status == "Flagged" && r.flags.Count > 0))
            .OrderBy(r => r.name)
            .ToList();

            return Results.Ok(new
            {
                semester = new { id = semester.Id, name = semester.Name },
                terms,
                coordinates = scope.Programs?.Select(p => p.ToString()).Order(),
                blocks = blocks.Where(b => !scope.IsCoordinator || ojts.Any(o => o.StudentRegistrationId == b.Key)).Select(b => b.Value).Distinct().OrderBy(b => b).ToList(),
                students = rows
            });
        }

        // GET /api/ojt/admin/students/{id} — one student's agencies, MOA, days and documents (OJT-40).
        private static async Task<IResult> GetStudentAsync(Guid ojtId, OjtScope scope, AppDbContext db, CancellationToken ct)
        {
            var ojt = await OjtCommon.LoadAsync(db, o => o.Id == ojtId, ct);
            if (ojt is null) return Results.NotFound(new { message = "Student OJT not found." });
            var reg = ojt.StudentRegistration!;
            var requirement = await OjtCommon.RequirementAsync(db, reg.Program, ojt.SemesterId, ct);
            var cap = requirement?.MaxHoursPerDay ?? OjtCommon.FallbackMaxHoursPerDay;
            var hours = OjtCommon.Hours(ojt, cap);
            var termEnd = await db.Semesters.AsNoTracking().Where(s => s.Id == ojt.SemesterId).Select(s => (DateOnly?)s.EndDate).FirstOrDefaultAsync(ct);

            var documents = ojt.Placements.SelectMany(p => p.Documents).ToList();
            var changes = await OjtTimeLog.ChangesAsync(db, ojt.Placements.Select(p => p.Id).ToList(), null, ct);
            var overlaps = await OjtDutySchedule.ClassOverlapsAsync(db, [reg.Id], (await ActiveSemesterAsync(db, ct))?.Id ?? ojt.SemesterId, ct);
            var paper = await OjtPapers.DetailsAsync(db, ct);
            var hasMedical = documents.Any(d => d.Type == OjtDocumentType.MedicalCertificate);
            var hasConsent = documents.Any(d => d.Type == OjtDocumentType.ParentalConsent);

            return Results.Ok(new
            {
                id = ojt.Id,
                canDecide = !scope.IsCoordinator, // the MOA, the start and the end of an OJT are the Academic Head's
                pace = OjtCommon.Pace(ojt, OjtCommon.Live(ojt), cap, OjtCommon.Today, termEnd),
                student = new
                {
                    name = reg.FullName,
                    studentNumber = reg.OfficialStudentNumber ?? reg.StudentNumber,
                    program = reg.Program.ToString(),
                    email = reg.Email,
                    mobile = reg.MobileNumber
                },
                status = ojt.Status.ToString(),
                finalGrade = ojt.FinalGrade,
                completedAtUtc = OjtCommon.Utc(ojt.CompletedAtUtc),
                requirementSet = requirement is not null,
                maxHoursPerDay = cap,
                hours,
                dutyOverlaps = overlaps.GetValueOrDefault(reg.Id) ?? [],
                canComplete = ojt.Status != OjtStatus.Completed && ojt.RequiredHours > 0 && hours.ApprovedHours >= ojt.RequiredHours,
                hasResume = await db.ResumeProfiles.AnyAsync(r => r.StudentRegistrationId == reg.Id, ct),
                blankOnPapers = OjtPapers.Missing(paper, reg.Program),
                missingDocuments = new[] { hasMedical ? null : "Medical certificate", hasConsent ? null : "Parental consent" }
                    .Where(x => x is not null).ToList(),
                placements = ojt.Placements.OrderByDescending(p => p.PlacementNo).Select(OjtCommon.PlacementDto).ToList(),
                days = ojt.Placements
                    .SelectMany(p => p.DutyDays.Select(d => new { p.PlacementNo, d }))
                    .OrderByDescending(x => x.d.WorkDate)
                    .Select(x => new
                    {
                        placementNo = x.PlacementNo,
                        day = OjtCommon.DaySummary(x.d, cap),
                        changes = changes.GetValueOrDefault((x.d.PlacementId, x.d.WorkDate))
                    })
                    .ToList()
            });
        }

        // GET /api/ojt/admin/attendance?date= — everyone expected on duty that day: who is in, who is
        // out, who has not timed in, and which records to look at twice.
        private static async Task<IResult> AttendanceAsync(string? date, OjtScope scope, AppDbContext db, CancellationToken ct)
        {
            var today = OjtCommon.Today;
            var on = today;
            if (!string.IsNullOrWhiteSpace(date)
                && !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out on))
            {
                return Bad("Choose a date.");
            }
            if (on > today) return Bad("Choose today or an earlier date.");

            // By date, not by term: an OJT may run past the end of its term.
            var caps = await CapsAsync(db, ct);
            var dayByPlacement = (await OjtCommon.DayTimesAsync(db,
                    db.DutyDays.Where(d => d.WorkDate == on), ct))
                .ToDictionary(d => d.PlacementId);
            var withRecord = dayByPlacement.Keys.ToList();
            // Started at an agency by that day and not yet ended, or with a record on it anyway.
            var placements = await db.OjtPlacements.AsNoTracking()
                .Include(p => p.HostEstablishment)
                .Include(p => p.StudentOjt).ThenInclude(o => o!.StudentRegistration)
                .Where(p => (p.StartDate != null && p.StartDate <= on && (p.EndDate == null || p.EndDate >= on)) || withRecord.Contains(p.Id))
                .ToListAsync(ct);
            placements.RemoveAll(p => !scope.Covers(p.StudentOjt!.StudentRegistration!));
            var changes = await OjtTimeLog.ChangesAsync(db, placements.Select(p => p.Id).ToList(), on, ct);

            var rows = placements.Select(p =>
            {
                var reg = p.StudentOjt!.StudentRegistration!;
                var day = dayByPlacement.GetValueOrDefault(p.Id);
                var punches = day?.Punches.OrderBy(x => x.TimeInUtc).ToList() ?? [];
                var open = punches.Any(x => x.TimeOutUtc is null);
                var missed = day is not null && OjtTimeLog.IsMissed(day);
                return new
                {
                    ojtId = p.StudentOjtId,
                    dayId = day?.Id,
                    name = $"{reg.LastName}, {reg.FirstName}",
                    studentNumber = reg.OfficialStudentNumber ?? reg.StudentNumber,
                    program = reg.Program.ToString(),
                    agency = p.HostEstablishment?.Name,
                    state = punches.Count == 0 ? "NotTimedIn" : !open ? "TimedOut" : missed ? "NoTimeOut" : "OnDuty",
                    punches = punches.Select(OjtCommon.PunchDto).ToList(),
                    workedHours = day is null ? 0 : OjtCommon.Round(OjtCommon.WorkedMinutes(day, Cap(caps, p.StudentOjt!.SemesterId, reg.Program)) / 60.0),
                    dayStatus = day?.Status.ToString(),
                    alerts = day is null ? [] : OjtTimeLog.Alerts(day),
                    changes = changes.GetValueOrDefault((p.Id, on))
                };
            }).OrderBy(r => r.name).ToList();

            return Results.Ok(new { date = on.ToString("yyyy-MM-dd"), isToday = on == today, rows });
        }

        // GET /api/ojt/admin/days/{id} — the day's DTR, journal and images together (OJT-26).
        private static async Task<IResult> GetDayAsync(Guid dayId, AppDbContext db, CancellationToken ct)
        {
            var day = await db.DutyDays.AsNoTracking()
                .Include(d => d.Punches).Include(d => d.Images)
                .Include(d => d.Placement).ThenInclude(p => p!.StudentOjt).ThenInclude(o => o!.StudentRegistration)
                .FirstOrDefaultAsync(d => d.Id == dayId, ct);
            if (day is null) return Results.NotFound(new { message = "Duty day not found." });
            var reg = day.Placement!.StudentOjt!.StudentRegistration!;
            var requirement = await OjtCommon.RequirementAsync(db, reg.Program, day.Placement.StudentOjt.SemesterId, ct);
            return Results.Ok(new
            {
                studentName = reg.FullName,
                day = OjtCommon.DayDetail(day, requirement?.MaxHoursPerDay ?? OjtCommon.FallbackMaxHoursPerDay),
                log = await OjtTimeLog.ForDayAsync(db, day, ct)
            });
        }

        // POST /api/ojt/admin/days/review — approve or return one or several days (OJT-26/27, BR-O8).
        private static async Task<IResult> ReviewDaysAsync(
            DayReviewRequest request, ClaimsPrincipal principal, OjtScope scope, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var ids = request.DayIds?.Distinct().ToList() ?? [];
            if (ids.Count == 0) return Bad("Choose at least one duty day.");
            var approve = string.Equals(request.Action, "approve", StringComparison.OrdinalIgnoreCase);
            var reject = string.Equals(request.Action, "return", StringComparison.OrdinalIgnoreCase);
            if (!approve && !reject) return Bad("Choose approve or return.");
            var remarks = (request.Remarks ?? string.Empty).Trim();
            if (reject && remarks.Length < 3) return Bad("Say what the student must correct.");

            var days = await db.DutyDays
                .Include(d => d.Punches)
                .Include(d => d.Placement).ThenInclude(p => p!.StudentOjt).ThenInclude(o => o!.StudentRegistration)
                .Where(d => ids.Contains(d.Id))
                .ToListAsync(ct);
            if (days.Any(d => !scope.Covers(d.Placement!.StudentOjt!.StudentRegistration!)))
            {
                return Results.NotFound(new { message = "Not found among the students you coordinate." });
            }
            var caps = new Dictionary<(ProgramTrack, Guid), int>();
            var reviewer = OjtCommon.UserId(principal)!.Value;
            var done = 0;
            var skipped = new List<string>();
            foreach (var day in days)
            {
                var ojt = day.Placement!.StudentOjt!;
                var reg = ojt.StudentRegistration!;
                if (day.Status != DutyDayStatus.Submitted)
                {
                    skipped.Add($"{reg.FullName} {day.WorkDate:MMM d} is not waiting for review");
                    continue;
                }
                if (ojt.Status == OjtStatus.Completed)
                {
                    skipped.Add($"{reg.FullName} has completed OJT");
                    continue;
                }
                if (approve && (day.Punches.Count == 0 || day.Punches.Any(p => p.TimeOutUtc is null)))
                {
                    skipped.Add($"{reg.FullName} {day.WorkDate:MMM d} has an incomplete DTR");
                    continue;
                }

                var key = (reg.Program, ojt.SemesterId);
                if (!caps.TryGetValue(key, out var cap))
                {
                    cap = (await OjtCommon.RequirementAsync(db, reg.Program, ojt.SemesterId, ct))?.MaxHoursPerDay ?? OjtCommon.FallbackMaxHoursPerDay;
                    caps[key] = cap;
                }

                day.Status = approve ? DutyDayStatus.Approved : DutyDayStatus.Returned;
                day.ApprovedMinutes = approve ? OjtCommon.WorkedMinutes(day, cap) : 0;
                day.ReviewedByUserId = reviewer;
                day.ReviewedAtUtc = DateTime.UtcNow;
                day.Remarks = remarks.Length == 0 ? null : (remarks.Length > 1000 ? remarks[..1000] : remarks);
                done++;

                audit.Record(AuditAction.OjtDutyDayReviewed,
                    $"{(approve ? "Approved" : "Returned")} {reg.FullName}'s duty day {day.WorkDate:yyyy-MM-dd}"
                        + (approve ? $" for {OjtCommon.Round(day.ApprovedMinutes / 60.0)} h." : $": {remarks}"),
                    nameof(DutyDay), day.Id.ToString());
                if (reg.UserId is { } studentUser && (!approve || ids.Count == 1))
                {
                    notifier.Notify(studentUser, NotificationKind.Ojt,
                        approve ? "Duty day approved" : "Duty day returned",
                        approve
                            ? $"Your duty day on {day.WorkDate:MMMM d} was approved for {OjtCommon.Round(day.ApprovedMinutes / 60.0)} h."
                            : $"Your duty day on {day.WorkDate:MMMM d} was returned: {remarks}",
                        "/ojt");
                }
            }

            // Bulk approvals tell each student once, not once per day.
            if (approve && ids.Count > 1)
            {
                foreach (var group in days.Where(d => d.Status == DutyDayStatus.Approved && d.ReviewedByUserId == reviewer)
                             .GroupBy(d => d.Placement!.StudentOjt!.StudentRegistration!.UserId))
                {
                    if (group.Key is { } studentUser)
                    {
                        notifier.Notify(studentUser, NotificationKind.Ojt, "Duty days approved",
                            $"{group.Count()} of your duty days were approved.", "/ojt");
                    }
                }
            }

            await db.SaveChangesAsync(ct);
            var message = $"{(approve ? "Approved" : "Returned")} {done} day{(done == 1 ? string.Empty : "s")}.";
            if (skipped.Count > 0) message += $" Skipped {skipped.Count}: {string.Join("; ", skipped.Take(5))}.";
            return Results.Ok(new { message, done, skipped });
        }

        // POST /api/ojt/admin/days/{id}/reopen — unlock an approved day, with a reason (BR-O9).
        private static async Task<IResult> ReopenDayAsync(Guid dayId, ReopenDayRequest request, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length < 5) return Bad("Give a reason for reopening the day.");
            var day = await db.DutyDays
                .Include(d => d.Placement).ThenInclude(p => p!.StudentOjt).ThenInclude(o => o!.StudentRegistration)
                .FirstOrDefaultAsync(d => d.Id == dayId, ct);
            if (day is null) return Results.NotFound(new { message = "Duty day not found." });
            if (day.Status != DutyDayStatus.Approved) return Conflict("Only an approved day can be reopened.");
            if (day.Placement!.StudentOjt!.Status == OjtStatus.Completed) return Conflict("The OJT is complete; its records are read-only (BR-O12).");

            var hours = OjtCommon.Round(day.ApprovedMinutes / 60.0);
            day.Status = DutyDayStatus.Returned;
            day.ApprovedMinutes = 0;
            day.Remarks = $"Reopened: {reason}";
            var reg = day.Placement.StudentOjt.StudentRegistration!;
            audit.Record(AuditAction.OjtDutyDayReopened,
                $"Reopened {reg.FullName}'s approved duty day {day.WorkDate:yyyy-MM-dd} ({hours} h removed from approved): {reason}",
                nameof(DutyDay), day.Id.ToString());
            if (reg.UserId is { } u)
            {
                notifier.Notify(u, NotificationKind.Ojt, "Duty day reopened",
                    $"Your approved duty day on {day.WorkDate:MMMM d} was reopened: {reason}", "/ojt");
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Day reopened. The student can correct it and send it again." });
        }

        // ------------------------------------------------------------------ establishment & MOA

        private static Task<OjtPlacement?> PlacementAsync(AppDbContext db, Guid id, CancellationToken ct) =>
            db.OjtPlacements
                .Include(p => p.HostEstablishment)
                .Include(p => p.DutyDays)
                .Include(p => p.StudentOjt).ThenInclude(o => o!.StudentRegistration)
                .FirstOrDefaultAsync(p => p.Id == id, ct);

        private static void Tell(Notifier notifier, OjtPlacement p, string title, string body)
        {
            if (p.StudentOjt?.StudentRegistration?.UserId is { } u)
            {
                notifier.Notify(u, NotificationKind.Ojt, title, body, "/ojt");
            }
        }

        // POST /api/ojt/admin/placements/{id}/establishment — confirm or return (OJT-10).
        private static async Task<IResult> DecideEstablishmentAsync(
            Guid id, EstablishmentDecisionRequest request, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            var confirm = string.Equals(request.Action, "confirm", StringComparison.OrdinalIgnoreCase);
            var reject = string.Equals(request.Action, "return", StringComparison.OrdinalIgnoreCase);
            if (!confirm && !reject) return Bad("Choose confirm or return.");
            if (!p.IsLive || p.Status != PlacementStatus.Preparing) return Conflict("This placement has already started or ended.");
            if (p.MoaStatus is MoaStatus.Generated or MoaStatus.ReleasedAtAdminOffice or MoaStatus.Signed)
            {
                return Conflict("The MOA has been generated. Cancel it first to change the establishment details.");
            }
            var remarks = (request.Remarks ?? string.Empty).Trim();
            if (reject && remarks.Length < 3) return Bad("Say what the student must correct.");
            if (confirm && p.EstablishmentStatus == EstablishmentReview.Draft) return Conflict("The student has not sent these details yet.");

            p.EstablishmentStatus = confirm ? EstablishmentReview.Confirmed : EstablishmentReview.Returned;
            p.EstablishmentRemarks = remarks.Length == 0 ? null : remarks;
            if (confirm && p.HostEstablishment is { } shared)
            {
                // Confirmed by the Academic Head: the agency directory now carries these as its latest
                // known details. Other placements keep their own copies, and MOAs their snapshots.
                shared.HeadName = p.HteHeadName;
                shared.HeadTitle = p.HteHeadTitle;
                shared.ContactNo = p.HteContactNo;
                shared.UpdatedAtUtc = DateTime.UtcNow;
            }
            var name = p.StudentOjt!.StudentRegistration!.FullName;
            audit.Record(AuditAction.OjtEstablishmentReviewed,
                $"{(confirm ? "Confirmed" : "Returned")} {name}'s establishment \"{p.HostEstablishment?.Name}\"{(remarks.Length > 0 ? $": {remarks}" : ".")}",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, confirm ? "Establishment details confirmed" : "Establishment details returned",
                confirm ? $"Your agency {p.HostEstablishment?.Name} was confirmed. Your MOA will be prepared next."
                        : $"Please correct your establishment details: {remarks}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = confirm ? "Details confirmed." : "Returned to the student." });
        }

        // POST /api/ojt/admin/placements/{id}/moa/generate — only the Academic Head generates the
        // MOA (OJT-11, BR-O4). Copies the confirmed details onto the agreement and returns the PDF.
        private static async Task<IResult> GenerateMoaAsync(Guid id, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (!p.IsLive) return Conflict("This placement has ended.");
            if (p.EstablishmentStatus != EstablishmentReview.Confirmed) return Conflict("Confirm the establishment details before generating the MOA.");
            if (p.MoaStatus is MoaStatus.AgencySubmitted or MoaStatus.AgencyTermsSubmitted) return Conflict("The agency's own MOA is waiting for you. Accept or return it first.");
            if (p.MoaStatus == MoaStatus.AgencyTermsAccepted) return Conflict("The school accepted the agency's terms. Withdraw that first to use the school's MOA.");
            if (p.MoaStatus is MoaStatus.Generated or MoaStatus.ReleasedAtAdminOffice or MoaStatus.Signed)
            {
                return Conflict("An MOA already exists for this placement. Download it again, or cancel it to issue a new one.");
            }

            var hte = p.HostEstablishment!;
            var year = InstitutionClock.Now.Year;
            var count = await db.OjtPlacements.CountAsync(x => x.MoaNo != null && x.MoaNo.StartsWith($"MOA-{year}-"), ct);
            p.MoaNo = $"MOA-{year}-{count + 1:D4}";
            while (await db.OjtPlacements.AnyAsync(x => x.MoaNo == p.MoaNo, ct))
            {
                count++;
                p.MoaNo = $"MOA-{year}-{count + 1:D4}";
            }
            p.MoaStatus = MoaStatus.Generated;
            p.MoaHteName = hte.Name;
            p.MoaHteAddress = hte.Address;
            p.MoaHeadName = p.HteHeadName;
            p.MoaHeadTitle = p.HteHeadTitle;
            var details = await OjtPapers.DetailsAsync(db, ct);
            p.MoaSchoolAddress = details.SchoolAddress;
            p.MoaSigningPlace = details.SigningPlace;
            p.MoaSchoolAdministrator = details.SchoolAdministrator;
            p.MoaAcademicHead = details.AcademicHead;
            // The wording in force now is kept with this MOA (OJT-11): editing the template later
            // never changes an MOA already issued.
            p.MoaTemplateText = await CurrentMoaTemplateAsync(db, ct);
            p.MoaGeneratedByUserId = OjtCommon.UserId(principal);
            p.MoaGeneratedAtUtc = DateTime.UtcNow;
            p.MoaReleasedAtUtc = null;
            p.MoaSignedOn = null;
            p.MoaSignedFileId = null;
            p.MoaFromAgency = false;
            p.MoaRemarks = null;

            var reg = p.StudentOjt!.StudentRegistration!;
            audit.Record(AuditAction.OjtMoaGenerated, $"Generated {p.MoaNo} for {reg.FullName} at {hte.Name}.", nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "MOA generated", $"Your MOA ({p.MoaNo}) has been generated. You will receive it in person at the admin office.");
            await db.SaveChangesAsync(ct);
            return await MoaFileAsync(db, p, ct);
        }

        // GET /api/ojt/admin/placements/{id}/moa/pdf — download the generated MOA again.
        private static async Task<IResult> MoaPdfAsync(Guid id, AppDbContext db, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (p.MoaNo is null || p.MoaStatus is MoaStatus.None or MoaStatus.Cancelled) return Conflict("No MOA has been generated for this placement.");
            return await MoaFileAsync(db, p, ct);
        }

        private static async Task<IResult> MoaFileAsync(AppDbContext db, OjtPlacement p, CancellationToken ct)
        {
            var reg = p.StudentOjt!.StudentRegistration!;
            var settings = await db.GetSettingsAsync(ct);
            var generatedOn = p.MoaGeneratedAtUtc is { } at ? DateOnly.FromDateTime(InstitutionClock.ToLocal(at)) : InstitutionClock.Today;
            var values = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["School"] = settings.InstitutionName,
                ["SchoolAddress"] = OjtPapers.OrLine(p.MoaSchoolAddress),
                ["SchoolAdministrator"] = OjtPapers.OrLine(p.MoaSchoolAdministrator),
                ["AcademicHead"] = OjtPapers.OrLine(p.MoaAcademicHead),
                ["SigningPlace"] = OjtPapers.OrLine(p.MoaSigningPlace),
                ["ExecutedOn"] = OjtPapers.DayOf(generatedOn),
                ["MoaNo"] = p.MoaNo ?? string.Empty,
                ["HteName"] = p.MoaHteName ?? string.Empty,
                ["HteAddress"] = p.MoaHteAddress ?? string.Empty,
                ["HeadName"] = p.MoaHeadName ?? string.Empty,
                ["HeadTitle"] = p.MoaHeadTitle ?? string.Empty,
                ["StudentName"] = OjtPdfStyle.FullName(reg),
                ["StudentNo"] = reg.OfficialStudentNumber ?? reg.StudentNumber,
                ["Program"] = OjtCommon.ProgramLabel(reg.Program),
                ["RequiredHours"] = p.StudentOjt.RequiredHours.ToString(CultureInfo.InvariantCulture),
                ["Coordinator"] = string.IsNullOrWhiteSpace(p.SupervisorName) ? "a coordinator the HTE designates" : p.SupervisorName,
                ["Today"] = generatedOn.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)
            };
            var bytes = OjtPapers.Moa(p.MoaTemplateText ?? MoaTemplate.Legacy, values);
            return Results.File(bytes, "application/pdf", $"{p.MoaNo}.pdf");
        }

        private static async Task<string> CurrentMoaTemplateAsync(AppDbContext db, CancellationToken ct) =>
            await db.OjtTemplates.AsNoTracking().Where(t => t.Kind == MoaTemplate.Kind).Select(t => t.Text).FirstOrDefaultAsync(ct)
                ?? MoaTemplate.Default;

        public record SaveTemplateRequest(string? Text);

        // GET /api/ojt/admin/templates/moa — the wording in use and the placeholders it may contain.
        private static async Task<IResult> GetMoaTemplateAsync(AppDbContext db, CancellationToken ct)
        {
            var row = await db.OjtTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Kind == MoaTemplate.Kind, ct);
            return Results.Ok(new
            {
                text = row?.Text ?? MoaTemplate.Default,
                isDefault = row is null,
                defaultText = MoaTemplate.Default,
                updatedAtUtc = row?.UpdatedAtUtc,
                placeholders = MoaTemplate.Placeholders.Select(p => new { key = p.Key, meaning = p.Meaning })
            });
        }

        // PUT /api/ojt/admin/templates/moa — the school's MOA wording (OJT-11). Blank restores the built-in text.
        private static async Task<IResult> SaveMoaTemplateAsync(SaveTemplateRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var text = (request.Text ?? string.Empty).Replace("\r\n", "\n").Trim();
            var row = await db.OjtTemplates.FirstOrDefaultAsync(t => t.Kind == MoaTemplate.Kind, ct);
            if (text.Length == 0 || text == MoaTemplate.Default)
            {
                if (row is null) return Results.Ok(new { message = "STI's MOA wording is in use." });
                db.OjtTemplates.Remove(row);
                audit.Record(AuditAction.OjtTemplateSaved, "Restored the built-in MOA wording.", nameof(OjtTemplate), row.Id.ToString());
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { message = "Restored STI's MOA wording. MOAs already generated keep their wording." });
            }
            if (MoaTemplate.Validate(text) is { } problem) return Results.BadRequest(new { message = problem });

            if (row is null)
            {
                row = new OjtTemplate { Kind = MoaTemplate.Kind };
                db.OjtTemplates.Add(row);
            }
            else if (row.Text == text)
            {
                return Results.Ok(new { message = "No changes to save." });
            }
            row.Text = text;
            row.UpdatedByUserId = OjtCommon.UserId(principal)!.Value;
            row.UpdatedAtUtc = DateTime.UtcNow;
            audit.Record(AuditAction.OjtTemplateSaved, $"Saved the school's MOA wording ({text.Length:N0} characters).", nameof(OjtTemplate), row.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "MOA wording saved. New MOAs use it; MOAs already generated keep their wording." });
        }

        // POST /api/ojt/admin/templates/moa/preview — the wording with sample data, as a PDF, before saving.
        private static async Task<IResult> PreviewMoaTemplateAsync(SaveTemplateRequest request, AppDbContext db, CancellationToken ct)
        {
            var text = (request.Text ?? string.Empty).Trim();
            if (text.Length == 0) text = MoaTemplate.Default;
            if (MoaTemplate.Validate(text) is { } problem) return Results.BadRequest(new { message = problem });
            var settings = await db.GetSettingsAsync(ct);
            var details = await OjtPapers.DetailsAsync(db, ct);
            var values = new Dictionary<string, string>(MoaTemplate.SampleValues(), StringComparer.Ordinal)
            {
                ["School"] = settings.InstitutionName,
                ["SchoolAddress"] = OjtPapers.OrLine(details.SchoolAddress),
                ["SchoolAdministrator"] = OjtPapers.OrLine(details.SchoolAdministrator),
                ["AcademicHead"] = OjtPapers.OrLine(details.AcademicHead),
                ["SigningPlace"] = OjtPapers.OrLine(details.SigningPlace),
                ["ExecutedOn"] = OjtPapers.DayOf(InstitutionClock.Today),
                ["Today"] = InstitutionClock.Today.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)
            };
            return Results.File(OjtPapers.Moa(text, values), "application/pdf", "moa-preview.pdf");
        }

        // ------------------------------------------------------------------ the school's papers

        public record PaperDetailsRequest(
            string? SchoolAddress, string? SigningPlace, string? SchoolAdministrator, string? AcademicHead,
            string? ProgramHeadItp, string? ProgramHeadHrs, string? ProgramHeadHra, string? ContactNumber, string? Email,
            bool UsesLetterheadPaper);

        // GET /api/ojt/admin/papers — the names and contacts printed on the MOA and the endorsement letter.
        private static async Task<IResult> GetPaperDetailsAsync(AppDbContext db, CancellationToken ct)
        {
            var d = await OjtPapers.DetailsAsync(db, ct);
            return Results.Ok(new
            {
                d.SchoolAddress, d.SigningPlace, d.SchoolAdministrator, d.AcademicHead, d.ProgramHeadItp, d.ProgramHeadHrs,
                d.ProgramHeadHra, d.ContactNumber, d.Email, d.UsesLetterheadPaper,
                updatedAtUtc = d.UpdatedByUserId is null ? null : OjtCommon.Utc(d.UpdatedAtUtc)
            });
        }

        // PUT /api/ojt/admin/papers — MOAs already generated keep the names they were made with.
        private static async Task<IResult> SavePaperDetailsAsync(
            PaperDetailsRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            static string Cut(string? value, int max)
            {
                var text = (value ?? string.Empty).Trim();
                return text.Length > max ? text[..max] : text;
            }
            var email = Cut(request.Email, 150);
            if (email.Length > 0 && !System.Net.Mail.MailAddress.TryCreate(email, out _)) return Bad("Enter a valid email address, or leave it blank.");
            if (Cut(request.SchoolAddress, 300).Length == 0) return Bad("Enter the school's address.");

            var row = await db.OjtPaperDetails.FirstOrDefaultAsync(ct);
            if (row is null) db.OjtPaperDetails.Add(row = new OjtPaperDetails());
            row.SchoolAddress = Cut(request.SchoolAddress, 300);
            row.SigningPlace = Cut(request.SigningPlace, 150);
            row.SchoolAdministrator = Cut(request.SchoolAdministrator, 150);
            row.AcademicHead = Cut(request.AcademicHead, 150);
            row.ProgramHeadItp = Cut(request.ProgramHeadItp, 150);
            row.ProgramHeadHrs = Cut(request.ProgramHeadHrs, 150);
            row.ProgramHeadHra = Cut(request.ProgramHeadHra, 150);
            row.ContactNumber = Cut(request.ContactNumber, 60);
            row.Email = email;
            row.UsesLetterheadPaper = request.UsesLetterheadPaper;
            row.UpdatedByUserId = OjtCommon.UserId(principal);
            row.UpdatedAtUtc = DateTime.UtcNow;
            audit.Record(AuditAction.OjtTemplateSaved, "Updated the names and contacts printed on the OJT papers.",
                nameof(OjtPaperDetails), row.Id.ToString(CultureInfo.InvariantCulture));
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Saved. New papers use these; MOAs already generated keep the names they were made with." });
        }

        // GET .../placements/{id}/endorsement/pdf — STI's endorsement letter to the company.
        private static async Task<IResult> EndorsementPdfAsync(Guid id, AppDbContext db, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (p.EstablishmentStatus is EstablishmentReview.Draft or EstablishmentReview.Returned)
            {
                return Conflict("The student has not sent the agency's details yet.");
            }
            if (p.StudentOjt!.RequiredHours == 0) return Conflict("Set the program's required OJT hours first; the letter states them.");
            var settings = await db.GetSettingsAsync(ct);
            var reg = p.StudentOjt.StudentRegistration!;
            var bytes = OjtPapers.Endorsement(p, reg, p.StudentOjt.RequiredHours, await OjtPapers.DetailsAsync(db, ct), settings.InstitutionName);
            return Results.File(bytes, "application/pdf", $"endorsement-{reg.LastName.ToLowerInvariant()}.pdf");
        }

        // GET .../students/{ojtId}/consent/pdf — the parent's consent form, filled in for this student.
        private static async Task<IResult> ConsentPdfAsync(Guid ojtId, AppDbContext db, CancellationToken ct)
        {
            var ojt = await OjtCommon.LoadAsync(db, o => o.Id == ojtId, ct);
            if (ojt is null) return Results.NotFound(new { message = "Student OJT not found." });
            return await OjtPapers.ConsentFileAsync(db, ojt.StudentRegistration!, ojt, ct);
        }

        // GET .../students/{ojtId}/resume/pdf — the student's resume on the school's form.
        private static async Task<IResult> ResumePdfAsync(Guid ojtId, AppDbContext db, CancellationToken ct)
        {
            var ojt = await db.StudentOjts.AsNoTracking().Include(o => o.StudentRegistration).FirstOrDefaultAsync(o => o.Id == ojtId, ct);
            if (ojt is null) return Results.NotFound(new { message = "Student OJT not found." });
            if (!await db.ResumeProfiles.AnyAsync(r => r.StudentRegistrationId == ojt.StudentRegistrationId, ct))
            {
                return Results.NotFound(new { message = "The student has not written a resume yet." });
            }
            return await OjtPapers.ResumeFileAsync(db, ojt.StudentRegistration!, ct);
        }

        // POST .../moa/released — handed out at the admin office (OJT-12).
        private static async Task<IResult> MoaReleasedAsync(Guid id, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (p.MoaStatus != MoaStatus.Generated) return Conflict("Only a generated MOA can be marked released.");
            p.MoaStatus = MoaStatus.ReleasedAtAdminOffice;
            p.MoaReleasedAtUtc = DateTime.UtcNow;
            audit.Record(AuditAction.OjtMoaStatusChanged, $"{p.MoaNo} for {p.StudentOjt!.StudentRegistration!.FullName}: Generated → Released at the admin office.",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "MOA ready for pickup", $"Your MOA ({p.MoaNo}) is ready at the admin office. Have it signed by {p.MoaHeadName}.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "MOA marked as released." });
        }

        // POST .../moa/signed {signedOn} — records the signing date (OJT-12).
        private static async Task<IResult> MoaSignedAsync(Guid id, MoaSignedRequest request, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (p.MoaStatus is not (MoaStatus.Generated or MoaStatus.ReleasedAtAdminOffice)) return Conflict("Only a generated or released MOA can be marked signed.");
            if (!DateOnly.TryParseExact(request.SignedOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var signedOn))
            {
                return Bad("Enter the date the MOA was signed.");
            }
            if (signedOn > OjtCommon.Today) return Bad("The signing date cannot be in the future.");
            var before = p.MoaStatus;
            p.MoaStatus = MoaStatus.Signed;
            p.MoaReleasedAtUtc ??= DateTime.UtcNow;
            p.MoaSignedOn = signedOn;
            p.MoaRemarks = null;
            audit.Record(AuditAction.OjtMoaStatusChanged, $"{p.MoaNo} for {p.StudentOjt!.StudentRegistration!.FullName}: {before} → Signed on {signedOn:yyyy-MM-dd}.",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "MOA signed", $"Your MOA ({p.MoaNo}) is recorded as signed. The Academic Head will mark you ready for OJT.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "MOA recorded as signed." });
        }

        // POST .../moa/scan — upload the scan of the signed MOA (OJT-13).
        private static async Task<IResult> MoaScanAsync(Guid id, IFormFileCollection files, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (p.MoaStatus is not (MoaStatus.Signed or MoaStatus.Terminated)) return Conflict("Record the MOA as signed before uploading its scan.");
            var (stored, refusal) = await PagedUpload.ReadAsync(files, OjtCommon.UserId(principal)!.Value, "signed-moa", ct);
            if (refusal is not null) return Bad(refusal);
            db.StoredFiles.Add(stored!);
            p.MoaSignedFileId = stored!.Id;
            db.OjtDocuments.Add(new OjtDocument { PlacementId = p.Id, Type = OjtDocumentType.SignedMoa, FileId = stored.Id, UploadedByUserId = stored.UploadedByUserId });
            audit.Record(AuditAction.OjtDocumentUploaded, $"Uploaded the signed scan of {OjtAgencyMoa.NameOf(p)}.", nameof(OjtPlacement), p.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Signed MOA scan uploaded." });
        }

        // POST .../moa/cancel — a correction cancels the MOA and reopens the details (BR-O7).
        private static async Task<IResult> MoaCancelAsync(Guid id, MoaCancelRequest request, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (p.Status != PlacementStatus.Preparing) return Conflict("The student has already started at this agency; terminate the placement instead.");
            if (p.MoaStatus is not (MoaStatus.Generated or MoaStatus.ReleasedAtAdminOffice or MoaStatus.Signed)) return Conflict("There is no MOA to cancel.");
            var remarks = (request.Remarks ?? string.Empty).Trim();
            if (remarks.Length < 3) return Bad("Say what must be corrected.");
            var moaNo = OjtAgencyMoa.NameOf(p);
            p.MoaStatus = MoaStatus.Cancelled;
            p.MoaFromAgency = false;
            OjtAgencyMoa.ClearTerms(p);
            p.MoaSignedFileId = null; // the scan stays among the placement's documents
            p.MoaSignedOn = null;
            p.EstablishmentStatus = EstablishmentReview.Returned;
            p.EstablishmentRemarks = remarks;
            audit.Record(AuditAction.OjtMoaStatusChanged, $"Cancelled {moaNo} for {p.StudentOjt!.StudentRegistration!.FullName} to correct the details: {remarks}",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "MOA cancelled for correction", $"Your MOA ({moaNo}) was cancelled. Correct your establishment details: {remarks}");
            // Keep MoaNo history unique: the cancelled number stays on its row; a new one is minted next time.
            p.MoaNo = null;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "MOA cancelled. The student can correct the details." });
        }

        // POST .../ready {startDate} — OJT-15, OJT-03, BR-O5.
        // PUT .../duty-schedule — the Academic Head corrects the weekly duty hours, also after the start (INT-03).
        private static async Task<IResult> SaveDutyScheduleAsync(
            Guid id, DutyScheduleRequest request, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (!p.IsLive) return Conflict("This placement has already ended.");
            var (hours, refusal) = OjtDutySchedule.Parse(request);
            if (refusal is not null) return Bad(refusal);

            var (before, after) = await OjtDutySchedule.ReplaceAsync(db, p, hours, ct);
            var reg = p.StudentOjt!.StudentRegistration!;
            if (before != after)
            {
                audit.Record(AuditAction.OjtDutyScheduleSaved, $"Changed {reg.FullName}'s duty schedule at {p.HostEstablishment?.Name}: {before} → {after}.",
                    nameof(OjtPlacement), p.Id.ToString());
                Tell(notifier, p, "Your duty schedule was changed", $"The school set it to: {after}.");
            }
            await db.SaveChangesAsync(ct);
            var overlaps = await OjtDutySchedule.ClassOverlapsAsync(db, [reg.Id], (await ActiveSemesterAsync(db, ct))?.Id ?? p.StudentOjt.SemesterId, ct);
            return Results.Ok(OjtDutySchedule.Saved(overlaps.GetValueOrDefault(reg.Id)));
        }

        private static async Task<IResult> MarkReadyAsync(Guid id, MarkReadyRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (p.Status != PlacementStatus.Preparing) return Conflict("This placement is not waiting to start.");
            if (p.MoaStatus != MoaStatus.Signed) return Conflict("The MOA must be recorded as signed first.");
            var ojt = p.StudentOjt!;
            var reg = ojt.StudentRegistration!;
            var requirement = await OjtCommon.RequirementAsync(db, reg.Program, ojt.SemesterId, ct);
            if (requirement is null) return Conflict($"Set the required OJT hours for {reg.Program} first.");
            if (!DateOnly.TryParseExact(request.StartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
            {
                return Bad("Choose the start date.");
            }
            if (p.MoaSignedOn is { } signed && start < signed) return Bad("The start date cannot be before the MOA was signed.");

            p.Status = PlacementStatus.Ready;
            p.StartDate = start;
            p.MarkedReadyAtUtc = DateTime.UtcNow;
            p.MarkedReadyByUserId = OjtCommon.UserId(principal);
            if (ojt.RequiredHours == 0) ojt.RequiredHours = requirement.RequiredHours;
            if (ojt.Status == OjtStatus.NotStarted) ojt.Status = OjtStatus.InProgress;
            audit.Record(AuditAction.OjtMarkedReady, $"Marked {reg.FullName} ready for OJT at {p.HostEstablishment?.Name}, starting {start:yyyy-MM-dd}.",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "You are ready for OJT", $"You can time in at {p.HostEstablishment?.Name} from {start:MMMM d, yyyy}.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = $"Marked ready. Time in opens on {start:MMMM d, yyyy}." });
        }

        // ------------------------------------------------------------------ completion & termination

        // POST /api/ojt/admin/students/{id}/complete — OJT-32.
        private static async Task<IResult> CompleteAsync(Guid ojtId, CompleteOjtRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var ojt = await OjtCommon.LoadAsync(db, o => o.Id == ojtId, ct);
            if (ojt is null) return Results.NotFound(new { message = "Student OJT not found." });
            if (ojt.Status == OjtStatus.Completed) return Conflict("Already completed.");
            var reg = ojt.StudentRegistration!;
            var cap = (await OjtCommon.RequirementAsync(db, reg.Program, ojt.SemesterId, ct))?.MaxHoursPerDay ?? OjtCommon.FallbackMaxHoursPerDay;
            var hours = OjtCommon.Hours(ojt, cap);
            if (ojt.RequiredHours <= 0 || hours.ApprovedHours < ojt.RequiredHours)
            {
                return Conflict($"Approved hours ({hours.ApprovedHours}) have not reached the required {ojt.RequiredHours}.");
            }
            if (ojt.Placements.SelectMany(p => p.DutyDays).Any(d => d.Status == DutyDayStatus.Submitted))
            {
                return Conflict("Review the days still waiting before completing the OJT.");
            }

            var grade = (request.FinalGrade ?? string.Empty).Trim();
            ojt.Status = OjtStatus.Completed;
            ojt.CompletedAtUtc = DateTime.UtcNow;
            ojt.CompletedByUserId = OjtCommon.UserId(principal);
            ojt.FinalGrade = grade.Length == 0 ? null : (grade.Length > 10 ? grade[..10] : grade);
            foreach (var p in ojt.Placements.Where(p => p.IsLive))
            {
                p.Status = PlacementStatus.Completed;
                p.EndDate = OjtCommon.Today;
            }

            var posted = await PostToAcademicRecordAsync(db, ojt, reg, ct);
            audit.Record(AuditAction.OjtCompleted,
                $"Marked {reg.FullName}'s OJT Completed with {hours.ApprovedHours} of {ojt.RequiredHours} h approved"
                    + (ojt.FinalGrade is null ? "." : $", grade {ojt.FinalGrade}.")
                    + (posted.Count > 0 ? $" Recorded Passed in the academic record for {string.Join(", ", posted)}." : string.Empty),
                nameof(StudentOjt), ojt.Id.ToString());
            if (reg.UserId is { } u)
            {
                notifier.Notify(u, NotificationKind.Ojt, "OJT completed",
                    "Congratulations! Your OJT is marked Completed.", "/ojt");
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "OJT marked Completed." });
        }

        /// <summary>
        /// INT-04: the completed internship goes into SEN-GEN's academic record as a Passed verdict for
        /// each OJT subject the student is enrolled in this term (so prerequisites and year level see
        /// it), with the final grade in the remarks — the record holds verdicts, not grades. A verdict
        /// the Registrar already recorded for that subject and term is left as it is.
        /// </summary>
        private static async Task<List<string>> PostToAcademicRecordAsync(AppDbContext db, StudentOjt ojt, StudentRegistration reg, CancellationToken ct)
        {
            var subjects = await db.SlotRequests.AsNoTracking()
                .Where(r => r.StudentRegistrationId == reg.Id && r.Status == SlotRequestStatus.Approved
                    && r.Section!.SemesterId == ojt.SemesterId && r.Section.Subject!.IsInternship)
                .Select(r => new { r.Section!.SubjectId, r.Section.Subject!.Code })
                .Distinct()
                .ToListAsync(ct);
            var subjectIds = subjects.Select(s => s.SubjectId).ToList();
            var existing = await db.StudentSubjectRecords.AsNoTracking()
                .Where(r => r.StudentRegistrationId == reg.Id && r.SemesterId == ojt.SemesterId && subjectIds.Contains(r.SubjectId))
                .Select(r => r.SubjectId)
                .ToListAsync(ct);

            var posted = new List<string>();
            foreach (var s in subjects.Where(s => !existing.Contains(s.SubjectId)))
            {
                db.StudentSubjectRecords.Add(new StudentSubjectRecord
                {
                    StudentRegistrationId = reg.Id,
                    SubjectId = s.SubjectId,
                    SemesterId = ojt.SemesterId,
                    Verdict = SubjectVerdict.Passed,
                    Remarks = "OJT completed" + (ojt.FinalGrade is null ? "." : $"; final grade {ojt.FinalGrade}."),
                    RecordedByUserId = ojt.CompletedByUserId,
                    RecordedAtUtc = DateTime.UtcNow
                });
                posted.Add(s.Code);
            }
            return posted;
        }

        // POST .../terminate — multipart: reason, details, lastDutyDate, file? (OJT-35/37, BR-O14/O15).
        private static async Task<IResult> TerminateAsync(
            Guid id, [FromForm] string? reason, [FromForm] string? details, [FromForm] string? lastDutyDate, IFormFile? file,
            ClaimsPrincipal principal, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (!p.IsLive) return Conflict("This placement has already ended.");
            if (!Enum.TryParse<TerminationReason>(reason, true, out var parsedReason)) return Bad("Choose the reason for the termination.");
            var text = (details ?? string.Empty).Trim();
            if (text.Length < 5) return Bad("Describe what happened.");

            DateOnly? last = null;
            if (p.Status == PlacementStatus.Ready)
            {
                if (!DateOnly.TryParseExact(lastDutyDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                {
                    return Bad("Enter the last duty date.");
                }
                if (p.StartDate is { } start && parsed < start) return Bad("The last duty date cannot be before the start date.");
                if (parsed > OjtCommon.Today) return Bad("The last duty date cannot be in the future.");
                last = parsed;
            }

            Guid? fileId = null;
            if (file is { Length: > 0 })
            {
                var (stored, refusal) = await FileUploads.ReadAsync(file, OjtCommon.UserId(principal)!.Value, ct);
                if (refusal is not null) return Bad(refusal);
                db.StoredFiles.Add(stored!);
                fileId = stored!.Id;
                db.OjtDocuments.Add(new OjtDocument { PlacementId = p.Id, Type = OjtDocumentType.TerminationSupport, FileId = stored.Id, UploadedByUserId = stored.UploadedByUserId });
            }

            p.Status = PlacementStatus.Terminated;
            p.TerminationReason = parsedReason;
            p.TerminationDetails = text.Length > 2000 ? text[..2000] : text;
            p.LastDutyDate = last;
            p.EndDate = last;
            p.TerminatedAtUtc = DateTime.UtcNow;
            p.TerminatedByUserId = OjtCommon.UserId(principal);
            p.TerminationFileId = fileId;
            if (p.MoaStatus is not (MoaStatus.None or MoaStatus.Cancelled)) p.MoaStatus = MoaStatus.Terminated;

            // Close any open time in; days after the last duty date cannot count (OJT-37).
            foreach (var day in p.DutyDays.Where(d => last is null || d.WorkDate > last))
            {
                if (day.Status is DutyDayStatus.Open or DutyDayStatus.Returned or DutyDayStatus.Submitted)
                {
                    day.Status = DutyDayStatus.Returned;
                    day.Remarks = "After the last duty date of a terminated placement — not counted.";
                }
            }
            var punches = await db.DtrPunches.Include(x => x.DutyDay)
                .Where(x => x.DutyDay!.PlacementId == p.Id && x.TimeOutUtc == null).ToListAsync(ct);
            foreach (var punch in punches)
            {
                OjtTimeLog.Record(db, punch.DutyDay!, punch, DtrLogAction.Removed, OjtCommon.UserId(principal)!.Value,
                    (punch.TimeInUtc, null), (null, null), "Still timed in when the placement was terminated.");
            }
            db.DtrPunches.RemoveRange(punches);

            var reg = p.StudentOjt!.StudentRegistration!;
            audit.Record(AuditAction.OjtPlacementTerminated,
                $"Terminated {reg.FullName}'s placement {p.PlacementNo} at {p.HostEstablishment?.Name} ({parsedReason}"
                    + (last is null ? string.Empty : $", last duty {last:yyyy-MM-dd}") + $"): {text}",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "OJT placement terminated",
                $"Your placement at {p.HostEstablishment?.Name} was terminated. Your approved hours carry over — enter a new agency to continue.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Placement terminated. Approved hours carry over to the student's next agency." });
        }

        // POST .../termination-request/decline — keep the placement; tell the student why.
        private static async Task<IResult> DeclineTerminationAsync(Guid id, DeclineTerminationRequest request, AppDbContext db, AuditLog audit, Notifier notifier, CancellationToken ct)
        {
            var p = await PlacementAsync(db, id, ct);
            if (p is null) return Results.NotFound(new { message = "Placement not found." });
            if (p.TerminationRequestedAtUtc is null || p.TerminationRequestRemarks is not null) return Conflict("There is no pending termination request.");
            var remarks = (request.Remarks ?? string.Empty).Trim();
            if (remarks.Length < 3) return Bad("Tell the student why the request is declined.");
            p.TerminationRequestRemarks = remarks;
            audit.Record(AuditAction.OjtPlacementTerminated, $"Declined {p.StudentOjt!.StudentRegistration!.FullName}'s termination request: {remarks}",
                nameof(OjtPlacement), p.Id.ToString());
            Tell(notifier, p, "Termination request declined", remarks);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Request declined." });
        }

        // ------------------------------------------------------------------ reports

        // GET /api/ojt/admin/report — Excel: students with MOA status, hours and completion (OJT-33),
        // and terminations by agency, program and reason (OJT-41).
        private static async Task<IResult> ReportAsync(Guid? semesterId, OjtScope scope, AppDbContext db, CancellationToken ct)
        {
            var semester = await TermAsync(db, semesterId, ct);
            if (semester is null) return Conflict("There is no active term.");
            var caps = await CapsAsync(db, ct);
            var enrolled = await OjtCommon.EnrolledRegistrationIds(db, semester.Id).ToListAsync(ct);
            var ojts = await OjtCommon.SummariesAsync(db,
                o => o.SemesterId == semester.Id && (enrolled.Contains(o.StudentRegistrationId) || o.Placements.Any()), ct);

            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("OJT students");
            string[] head = ["Student no.", "Name", "Program", "Agency", "Placement", "MOA no.", "MOA status", "Start", "Required h", "Approved h", "Pending h", "Remaining h", "Status", "Grade"];
            for (var i = 0; i < head.Length; i++) sheet.Cell(1, i + 1).Value = head[i];
            var row = 2;
            foreach (var o in ojts.Where(o => scope.Covers(o.StudentRegistration!)).OrderBy(o => o.StudentRegistration!.Program).ThenBy(o => o.StudentRegistration!.LastName))
            {
                var reg = o.StudentRegistration!;
                var hours = OjtCommon.Hours(o, Cap(caps, o.SemesterId, reg.Program));
                var cur = OjtCommon.Live(o) ?? o.Placements.OrderByDescending(p => p.PlacementNo).FirstOrDefault();
                sheet.Cell(row, 1).Value = reg.OfficialStudentNumber ?? reg.StudentNumber;
                sheet.Cell(row, 2).Value = $"{reg.LastName}, {reg.FirstName}";
                sheet.Cell(row, 3).Value = reg.Program.ToString();
                sheet.Cell(row, 4).Value = cur?.HostEstablishment?.Name ?? string.Empty;
                sheet.Cell(row, 5).Value = cur?.PlacementNo ?? 0;
                sheet.Cell(row, 6).Value = cur is { MoaFromAgency: true } ? "Agency's own" : cur?.MoaNo ?? string.Empty;
                sheet.Cell(row, 7).Value = cur?.MoaStatus.ToString() ?? "None";
                sheet.Cell(row, 8).Value = cur?.StartDate?.ToString("yyyy-MM-dd") ?? string.Empty;
                sheet.Cell(row, 9).Value = hours.RequiredHours;
                sheet.Cell(row, 10).Value = hours.ApprovedHours;
                sheet.Cell(row, 11).Value = hours.PendingHours;
                sheet.Cell(row, 12).Value = hours.RemainingHours;
                sheet.Cell(row, 13).Value = o.Status.ToString();
                sheet.Cell(row, 14).Value = o.FinalGrade ?? string.Empty;
                row++;
            }
            sheet.Row(1).Style.Font.Bold = true;
            sheet.Columns().AdjustToContents();

            var term = book.AddWorksheet("Terminations");
            string[] thead = ["Agency", "Program", "Reason", "Student", "Last duty", "Details", "Terminated"];
            for (var i = 0; i < thead.Length; i++) term.Cell(1, i + 1).Value = thead[i];
            row = 2;
            foreach (var x in ojts.SelectMany(o => o.Placements.Where(p => p.Status == PlacementStatus.Terminated).Select(p => (o, p)))
                         .OrderBy(x => x.p.HostEstablishment?.Name))
            {
                term.Cell(row, 1).Value = x.p.HostEstablishment?.Name ?? string.Empty;
                term.Cell(row, 2).Value = x.o.StudentRegistration!.Program.ToString();
                term.Cell(row, 3).Value = x.p.TerminationReason?.ToString() ?? string.Empty;
                term.Cell(row, 4).Value = x.o.StudentRegistration.FullName;
                term.Cell(row, 5).Value = x.p.LastDutyDate?.ToString("yyyy-MM-dd") ?? string.Empty;
                term.Cell(row, 6).Value = x.p.TerminationDetails ?? string.Empty;
                term.Cell(row, 7).Value = x.p.TerminatedAtUtc is { } t ? InstitutionClock.ToLocal(t).ToString("yyyy-MM-dd") : string.Empty;
                row++;
            }
            var summaryRow = row + 2;
            term.Cell(summaryRow, 1).Value = "Terminations by agency";
            term.Cell(summaryRow, 1).Style.Font.Bold = true;
            foreach (var g in ojts.SelectMany(o => o.Placements).Where(p => p.Status == PlacementStatus.Terminated)
                         .GroupBy(p => p.HostEstablishment?.Name ?? "?").OrderByDescending(g => g.Count()))
            {
                summaryRow++;
                term.Cell(summaryRow, 1).Value = g.Key;
                term.Cell(summaryRow, 2).Value = g.Count();
            }
            term.Row(1).Style.Font.Bold = true;
            term.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return Results.File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"ojt-report-{InstitutionClock.Today:yyyy-MM-dd}.xlsx");
        }

        // GET /api/ojt/admin/students/{id}/journal/pdf — the full journal with images (OJT-34).
        private static async Task<IResult> JournalPdfAsync(Guid ojtId, AppDbContext db, CancellationToken ct)
        {
            var ojt = await OjtCommon.LoadAsync(db, o => o.Id == ojtId, ct);
            if (ojt is null) return Results.NotFound(new { message = "Student OJT not found." });
            var fileIds = ojt.Placements.SelectMany(p => p.DutyDays).SelectMany(d => d.Images).Select(i => i.FileId).ToList();
            var images = await db.StoredFiles.AsNoTracking().Where(f => fileIds.Contains(f.Id) && f.ArchivedAtUtc == null)
                .ToDictionaryAsync(f => f.Id, f => f.Content, ct);
            var settings = await db.GetSettingsAsync(ct);
            var bytes = new JournalPdfDocument(ojt, images, settings.InstitutionName).GeneratePdf();
            return Results.File(bytes, "application/pdf", $"journal-{ojt.StudentRegistration!.LastName.ToLowerInvariant()}.pdf");
        }
    }
}
