using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.FileBackups
{
    /// <summary>
    /// The automatic part: prepares a backup each day, week or month, tells the Academic Head it is
    /// ready, and removes the files of downloaded backups when their date comes. Files are never removed
    /// before someone has downloaded them.
    /// </summary>
    internal static class FileBackupSchedule
    {
        private const string Actor = "SEN-GEN (automatic)";

        /// <summary>The day the current period began: today, this week's Monday, or the 1st.</summary>
        public static DateOnly PeriodStart(FileBackupFrequency frequency, DateOnly today) => frequency switch
        {
            FileBackupFrequency.Weekly => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            FileBackupFrequency.Monthly => new DateOnly(today.Year, today.Month, 1),
            _ => today
        };

        /// <summary>Due once per period. If the server was off on the day, it runs as soon as it is back.</summary>
        public static bool IsDue(FileBackupFrequency frequency, DateOnly? lastRun, DateOnly today) =>
            frequency != FileBackupFrequency.Off && (lastRun is null || lastRun < PeriodStart(frequency, today));

        public static async Task<int> SweepAsync(AppDbContext db, EmailOutbox outbox, Notifier notifier, string baseUrl, DateOnly today, CancellationToken ct)
        {
            foreach (var backup in await db.FileBackups.Where(b => b.Status == FileBackupStatus.Downloaded && b.RemoveAfterUtc <= DateTime.UtcNow).ToListAsync(ct))
            {
                var (files, bytes) = await FileBackupService.ClearAsync(db, backup, ct);
                db.AuditEntries.Add(new AuditEntry
                {
                    Action = AuditAction.FileBackupFilesRemoved, ActorName = Actor, ActorRole = "System",
                    Summary = $"Removed {files} files ({FileBackupService.Size(bytes)}) kept in {backup.Name}.zip, downloaded by {backup.DownloadedByName}.",
                    EntityType = nameof(FileBackup), EntityId = backup.Id.ToString()
                });
                await db.SaveChangesAsync(ct);
            }

            var settings = await db.GetSettingsForUpdateAsync(ct);
            if (!IsDue(settings.BackupFrequency, settings.BackupLastRunOn, today)) return 0;

            var added = await FileBackupService.PrepareAsync(db, null, ct);
            settings.BackupLastRunOn = today;
            var waiting = await db.FileBackups.AsNoTracking().Where(b => b.Status == FileBackupStatus.Ready)
                .Select(b => new { b.FileCount, b.TotalBytes }).ToListAsync(ct);
            if (added > 0)
            {
                db.AuditEntries.Add(new AuditEntry
                {
                    Action = AuditAction.FileBackupPrepared, ActorName = Actor, ActorRole = "System",
                    Summary = $"Prepared a {settings.BackupFrequency.ToString().ToLowerInvariant()} backup: {added} files added.", EntityType = nameof(FileBackup)
                });
            }
            var queued = 0;
            if (waiting.Count > 0)
            {
                // Also when nothing was added: a backup nobody downloaded is still taking up space.
                var text = $"{waiting.Sum(b => b.FileCount)} files ({FileBackupService.Size(waiting.Sum(b => b.TotalBytes))}) in {waiting.Count} ZIP{(waiting.Count == 1 ? string.Empty : "s")}.";
                foreach (var head in await db.Users.AsNoTracking().Where(u => u.IsActive && u.Role == UserRole.AcademicHead).ToListAsync(ct))
                {
                    notifier.Notify(head.Id, NotificationKind.General, "File backup ready to download", text, "/file-backups");
                    if (outbox.Queue(head.Email, head.FullName, "File backup ready to download",
                        EmailLayout.Wrap($"<h2>File backup ready to download</h2><p>Hi {EmailLayout.Escape(head.FirstName)},</p><p>{EmailLayout.Escape(text)}</p>" +
                            "<p>Download the ZIP and keep it in a safe place. The files are removed from the system only after the download.</p>" +
                            $"<p><a href=\"{EmailLayout.Escape(baseUrl.TrimEnd('/'))}/file-backups\">Open file backups</a></p>"),
                        "FileBackup", $"file-backup:{head.Id}:{today:yyyy-MM-dd}")) queued++;
                }
            }
            await db.SaveChangesAsync(ct);
            return queued;
        }
    }
}
