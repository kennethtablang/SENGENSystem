using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Files;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    public record EstablishmentRequest(
        string? Name, string? Address, string? HeadName, string? HeadTitle, string? ContactNo,
        string? SupervisorName, string? SupervisorContact, bool Submit);

    public record ManualTimeRequest(string? Date, string? TimeIn, string? TimeOut, string? Reason);

    /// <summary>New times for a recorded one. Leave the time out blank only while still timed in.</summary>
    public record CorrectTimeRequest(string? TimeIn, string? TimeOut, string? Reason);

    public record RemoveTimeRequest(string? Reason);

    public record JournalRequest(string? Activities, string? Reflection);

    public record TerminationRequestBody(string? Reason);

    public record ResumeItemRequest(string? Section, string? Title, string? Details, string? DateFrom, string? DateTo);

    /// <summary>The fields of the school's resume form that the SIS does not hold.</summary>
    public record ResumeFormRequest(
        string? TertiaryYears, string? SeniorHighStrand, string? SeniorHighSchool, string? SeniorHighAddress, string? SeniorHighYears,
        string? JuniorHighSchool, string? JuniorHighAddress, string? JuniorHighYears, string? Religion, string? Weight, string? Height);

    public record ResumeRequest(string? Objective, List<ResumeItemRequest>? Items, ResumeFormRequest? Form = null);

    /// <summary>
    /// Vertical slice: the OJT student's own side of OJT Monitoring — resume, establishment details,
    /// the digital DTR (server-clock time in/out plus flagged manual entries), the daily journal with
    /// photos, supporting documents, and a termination request. Visible only to students enrolled in
    /// an OJT subject this term (SH-03).
    /// </summary>
    public static class OjtStudentEndpoints
    {
        internal sealed record Mine(
            StudentRegistration Registration, Semester Semester, StudentOjt Ojt, OjtRequirement? Requirement)
        {
            public int Cap => Requirement?.MaxHoursPerDay ?? OjtCommon.FallbackMaxHoursPerDay;

            /// <summary>Resolved for the overview only: the student is not enrolled in an OJT subject.</summary>
            public bool NotEnrolled { get; init; }

            /// <summary>The term in progress. Differs from <see cref="Semester"/> for an OJT of an earlier term.</summary>
            public Guid ActiveSemesterId { get; init; } = Semester.Id;
        }

        public static IEndpointRouteBuilder MapOjtStudent(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/ojt/me")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Student)));

            group.MapGet("", GetAsync);
            group.MapPut("establishment", SaveEstablishmentAsync);
            group.MapPut("duty-schedule", SaveDutyScheduleAsync);
            group.MapPost("time-in", TimeInAsync);
            group.MapPost("time-out", TimeOutAsync);
            group.MapPost("time/undo", UndoTimeAsync);
            group.MapPost("manual-time", ManualTimeAsync);
            group.MapPost("punches/{punchId:guid}/correct", CorrectPunchAsync);
            group.MapPost("punches/{punchId:guid}/remove", RemovePunchAsync);
            group.MapGet("days/{dayId:guid}", GetDayAsync);
            group.MapPut("days/{dayId:guid}/journal", SaveJournalAsync);
            group.MapPost("days/{dayId:guid}/submit", SubmitDayAsync);
            group.MapPost("days/{dayId:guid}/images", AddImageAsync).DisableAntiforgery();
            group.MapDelete("images/{imageId:guid}", DeleteImageAsync);
            group.MapPost("documents", UploadDocumentAsync).DisableAntiforgery();
            group.MapPost("termination-request", RequestTerminationAsync);
            group.MapGet("resume", GetResumeAsync);
            group.MapPut("resume", SaveResumeAsync);
            group.MapGet("resume/pdf", ResumePdfAsync);
            group.MapPost("resume/photo", SaveResumePhotoAsync).DisableAntiforgery();
            group.MapDelete("resume/photo", DeleteResumePhotoAsync);
            group.MapGet("consent/pdf", ConsentPdfAsync);
            group.MapGet("dtr/pdf", DtrPdfAsync);

            // Files are served to their owner and to the Academic Head only (BR-O11).
            app.MapGet("/api/ojt/files/{fileId:guid}", FileAsync).RequireAuthorization();
            return app;
        }

        // ------------------------------------------------------------------ resolution

        internal static async Task<(Mine? Mine, IResult? Error)> ResolveAsync(
            ClaimsPrincipal principal, AppDbContext db, CancellationToken ct, bool requireEnrolled = true)
        {
            if (OjtCommon.UserId(principal) is not { } userId) return (null, Results.Unauthorized());

            var registration = await db.StudentRegistrations.AsNoTracking()
                .OrderByDescending(r => r.CreatedAtUtc)
                .FirstOrDefaultAsync(r => r.UserId == userId, ct);
            if (registration is null)
            {
                return (null, Results.NotFound(new { message = "Your account is not linked to a student record." }));
            }

            var semester = await db.ActiveSemesterAsync(ct);
            if (semester is null)
            {
                return (null, Results.NotFound(new { message = "There is no active term." }));
            }

            var enrolled = await OjtCommon.IsEnrolledAsync(db, registration.Id, semester.Id, ct);
            var ojt = await OjtCommon.LoadAsync(db, o => o.StudentRegistrationId == registration.Id && o.SemesterId == semester.Id, ct);
            var activeId = semester.Id;
            if (ojt is null || ojt.Placements.Count == 0)
            {
                // OJT is taken once, so an OJT started in an earlier term is still theirs: to finish if it is
                // not completed (enrolled again, it moves to this term), and to read and print if it is.
                var earlier = await db.StudentOjts.AsNoTracking()
                    .Where(o => o.StudentRegistrationId == registration.Id && o.SemesterId != activeId && o.Placements.Any())
                    .OrderByDescending(o => o.Status == OjtStatus.Completed).ThenByDescending(o => o.Semester!.StartDate)
                    .Select(o => new { o.Id, o.Semester, o.Status }).FirstOrDefaultAsync(ct);
                if (earlier is not null && enrolled && earlier.Status != OjtStatus.Completed)
                {
                    if (ojt is not null) db.Entry(ojt).State = EntityState.Detached;
                    await OjtCommon.EnsureStudentOjtsAsync(db, activeId, ct);
                    ojt = await OjtCommon.LoadAsync(db, o => o.StudentRegistrationId == registration.Id && o.SemesterId == activeId, ct);
                }
                else if (earlier is not null)
                {
                    ojt = await OjtCommon.LoadAsync(db, o => o.Id == earlier.Id, ct);
                    semester = earlier.Semester!;
                }
            }
            if (ojt is null)
            {
                if (!enrolled)
                {
                    return requireEnrolled
                        ? (null, Results.Json(new { message = "OJT Monitoring is only for students enrolled in an OJT subject this term." },
                            statusCode: StatusCodes.Status403Forbidden))
                        : (new Mine(registration, semester, new StudentOjt { StudentRegistrationId = registration.Id }, null) { NotEnrolled = true }, null);
                }
                await OjtCommon.EnsureStudentOjtsAsync(db, semester.Id, ct);
                ojt = (await OjtCommon.LoadAsync(db, o => o.StudentRegistrationId == registration.Id && o.SemesterId == semester.Id, ct))!;
            }

            var requirement = await OjtCommon.RequirementAsync(db, registration.Program, semester.Id, ct);
            if (ojt.RequiredHours == 0 && requirement is not null)
            {
                ojt.RequiredHours = requirement.RequiredHours;
                await db.SaveChangesAsync(ct);
            }
            return (new Mine(registration, semester, ojt, requirement) { ActiveSemesterId = activeId }, null);
        }

        private static IResult Conflict(string message) => Results.Conflict(new { message });

        private static IResult Bad(string message) => Results.BadRequest(new { message });

        private static (DutyDay? Day, OjtPlacement? Placement) FindDay(Mine mine, Guid dayId)
        {
            foreach (var placement in mine.Ojt.Placements)
            {
                var day = placement.DutyDays.FirstOrDefault(d => d.Id == dayId);
                if (day is not null) return (day, placement);
            }
            return (null, null);
        }

        // ------------------------------------------------------------------ overview

        // GET /api/ojt/me — everything the student's OJT page shows.
        private static async Task<IResult> GetAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct, requireEnrolled: false);
            if (error is not null) return error;
            var m = mine!;
            if (m.NotEnrolled)
            {
                return Results.Ok(new { enrolled = false, semester = new { id = m.Semester.Id, name = m.Semester.Name } });
            }

            var today = OjtCommon.Today;
            var live = OjtCommon.Live(m.Ojt);
            var openPunch = live?.DutyDays.SelectMany(d => d.Punches).FirstOrDefault(p => p.TimeOutUtc is null);
            var todayDay = live?.DutyDays.FirstOrDefault(d => d.WorkDate == today);
            var blocker = OjtCommon.TimeInBlocker(m.Ojt, live, today);
            var missed = live?.DutyDays.FirstOrDefault(OjtTimeLog.IsMissed);
            var undo = OjtTimeLog.Undoable(live, DateTime.UtcNow);
            var r = m.Registration;

            return Results.Ok(new
            {
                enrolled = true,
                isEarlierTerm = m.Semester.Id != m.ActiveSemesterId,
                semester = new { id = m.Semester.Id, name = m.Semester.Name, endDate = m.Semester.EndDate.ToString("yyyy-MM-dd") },
                requirementSet = m.Requirement is not null,
                maxHoursPerDay = m.Cap,
                student = new
                {
                    name = $"{r.FirstName} {r.MiddleName} {r.LastName}".Replace("  ", " ").Trim(),
                    studentNumber = r.OfficialStudentNumber ?? r.StudentNumber,
                    program = r.Program.ToString(),
                    programLabel = OjtCommon.ProgramLabel(r.Program),
                    email = r.Email,
                    mobile = r.MobileNumber,
                    address = $"{r.AddressLine}, {r.Barangay}, {r.CityMunicipality}, {r.Province}"
                },
                ojt = new
                {
                    id = m.Ojt.Id,
                    status = m.Ojt.Status.ToString(),
                    finalGrade = m.Ojt.FinalGrade,
                    completedAtUtc = OjtCommon.Utc(m.Ojt.CompletedAtUtc)
                },
                coordinators = (await OjtCoordinators.Active(db).Where(c => c.Program == r.Program).Select(c => c.User!).ToListAsync(ct))
                    .OrderBy(u => u.LastName).Select(u => new { name = u.FullName, email = u.Email }),
                hours = OjtCommon.Hours(m.Ojt, m.Cap),
                pace = OjtCommon.Pace(m.Ojt, live, m.Cap, today, m.Semester.EndDate),
                live = live is null ? null : OjtCommon.PlacementDto(live),
                placements = m.Ojt.Placements.OrderBy(p => p.PlacementNo).Select(OjtCommon.PlacementDto).ToList(),
                canEditDutySchedule = live?.Status == PlacementStatus.Preparing,
                dutyOverlaps = (await OjtDutySchedule.ClassOverlapsAsync(db, [r.Id], m.ActiveSemesterId, ct)).GetValueOrDefault(r.Id) ?? [],
                canEditEstablishment = m.Ojt.Status != OjtStatus.Completed && (live is null || EstablishmentEditable(live)),
                today = new
                {
                    date = today.ToString("yyyy-MM-dd"),
                    canTimeIn = blocker is null && openPunch is null
                        && (todayDay is null || todayDay.Status is DutyDayStatus.Open or DutyDayStatus.Returned),
                    canTimeOut = openPunch is not null && missed is null,
                    // Forgot to time out on an earlier day: that comes first, typed in with a reason.
                    missedTimeOut = missed is null ? null : new { date = missed.WorkDate.ToString("yyyy-MM-dd") },
                    sessions = todayDay is null ? [] : todayDay.Punches.OrderBy(p => p.TimeInUtc).Select(OjtCommon.PunchDto).ToList(),
                    undo = undo is not { } u ? null : new
                    {
                        action = u.IsTimeOut ? "time out" : "time in",
                        secondsLeft = (int)(u.UntilUtc - DateTime.UtcNow).TotalSeconds
                    },
                    blocker,
                    openPunch = openPunch is null ? null : new { id = openPunch.Id, timeInUtc = OjtCommon.Utc(openPunch.TimeInUtc) },
                    dayId = todayDay?.Id
                },
                days = m.Ojt.Placements
                    .SelectMany(p => p.DutyDays.Select(d => new { p.PlacementNo, d }))
                    .OrderByDescending(x => x.d.WorkDate)
                    .Select(x => new
                    {
                        placementNo = x.PlacementNo,
                        day = OjtCommon.DaySummary(x.d, m.Cap),
                        canEdit = OjtCommon.StudentCanEdit(m.Ojt, m.Ojt.Placements.First(p => p.Id == x.d.PlacementId), x.d)
                    })
                    .ToList()
            });
        }

        private static bool EstablishmentEditable(OjtPlacement p) =>
            p.Status == PlacementStatus.Preparing
            && p.MoaStatus is MoaStatus.None or MoaStatus.Cancelled
            && p.EstablishmentStatus != EstablishmentReview.Confirmed;

        // ------------------------------------------------------------------ establishment

        // PUT /api/ojt/me/duty-schedule — the weekly duty hours agreed with the agency (INT-03). The
        // student keeps them until the Academic Head marks the placement ready, which accepts them.
        private static async Task<IResult> SaveDutyScheduleAsync(
            DutyScheduleRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            if (OjtCommon.Live(m.Ojt) is not { } live) return Conflict("Save your agency details first.");
            if (live.Status != PlacementStatus.Preparing)
            {
                return Conflict("Your duty schedule was accepted when you were marked ready. Ask your OJT Coordinator or the Academic Head to change it.");
            }
            var (hours, refusal) = OjtDutySchedule.Parse(request);
            if (refusal is not null) return Bad(refusal);

            var (before, after) = await OjtDutySchedule.ReplaceAsync(db, live, hours, ct);
            audit.Record(AuditAction.OjtDutyScheduleSaved,
                $"{m.Registration.FullName} set the duty schedule of placement {live.PlacementNo}: {before} → {after}.",
                nameof(OjtPlacement), live.Id.ToString());
            await db.SaveChangesAsync(ct);
            var overlaps = await OjtDutySchedule.ClassOverlapsAsync(db, [m.Registration.Id], m.ActiveSemesterId, ct);
            return Results.Ok(OjtDutySchedule.Saved(overlaps.GetValueOrDefault(m.Registration.Id)));
        }

        // PUT /api/ojt/me/establishment — enter or correct the agency's details (OJT-09), optionally
        // sending them to the Academic Head for confirmation. After a termination this starts the
        // next placement (OJT-39).
        private static async Task<IResult> SaveEstablishmentAsync(
            EstablishmentRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit,
            Notifier notifier, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            if (m.Ojt.Status == OjtStatus.Completed) return Conflict("Your OJT is already complete.");

            string Clean(string? s, int max) => (s ?? string.Empty).Trim() is var t && t.Length > max ? t[..max] : (s ?? string.Empty).Trim();
            var name = Clean(request.Name, 200);
            var address = Clean(request.Address, 300);
            var headName = Clean(request.HeadName, 150);
            var headTitle = Clean(request.HeadTitle, 100);
            var contact = Clean(request.ContactNo, 40);
            var coordinator = Clean(request.SupervisorName, 150);
            var coordinatorContact = Clean(request.SupervisorContact, 40);

            if (request.Submit)
            {
                var missing = new List<string>();
                if (name.Length == 0) missing.Add("establishment name");
                if (address.Length == 0) missing.Add("address");
                if (headName.Length == 0) missing.Add("name of its president or head");
                if (headTitle.Length == 0) missing.Add("the head's title");
                if (contact.Length == 0) missing.Add("contact number");
                if (missing.Count > 0) return Bad($"Fill in the {string.Join(", ", missing)} before sending.");
            }
            else if (name.Length == 0 || address.Length == 0)
            {
                return Bad("Enter at least the establishment's name and address to save a draft.");
            }

            var live = OjtCommon.Live(m.Ojt);
            if (live is not null && !EstablishmentEditable(live))
            {
                return Conflict(live.EstablishmentStatus == EstablishmentReview.Confirmed && live.MoaStatus is MoaStatus.None or MoaStatus.Cancelled
                    ? "The school has confirmed these details. Ask them to return the details if something must change."
                    : "These details are locked because the MOA has been generated. A correction needs the Academic Head to cancel that MOA first.");
            }

            // The shared agency directory is keyed by name + address. A student may add a new agency
            // to it, but never edits an existing row: other students' placements point at the same
            // row. Their head/contact entries are kept on their own placement below.
            var hte = await db.HostEstablishments.FirstOrDefaultAsync(h => h.Name == name && h.Address == address, ct);
            if (hte is null)
            {
                hte = new HostEstablishment { Name = name, Address = address, HeadName = headName, HeadTitle = headTitle, ContactNo = contact };
                db.HostEstablishments.Add(hte);
            }

            if (live is null)
            {
                live = new OjtPlacement
                {
                    StudentOjtId = m.Ojt.Id,
                    PlacementNo = (m.Ojt.Placements.Select(p => (int?)p.PlacementNo).Max() ?? 0) + 1
                };
                db.OjtPlacements.Add(live);
            }
            live.HostEstablishmentId = hte.Id;
            live.HostEstablishment = hte;
            live.SupervisorName = coordinator;
            live.SupervisorContact = coordinatorContact;
            live.HteHeadName = headName;
            live.HteHeadTitle = headTitle;
            live.HteContactNo = contact;

            if (request.Submit)
            {
                live.EstablishmentStatus = EstablishmentReview.Submitted;
                live.EstablishmentSubmittedAtUtc = DateTime.UtcNow;
                notifier.NotifyMany(await OjtCoordinators.ReviewerIdsAsync(db, m.Registration.Program, ct), NotificationKind.Ojt,
                    "OJT establishment details to confirm",
                    $"{m.Registration.FullName} sent the details of {name} for confirmation.",
                    "/ojt/monitoring");
                audit.Record(AuditAction.OjtEstablishmentSubmitted,
                    $"{m.Registration.FullName} ({m.Registration.StudentNumber}) sent establishment \"{name}\" (placement {live.PlacementNo}) for confirmation.",
                    nameof(OjtPlacement), live.Id.ToString());
            }
            else if (live.EstablishmentStatus != EstablishmentReview.Returned)
            {
                live.EstablishmentStatus = EstablishmentReview.Draft;
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(new
            {
                message = request.Submit
                    ? "Sent to the school for confirmation."
                    : "Draft saved."
            });
        }

        internal static Task<List<Guid>> AcademicHeadIdsAsync(AppDbContext db, CancellationToken ct) =>
            db.Users.AsNoTracking()
                .Where(u => u.IsActive && u.Role == UserRole.AcademicHead)
                .Select(u => u.Id)
                .ToListAsync(ct);

        // ------------------------------------------------------------------ DTR

        // POST /api/ojt/me/time-in — on the server's clock (OJT-17).
        private static async Task<IResult> TimeInAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            var today = OjtCommon.Today;
            var live = OjtCommon.Live(m.Ojt);
            if (OjtCommon.TimeInBlocker(m.Ojt, live, today) is { } blocker) return Conflict(blocker);

            if (live!.DutyDays.SelectMany(d => d.Punches).Any(p => p.TimeOutUtc is null))
            {
                return Conflict("You are already timed in. Time out first.");
            }

            var day = live.DutyDays.FirstOrDefault(d => d.WorkDate == today);
            if (day is null)
            {
                day = new DutyDay { PlacementId = live.Id, WorkDate = today };
                db.DutyDays.Add(day);
            }
            else if (day.Status is DutyDayStatus.Submitted or DutyDayStatus.Approved)
            {
                return Conflict("Today's entry was already sent for review, so it cannot take another time in.");
            }

            var punch = new DtrPunch { DutyDayId = day.Id, TimeInUtc = DateTime.UtcNow };
            db.DtrPunches.Add(punch);
            OjtTimeLog.Record(db, day, punch, DtrLogAction.TimedIn, OjtCommon.UserId(principal)!.Value, (null, null), (punch.TimeInUtc, null));
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // A double click: the other request got there first and the unique index kept one.
                return Conflict("You are already timed in.");
            }
            return Results.Ok(new { message = $"Timed in at {InstitutionClock.ToLocal(punch.TimeInUtc):h:mm tt}.", dayId = day.Id });
        }

        // POST /api/ojt/me/time-out — closes today's open time in.
        private static async Task<IResult> TimeOutAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            var live = OjtCommon.Live(m.Ojt);
            var open = live?.DutyDays.SelectMany(d => d.Punches.Select(p => (d, p))).FirstOrDefault(x => x.p.TimeOutUtc is null);
            if (open is not { } found || found.p is null) return Conflict("You are not timed in.");

            if (OjtTimeLog.IsMissed(found.d, found.p, DateTime.UtcNow))
            {
                return Conflict($"You did not time out on {found.d.WorkDate:MMMM d}. Enter the missing time out as a manual entry with a reason.");
            }

            var now = DateTime.UtcNow;
            if (now <= found.p.TimeInUtc.AddMinutes(1))
            {
                return Conflict("Wait at least a minute after timing in before you time out.");
            }
            found.p.TimeOutUtc = now;
            OjtTimeLog.Record(db, found.d, found.p, DtrLogAction.TimedOut, OjtCommon.UserId(principal)!.Value,
                (found.p.TimeInUtc, null), (found.p.TimeInUtc, now));
            await db.SaveChangesAsync(ct);
            var minutes = OjtCommon.WorkedMinutes(found.d, m.Cap);
            return Results.Ok(new
            {
                message = $"Timed out at {InstitutionClock.ToLocal(now):h:mm tt}. {OjtCommon.Round(minutes / 60.0)} h counted {(found.d.WorkDate == OjtCommon.Today ? "today so far" : $"for {found.d.WorkDate:MMMM d}")}."
            });
        }

        // POST /api/ojt/me/time/undo — take back the last click within a few minutes. The history keeps it.
        private static async Task<IResult> UndoTimeAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            if (OjtTimeLog.Undoable(OjtCommon.Live(mine!.Ojt), DateTime.UtcNow) is not { } last)
            {
                return Conflict($"There is nothing to undo. A time in or time out can be undone for {OjtTimeLog.UndoWindow.TotalMinutes:0} minutes; after that, correct it in the duty day.");
            }

            var (day, punch, isTimeOut, _) = last;
            var userId = OjtCommon.UserId(principal)!.Value;
            if (isTimeOut)
            {
                OjtTimeLog.Record(db, day, punch, DtrLogAction.TimeOutUndone, userId, (punch.TimeInUtc, punch.TimeOutUtc), (punch.TimeInUtc, null));
                punch.TimeOutUtc = null;
            }
            else
            {
                OjtTimeLog.Record(db, day, punch, DtrLogAction.TimeInUndone, userId, (punch.TimeInUtc, null), (null, null));
                RemovePunch(db, day, punch);
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new
            {
                message = isTimeOut
                    ? $"Time out undone. You are still timed in since {InstitutionClock.ToLocal(punch.TimeInUtc):h:mm tt}."
                    : "Time in undone."
            });
        }

        // POST /api/ojt/me/punches/{id}/correct — fix a wrong time, with a reason. The entry is marked
        // for the Academic Head and the history keeps the time first recorded.
        private static async Task<IResult> CorrectPunchAsync(
            Guid punchId, CorrectTimeRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            if (FindPunch(m, punchId) is not { } found) return Results.NotFound(new { message = "Entry not found." });
            var (placement, day, punch) = found;
            if (!OjtCommon.StudentCanEdit(m.Ojt, placement, day)) return Conflict("That day has already been sent for review or approved.");
            if (Reason(request.Reason) is not { } reason) return Bad("Say why the time is wrong.");
            if (!TryTime(request.TimeIn, out var inTime)) return Bad("Enter the correct time in.");

            // Times are typed to the minute; one left unchanged keeps its exact clocked second.
            var inUtc = Keep(punch.TimeInUtc, InstitutionClock.ToUtc(day.WorkDate.ToDateTime(inTime)));
            DateTime? outUtc = null;
            if (!string.IsNullOrWhiteSpace(request.TimeOut))
            {
                if (!TryTime(request.TimeOut, out var outTime)) return Bad("Enter the correct time out.");
                if (OjtTimeLog.TypedTimeOut(inUtc, day.WorkDate, outTime) is not { } typedOut) return Bad(OutBeforeIn);
                outUtc = Keep(punch.TimeOutUtc, typedOut);
            }
            else if (punch.TimeOutUtc is not null || OjtTimeLog.IsMissed(day, punch, DateTime.UtcNow))
            {
                return Bad("Enter the correct time out.");
            }
            if ((outUtc ?? inUtc) > DateTime.UtcNow) return Bad("Times in the future cannot be entered.");
            if (OjtTimeLog.Overlaps(m.Ojt, punch.Id, inUtc, outUtc)) return Bad("That time overlaps another time you already have.");

            var before = OjtTimeLog.Span(punch.TimeInUtc, punch.TimeOutUtc);
            var after = OjtTimeLog.Span(inUtc, outUtc);
            if (before == after) return Bad("Those are the times already recorded.");

            OjtTimeLog.Record(db, day, punch, DtrLogAction.Corrected, OjtCommon.UserId(principal)!.Value,
                (punch.TimeInUtc, punch.TimeOutUtc), (inUtc, outUtc), reason);
            punch.TimeInUtc = inUtc;
            punch.TimeOutUtc = outUtc;
            punch.IsManual = true;
            punch.ManualReason = reason;
            audit.Record(AuditAction.OjtTimeCorrected,
                $"{m.Registration.FullName} corrected a time on {day.WorkDate:yyyy-MM-dd}: {before} → {after}. Reason: {reason}",
                nameof(DtrPunch), punch.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Time corrected. The reviewer sees the original time and your reason." });
        }

        // POST /api/ojt/me/punches/{id}/remove — a session that never happened (a wrong click found late).
        private static async Task<IResult> RemovePunchAsync(
            Guid punchId, RemoveTimeRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            if (FindPunch(m, punchId) is not { } found) return Results.NotFound(new { message = "Entry not found." });
            var (placement, day, punch) = found;
            if (!OjtCommon.StudentCanEdit(m.Ojt, placement, day)) return Conflict("That day has already been sent for review or approved.");
            if (Reason(request.Reason) is not { } reason) return Bad("Say why this time should be removed.");

            OjtTimeLog.Record(db, day, punch, DtrLogAction.Removed, OjtCommon.UserId(principal)!.Value,
                (punch.TimeInUtc, punch.TimeOutUtc), (null, null), reason);
            audit.Record(AuditAction.OjtTimeCorrected,
                $"{m.Registration.FullName} removed a time on {day.WorkDate:yyyy-MM-dd}: {OjtTimeLog.Span(punch.TimeInUtc, punch.TimeOutUtc)}. Reason: {reason}",
                nameof(DtrPunch), punch.Id.ToString());
            db.DtrPunches.Remove(punch);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Time removed. It stays in the day's history for the reviewer." });
        }

        private static readonly string OutBeforeIn =
            $"The time out must be after the time in. A night shift may end the next morning, up to {OjtTimeLog.LongOpenHours} hours after it started.";

        private static DateTime Keep(DateTime? recorded, DateTime typed) =>
            recorded is { } r && r >= typed && r < typed.AddMinutes(1) ? r : typed;

        private static string? Reason(string? value)
        {
            var reason = (value ?? string.Empty).Trim();
            return reason.Length < 5 ? null : reason.Length > 300 ? reason[..300] : reason;
        }

        private static (OjtPlacement Placement, DutyDay Day, DtrPunch Punch)? FindPunch(Mine mine, Guid punchId)
        {
            foreach (var placement in mine.Ojt.Placements)
            {
                foreach (var day in placement.DutyDays)
                {
                    if (day.Punches.FirstOrDefault(p => p.Id == punchId) is { } punch) return (placement, day, punch);
                }
            }
            return null;
        }

        /// <summary>Removes a punch, and the duty day with it when the wrong click was all there was to it.</summary>
        private static void RemovePunch(AppDbContext db, DutyDay day, DtrPunch punch)
        {
            var empty = day.Status == DutyDayStatus.Open && day.Punches.Count == 1 && day.Images.Count == 0
                && string.IsNullOrWhiteSpace(day.Activities) && string.IsNullOrWhiteSpace(day.Reflection);
            db.DtrPunches.Remove(punch);
            if (empty) db.DutyDays.Remove(day);
        }

        // POST /api/ojt/me/manual-time — a missed time typed in with a reason, flagged for the
        // Academic Head (OJT-18). With no timeIn, it closes that day's open time in.
        private static async Task<IResult> ManualTimeAsync(
            ManualTimeRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            var reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length < 5) return Bad("Give a reason for the manual entry.");
            if (reason.Length > 300) reason = reason[..300];

            if (!DateOnly.TryParseExact(request.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                return Bad("Choose the duty date.");
            }
            if (!TryTime(request.TimeOut, out var outTime)) return Bad("Enter the time out (HH:mm).");
            TimeOnly? inTime = null;
            if (!string.IsNullOrWhiteSpace(request.TimeIn))
            {
                if (!TryTime(request.TimeIn, out var parsedIn)) return Bad("Enter the time in as HH:mm.");
                inTime = parsedIn;
            }

            var live = OjtCommon.Live(m.Ojt);
            var placement = live ?? m.Ojt.Placements
                .Where(p => p.Status == PlacementStatus.Terminated && p.LastDutyDate >= date && p.StartDate <= date)
                .OrderByDescending(p => p.PlacementNo).FirstOrDefault();
            if (placement is null || placement.StartDate is null || placement.Status is PlacementStatus.Preparing)
            {
                return Conflict("You can only enter time for an agency you have started at.");
            }
            if (m.Ojt.Status == OjtStatus.Completed) return Conflict("Your OJT is complete. The DTR is read-only.");
            if (date < placement.StartDate) return Bad($"That date is before your start date, {placement.StartDate:MMMM d, yyyy}.");
            if (placement.LastDutyDate is { } last && date > last) return Bad($"That date is after your last duty date, {last:MMMM d, yyyy}.");

            var day = placement.DutyDays.FirstOrDefault(d => d.WorkDate == date);
            if (day is not null && !OjtCommon.StudentCanEdit(m.Ojt, placement, day))
            {
                return Conflict("That day has already been sent for review or approved.");
            }

            DtrPunch punch;
            DateTime outUtc;
            if (inTime is null)
            {
                punch = day?.Punches.FirstOrDefault(p => p.TimeOutUtc is null)!;
                if (punch is null) return Bad("There is no open time in on that day. Enter both the time in and the time out.");
                if (OjtTimeLog.TypedTimeOut(punch.TimeInUtc, date, outTime) is not { } typedOut) return Bad(OutBeforeIn);
                outUtc = typedOut;
                if (outUtc > DateTime.UtcNow) return Bad("Times in the future cannot be entered.");
                if (OjtTimeLog.Overlaps(m.Ojt, punch.Id, punch.TimeInUtc, outUtc)) return Bad("That time overlaps another time you already have.");
                punch.TimeOutUtc = outUtc;
                punch.IsManual = true;
                punch.ManualReason = reason;
                OjtTimeLog.Record(db, day!, punch, DtrLogAction.MissingTimeOutAdded, OjtCommon.UserId(principal)!.Value,
                    (punch.TimeInUtc, null), (punch.TimeInUtc, outUtc), reason);
            }
            else
            {
                var inUtc = InstitutionClock.ToUtc(date.ToDateTime(inTime.Value));
                if (OjtTimeLog.TypedTimeOut(inUtc, date, outTime) is not { } typedOut) return Bad(OutBeforeIn);
                outUtc = typedOut;
                if (outUtc > DateTime.UtcNow) return Bad("Times in the future cannot be entered.");
                if (OjtTimeLog.Overlaps(m.Ojt, null, inUtc, outUtc)) return Bad("That time overlaps another time you already have.");
                if (day is null)
                {
                    day = new DutyDay { PlacementId = placement.Id, WorkDate = date };
                    db.DutyDays.Add(day);
                }
                punch = new DtrPunch { DutyDayId = day.Id, TimeInUtc = inUtc, TimeOutUtc = outUtc, IsManual = true, ManualReason = reason };
                db.DtrPunches.Add(punch);
                OjtTimeLog.Record(db, day, punch, DtrLogAction.ManualAdded, OjtCommon.UserId(principal)!.Value, (null, null), (inUtc, outUtc), reason);
            }

            audit.Record(AuditAction.OjtManualTimeEntered,
                $"{m.Registration.FullName} entered a manual time on {date:yyyy-MM-dd}: "
                    + $"{(inTime is null ? "(open)" : inTime.Value.ToString("HH:mm"))}–{outTime:HH:mm}. Reason: {reason}",
                nameof(DtrPunch), punch.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Manual entry saved. It is marked as manual for the reviewer." });
        }

        private static bool TryTime(string? value, out TimeOnly time) =>
            TimeOnly.TryParseExact((value ?? string.Empty).Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

        // ------------------------------------------------------------------ journal

        // GET /api/ojt/me/days/{id}
        private static async Task<IResult> GetDayAsync(Guid dayId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var (day, placement) = FindDay(mine!, dayId);
            if (day is null) return Results.NotFound(new { message = "Duty day not found." });
            return Results.Ok(new
            {
                day = OjtCommon.DayDetail(day, mine!.Cap),
                log = await OjtTimeLog.ForDayAsync(db, day, ct),
                canEdit = OjtCommon.StudentCanEdit(mine.Ojt, placement!, day),
                maxImages = OjtCommon.MaxImagesPerEntry
            });
        }

        // PUT /api/ojt/me/days/{id}/journal — save a draft; editable until the day is approved (OJT-25).
        private static async Task<IResult> SaveJournalAsync(
            Guid dayId, JournalRequest request, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var (day, placement) = FindDay(mine!, dayId);
            if (day is null) return Results.NotFound(new { message = "Duty day not found." });
            if (!OjtCommon.StudentCanEdit(mine!.Ojt, placement!, day)) return Conflict("This entry can no longer be changed.");

            day.Activities = Limit(request.Activities, 4000);
            day.Reflection = Limit(request.Reflection, 4000);
            day.JournalUpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Journal saved." });
        }

        private static string? Limit(string? value, int max)
        {
            var t = value?.Trim();
            if (string.IsNullOrEmpty(t)) return null;
            return t.Length > max ? t[..max] : t;
        }

        // POST /api/ojt/me/days/{id}/submit — send the day for review. Needs a complete DTR and a
        // journal entry (BR-O8).
        private static async Task<IResult> SubmitDayAsync(
            Guid dayId, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var (day, placement) = FindDay(mine!, dayId);
            if (day is null) return Results.NotFound(new { message = "Duty day not found." });
            if (!OjtCommon.StudentCanEdit(mine!.Ojt, placement!, day)) return Conflict("This day was already sent or approved.");
            if (day.Punches.Count == 0) return Bad("Record at least one time in and time out first.");
            if (day.Punches.Any(p => p.TimeOutUtc is null)) return Bad("Time out (or enter the missing time out) before sending the day.");
            if (string.IsNullOrWhiteSpace(day.Activities)) return Bad("Write the day's activities in your journal before sending.");

            day.Status = DutyDayStatus.Submitted;
            day.SubmittedAtUtc = DateTime.UtcNow;
            audit.Record(AuditAction.OjtDutyDaySubmitted,
                $"{mine.Registration.FullName} sent duty day {day.WorkDate:yyyy-MM-dd} "
                    + $"({OjtCommon.Round(OjtCommon.WorkedMinutes(day, mine.Cap) / 60.0)} h) for review.",
                nameof(DutyDay), day.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Sent for review." });
        }

        // POST /api/ojt/me/days/{id}/images — multipart: file, caption, confirmAllowed (OJT-24, BR-O11).
        private static async Task<IResult> AddImageAsync(
            Guid dayId, IFormFile? file, [FromForm] string? caption, [FromForm] bool confirmAllowed,
            ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var (day, placement) = FindDay(mine!, dayId);
            if (day is null) return Results.NotFound(new { message = "Duty day not found." });
            if (!OjtCommon.StudentCanEdit(mine!.Ojt, placement!, day)) return Conflict("This entry can no longer be changed.");
            if (!confirmAllowed) return Bad("Confirm that the company allows this photo to be taken and shared.");
            if (day.Images.Count >= OjtCommon.MaxImagesPerEntry)
            {
                return Conflict($"An entry can carry at most {OjtCommon.MaxImagesPerEntry} images.");
            }

            var (stored, refusal) = await FileUploads.ReadAsync(file, OjtCommon.UserId(principal)!.Value, ct, imagesOnly: true);
            if (refusal is not null) return Bad(refusal);
            db.StoredFiles.Add(stored!);
            db.JournalImages.Add(new JournalImage
            {
                DutyDayId = day.Id,
                FileId = stored!.Id,
                Caption = (caption ?? string.Empty).Trim() is var c && c.Length > 300 ? c[..300] : (caption ?? string.Empty).Trim(),
                SortOrder = (day.Images.Select(i => (int?)i.SortOrder).Max() ?? 0) + 1
            });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Image attached." });
        }

        // DELETE /api/ojt/me/images/{id}
        private static async Task<IResult> DeleteImageAsync(Guid imageId, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            foreach (var placement in mine!.Ojt.Placements)
            {
                foreach (var day in placement.DutyDays)
                {
                    var image = day.Images.FirstOrDefault(i => i.Id == imageId);
                    if (image is null) continue;
                    if (!OjtCommon.StudentCanEdit(mine.Ojt, placement, day)) return Conflict("This entry can no longer be changed.");
                    db.JournalImages.Remove(image);
                    await db.StoredFiles.Where(f => f.Id == image.FileId).ExecuteDeleteAsync(ct);
                    await db.SaveChangesAsync(ct);
                    return Results.NoContent();
                }
            }
            return Results.NotFound(new { message = "Image not found." });
        }

        // ------------------------------------------------------------------ documents & termination

        private static readonly OjtDocumentType[] StudentDocumentTypes =
        [
            OjtDocumentType.MedicalCertificate, OjtDocumentType.ParentalConsent, OjtDocumentType.SignedDtr,
            OjtDocumentType.HteEvaluation, OjtDocumentType.CertificateOfCompletion
        ];

        // POST /api/ojt/me/documents — multipart: type, coverMonth?, file (OJT-14/22/31).
        private static async Task<IResult> UploadDocumentAsync(
            [FromForm] string? type, [FromForm] string? coverMonth, IFormFile? file,
            ClaimsPrincipal principal, AppDbContext db, AuditLog audit, FileProtector protector, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            if (!Enum.TryParse<OjtDocumentType>(type, true, out var docType) || !StudentDocumentTypes.Contains(docType))
            {
                return Bad("Choose which document this is.");
            }
            string? month = null;
            if (docType == OjtDocumentType.SignedDtr)
            {
                if (!DateOnly.TryParseExact($"{coverMonth}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                {
                    return Bad("Choose the month the signed DTR covers.");
                }
                month = coverMonth;
            }

            var placement = OjtCommon.Live(m.Ojt) ?? m.Ojt.Placements.OrderByDescending(p => p.PlacementNo).FirstOrDefault();
            if (placement is null) return Conflict("Enter your establishment details first; documents are filed under an agency.");

            var sensitive = docType == OjtDocumentType.MedicalCertificate;
            if (sensitive && !protector.IsAvailable) return Conflict(FileProtector.UnavailableMessage);
            var (stored, refusal) = await FileUploads.ReadAsync(file, OjtCommon.UserId(principal)!.Value, ct, sensitive: sensitive);
            if (refusal is not null) return Bad(refusal);
            if (sensitive) stored!.Content = protector.Protect(stored.Content); // NFR-11: encrypted at rest
            db.StoredFiles.Add(stored!);
            db.OjtDocuments.Add(new OjtDocument
            {
                PlacementId = placement.Id,
                Type = docType,
                CoverMonth = month,
                FileId = stored!.Id,
                UploadedByUserId = stored.UploadedByUserId
            });
            audit.Record(AuditAction.OjtDocumentUploaded,
                $"{m.Registration.FullName} uploaded {docType}{(month is null ? string.Empty : $" ({month})")} for placement {placement.PlacementNo}.",
                nameof(OjtPlacement), placement.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Document uploaded." });
        }

        // POST /api/ojt/me/termination-request — the student asks the Academic Head to end the
        // current placement (OJT-36). Only the Academic Head decides (BR-O14).
        private static async Task<IResult> RequestTerminationAsync(
            TerminationRequestBody request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit,
            Notifier notifier, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            var reason = (request.Reason ?? string.Empty).Trim();
            if (reason.Length < 10) return Bad("Explain why you cannot continue at this agency.");
            var live = OjtCommon.Live(m.Ojt);
            if (live is null || live.Status != PlacementStatus.Ready) return Conflict("You have no started placement to end.");

            live.TerminationRequestReason = reason.Length > 1000 ? reason[..1000] : reason;
            live.TerminationRequestedAtUtc = DateTime.UtcNow;
            live.TerminationRequestRemarks = null;
            notifier.NotifyMany(await AcademicHeadIdsAsync(db, ct), NotificationKind.Ojt,
                "OJT termination requested",
                $"{m.Registration.FullName} asked to end their placement at {live.HostEstablishment?.Name}.",
                "/ojt/monitoring");
            audit.Record(AuditAction.OjtTerminationRequested,
                $"{m.Registration.FullName} requested termination of placement {live.PlacementNo}: {reason}",
                nameof(OjtPlacement), live.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Request sent. The Academic Head will decide." });
        }

        // ------------------------------------------------------------------ resume

        // GET /api/ojt/me/resume — details filled in from SEN-GEN plus what the student entered (OJT-06).
        private static async Task<IResult> GetResumeAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var r = mine!.Registration;
            var profile = await db.ResumeProfiles.AsNoTracking().Include(p => p.Items)
                .FirstOrDefaultAsync(p => p.StudentRegistrationId == r.Id, ct);
            return Results.Ok(new
            {
                fromSis = new
                {
                    name = $"{r.FirstName} {r.MiddleName} {r.LastName}".Replace("  ", " ").Trim(),
                    program = OjtCommon.ProgramLabel(r.Program),
                    email = r.Email,
                    mobile = r.MobileNumber,
                    address = $"{r.AddressLine}, {r.Barangay}, {r.CityMunicipality}, {r.Province}",
                    birthDate = r.DateOfBirth.ToString("yyyy-MM-dd"),
                    birthplace = r.Birthplace,
                    gender = r.Gender.ToString(),
                    civilStatus = r.CivilStatus.ToString(),
                    nationality = r.Citizenship,
                    lastSchool = r.SchoolName
                },
                form = OjtPapers.FormOf(profile, r),
                photoFileId = profile?.PhotoFileId,
                objective = profile?.Objective ?? string.Empty,
                updatedAtUtc = OjtCommon.Utc(profile?.UpdatedAtUtc),
                items = (profile?.Items ?? []).OrderBy(i => i.Section).ThenBy(i => i.SortOrder).Select(i => new
                {
                    section = i.Section.ToString(),
                    title = i.Title,
                    details = i.Details,
                    dateFrom = i.DateFrom?.ToString("yyyy-MM-dd"),
                    dateTo = i.DateTo?.ToString("yyyy-MM-dd")
                }).ToList()
            });
        }

        // PUT /api/ojt/me/resume — replace the student's resume details (OJT-08).
        private static async Task<IResult> SaveResumeAsync(
            ResumeRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var r = mine!.Registration;
            var items = request.Items ?? [];
            if (items.Count > 60) return Bad("Keep the resume to 60 entries or fewer.");

            var parsed = new List<ResumeItem>();
            var order = 0;
            foreach (var item in items)
            {
                if (!Enum.TryParse<ResumeSection>(item.Section, true, out var section)) return Bad("Each entry needs a section.");
                var title = (item.Title ?? string.Empty).Trim();
                if (title.Length == 0) continue;
                DateOnly? from = ParseDate(item.DateFrom), to = ParseDate(item.DateTo);
                if (from is not null && to is not null && to < from) return Bad($"\"{title}\" ends before it starts.");
                parsed.Add(new ResumeItem
                {
                    Section = section,
                    Title = title.Length > 200 ? title[..200] : title,
                    Details = Limit(item.Details, 1000) ?? string.Empty,
                    DateFrom = from,
                    DateTo = to,
                    SortOrder = ++order
                });
            }

            var profile = await db.ResumeProfiles.Include(p => p.Items).FirstOrDefaultAsync(p => p.StudentRegistrationId == r.Id, ct);
            if (profile is null)
            {
                profile = new ResumeProfile { StudentRegistrationId = r.Id };
                db.ResumeProfiles.Add(profile);
            }
            else
            {
                db.ResumeItems.RemoveRange(profile.Items);
            }
            profile.Objective = Limit(request.Objective, 1000) ?? string.Empty;
            if (request.Form is { } f)
            {
                profile.TertiaryYears = Limit(f.TertiaryYears, 40) ?? string.Empty;
                profile.SeniorHighStrand = Limit(f.SeniorHighStrand, 150) ?? string.Empty;
                profile.SeniorHighSchool = Limit(f.SeniorHighSchool, 200) ?? string.Empty;
                profile.SeniorHighAddress = Limit(f.SeniorHighAddress, 300) ?? string.Empty;
                profile.SeniorHighYears = Limit(f.SeniorHighYears, 40) ?? string.Empty;
                profile.JuniorHighSchool = Limit(f.JuniorHighSchool, 200) ?? string.Empty;
                profile.JuniorHighAddress = Limit(f.JuniorHighAddress, 300) ?? string.Empty;
                profile.JuniorHighYears = Limit(f.JuniorHighYears, 40) ?? string.Empty;
                profile.Religion = Limit(f.Religion, 80) ?? string.Empty;
                profile.Weight = Limit(f.Weight, 30) ?? string.Empty;
                profile.Height = Limit(f.Height, 30) ?? string.Empty;
            }
            profile.UpdatedAtUtc = DateTime.UtcNow;
            foreach (var item in parsed)
            {
                item.ResumeProfileId = profile.Id;
                db.ResumeItems.Add(item);
            }
            audit.Record(AuditAction.OjtResumeSaved, $"{r.FullName} updated their resume ({parsed.Count} entries).",
                nameof(ResumeProfile), profile.Id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Resume saved." });
        }

        private static DateOnly? ParseDate(string? value) =>
            DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

        // GET /api/ojt/me/resume/pdf — the resume as a PDF from the school's layout (OJT-07).
        private static async Task<IResult> ResumePdfAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            return await OjtPapers.ResumeFileAsync(db, mine!.Registration, ct);
        }

        // POST /api/ojt/me/resume/photo — the 2 x 2 picture; replaces the one before it.
        private static async Task<IResult> SaveResumePhotoAsync(IFormFile? file, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var (stored, refusal) = await FileUploads.ReadAsync(file, OjtCommon.UserId(principal)!.Value, ct, imagesOnly: true);
            if (refusal is not null) return Bad(refusal);
            var registrationId = mine!.Registration.Id;
            var profile = await db.ResumeProfiles.FirstOrDefaultAsync(p => p.StudentRegistrationId == registrationId, ct);
            if (profile is null) db.ResumeProfiles.Add(profile = new ResumeProfile { StudentRegistrationId = registrationId });
            var before = profile.PhotoFileId;
            db.StoredFiles.Add(stored!);
            profile.PhotoFileId = stored!.Id;
            profile.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            if (before is { } old) await db.StoredFiles.Where(x => x.Id == old).ExecuteDeleteAsync(ct);
            return Results.Ok(new { message = "Picture saved.", photoFileId = stored.Id });
        }

        // DELETE /api/ojt/me/resume/photo
        private static async Task<IResult> DeleteResumePhotoAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var registrationId = mine!.Registration.Id;
            var profile = await db.ResumeProfiles.FirstOrDefaultAsync(p => p.StudentRegistrationId == registrationId, ct);
            if (profile?.PhotoFileId is not { } old) return Results.NotFound(new { message = "There is no picture to remove." });
            profile.PhotoFileId = null;
            await db.SaveChangesAsync(ct);
            await db.StoredFiles.Where(x => x.Id == old).ExecuteDeleteAsync(ct);
            return Results.Ok(new { message = "Picture removed." });
        }

        // GET /api/ojt/me/consent/pdf — the consent form to print, for the parent or guardian to sign.
        private static async Task<IResult> ConsentPdfAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            return error ?? await OjtPapers.ConsentFileAsync(db, mine!.Registration, mine.Ojt, ct);
        }

        // GET /api/ojt/me/dtr/pdf?month=yyyy-MM — the printable monthly DTR for the HTE coordinator (OJT-21).
        private static async Task<IResult> DtrPdfAsync(string? month, ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var (mine, error) = await ResolveAsync(principal, db, ct);
            if (error is not null) return error;
            var m = mine!;
            if (!DateOnly.TryParseExact($"{month}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first))
            {
                first = new DateOnly(OjtCommon.Today.Year, OjtCommon.Today.Month, 1);
            }
            var settings = await db.GetSettingsAsync(ct);
            var bytes = OjtDtrPdf.Generate(m.Registration, m.Ojt, first, m.Cap, settings.InstitutionName);
            return Results.File(bytes, "application/pdf", $"dtr-{m.Registration.LastName.ToLowerInvariant()}-{first:yyyy-MM}.pdf");
        }

        // ------------------------------------------------------------------ files

        // GET /api/ojt/files/{id} — an OJT file for its owner, or for the Academic Head (BR-O11, NFR-10).
        private static async Task<IResult> FileAsync(Guid fileId, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, FileProtector protector, CancellationToken ct)
        {
            if (OjtCommon.UserId(principal) is not { } userId) return Results.Unauthorized();
            var isHead = principal.IsInRole(nameof(UserRole.AcademicHead));

            // Which student OJT does this file belong to?
            var ownerUserId = await db.OjtDocuments.AsNoTracking().Where(d => d.FileId == fileId)
                    .Select(d => d.Placement!.StudentOjt!.StudentRegistration!.UserId).FirstOrDefaultAsync(ct)
                ?? await db.JournalImages.AsNoTracking().Where(i => i.FileId == fileId)
                    .Select(i => i.DutyDay!.Placement!.StudentOjt!.StudentRegistration!.UserId).FirstOrDefaultAsync(ct)
                ?? await db.OjtPlacements.AsNoTracking().Where(p => p.MoaSignedFileId == fileId || p.TerminationFileId == fileId || p.MoaTermsFileId == fileId)
                    .Select(p => p.StudentOjt!.StudentRegistration!.UserId).FirstOrDefaultAsync(ct)
                ?? await db.ResumeProfiles.AsNoTracking().Where(p => p.PhotoFileId == fileId)
                    .Select(p => p.StudentRegistration!.UserId).FirstOrDefaultAsync(ct);

            var belongsToOjt = ownerUserId is not null
                || await db.OjtPlacements.AsNoTracking().AnyAsync(p => p.MoaSignedFileId == fileId || p.TerminationFileId == fileId, ct);
            if (!belongsToOjt) return Results.NotFound();
            if (!isHead && ownerUserId != userId)
            {
                // An OJT Coordinator opens their programs' files, except medical certificates and what supports a termination.
                var programs = await OjtCoordinators.ProgramsAsync(db, userId, ct);
                if (programs.Count == 0 || !await db.StudentRegistrations.AnyAsync(r => r.UserId == ownerUserId && programs.Contains(r.Program), ct)
                    || await db.StoredFiles.AnyAsync(f => f.Id == fileId && f.IsSensitive, ct)
                    || await db.OjtPlacements.AnyAsync(p => p.TerminationFileId == fileId, ct))
                {
                    return Results.NotFound();
                }
            }

            var file = await db.StoredFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fileId, ct);
            if (file is null) return Results.NotFound();
            if (file.ArchivedAtUtc is not null) return await FileBackups.ArchivedFile.AnswerAsync(db, fileId, withPath: isHead, ct);
            if (file.IsSensitive)
            {
                // NFR-11: every view of a medical certificate is logged, with whose it is.
                var of = ownerUserId is null ? null : await db.StudentRegistrations.AsNoTracking().Where(r => r.UserId == ownerUserId)
                    .OrderByDescending(r => r.CreatedAtUtc).FirstOrDefaultAsync(ct);
                audit.Record(AuditAction.SensitiveFileViewed, $"Viewed sensitive file \"{file.FileName}\"{(of is null ? string.Empty : $" of {of.FullName} ({of.StudentNumber})")}.",
                    nameof(StoredFile), file.Id.ToString());
                await db.SaveChangesAsync(ct);
            }
            return Results.File(protector.Unprotect(file.Content), file.ContentType, file.FileName);
        }
    }
}
