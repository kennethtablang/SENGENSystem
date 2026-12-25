using System.IdentityModel.Tokens.Jwt;
using System.Linq.Expressions;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    /// <summary>Required, approved, pending and remaining hours (OJT-28/29/38). Remaining is never stored.</summary>
    /// <summary>
    /// When the student finishes at the pace of their last weeks: hours worked per working day (Mon–Fri), counting
    /// days not yet approved, against the hours still needed.
    /// </summary>
    public record OjtPaceDto(double HoursPerWorkingDay, int WindowWorkingDays, double HoursToGo, string EstimatedFinish, bool AfterTermEnd, string? TermEnd);

    public record OjtHoursDto(int RequiredHours, double ApprovedHours, double PendingHours, double RemainingHours, double ProgressPercent);

    /// <summary>
    /// Shared rules of the OJT Monitoring slice: who counts as an OJT student this term, how hours
    /// add up, and when the DTR accepts a time in. Kept in one place so the student's page and the
    /// Academic Head's monitor can never compute a different total for the same student.
    /// </summary>
    internal static class OjtCommon
    {
        /// <summary>Most journal images one entry may carry (OJT-24).</summary>
        public const int MaxImagesPerEntry = 5;

        /// <summary>Default daily cap when no requirement row exists yet (it cannot start then anyway).</summary>
        public const int FallbackMaxHoursPerDay = 8;

        /// <summary>Working days without a time in before a student is flagged (OJT-30).</summary>
        public const int IdleDaysFlag = 3;

        /// <summary>How far back the pace looks, in calendar days.</summary>
        public const int PaceWindowDays = 28;

        /// <summary>Working days of OJT a pace needs before it means anything.</summary>
        public const int PaceMinimumDays = 5;

        public static Guid? UserId(ClaimsPrincipal principal)
        {
            var value = principal.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            return Guid.TryParse(value, out var id) ? id : null;
        }

        public static string? Utc(DateTime? value) =>
            value is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Utc).ToString("o") : null;

        /// <summary>The program's name alone, as the school's papers write it.</summary>
        public static string ProgramName(ProgramTrack program) => ProgramLabel(program).Split(" (")[0];

        public static string ProgramLabel(ProgramTrack program) => program switch
        {
            ProgramTrack.ITP => "Information Technology Program (ITP)",
            ProgramTrack.HRS => "Hospitality and Restaurant Services (HRS)",
            ProgramTrack.HRA => "Hotel and Restaurant Administration (HRA)",
            _ => program.ToString()
        };

        /// <summary>
        /// The registrations enrolled in an OJT subject this term (OJT-05, INT-02): an approved seat in
        /// a section of a subject flagged <see cref="Subject.IsInternship"/>.
        /// </summary>
        public static IQueryable<Guid> EnrolledRegistrationIds(AppDbContext db, Guid semesterId) =>
            db.SlotRequests.AsNoTracking()
                .Where(r => r.Status == SlotRequestStatus.Approved
                    && r.Section!.SemesterId == semesterId
                    && r.Section.Subject!.IsInternship)
                .Select(r => r.StudentRegistrationId)
                .Distinct();

        /// <summary>The block (section letter) the student holds their OJT seat in, for filtering.</summary>
        public static async Task<Dictionary<Guid, string>> OjtBlocksAsync(AppDbContext db, Guid semesterId, CancellationToken ct) =>
            (await db.SlotRequests.AsNoTracking()
                .Where(r => r.Status == SlotRequestStatus.Approved
                    && r.Section!.SemesterId == semesterId
                    && r.Section.Subject!.IsInternship)
                .Select(r => new { r.StudentRegistrationId, r.Section!.Block, r.Section.YearLevel })
                .ToListAsync(ct))
            .GroupBy(x => x.StudentRegistrationId)
            .ToDictionary(g => g.Key, g => $"{g.First().YearLevel}{g.First().Block}");

        public static Task<bool> IsEnrolledAsync(AppDbContext db, Guid registrationId, Guid semesterId, CancellationToken ct) =>
            db.SlotRequests.AsNoTracking().AnyAsync(r => r.StudentRegistrationId == registrationId
                && r.Status == SlotRequestStatus.Approved
                && r.Section!.SemesterId == semesterId
                && r.Section.Subject!.IsInternship, ct);

        public static Task<OjtRequirement?> RequirementAsync(AppDbContext db, ProgramTrack program, Guid semesterId, CancellationToken ct) =>
            db.OjtRequirements.AsNoTracking().FirstOrDefaultAsync(r => r.Program == program && r.SemesterId == semesterId, ct);

        /// <summary>
        /// Creates the term's <see cref="StudentOjt"/> rows for every enrolled student who lacks one,
        /// and copies the program's required hours onto rows still at zero. Idempotent.
        /// OJT is taken once: a student enrolled in the subject again keeps their unfinished OJT, with its
        /// agency and hours, now filed under this term; one who already completed it gets no second.
        /// </summary>
        public static async Task EnsureStudentOjtsAsync(AppDbContext db, Guid semesterId, CancellationToken ct)
        {
            var enrolled = await EnrolledRegistrationIds(db, semesterId).ToListAsync(ct);
            if (enrolled.Count == 0) return;

            var existing = await db.StudentOjts.Where(o => o.SemesterId == semesterId).ToListAsync(ct);
            var requirements = await db.OjtRequirements.AsNoTracking()
                .Where(r => r.SemesterId == semesterId)
                .ToDictionaryAsync(r => r.Program, r => r.RequiredHours, ct);
            var programs = await db.StudentRegistrations.AsNoTracking()
                .Where(r => enrolled.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => r.Program, ct);

            var elsewhere = (await db.StudentOjts.Include(o => o.Semester)
                    .Where(o => enrolled.Contains(o.StudentRegistrationId) && o.SemesterId != semesterId && o.Placements.Any()).ToListAsync(ct))
                .ToLookup(o => o.StudentRegistrationId);
            var started = elsewhere.Count == 0 ? []
                : (await db.OjtPlacements.AsNoTracking().Where(p => p.StudentOjt!.SemesterId == semesterId).Select(p => p.StudentOjtId).ToListAsync(ct)).ToHashSet();

            var changed = false;
            foreach (var registrationId in enrolled)
            {
                var row = existing.FirstOrDefault(o => o.StudentRegistrationId == registrationId);
                if (elsewhere[registrationId].OrderByDescending(o => o.Status == OjtStatus.Completed).ThenByDescending(o => o.Semester!.StartDate).FirstOrDefault() is { } theirs
                    && (row is null || !started.Contains(row.Id)))
                {
                    if (row is not null) db.StudentOjts.Remove(row); // never used
                    if (theirs.Status != OjtStatus.Completed) theirs.SemesterId = semesterId;
                    changed |= row is not null || theirs.Status != OjtStatus.Completed;
                    continue;
                }
                var required = programs.TryGetValue(registrationId, out var program)
                    && requirements.TryGetValue(program, out var hours) ? hours : 0;
                if (row is null)
                {
                    db.StudentOjts.Add(new StudentOjt
                    {
                        StudentRegistrationId = registrationId,
                        SemesterId = semesterId,
                        RequiredHours = required
                    });
                    changed = true;
                }
                else if (row.RequiredHours == 0 && required > 0)
                {
                    row.RequiredHours = required;
                    changed = true;
                }
            }

            if (changed)
            {
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    // Two requests raced to create the same row; the unique index kept one. Drop
                    // what this request staged and carry on with what is in the database.
                    foreach (var entry in db.ChangeTracker.Entries<StudentOjt>().Where(e => e.State != EntityState.Unchanged).ToList())
                    {
                        entry.State = EntityState.Detached;
                    }
                }
            }
        }

        /// <summary>
        /// One student's OJT with everything the pages need, tracked. Each part is read by itself and EF
        /// joins them up in memory; one query with Includes made the database sort the journals' full text.
        /// </summary>
        public static async Task<StudentOjt?> LoadAsync(AppDbContext db, Expression<Func<StudentOjt, bool>> which, CancellationToken ct)
        {
            var ojt = await db.StudentOjts.Include(o => o.StudentRegistration).FirstOrDefaultAsync(which, ct);
            if (ojt is null) return null;
            await db.OjtPlacements.Include(p => p.HostEstablishment).Where(p => p.StudentOjtId == ojt.Id).LoadAsync(ct);
            await db.DutyDays.Where(d => d.Placement!.StudentOjtId == ojt.Id).LoadAsync(ct);
            await db.DutyDays.Where(d => d.Placement!.StudentOjtId == ojt.Id).SelectMany(d => d.Punches).LoadAsync(ct);
            await db.DutyDays.Where(d => d.Placement!.StudentOjtId == ojt.Id).SelectMany(d => d.Images).LoadAsync(ct);
            await db.OjtPlacements.Where(p => p.StudentOjtId == ojt.Id).SelectMany(p => p.Documents).LoadAsync(ct);
            await db.OjtPlacements.Where(p => p.StudentOjtId == ojt.Id).SelectMany(p => p.DutyHours).LoadAsync(ct);
            return ojt;
        }

        /// <summary>The one OJT of each of these students, whichever term it is filed under; read-only, as <see cref="SummariesAsync"/>.</summary>
        public static async Task<Dictionary<Guid, StudentOjt>> OneEachAsync(AppDbContext db, IReadOnlyCollection<Guid> registrationIds, CancellationToken ct) =>
            (await SummariesAsync(db, o => registrationIds.Contains(o.StudentRegistrationId), ct)).GroupBy(o => o.StudentRegistrationId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.Status == OjtStatus.Completed).ThenByDescending(o => o.Placements.Count).First());

        /// <summary>
        /// Many students at once, read-only, with only what their hours, status and flags need. Journals,
        /// photos, documents and MOA wording are left out (null or empty): a class's journals run to
        /// megabytes, and sorting them held so much database memory that other pages had to wait.
        /// Use <see cref="LoadAsync"/> for a page that shows or changes one student's records.
        /// </summary>
        public static async Task<List<StudentOjt>> SummariesAsync(AppDbContext db, Expression<Func<StudentOjt, bool>> which, CancellationToken ct)
        {
            var ojts = await db.StudentOjts.AsNoTracking().Include(o => o.StudentRegistration).Where(which).ToListAsync(ct);
            var placements = (await db.StudentOjts.Where(which).SelectMany(o => o.Placements).AsNoTracking()
                .Select(p => new OjtPlacement
                {
                    Id = p.Id,
                    StudentOjtId = p.StudentOjtId,
                    PlacementNo = p.PlacementNo,
                    HostEstablishment = p.HostEstablishment,
                    HostEstablishmentId = p.HostEstablishmentId,
                    EstablishmentStatus = p.EstablishmentStatus,
                    Status = p.Status,
                    StartDate = p.StartDate,
                    EndDate = p.EndDate,
                    MoaStatus = p.MoaStatus,
                    MoaNo = p.MoaNo,
                    MoaFromAgency = p.MoaFromAgency,
                    TerminationRequestedAtUtc = p.TerminationRequestedAtUtc,
                    TerminationRequestRemarks = p.TerminationRequestRemarks,
                    TerminationReason = p.TerminationReason,
                    TerminationDetails = p.TerminationDetails,
                    LastDutyDate = p.LastDutyDate,
                    TerminatedAtUtc = p.TerminatedAtUtc
                })
                .ToListAsync(ct)).ToLookup(p => p.StudentOjtId);
            var days = (await DayTimesAsync(db, db.StudentOjts.Where(which).SelectMany(o => o.Placements).SelectMany(p => p.DutyDays), ct))
                .ToLookup(d => d.PlacementId);

            foreach (var ojt in ojts)
            {
                ojt.Placements = placements[ojt.Id].ToList();
                foreach (var placement in ojt.Placements) placement.DutyDays = days[placement.Id].ToList();
            }
            return ojts;
        }

        /// <summary>These days with their punches, read-only and without the journal.</summary>
        public static async Task<List<DutyDay>> DayTimesAsync(AppDbContext db, IQueryable<DutyDay> which, CancellationToken ct)
        {
            var days = await which.AsNoTracking()
                .Select(d => new DutyDay
                {
                    Id = d.Id,
                    PlacementId = d.PlacementId,
                    WorkDate = d.WorkDate,
                    Status = d.Status,
                    SubmittedAtUtc = d.SubmittedAtUtc,
                    ReviewedAtUtc = d.ReviewedAtUtc,
                    ApprovedMinutes = d.ApprovedMinutes
                })
                .ToListAsync(ct);
            var punches = (await which.SelectMany(d => d.Punches).AsNoTracking().ToListAsync(ct)).ToLookup(p => p.DutyDayId);
            foreach (var day in days) day.Punches = punches[day.Id].ToList();
            return days;
        }

        /// <summary>Minutes worked on a day from its closed punches, capped at the daily limit (OJT-19/20).</summary>
        public static int WorkedMinutes(DutyDay day, int maxHoursPerDay)
        {
            var raw = day.Punches
                .Where(p => p.TimeOutUtc is not null)
                .Sum(p => (int)Math.Floor((p.TimeOutUtc!.Value - p.TimeInUtc).TotalMinutes));
            return Math.Min(Math.Max(raw, 0), maxHoursPerDay * 60);
        }

        public static OjtHoursDto Hours(StudentOjt ojt, int maxHoursPerDay)
        {
            var days = ojt.Placements.SelectMany(p => p.DutyDays).ToList();
            var approved = days.Where(d => d.Status == DutyDayStatus.Approved).Sum(d => d.ApprovedMinutes) / 60.0;
            var pending = days.Where(d => d.Status == DutyDayStatus.Submitted).Sum(d => WorkedMinutes(d, maxHoursPerDay)) / 60.0;
            var remaining = Math.Max(ojt.RequiredHours - approved, 0);
            var percent = ojt.RequiredHours > 0 ? Math.Min(100, approved / ojt.RequiredHours * 100) : 0;
            return new OjtHoursDto(ojt.RequiredHours, Round(approved), Round(pending), Round(remaining), Math.Round(percent, 1));
        }

        public static double Round(double hours) => Math.Round(hours, 2);

        /// <summary>The placement still in play (BR-O10), if any.</summary>
        public static OjtPlacement? Live(StudentOjt ojt) =>
            ojt.Placements.Where(p => p.IsLive).OrderByDescending(p => p.PlacementNo).FirstOrDefault();

        /// <summary>
        /// Why time in is closed right now, or null when it is open (OJT-16, BR-O5/O6, OJT-37).
        /// </summary>
        public static string? TimeInBlocker(StudentOjt ojt, OjtPlacement? placement, DateOnly today)
        {
            if (ojt.Status == OjtStatus.Completed) return "Your OJT is complete. The DTR is now read-only.";
            if (placement is null) return "You have no active agency. Enter your establishment details first.";
            if (placement.Status != PlacementStatus.Ready)
                return placement.MoaStatus == MoaStatus.Signed
                    ? "Waiting for the Academic Head to mark you ready for OJT."
                    : "Time in opens once your MOA is signed and the Academic Head marks you ready.";
            if (placement.StartDate is { } start && today < start)
                return $"Time in opens on your start date, {start:MMMM d, yyyy}.";
            return null;
        }

        /// <summary>
        /// The estimated finish at the student's recent pace, or null when there is nothing to go on: not started,
        /// completed, under a week of OJT, or no hours in the last four weeks (the idle flag covers that).
        /// </summary>
        public static OjtPaceDto? Pace(StudentOjt ojt, OjtPlacement? live, int maxHoursPerDay, DateOnly today, DateOnly? termEnd)
        {
            if (ojt.Status == OjtStatus.Completed || live is not { Status: PlacementStatus.Ready, StartDate: { } start } || start > today)
            {
                return null;
            }

            // Approved days count as approved; days not decided yet as worked, since most are approved as they are.
            double Worked(DutyDay d) => (d.Status == DutyDayStatus.Approved ? d.ApprovedMinutes : WorkedMinutes(d, maxHoursPerDay)) / 60.0;
            var counted = ojt.Placements.SelectMany(p => p.DutyDays.Where(d => d.Status == DutyDayStatus.Approved || p.Id == live.Id)).ToList();
            var workedToday = counted.Any(d => d.WorkDate == today && Worked(d) > 0);
            var to = workedToday ? today : today.AddDays(-1); // a day still to come is not a day without work
            var from = start > today.AddDays(-PaceWindowDays + 1) ? start : today.AddDays(-PaceWindowDays + 1);
            var window = WorkingDaysBetween(from.AddDays(-1), to);
            var inWindow = counted.Where(d => d.WorkDate >= from && d.WorkDate <= to).Sum(Worked);
            if (window < PaceMinimumDays || inWindow <= 0) return null;

            var rate = inWindow / window;
            var toGo = Math.Max(ojt.RequiredHours - counted.Sum(Worked), 0);
            var finish = workedToday || toGo == 0 ? today : today.AddDays(-1);
            for (var needed = (int)Math.Ceiling(toGo / rate); needed > 0;)
            {
                finish = finish.AddDays(1);
                if (finish.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday) needed--;
            }
            return new OjtPaceDto(Round(rate), window, Round(toGo), finish.ToString("yyyy-MM-dd"),
                termEnd is { } end && finish > end, termEnd?.ToString("yyyy-MM-dd"));
        }

        /// <summary>Students to flag on the monitor (OJT-30): idle too long, or not enough term left.</summary>
        public static List<string> Flags(StudentOjt ojt, OjtPlacement? live, OjtHoursDto hours, int maxHoursPerDay,
            DateOnly today, DateOnly? termEnd)
        {
            var flags = new List<string>();
            if (ojt.Status == OjtStatus.Completed || live is not { Status: PlacementStatus.Ready, StartDate: { } start } || start > today)
            {
                return flags;
            }

            var lastDay = live.DutyDays.Where(d => d.Punches.Count > 0).Select(d => (DateOnly?)d.WorkDate).Max() ?? start.AddDays(-1);
            var missed = WorkingDaysBetween(lastDay, today);
            if (missed >= IdleDaysFlag)
            {
                flags.Add($"No time in for {missed} working days");
            }

            if (termEnd is { } end && end >= today && hours.RemainingHours > 0)
            {
                var daysLeft = WorkingDaysBetween(today.AddDays(-1), end);
                if (daysLeft * maxHoursPerDay < hours.RemainingHours)
                {
                    flags.Add("Too few days left in the term to finish");
                }
            }
            if (!flags.Contains("Too few days left in the term to finish") && Pace(ojt, live, maxHoursPerDay, today, termEnd) is { AfterTermEnd: true })
            {
                flags.Add("At this pace, finishes after the term");
            }
            return flags;
        }

        /// <summary>Mon–Fri days strictly after <paramref name="from"/> up to and including <paramref name="to"/>.</summary>
        private static int WorkingDaysBetween(DateOnly from, DateOnly to)
        {
            var count = 0;
            for (var d = from.AddDays(1); d <= to; d = d.AddDays(1))
            {
                if (d.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday) count++;
            }
            return count;
        }

        public static object PunchDto(DtrPunch p) => new
        {
            id = p.Id,
            timeInUtc = Utc(p.TimeInUtc),
            timeOutUtc = Utc(p.TimeOutUtc),
            minutes = p.TimeOutUtc is { } o ? (int)Math.Floor((o - p.TimeInUtc).TotalMinutes) : (int?)null,
            isManual = p.IsManual,
            manualReason = p.ManualReason
        };

        public static object DaySummary(DutyDay d, int maxHoursPerDay) => new
        {
            id = d.Id,
            placementId = d.PlacementId,
            workDate = d.WorkDate.ToString("yyyy-MM-dd"),
            status = d.Status.ToString(),
            workedHours = Round(WorkedMinutes(d, maxHoursPerDay) / 60.0),
            approvedHours = Round(d.ApprovedMinutes / 60.0),
            punchCount = d.Punches.Count,
            hasOpenPunch = d.Punches.Any(p => p.TimeOutUtc is null),
            missedTimeOut = OjtTimeLog.IsMissed(d),
            hasManual = d.Punches.Any(p => p.IsManual),
            alerts = OjtTimeLog.Alerts(d),
            hasJournal = !string.IsNullOrWhiteSpace(d.Activities),
            imageCount = d.Images.Count,
            remarks = d.Remarks,
            submittedAtUtc = Utc(d.SubmittedAtUtc),
            reviewedAtUtc = Utc(d.ReviewedAtUtc)
        };

        public static object DayDetail(DutyDay d, int maxHoursPerDay) => new
        {
            summary = DaySummary(d, maxHoursPerDay),
            punches = d.Punches.OrderBy(p => p.TimeInUtc).Select(PunchDto).ToList(),
            activities = d.Activities ?? string.Empty,
            reflection = d.Reflection ?? string.Empty,
            journalUpdatedAtUtc = Utc(d.JournalUpdatedAtUtc),
            images = d.Images.OrderBy(i => i.SortOrder).Select(i => new { id = i.Id, fileId = i.FileId, caption = i.Caption }).ToList()
        };

        public static object PlacementDto(OjtPlacement p) => new
        {
            id = p.Id,
            placementNo = p.PlacementNo,
            status = p.Status.ToString(),
            establishment = new
            {
                name = p.HostEstablishment?.Name ?? string.Empty,
                address = p.HostEstablishment?.Address ?? string.Empty,
                headName = p.HteHeadName,
                headTitle = p.HteHeadTitle,
                contactNo = p.HteContactNo,
                supervisorName = p.SupervisorName,
                supervisorContact = p.SupervisorContact
            },
            establishmentStatus = p.EstablishmentStatus.ToString(),
            establishmentRemarks = p.EstablishmentRemarks,
            establishmentSubmittedAtUtc = Utc(p.EstablishmentSubmittedAtUtc),
            moa = new
            {
                status = p.MoaStatus.ToString(),
                moaNo = p.MoaNo,
                generatedAtUtc = Utc(p.MoaGeneratedAtUtc),
                releasedAtUtc = Utc(p.MoaReleasedAtUtc),
                signedOn = p.MoaSignedOn?.ToString("yyyy-MM-dd"),
                signedFileId = p.MoaSignedFileId,
                fromAgency = p.MoaFromAgency,
                termsFileId = p.MoaTermsFileId,
                termsAcceptedAtUtc = Utc(p.MoaTermsAcceptedAtUtc),
                termsAcceptedBy = p.MoaTermsAcceptedByName,
                remarks = p.MoaRemarks
            },
            markedReadyAtUtc = Utc(p.MarkedReadyAtUtc),
            startDate = p.StartDate?.ToString("yyyy-MM-dd"),
            endDate = p.EndDate?.ToString("yyyy-MM-dd"),
            dutySchedule = OjtDutySchedule.Dto(p),
            approvedHours = Round(p.DutyDays.Where(d => d.Status == DutyDayStatus.Approved).Sum(d => d.ApprovedMinutes) / 60.0),
            termination = p.Status == PlacementStatus.Terminated
                ? new
                {
                    reason = p.TerminationReason?.ToString(),
                    details = p.TerminationDetails,
                    lastDutyDate = p.LastDutyDate?.ToString("yyyy-MM-dd"),
                    terminatedAtUtc = Utc(p.TerminatedAtUtc),
                    fileId = p.TerminationFileId
                }
                : null,
            terminationRequest = p.TerminationRequestedAtUtc is null ? null : new
            {
                reason = p.TerminationRequestReason,
                requestedAtUtc = Utc(p.TerminationRequestedAtUtc),
                remarks = p.TerminationRequestRemarks
            },
            documents = p.Documents.OrderByDescending(d => d.UploadedAtUtc).Select(d => new
            {
                id = d.Id,
                type = d.Type.ToString(),
                coverMonth = d.CoverMonth,
                fileId = d.FileId,
                uploadedAtUtc = Utc(d.UploadedAtUtc),
                remarks = d.Remarks
            }).ToList()
        };

        /// <summary>
        /// Days a duty day may still be edited by the student: before approval, while the OJT is open,
        /// and — after a termination — only until the pending days are reviewed (BR-O12/O15).
        /// </summary>
        public static bool StudentCanEdit(StudentOjt ojt, OjtPlacement placement, DutyDay day) =>
            ojt.Status != OjtStatus.Completed
            && day.Status is DutyDayStatus.Open or DutyDayStatus.Returned
            && (placement.Status == PlacementStatus.Ready
                || (placement.Status == PlacementStatus.Terminated && placement.LastDutyDate is { } last && day.WorkDate <= last));

        public static DateOnly Today => InstitutionClock.Today;
    }
}
