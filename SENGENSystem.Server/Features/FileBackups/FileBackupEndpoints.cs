using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common.Auditing;
using SENGENSystem.Server.Common.Files;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Clearance;
using System.Security.Claims;

namespace SENGENSystem.Server.Features.FileBackups
{
    /// <summary>
    /// Vertical slice: the Academic Head's backups of uploaded files. Set how often one is prepared,
    /// download it as a ZIP in folders, and have the files removed from the system afterwards.
    /// </summary>
    public static class FileBackupEndpoints
    {
        public record SettingsRequest(string? Frequency, int? RemoveAfterDays, bool? MedicalCertificates, bool? ClearanceProofs);

        public record ConfirmRequest(long Bytes);

        public static IEndpointRouteBuilder MapFileBackups(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/api/file-backups")
                .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.AcademicHead)));
            group.MapGet("", ListAsync);
            group.MapGet("find", FindAsync);
            group.MapPut("settings", SaveSettingsAsync);
            group.MapPost("", PrepareAsync);
            group.MapGet("{id:guid}/zip", ZipAsync);
            group.MapPost("{id:guid}/confirm", ConfirmAsync);
            group.MapPost("{id:guid}/keep", KeepAsync);
            group.MapPost("{id:guid}/remove-files", RemoveFilesAsync);
            group.MapDelete("{id:guid}", DiscardAsync);
            return app;
        }

        private static IResult Conflict(string message) => Results.Conflict(new { message });

        private static IResult Missing() => Results.NotFound(new { message = "Backup not found." });

        private static async Task<string> NameAsync(ClaimsPrincipal principal, AppDbContext db, CancellationToken ct)
        {
            var id = ClearanceCommon.UserId(principal);
            return await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync(ct) ?? "Unknown";
        }

        private static async Task<IResult> ListAsync(AppDbContext db, CancellationToken ct)
        {
            var settings = await db.GetSettingsAsync(ct);
            var sizes = await db.StoredFiles.AsNoTracking().GroupBy(f => f.ArchivedAtUtc != null)
                .Select(g => new { Archived = g.Key, Count = g.Count(), Bytes = g.Sum(f => f.SizeBytes) }).ToListAsync(ct);
            var stored = sizes.FirstOrDefault(s => !s.Archived);
            var moved = sizes.FirstOrDefault(s => s.Archived);
            var waiting = (await FileBackupService.CandidatesAsync(db, settings, ct)).Count;
            // Every backup still to act on, and the latest finished ones; older ones are found by student.
            var backups = await db.FileBackups.AsNoTracking()
                .OrderBy(b => b.Status == FileBackupStatus.Cleared).ThenByDescending(b => b.CreatedAtUtc).Take(60).ToListAsync(ct);
            return Results.Ok(new
            {
                settings = new
                {
                    frequency = settings.BackupFrequency.ToString(),
                    removeAfterDays = settings.BackupRemoveAfterDays,
                    medicalCertificates = settings.BackupMedicalCertificates,
                    clearanceProofs = settings.BackupClearanceProofs,
                    lastRunOn = settings.BackupLastRunOn?.ToString("yyyy-MM-dd")
                },
                stored = new { files = stored?.Count ?? 0, bytes = stored?.Bytes ?? 0 },
                moved = new { files = moved?.Count ?? 0, bytes = moved?.Bytes ?? 0 },
                waitingFiles = waiting,
                backups = backups.Select(b => new
                {
                    id = b.Id,
                    name = b.Name,
                    status = b.Status.ToString(),
                    isAutomatic = b.IsAutomatic,
                    createdBy = b.CreatedByName,
                    createdAtUtc = ClearanceCommon.Utc(b.CreatedAtUtc),
                    files = b.FileCount,
                    students = b.StudentCount,
                    bytes = b.TotalBytes,
                    hasMedical = b.HasMedical,
                    downloadedAtUtc = ClearanceCommon.Utc(b.DownloadedAtUtc),
                    downloadedBy = b.DownloadedByName,
                    removeAfterUtc = ClearanceCommon.Utc(b.RemoveAfterUtc),
                    clearedAtUtc = ClearanceCommon.Utc(b.ClearedAtUtc)
                }).ToList()
            });
        }

        // GET /api/file-backups/find?q= — which ZIP holds a student's file.
        private static async Task<IResult> FindAsync(string? q, AppDbContext db, CancellationToken ct)
        {
            var text = (q ?? string.Empty).Trim();
            if (text.Length < 2) return Results.Ok(new { files = Array.Empty<object>(), more = false });
            var rows = await db.FileBackupItems.AsNoTracking().Where(i => i.StudentName.Contains(text) || i.StudentNumber.Contains(text))
                .OrderBy(i => i.StudentName).ThenBy(i => i.Path).Take(201)
                .Select(i => new { id = i.Id, student = i.StudentName, number = i.StudentNumber, kind = i.Kind, term = i.Term, path = i.Path, backup = i.Backup!.Name }).ToListAsync(ct);
            return Results.Ok(new { files = rows.Take(200).ToList(), more = rows.Count > 200 });
        }

        private static async Task<IResult> SaveSettingsAsync(SettingsRequest request, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            if (!Enum.TryParse<FileBackupFrequency>(request.Frequency, true, out var frequency) || !Enum.IsDefined(frequency))
            {
                return Results.BadRequest(new { message = "Choose daily, weekly, monthly or off." });
            }
            if (request.RemoveAfterDays is not (>= 0 and <= SystemSettings.MaxBackupRemoveAfterDays))
            {
                return Results.BadRequest(new { message = $"Choose up to {SystemSettings.MaxBackupRemoveAfterDays} days." });
            }
            var s = await db.GetSettingsForUpdateAsync(ct);
            string Say(FileBackupFrequency f, int days, bool medical, bool proofs) =>
                $"{f}, {(days == 0 ? "files kept after download" : $"files removed {days} day{(days == 1 ? string.Empty : "s")} after download")}, "
                + $"medical certificates {(medical ? "included" : "left out")}, clearance proofs {(proofs ? "included" : "left out")}";
            var before = Say(s.BackupFrequency, s.BackupRemoveAfterDays, s.BackupMedicalCertificates, s.BackupClearanceProofs);
            s.BackupFrequency = frequency;
            s.BackupRemoveAfterDays = request.RemoveAfterDays.Value;
            s.BackupMedicalCertificates = request.MedicalCertificates ?? s.BackupMedicalCertificates;
            s.BackupClearanceProofs = request.ClearanceProofs ?? s.BackupClearanceProofs;
            var after = Say(s.BackupFrequency, s.BackupRemoveAfterDays, s.BackupMedicalCertificates, s.BackupClearanceProofs);
            if (before == after) return Results.Ok(new { message = "Nothing changed." });
            audit.Record(AuditAction.FileBackupSettingsChanged, $"File backups: {before} → {after}.");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Backup settings saved." });
        }

        // POST /api/file-backups — do not wait for the schedule.
        private static async Task<IResult> PrepareAsync(ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var added = await FileBackupService.PrepareAsync(db, await NameAsync(principal, db, ct), ct);
            if (added == 0) return Results.Ok(new { added, message = "There are no new finished files to back up." });
            audit.Record(AuditAction.FileBackupPrepared, $"Prepared a backup: {added} files added.", nameof(FileBackup));
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { added, message = $"{added} file{(added == 1 ? string.Empty : "s")} ready to download." });
        }

        // GET /api/file-backups/{id}/zip
        private static async Task<IResult> ZipAsync(Guid id, AppDbContext db, AuditLog audit, FileProtector protector, CancellationToken ct)
        {
            var found = await db.FileBackups.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
            if (found is null) return Missing();
            if (found.Status == FileBackupStatus.Cleared) return Conflict("These files are no longer in the system. Use the ZIP that was downloaded.");
            await FileBackupService.StartAsync(db, id, ct);
            var backup = await db.FileBackups.AsNoTracking().SingleAsync(b => b.Id == id, ct); // with every file that joined in time
            audit.Record(AuditAction.FileBackupDownloaded,
                $"Opened {backup.Name}.zip for download: {backup.FileCount} files of {backup.StudentCount} students{(backup.HasMedical ? ", with medical certificates" : string.Empty)}.",
                nameof(FileBackup), id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Stream(async output =>
            {
                var written = await FileBackupService.WriteZipAsync(db, protector, backup, output, ct);
                await db.FileBackups.Where(b => b.Id == id).ExecuteUpdateAsync(u => u.SetProperty(b => b.ZipBytes, written), ct);
            }, "application/zip", $"{backup.Name}.zip");
        }

        // POST /api/file-backups/{id}/confirm {bytes} — the browser received the whole ZIP.
        private static async Task<IResult> ConfirmAsync(Guid id, ConfirmRequest request, ClaimsPrincipal principal, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var backup = await db.FileBackups.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (backup is null) return Missing();
            if (backup.Status == FileBackupStatus.Cleared) return Conflict("These files were already removed.");
            if (backup.ZipBytes is null || backup.ZipBytes != request.Bytes) return Conflict("The ZIP did not arrive whole, so nothing will be removed. Download it again.");
            if (backup.Status == FileBackupStatus.Downloaded) return Results.Ok(new { message = "Downloaded again." });

            var settings = await db.GetSettingsAsync(ct);
            backup.Status = FileBackupStatus.Downloaded;
            backup.DownloadedAtUtc = DateTime.UtcNow;
            backup.DownloadedByName = await NameAsync(principal, db, ct);
            backup.RemoveAfterUtc = settings.BackupRemoveAfterDays == 0 ? null : DateTime.UtcNow.AddDays(settings.BackupRemoveAfterDays);
            var then = backup.RemoveAfterUtc is { } at ? $"The files are removed from the system on {Common.InstitutionClock.ToLocal(at):MMMM d, yyyy}." : "The files stay in the system.";
            audit.Record(AuditAction.FileBackupDownloaded, $"Downloaded {backup.Name}.zip whole ({FileBackupService.Size(request.Bytes)}). {then}", nameof(FileBackup), id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = $"{backup.Name}.zip downloaded. {then}" });
        }

        // POST /api/file-backups/{id}/keep — stop the automatic removal.
        private static async Task<IResult> KeepAsync(Guid id, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var backup = await db.FileBackups.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (backup is null) return Missing();
            if (backup.Status != FileBackupStatus.Downloaded || backup.RemoveAfterUtc is null) return Conflict("These files are not due to be removed.");
            backup.RemoveAfterUtc = null;
            audit.Record(AuditAction.FileBackupSettingsChanged, $"Kept the files of {backup.Name} in the system; they are not removed automatically.", nameof(FileBackup), id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "The files stay in the system until you remove them." });
        }

        // POST /api/file-backups/{id}/remove-files — now, without waiting for the date.
        private static async Task<IResult> RemoveFilesAsync(Guid id, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var backup = await db.FileBackups.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (backup is null) return Missing();
            if (backup.Status != FileBackupStatus.Downloaded) return Conflict(backup.Status == FileBackupStatus.Ready ? "Download the ZIP first." : "These files were already removed.");
            var (files, bytes) = await FileBackupService.ClearAsync(db, backup, ct);
            audit.Record(AuditAction.FileBackupFilesRemoved, $"Removed {files} files ({FileBackupService.Size(bytes)}) kept in {backup.Name}.zip.", nameof(FileBackup), id.ToString());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = $"{files} files removed. {FileBackupService.Size(bytes)} is free again." });
        }

        // DELETE /api/file-backups/{id} — forget the list; the files are still here and join the next backup.
        private static async Task<IResult> DiscardAsync(Guid id, AppDbContext db, AuditLog audit, CancellationToken ct)
        {
            var backup = await db.FileBackups.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (backup is null) return Missing();
            if (backup.Status == FileBackupStatus.Cleared) return Conflict("This list is the only record of where these files are, so it is kept.");
            audit.Record(AuditAction.FileBackupPrepared, $"Discarded the list of {backup.Name}. Its {backup.FileCount} files stay in the system and join the next backup.", nameof(FileBackup), id.ToString());
            db.FileBackups.Remove(backup);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Discarded. The files stay in the system and join the next backup." });
        }
    }
}
