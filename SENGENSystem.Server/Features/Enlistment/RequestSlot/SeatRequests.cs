using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.AcademicRecords;
using SENGENSystem.Server.Features.Enlistment.Approvals;
using SENGENSystem.Server.Features.Ojt;
using SENGENSystem.Server.Features.Registration;

namespace SENGENSystem.Server.Features.Enlistment.RequestSlot
{
    /// <summary>What became of one seat request: refused (<paramref name="Request"/> null), waiting, or approved.</summary>
    internal sealed record SeatRequestOutcome(
        SlotRequest? Request, bool Approved, int StatusCode, string Message, IReadOnlyList<string> Reasons, bool RequiresConfirmation = false);

    /// <summary>
    /// Asks for one seat for one student. The single "Request seat" button and the recommended subjects both come
    /// through here, so asking for all of them is never a weaker check than asking for each subject in turn.
    /// </summary>
    internal static class SeatRequests
    {
        /// <summary>The caller has already checked that the student may enlist and that enlistment is open.</summary>
        public static async Task<SeatRequestOutcome> RequestAsync(
            StudentRegistration registration,
            Semester semester,
            EnlistmentPlan plan,
            Guid sectionId,
            bool acceptOjtOverlap,
            AppDbContext db,
            AuditLog audit,
            Notifier notifier,
            CancellationToken cancellationToken)
        {
            // Everything below reads this student's live set and then adds to it. Serialized with
            // their other enlistment changes so a co-requisite can't be withdrawn mid-check.
            await using var studentLock = await StudentEnlistmentLock.AcquireAsync(
                db, registration.Id, cancellationToken);

            var settings = await db.GetSettingsAsync(cancellationToken);

            var section = await db.Sections
                .Include(s => s.Subject)
                .FirstOrDefaultAsync(s => s.Id == sectionId && s.SemesterId == semester.Id, cancellationToken);
            if (section is null)
            {
                return Refused(StatusCodes.Status404NotFound, "Section not found for the active semester.");
            }

            // FR-ENL-01/06: a seat may only be requested in a subject this student's own program and
            // year level still owe for this term. The browser already hides everything else, so
            // reaching here means a stale page or a hand-made request — either way the answer is the
            // same, and it names the subject rather than just refusing. Falls open when no plan
            // could be resolved (no curriculum for their program): a setup gap must not silently
            // block every student in that program from enlisting at all.
            if (plan.IsResolved && !plan.SubjectIds.Contains(section.SubjectId))
            {
                return Refused(StatusCodes.Status403Forbidden,
                    $"{section.Subject?.Code} is not one of your subjects this term. " +
                              $"You are taking the {plan.ProgramCode} {YearLevelPolicy.Label(plan.YearLevel)} " +
                              $"{plan.TermLabel} subjects — pick from those, or see the Registrar if your " +
                              "year level looks wrong.");
            }

            // FR-ENL-06 / F-10: the prerequisite chain, which until now was modeled, editable, and
            // printed on the prospectus while being enforced nowhere. It is checked here rather than
            // only at approval so the student learns at the moment they click, not days later from a
            // Registrar — and it is checked at approval too, because a record can change in between.
            //
            // Falls open for a student with no academic history at all: see AcademicHistory
            // .IsEnforceable for why that is the honest reading of an empty record rather than a
            // loophole.
            // Only this term's live requests. Every check below — co-requisites, duplicate subject,
            // the per-student unit ceiling, time overlap — is a statement about one semester's load,
            // so carrying a previous term's approvals in would tell a returning student they
            // "already have" the subject they are re-enrolling in and count last term's units
            // against this term's cap.
            var active = await db.SlotRequests
                .Include(r => r.Section).ThenInclude(s => s!.Subject)
                .Where(r => r.StudentRegistrationId == registration.Id
                    && r.Section!.SemesterId == semester.Id
                    && (r.Status == SlotRequestStatus.Requested || r.Status == SlotRequestStatus.Approved))
                .ToListAsync(cancellationToken);

            var history = await AcademicHistory.LoadAsync(db, registration.Id, cancellationToken);
            // A co-requisite is met by a seat (requested or approved) in it this term.
            var takingThisTerm = active
                .Select(r => r.Section?.SubjectId)
                .OfType<Guid>()
                .ToHashSet();
            var unmet = await history.UnmetPrerequisitesAsync(
                db, section.SubjectId, cancellationToken, takingThisTerm);
            if (history.IsEnforceable && unmet.Count > 0)
            {
                var code = section.Subject?.Code ?? "this subject";
                audit.Record(AuditAction.PrerequisiteBlocked,
                    $"{registration.StudentNumber} was refused a seat in {code} — unmet prerequisite(s): " +
                    $"{string.Join(", ", unmet.Select(s => s.Code))}.",
                    "StudentRegistration", registration.Id.ToString());
                await db.SaveChangesAsync(cancellationToken);

                return Refused(StatusCodes.Status409Conflict,
                    AcademicHistory.Refusal(code, unmet, aboutSelf: true, section.Subject),
                    unmet.Select(s => $"{s.Code} — {s.Title}").ToList());
            }

            var sectionSlots = await PublishedSlotsAsync(db, [section.Id], cancellationToken);
            if (sectionSlots.Count == 0)
            {
                return Refused(StatusCodes.Status400BadRequest, "This section's schedule has not been published yet.");
            }

            if (active.Any(r => r.SectionId == section.Id))
            {
                return Refused(StatusCodes.Status409Conflict, "You already have a request for this section.");
            }
            var sameSubject = active.FirstOrDefault(r => r.Section?.SubjectId == section.SubjectId);
            if (sameSubject is not null)
            {
                return Refused(StatusCodes.Status409Conflict,
                    $"You already have a {sameSubject.Status} request for " +
                              $"{section.Subject?.Code} in section {sameSubject.Section?.SectionCode}.");
            }

            // FR-ENL-09/26: the per-student unit limit (Parameters, 25 by default; 0 = none), or the
            // Registrar's overload for this student this term.
            var limit = await UnitLimits.ForStudentAsync(db, settings, registration.Id, semester.Id, cancellationToken);
            if (limit.MaxUnits is { } maxUnits)
            {
                var currentUnits = active.Sum(r => r.Section?.Subject?.Units ?? 0);
                var thisUnits = section.Subject?.Units ?? 0;
                if (currentUnits + thisUnits > maxUnits)
                {
                    return Refused(StatusCodes.Status409Conflict,
                        $"This would put you at {currentUnits + thisUnits} units, over your {maxUnits}-unit limit for this term. " +
                        (limit.IsOverload
                            ? "That is the overload the Registrar allowed. Drop a subject first, or ask the Registrar."
                            : "Drop a subject first, or ask the Registrar for an overload."));
                }
            }

            if (section.EnrolledCount >= section.Capacity)
            {
                return Refused(StatusCodes.Status409Conflict, "This section is already full. Please pick another section.");
            }

            // FR-ENL-07: no overlapping time slots across the student's chosen sections.
            var mySlots = await PublishedSlotsAsync(db, active.Select(r => r.SectionId).ToList(), cancellationToken);
            foreach (var candidate in sectionSlots)
            {
                var clash = mySlots.FirstOrDefault(s => s.Slot.OverlapsWith(candidate.Slot));
                if (clash != default)
                {
                    return Refused(StatusCodes.Status409Conflict,
                        $"This section overlaps your {clash.SubjectCode} class on " +
                                  $"{candidate.Slot.Day} {Format(candidate.Slot.StartMinutes)}–{Format(candidate.Slot.EndMinutes)}.");
                }
            }

            // INT-03: a class during the student's OJT duty hours needs a yes first. It is a warning,
            // not a rule — the agency may release them for it — so the student may send it again.
            var overlaps = section.Subject?.IsInternship == true
                ? []
                : OjtDutySchedule.Overlaps(
                    (await OjtDutySchedule.ForStudentsAsync(db, [registration.Id], semester.Id, cancellationToken))[registration.Id],
                    sectionSlots.Select(s => s.Slot));
            if (overlaps.Count > 0 && !acceptOjtOverlap)
            {
                return Refused(StatusCodes.Status409Conflict,
                    $"{section.Subject?.Code} ({section.SectionCode}) overlaps your OJT duty schedule.", overlaps)
                    with { RequiresConfirmation = true };
            }

            // Two checks above let a student through when there is nothing to check against: no curriculum
            // for the program, and no academic record. That is right for asking, but it is not a pass, so
            // the system leaves those to the Registrar. So is a class during OJT duty, which is a judgment.
            var leftToRegistrar =
                !plan.IsResolved ? "no curriculum is set up for your program"
                : unmet.Count > 0 ? $"your academic record does not show {string.Join(", ", unmet.Select(s => s.Code))}"
                : overlaps.Count > 0 ? "it overlaps your OJT duty"
                : null;

            var slotRequest = new SlotRequest
            {
                StudentRegistrationId = registration.Id,
                StudentRegistration = registration,
                SectionId = section.Id,
                Section = section
            };
            db.SlotRequests.Add(slotRequest);
            audit.Record(AuditAction.SlotRequested,
                $"{registration.StudentNumber} requested a seat in {section.Subject?.Code} ({section.SectionCode})" +
                $"{(overlaps.Count > 0 ? ", accepting that it overlaps their OJT duty" : string.Empty)}.",
                "SlotRequest", slotRequest.Id.ToString());

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // The unique (student, section) live-request index caught a race. Let go of the rows, so a
                // request for several can carry on with the next subject.
                db.Entry(slotRequest).State = EntityState.Detached;
                foreach (var entry in db.ChangeTracker.Entries<AuditEntry>().Where(e => e.State == EntityState.Added).ToList())
                {
                    entry.State = EntityState.Detached;
                }
                return Refused(StatusCodes.Status409Conflict, "You already have a request for this section.");
            }

            var waiting = $"Seat requested for {section.Subject?.Code} ({section.SectionCode}) — awaiting Registrar approval";
            if (!settings.AutoApproveSeats || leftToRegistrar is not null)
            {
                return new SeatRequestOutcome(slotRequest, false, StatusCodes.Status201Created,
                    settings.AutoApproveSeats ? $"{waiting}, because {leftToRegistrar}." : $"{waiting}.", []);
            }

            // The same approval the Registrar's button runs, with its own re-checks and seat count. The lock
            // goes first: the approval retries a lost race for the seat, which needs each save to stand alone,
            // and a section must not stay locked while the rest of the list is requested.
            await studentLock.DisposeAsync();
            var (approved, reason) = await ApprovalsEndpoints.TryApproveAsync(slotRequest, null, db, audit, notifier, cancellationToken);
            return new SeatRequestOutcome(slotRequest, approved, StatusCodes.Status201Created,
                approved ? $"You have a seat in {section.Subject?.Code} ({section.SectionCode})." : $"{waiting}.",
                reason is null ? [] : [reason]);
        }

        /// <summary>
        /// Tells whoever needs to know, once for everything asked for together: the Registrars about seats that
        /// wait for them, and the student, by email, about seats already approved.
        /// </summary>
        public static async Task AnnounceAsync(
            AppDbContext db, StudentRegistration registration, IReadOnlyList<SlotRequest> waiting, IReadOnlyList<SlotRequest> approved,
            Notifier notifier, EmailOutbox outbox, AuditLog audit, Features.Reports.Live.ReportsBroadcaster broadcaster, CancellationToken cancellationToken)
        {
            if (waiting.Count + approved.Count == 0) return;
            static string List(IEnumerable<SlotRequest> seats) =>
                string.Join(", ", seats.Select(r => $"{r.Section!.Subject?.Code} ({r.Section.SectionCode})"));

            if (waiting.Count > 0)
            {
                var registrarIds = await db.Users.AsNoTracking()
                    .Where(u => u.IsActive && u.Role == UserRole.Registrar)
                    .Select(u => u.Id)
                    .ToListAsync(cancellationToken);
                notifier.NotifyMany(registrarIds, NotificationKind.SlotRequested,
                    waiting.Count == 1 ? "New slot request" : $"{waiting.Count} new slot requests",
                    $"{registration.FullName} ({registration.StudentNumber}) requested " +
                    (waiting.Count == 1 ? $"a seat in {List(waiting)}." : $"{waiting.Count} seats: {string.Join(", ", waiting.Select(r => r.Section!.Subject?.Code))}."),
                    "/approvals");
            }

            if (approved.Count > 0)
            {
                var (subject, body) = EnlistmentEmails.SeatsApproved(registration, approved);
                outbox.Queue(registration.Email, registration.FullName, subject, body,
                    kind: "EnlistmentApproval", dedupeKey: $"slot-approved:{approved[0].Id}");
                audit.Record(AuditAction.NotificationDispatched,
                    $"Queued slot-approval confirmation to {registration.Email} for {approved.Count} seat(s).",
                    "StudentRegistration", registration.Id.ToString());
            }

            await db.SaveChangesAsync(cancellationToken);
            broadcaster.Announce("enlistment");
        }

        private static SeatRequestOutcome Refused(int status, string message, IReadOnlyList<string>? reasons = null) =>
            new(null, false, status, message, reasons ?? []);

        private static async Task<List<(TimeSlot Slot, string SubjectCode)>> PublishedSlotsAsync(
            AppDbContext db, List<Guid> sectionIds, CancellationToken cancellationToken)
        {
            if (sectionIds.Count == 0) return [];
            var rows = await db.ScheduleAssignments.AsNoTracking()
                .Where(a => sectionIds.Contains(a.SectionId) && a.IsPublished)
                .Include(a => a.TimeSlot)
                .Include(a => a.Section).ThenInclude(s => s!.Subject)
                .ToListAsync(cancellationToken);
            return rows
                .Where(a => a.TimeSlot is not null)
                .Select(a => (a.TimeSlot!, a.Section?.Subject?.Code ?? string.Empty))
                .ToList();
        }

        private static string Format(int minutes) => $"{minutes / 60:D2}:{minutes % 60:D2}";
    }
}
