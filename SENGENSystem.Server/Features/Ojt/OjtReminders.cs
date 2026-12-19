using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    /// <summary>
    /// OJT reminders (SH-04), swept once an hour with the clearance ones:
    /// <list type="bullet">
    /// <item>A student who forgot to time out is told once, while they still remember the time.</item>
    /// <item>A student with duty days not sent for review for <see cref="WaitDays"/> days is reminded, at most once a week.</item>
    /// <item>The Academic Head, and each OJT Coordinator for their programs, gets what has waited on them that long, at most once a week.</item>
    /// </list>
    /// </summary>
    internal static class OjtReminders
    {
        /// <summary>Days something may wait before anyone is reminded of it.</summary>
        public const int WaitDays = 3;

        public const string Kind = "OjtReminder";

        /// <summary>Runs one sweep for <paramref name="today"/>. Returns how many emails were queued.</summary>
        public static async Task<int> SweepAsync(AppDbContext db, EmailOutbox outbox, Notifier notifier, string clientBaseUrl,
            DateOnly today, CancellationToken ct)
        {
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            if (semester is null) return 0;
            var baseUrl = clientBaseUrl.TrimEnd('/');
            var week = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).ToString("yyyyMMdd");
            var waitedSince = InstitutionClock.ToUtc(today.AddDays(1 - WaitDays).ToDateTime(TimeOnly.MinValue));
            var queued = 0;

            async Task<bool> SendOnceAsync(string key, string to, string name, string subject, string body)
            {
                if (await db.OutboxEmails.AnyAsync(e => e.DedupeKey == key, ct)) return false;
                if (!outbox.Queue(to, name, subject, EmailLayout.Wrap(body), Kind, key)) return false;
                queued++;
                return true;
            }

            // Only the days still in the student's hands, at an agency they are at or left.
            var open = db.DutyDays.Where(d => (d.Status == DutyDayStatus.Open || d.Status == DutyDayStatus.Returned)
                && d.Punches.Any()
                // An earlier term's OJT goes on while the student is still at the agency.
                && (d.Placement!.StudentOjt!.SemesterId == semester.Id || d.Placement.Status == PlacementStatus.Ready)
                && d.Placement.StudentOjt.Status != OjtStatus.Completed);
            var days = await OjtCommon.DayTimesAsync(db, open, ct);
            var students = await db.StudentOjts.AsNoTracking()
                .Include(o => o.StudentRegistration).ThenInclude(r => r!.User)
                .Where(o => o.Placements.Any(p => open.Any(d => d.PlacementId == p.Id)))
                .ToDictionaryAsync(o => o.Id, ct);
            var placements = await db.OjtPlacements.AsNoTracking().Where(p => open.Any(d => d.PlacementId == p.Id))
                .Select(p => new OjtPlacement { Id = p.Id, StudentOjtId = p.StudentOjtId, PlacementNo = p.PlacementNo, Status = p.Status, LastDutyDate = p.LastDutyDate })
                .ToDictionaryAsync(p => p.Id, ct);
            foreach (var placement in placements.Values) placement.StudentOjt = students[placement.StudentOjtId];
            days.RemoveAll(d => !placements.ContainsKey(d.PlacementId));
            foreach (var day in days) day.Placement = placements[day.PlacementId];

            foreach (var student in days
                .Where(d => OjtCommon.StudentCanEdit(d.Placement!.StudentOjt!, d.Placement, d))
                .GroupBy(d => d.Placement!.StudentOjtId))
            {
                var reg = student.First().Placement!.StudentOjt!.StudentRegistration!;
                var email = !string.IsNullOrWhiteSpace(reg.User?.Email) ? reg.User!.Email : reg.Email;

                foreach (var day in student.Where(OjtTimeLog.IsMissed))
                {
                    var punch = day.Punches.First(p => p.TimeOutUtc is null);
                    var subject = $"You did not time out on {day.WorkDate:MMMM d}";
                    var what = $"You timed in at {InstitutionClock.ToLocal(punch.TimeInUtc):h:mm tt} and never timed out. "
                        + "Enter the time you left, with a reason. You cannot time in again until you do.";
                    if (await SendOnceAsync($"ojt-timeout:{punch.Id}", email, reg.FullName, subject,
                            $"<h2>{subject}</h2><p>Hi {EmailLayout.Escape(reg.FirstName)},</p><p>{what}</p>" +
                            $"<p><a href=\"{EmailLayout.Escape(baseUrl)}/ojt\">Open my OJT</a></p>")
                        && reg.UserId is { } userId)
                    {
                        notifier.Notify(userId, NotificationKind.Ojt, subject, what, "/ojt");
                    }
                }

                var unsent = student.Where(d => !OjtTimeLog.IsMissed(d) && (d.Status == DutyDayStatus.Returned
                        ? d.ReviewedAtUtc < waitedSince
                        : d.WorkDate <= today.AddDays(-WaitDays)))
                    .OrderBy(d => d.WorkDate).ToList();
                if (unsent.Count == 0) continue;

                var title = unsent.Count == 1 ? "1 duty day is not sent for review" : $"{unsent.Count} duty days are not sent for review";
                const string why = "Hours count only after you finish the journal, send the day, and the Academic Head approves it.";
                if (await SendOnceAsync($"ojt-unsent:{student.Key}:{week}", email, reg.FullName, title,
                        $"<h2>{title}</h2><p>Hi {EmailLayout.Escape(reg.FirstName)},</p><p>{why}</p><ul>" +
                        string.Concat(unsent.Take(10).Select(d =>
                            $"<li>{d.WorkDate:dddd, MMMM d}{(d.Status == DutyDayStatus.Returned ? " (returned to you)" : string.Empty)}</li>")) +
                        (unsent.Count > 10 ? $"<li>and {unsent.Count - 10} more</li>" : string.Empty) + "</ul>" +
                        $"<p><a href=\"{EmailLayout.Escape(baseUrl)}/ojt\">Open my OJT</a></p>")
                    && reg.UserId is { } id)
                {
                    notifier.Notify(id, NotificationKind.Ojt, title, $"The oldest is {unsent[0].WorkDate:MMMM d}. {why}", "/ojt");
                }
            }

            await RemindReviewersAsync(db, notifier, waitedSince, week, baseUrl, SendOnceAsync, ct);

            if (queued > 0) await db.SaveChangesAsync(ct);
            return queued;
        }

        /// <summary>What has waited too long on the Academic Head, or on a coordinator of <paramref name="programs"/>.</summary>
        private static async Task<string[]> WaitingAsync(AppDbContext db, DateTime waitedSince, List<ProgramTrack>? programs, CancellationToken ct)
        {
            var allDays = db.DutyDays.AsNoTracking();
            var placements = db.OjtPlacements.AsNoTracking();
            if (programs is not null)
            {
                allDays = allDays.Where(d => programs.Contains(d.Placement!.StudentOjt!.StudentRegistration!.Program));
                placements = placements.Where(p => programs.Contains(p.StudentOjt!.StudentRegistration!.Program));
            }
            var days = await allDays.CountAsync(d => d.Status == DutyDayStatus.Submitted && d.SubmittedAtUtc < waitedSince, ct);
            var agencies = await placements.CountAsync(p => p.Status == PlacementStatus.Preparing
                && p.EstablishmentStatus == EstablishmentReview.Submitted && p.EstablishmentSubmittedAtUtc < waitedSince, ct);
            string[] daily =
            [
                .. days > 0 ? [$"{days} duty day{(days == 1 ? string.Empty : "s")} to review"] : Array.Empty<string>(),
                .. agencies > 0 ? [$"{agencies} agency detail{(agencies == 1 ? string.Empty : "s")} to confirm"] : Array.Empty<string>()
            ];
            if (programs is not null) return daily; // the rest is the Academic Head's to decide

            var ends = await placements.CountAsync(p => (p.Status == PlacementStatus.Preparing || p.Status == PlacementStatus.Ready)
                && p.TerminationRequestedAtUtc < waitedSince && p.TerminationRequestRemarks == null, ct);
            var moas = await placements.CountAsync(p => p.Status == PlacementStatus.Preparing && (p.MoaStatus == MoaStatus.AgencySubmitted || p.MoaStatus == MoaStatus.AgencyTermsSubmitted)
                && !p.Documents.Any(d => (d.Type == OjtDocumentType.AgencyMoa || d.Type == OjtDocumentType.AgencyTerms) && d.UploadedAtUtc >= waitedSince), ct);
            return
            [
                .. daily,
                .. moas > 0 ? [$"{moas} agency MOA{(moas == 1 ? string.Empty : "s")} to check"] : Array.Empty<string>(),
                .. ends > 0 ? [$"{ends} request{(ends == 1 ? string.Empty : "s")} to end a placement"] : Array.Empty<string>()
            ];
        }

        private static async Task RemindReviewersAsync(AppDbContext db, Notifier notifier, DateTime waitedSince,
            string week, string baseUrl, Func<string, string, string, string, string, Task<bool>> send, CancellationToken ct)
        {
            async Task TellAsync(User reviewer, string[] waiting)
            {
                if (waiting.Length == 0) return;
                const string subject = "OJT items waiting for you";
                if (await send($"ojt-review:{reviewer.Id}:{week}", reviewer.Email, reviewer.FullName, subject,
                        $"<h2>{subject}</h2><p>These have waited {WaitDays} days or more:</p><ul>" +
                        string.Concat(waiting.Select(w => $"<li>{w}</li>")) + "</ul>" +
                        $"<p><a href=\"{EmailLayout.Escape(baseUrl)}/ojt/monitoring\">Open OJT monitoring</a></p>"))
                {
                    notifier.Notify(reviewer.Id, NotificationKind.Ojt, subject,
                        $"Waiting {WaitDays} days or more: {string.Join(", ", waiting)}.", "/ojt/monitoring");
                }
            }

            var all = await WaitingAsync(db, waitedSince, null, ct);
            if (all.Length == 0) return;
            foreach (var head in await db.Users.AsNoTracking().Where(u => u.IsActive && u.Role == UserRole.AcademicHead).ToListAsync(ct))
            {
                await TellAsync(head, all);
            }
            foreach (var coordinator in (await OjtCoordinators.Active(db).Include(c => c.User).ToListAsync(ct)).GroupBy(c => c.UserId))
            {
                await TellAsync(coordinator.First().User!, await WaitingAsync(db, waitedSince, coordinator.Select(c => c.Program).ToList(), ct));
            }
        }
    }
}
