using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Clearance
{
    /// <summary>
    /// Deadline reminders for the clearance (CLR-11, SH-04), swept once an hour:
    /// <list type="bullet">
    /// <item>3 days, 1 day and on the day the period closes: each student whose clearance is not yet
    /// Fully Cleared gets the list of offices still to sign; each office with students waiting gets the
    /// count; the Academic Head gets the requests still to decide.</item>
    /// <item>The day after it closes: the School Admin gets the list of students not Fully Cleared.</item>
    /// <item>The day before a deficiency's due date: the student is reminded of it.</item>
    /// </list>
    /// Every reminder carries a key and is sent at most once — the sweep checks every email ever
    /// queued, not only pending ones, so an hourly sweep never repeats a reminder that already went.
    /// </summary>
    internal static class ClearanceReminders
    {
        /// <summary>Days before closing on which reminders go out (0 = the closing day).</summary>
        public static readonly int[] DaysBeforeClose = [3, 1, 0];

        public const string Kind = "ClearanceReminder";

        /// <summary>Runs one sweep for <paramref name="today"/>. Returns how many emails were queued.</summary>
        public static async Task<int> SweepAsync(AppDbContext db, EmailOutbox outbox, Notifier notifier, string clientBaseUrl,
            DateOnly today, CancellationToken ct)
        {
            var semester = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.IsActive, ct);
            if (semester is null) return 0;
            var periods = await ClearanceCommon.PeriodsAsync(db, semester.Id, ct);
            var baseUrl = clientBaseUrl.TrimEnd('/');
            var queued = 0;

            async Task<bool> SendOnceAsync(string key, string to, string name, string subject, string body)
            {
                if (await db.OutboxEmails.AnyAsync(e => e.DedupeKey == key, ct)) return false;
                if (!outbox.Queue(to, name, subject, body, Kind, key)) return false;
                queued++;
                return true;
            }

            foreach (var period in periods)
            {
                var daysLeft = period.CloseDate.DayNumber - today.DayNumber;
                if (DaysBeforeClose.Contains(daysLeft) && today >= period.OpenDate)
                {
                    await RemindStudentsAsync(db, notifier, period, daysLeft, today, baseUrl, SendOnceAsync, ct);
                    await RemindOfficesAsync(db, period, daysLeft, today, baseUrl, SendOnceAsync, ct);
                }
                else if (daysLeft == -1)
                {
                    await ReportRemainingAsync(db, notifier, semester, period, baseUrl, SendOnceAsync, ct);
                }
            }

            await RemindDueDeficienciesAsync(db, notifier, today, baseUrl, SendOnceAsync, ct);

            if (queued > 0) await db.SaveChangesAsync(ct);
            return queued;
        }

        /// <summary>Keeps one type's reminder from being taken for another's on the same day.</summary>
        private static string Suffix(ClearancePeriod period) => period.ClearanceTypeId == ClearanceType.DefaultId ? string.Empty : $":{period.ClearanceTypeId:N}";

        private static string When(int daysLeft) => daysLeft switch
        {
            0 => "today",
            1 => "tomorrow",
            _ => $"in {daysLeft} days"
        };

        private static async Task RemindStudentsAsync(AppDbContext db, Notifier notifier, ClearancePeriod period, int daysLeft, DateOnly today,
            string baseUrl, Func<string, string, string, string, string, Task<bool>> send, CancellationToken ct)
        {
            var open = await db.Clearances.AsNoTracking()
                .Include(c => c.StudentRegistration).ThenInclude(r => r!.User)
                .Include(c => c.Items).ThenInclude(i => i.Office)
                .Where(c => c.PeriodId == period.Id && c.Status == ClearanceStatus.Open)
                .AsSplitQuery()
                .ToListAsync(ct);
            foreach (var c in open)
            {
                var reg = c.StudentRegistration!;
                var pending = c.Items.Where(i => !i.IsDone).OrderBy(i => i.SignOrder).Select(i => i.Office!.Name).ToList();
                var subject = $"Your clearance closes {When(daysLeft)}";
                var body = EmailLayout.Wrap(
                    $"<h2>Your clearance closes {When(daysLeft)} ({period.CloseDate:MMMM d, yyyy})</h2>" +
                    $"<p>Hi {EmailLayout.Escape(reg.FirstName)},</p>" +
                    "<p>These signatures are still missing:</p><ul>" +
                    string.Concat(pending.Select(o => $"<li>{EmailLayout.Escape(o)}</li>")) + "</ul>" +
                    "<p>Request the next signature from your clearance page. A clearance left unsigned at closing stays open and is marked late.</p>" +
                    $"<p><a href=\"{EmailLayout.Escape(baseUrl)}/clearance\">Open my clearance</a></p>");
                if (await send($"clearance-closing:{c.Id}:{today:yyyyMMdd}", ClearanceCommon.StudentEmail(reg), reg.FullName, subject, body)
                    && reg.UserId is { } userId)
                {
                    notifier.Notify(userId, NotificationKind.Clearance, subject,
                        $"Still to sign: {string.Join(", ", pending)}.", "/clearance");
                }
            }
        }

        private static async Task RemindOfficesAsync(AppDbContext db, ClearancePeriod period, int daysLeft, DateOnly today,
            string baseUrl, Func<string, string, string, string, string, Task<bool>> send, CancellationToken ct)
        {
            // Students waiting in each office's queue, and the signatories who can work it today.
            var waiting = await db.SigningRequests.AsNoTracking()
                .Where(r => r.PeriodId == period.Id && (r.Status == SigningRequestStatus.Waiting || r.Status == SigningRequestStatus.BeingChecked))
                .GroupBy(r => r.OfficeId).Select(g => new { OfficeId = g.Key, Count = g.Count() })
                .ToListAsync(ct);
            var signatories = await db.ClearanceSignatories.AsNoTracking()
                .Include(s => s.User).Include(s => s.Office)
                .Where(s => s.Office!.IsActive && s.User!.IsActive)
                .ToListAsync(ct);

            foreach (var w in waiting)
            {
                foreach (var s in signatories.Where(s => s.OfficeId == w.OfficeId && s.IsValidOn(today)))
                {
                    var body = EmailLayout.Wrap(
                        $"<h2>{w.Count} student(s) waiting at the {EmailLayout.Escape(s.Office!.Name)}</h2>" +
                        $"<p>The clearance period closes {When(daysLeft)} ({period.CloseDate:MMMM d, yyyy}). " +
                        "Students left unsigned at closing are marked late.</p>" +
                        $"<p><a href=\"{EmailLayout.Escape(baseUrl)}/clearance/queue\">Open the signing queue</a></p>");
                    await send($"clearance-office-closing:{w.OfficeId}:{s.UserId}:{today:yyyyMMdd}{Suffix(period)}", s.User!.Email, s.User.FullName,
                        $"Clearance closes {When(daysLeft)}: {w.Count} waiting", body);
                }
            }

            // Requests the Academic Head has not decided yet.
            var requested = await db.Clearances.CountAsync(c => c.PeriodId == period.Id && c.Status == ClearanceStatus.Requested, ct);
            if (requested == 0) return;
            var heads = await db.Users.AsNoTracking().Where(u => u.IsActive && u.Role == UserRole.AcademicHead).ToListAsync(ct);
            foreach (var head in heads)
            {
                var body = EmailLayout.Wrap(
                    $"<h2>{requested} clearance request(s) to decide</h2>" +
                    $"<p>The clearance period closes {When(daysLeft)} ({period.CloseDate:MMMM d, yyyy}).</p>" +
                    $"<p><a href=\"{EmailLayout.Escape(baseUrl)}/clearance/requests\">Open clearance requests</a></p>");
                await send($"clearance-requests-closing:{head.Id}:{today:yyyyMMdd}{Suffix(period)}", head.Email, head.FullName,
                    $"Clearance closes {When(daysLeft)}: {requested} request(s) to decide", body);
            }
        }

        private static async Task ReportRemainingAsync(AppDbContext db, Notifier notifier, Semester semester, ClearancePeriod period,
            string baseUrl, Func<string, string, string, string, string, Task<bool>> send, CancellationToken ct)
        {
            var remaining = await db.Clearances.AsNoTracking()
                .Include(c => c.StudentRegistration)
                .Include(c => c.Items).ThenInclude(i => i.Office)
                .Where(c => c.PeriodId == period.Id && (c.Status == ClearanceStatus.Open || c.Status == ClearanceStatus.Requested))
                .AsSplitQuery()
                .ToListAsync(ct);
            if (remaining.Count == 0) return;

            var rows = string.Concat(remaining.OrderBy(c => c.StudentRegistration!.LastName).Select(c =>
            {
                var reg = c.StudentRegistration!;
                var at = c.Status == ClearanceStatus.Requested ? "Request not yet approved"
                    : c.Items.Where(i => !i.IsDone).OrderBy(i => i.SignOrder).Select(i => i.Office!.Name).FirstOrDefault() ?? "—";
                return $"<tr><td>{EmailLayout.Escape(reg.OfficialStudentNumber ?? reg.StudentNumber)}</td>" +
                       $"<td>{EmailLayout.Escape($"{reg.LastName}, {reg.FirstName}")}</td><td>{EmailLayout.Escape(at)}</td></tr>";
            }));
            var body = EmailLayout.Wrap(
                $"<h2>{remaining.Count} clearance(s) not completed — {EmailLayout.Escape(semester.Name)}</h2>" +
                $"<p>The clearance period closed on {period.CloseDate:MMMM d, yyyy}. These clearances stay open and are marked late:</p>" +
                "<table cellpadding=\"6\" style=\"border-collapse:collapse\"><tr><th align=\"left\">Student no.</th><th align=\"left\">Name</th><th align=\"left\">Now at</th></tr>" +
                rows + "</table>" +
                $"<p><a href=\"{EmailLayout.Escape(baseUrl)}/clearance/overview\">Open clearance status</a></p>");

            var admins = await db.Users.AsNoTracking().Where(u => u.IsActive && u.Role == UserRole.SchoolAdmin).ToListAsync(ct);
            foreach (var admin in admins)
            {
                if (await send($"clearance-remaining:{period.Id}:{admin.Id}", admin.Email, admin.FullName,
                        $"Clearance closed: {remaining.Count} not completed", body))
                {
                    notifier.Notify(admin.Id, NotificationKind.Clearance, "Clearance period closed",
                        $"{remaining.Count} clearance(s) are not completed and are marked late.", "/clearance/overview");
                }
            }
        }

        private static async Task RemindDueDeficienciesAsync(AppDbContext db, Notifier notifier, DateOnly today,
            string baseUrl, Func<string, string, string, string, string, Task<bool>> send, CancellationToken ct)
        {
            var tomorrow = today.AddDays(1);
            var due = await db.Deficiencies.AsNoTracking()
                .Include(d => d.Office)
                .Include(d => d.StudentRegistration).ThenInclude(r => r!.User)
                .Where(d => d.Status == DeficiencyStatus.Open && d.DueDate == tomorrow)
                .ToListAsync(ct);
            foreach (var d in due)
            {
                var reg = d.StudentRegistration!;
                var subject = $"Due tomorrow: {d.Category} ({d.Office!.Name})";
                var body = EmailLayout.Wrap(
                    $"<h2>A clearance deficiency is due tomorrow</h2>" +
                    $"<p>Hi {EmailLayout.Escape(reg.FirstName)},</p>" +
                    $"<p><strong>{EmailLayout.Escape(d.Office.Name)}: {EmailLayout.Escape(d.Category)}</strong></p>" +
                    $"<p style=\"white-space:pre-wrap\">{EmailLayout.Escape(d.Details)}</p>" +
                    (string.IsNullOrWhiteSpace(d.HowToSettle) ? string.Empty : $"<p>How to settle: {EmailLayout.Escape(d.HowToSettle)}</p>") +
                    $"<p><a href=\"{EmailLayout.Escape(baseUrl)}/clearance\">Open my clearance</a></p>");
                if (await send($"deficiency-due:{d.Id}", ClearanceCommon.StudentEmail(reg), reg.FullName, subject, body)
                    && reg.UserId is { } userId)
                {
                    notifier.Notify(userId, NotificationKind.Clearance, subject, d.Details, "/clearance");
                }
            }
        }
    }
}
