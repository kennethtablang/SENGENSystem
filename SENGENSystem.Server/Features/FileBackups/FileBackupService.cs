using System.IO.Compression;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Files;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.FileBackups
{
    /// <summary>
    /// Chooses which uploaded files may leave the system, lists them in backups, writes a backup's ZIP
    /// and removes the files once the ZIP is safely downloaded.
    /// </summary>
    internal static class FileBackupService
    {
        /// <summary>One ZIP at most, so it downloads on a slow line and opens on a small computer.</summary>
        public const long MaxBackupBytes = 100L * 1024 * 1024;

        private const string Lock = "sengen:file-backups";

        public sealed record Candidate(Guid FileId, Guid RegistrationId, Guid SemesterId, string Area, string Kind, string What);

        private static readonly OjtDocumentType[] BeforeStart =
            [OjtDocumentType.MedicalCertificate, OjtDocumentType.ParentalConsent, OjtDocumentType.SignedMoa, OjtDocumentType.AgencyMoa, OjtDocumentType.AgencyTerms];

        public static string KindOf(OjtDocumentType type) => type switch
        {
            OjtDocumentType.MedicalCertificate => "Medical certificate",
            OjtDocumentType.ParentalConsent => "Parental consent",
            OjtDocumentType.SignedMoa => "Signed MOA",
            OjtDocumentType.SignedDtr => "Signed DTR",
            OjtDocumentType.HteEvaluation => "Agency evaluation",
            OjtDocumentType.CertificateOfCompletion => "Certificate of completion",
            OjtDocumentType.TerminationSupport => "Ended placement paper",
            OjtDocumentType.AgencyMoa => "Agency MOA",
            OjtDocumentType.AgencyTerms => "Agency terms",
            _ => type.ToString()
        };

        /// <summary>
        /// The files nobody still has to act on and that are in no backup yet: photos of approved duty
        /// days; papers needed before the OJT, once it started; the later papers, once the OJT is
        /// completed or the placement ended; and proofs of deficiencies that are settled. A resume photo
        /// stays, because the resume is printed with it at any time.
        /// </summary>
        public static async Task<List<Candidate>> CandidatesAsync(AppDbContext db, SystemSettings settings, CancellationToken ct)
        {
            var free = db.StoredFiles.Where(f => f.ArchivedAtUtc == null && !db.FileBackupItems.Any(i => i.FileId == f.Id)).Select(f => f.Id);

            var photos = await db.JournalImages.AsNoTracking()
                .Where(i => i.DutyDay!.Status == DutyDayStatus.Approved && free.Contains(i.FileId))
                .Select(i => new { i.FileId, i.SortOrder, i.DutyDay!.WorkDate, i.DutyDay.Placement!.StudentOjt!.StudentRegistrationId, i.DutyDay.Placement.StudentOjt.SemesterId })
                .ToListAsync(ct);

            var papers = await db.OjtDocuments.AsNoTracking()
                .Where(d => d.Placement!.Status != PlacementStatus.Preparing && free.Contains(d.FileId)
                    && (BeforeStart.Contains(d.Type) || d.Placement.Status == PlacementStatus.Terminated || d.Placement.StudentOjt!.Status == OjtStatus.Completed)
                    && (settings.BackupMedicalCertificates || d.Type != OjtDocumentType.MedicalCertificate))
                .Select(d => new { d.FileId, d.Type, d.CoverMonth, d.UploadedAtUtc, Agency = d.Placement!.HostEstablishment!.Name, d.Placement.StudentOjt!.StudentRegistrationId, d.Placement.StudentOjt.SemesterId })
                .ToListAsync(ct);

            List<Candidate> found =
            [
                .. photos.Select(p => new Candidate(p.FileId, p.StudentRegistrationId, p.SemesterId, "OJT/Journal photos", "Journal photo",
                    $"{p.WorkDate:yyyy-MM-dd} journal photo {p.SortOrder}")),
                .. papers.Select(d => new Candidate(d.FileId, d.StudentRegistrationId, d.SemesterId, "OJT/Papers", KindOf(d.Type),
                    $"{KindOf(d.Type)}{(d.CoverMonth is null ? string.Empty : $" {d.CoverMonth}")} - {FileBackupNames.Safe(d.Agency ?? "No agency", 30)} - {InstitutionClock.ToLocal(d.UploadedAtUtc):yyyy-MM-dd}"))
            ];

            if (settings.BackupClearanceProofs)
            {
                var proofs = await db.Deficiencies.AsNoTracking()
                    .Where(d => d.ProofFileId != null && free.Contains(d.ProofFileId.Value)
                        && (d.Status == DeficiencyStatus.Settled || d.Status == DeficiencyStatus.Waived || d.Status == DeficiencyStatus.PromissoryNote))
                    .Select(d => new { d.ProofFileId, d.StudentRegistrationId, d.SemesterId, d.Category, Office = d.Office!.Name, d.ProofSubmittedAtUtc, d.CreatedAtUtc })
                    .ToListAsync(ct);
                found.AddRange(proofs.Select(d => new Candidate(d.ProofFileId!.Value, d.StudentRegistrationId, d.SemesterId, "Clearance", "Clearance proof",
                    $"{FileBackupNames.Safe(d.Office, 25)} proof - {FileBackupNames.Safe(d.Category, 30)} - {InstitutionClock.ToLocal(d.ProofSubmittedAtUtc ?? d.CreatedAtUtc):yyyy-MM-dd}")));
            }
            return found.DistinctBy(c => c.FileId).ToList();
        }

        /// <summary>
        /// Lists every waiting file in backups of at most <see cref="MaxBackupBytes"/>. Files join an
        /// automatic backup nobody has started to download, so a missed week does not pile up small ZIPs.
        /// Returns how many files were added.
        /// </summary>
        public static async Task<int> PrepareAsync(AppDbContext db, string? byName, CancellationToken ct)
        {
            var settings = await db.GetSettingsAsync(ct);
            await using var one = await SqlAppLock.AcquireAsync(db, Lock, "Another backup is being prepared. Try again in a moment.", ct);
            var found = await CandidatesAsync(db, settings, ct);
            if (found.Count == 0) return 0;

            var facts = await FactsAsync(db, found, ct);
            var files = new Dictionary<Guid, (long Size, string Type)>();
            foreach (var ids in found.Select(c => c.FileId).Chunk(500))
            {
                foreach (var f in await db.StoredFiles.AsNoTracking().Where(f => ids.Contains(f.Id)).Select(f => new { f.Id, f.SizeBytes, f.ContentType }).ToListAsync(ct))
                {
                    files[f.Id] = (f.SizeBytes, f.ContentType);
                }
            }

            // Taking the row here and in StartAsync means a file never joins a ZIP that is being written.
            FileBackup? current = null;
            var open = await db.FileBackups.Where(b => b.Status == FileBackupStatus.Ready && b.DownloadStartedAtUtc == null && b.TotalBytes < MaxBackupBytes)
                .OrderByDescending(b => b.CreatedAtUtc).FirstOrDefaultAsync(ct);
            if (open is not null && await db.FileBackups.Where(b => b.Id == open.Id && b.DownloadStartedAtUtc == null)
                    .ExecuteUpdateAsync(u => u.SetProperty(b => b.FileCount, b => b.FileCount), ct) == 1)
            {
                current = open;
            }
            var taken = current is null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(await db.FileBackupItems.Where(i => i.BackupId == current.Id).Select(i => i.Path).ToListAsync(ct), StringComparer.OrdinalIgnoreCase);
            var students = current is null ? new HashSet<string>()
                : (await db.FileBackupItems.Where(i => i.BackupId == current.Id).Select(i => i.StudentNumber).Distinct().ToListAsync(ct)).ToHashSet();

            var today = $"SENGEN-files-{InstitutionClock.Today:yyyy-MM-dd}";
            var names = (await db.FileBackups.Where(b => b.Name.StartsWith(today)).Select(b => b.Name).ToListAsync(ct)).ToHashSet();
            var added = 0;
            var listed = found.Where(c => files.ContainsKey(c.FileId) && facts.ContainsKey((c.RegistrationId, c.SemesterId)))
                .Select(c => (File: c, Of: facts[(c.RegistrationId, c.SemesterId)], Stored: files[c.FileId]))
                .OrderBy(x => x.Of.TermStart).ThenBy(x => x.Of.Program).ThenBy(x => x.Of.Section).ThenBy(x => x.Of.LastName).ThenBy(x => x.Of.FirstName)
                .ThenBy(x => x.File.RegistrationId).ThenBy(x => x.File.Area).ThenBy(x => x.File.What);
            foreach (var (file, of, stored) in listed)
            {
                if (current is null || (current.FileCount > 0 && current.TotalBytes + stored.Size > MaxBackupBytes))
                {
                    var name = today;
                    for (var n = 2; !names.Add(name); n++) name = $"{today}-{n}";
                    current = new FileBackup { Name = name, IsAutomatic = byName is null, CreatedByName = byName };
                    db.FileBackups.Add(current);
                    taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    students = [];
                }
                db.FileBackupItems.Add(new FileBackupItem
                {
                    BackupId = current.Id,
                    FileId = file.FileId,
                    Path = FileBackupNames.Unique(FileBackupNames.Path(of.Term, of.Program, of.Section, of.LastName, of.FirstName, of.Number, file.Area, file.What, stored.Type), taken),
                    StudentNumber = of.Number,
                    StudentName = $"{of.LastName}, {of.FirstName}",
                    Program = of.Program,
                    Section = of.Section,
                    Term = of.Term,
                    Kind = file.Kind,
                    SizeBytes = stored.Size
                });
                current.FileCount++;
                current.TotalBytes += stored.Size;
                current.HasMedical |= file.Kind == "Medical certificate";
                students.Add(of.Number);
                current.StudentCount = students.Count;
                added++;
            }
            await db.SaveChangesAsync(ct);
            return added;
        }

        private sealed record Facts(string LastName, string FirstName, string Number, string Program, string Section, string Term, DateOnly TermStart);

        /// <summary>Each student's name, program and section in the term the file belongs to.</summary>
        private static async Task<Dictionary<(Guid, Guid), Facts>> FactsAsync(AppDbContext db, List<Candidate> found, CancellationToken ct)
        {
            var terms = await db.Semesters.AsNoTracking().Select(s => new { s.Id, s.Name, s.StartDate }).ToDictionaryAsync(s => s.Id, ct);
            var facts = new Dictionary<(Guid, Guid), Facts>();
            foreach (var ids in found.Select(c => c.RegistrationId).Distinct().Chunk(500))
            {
                var people = await db.StudentRegistrations.AsNoTracking().Where(r => ids.Contains(r.Id))
                    .Select(r => new { r.Id, r.LastName, r.FirstName, Number = r.OfficialStudentNumber ?? r.StudentNumber, r.Program }).ToDictionaryAsync(r => r.Id, ct);
                var sections = (await db.SlotRequests.AsNoTracking().Where(r => r.Status == SlotRequestStatus.Approved && ids.Contains(r.StudentRegistrationId))
                        .Select(r => new { r.StudentRegistrationId, r.Section!.SemesterId, r.Section.YearLevel, r.Section.Block }).ToListAsync(ct))
                    .GroupBy(x => (x.StudentRegistrationId, x.SemesterId))
                    .ToDictionary(g => g.Key, g => g.GroupBy(x => $"{x.YearLevel}{x.Block}").OrderByDescending(x => x.Count()).ThenBy(x => x.Key).First().Key);
                foreach (var key in found.Select(c => (c.RegistrationId, c.SemesterId)).Distinct().Where(k => people.ContainsKey(k.RegistrationId) && terms.ContainsKey(k.SemesterId)))
                {
                    var r = people[key.RegistrationId];
                    facts[key] = new Facts(r.LastName, r.FirstName, r.Number, r.Program.ToString(), sections.GetValueOrDefault(key, "No section"), terms[key.SemesterId].Name, terms[key.SemesterId].StartDate);
                }
            }
            return facts;
        }

        /// <summary>Closes the backup to new files. From here its list, its ZIP and what is removed later are the same.</summary>
        public static Task StartAsync(AppDbContext db, Guid id, CancellationToken ct) =>
            db.FileBackups.Where(b => b.Id == id && b.DownloadStartedAtUtc == null)
                .ExecuteUpdateAsync(u => u.SetProperty(b => b.DownloadStartedAtUtc, DateTime.UtcNow), ct);

        /// <summary>
        /// Writes the ZIP straight to the response, one file in memory at a time, and returns its size.
        /// An Excel index comes last, because only then is it known which files were still there.
        /// </summary>
        public static async Task<long> WriteZipAsync(AppDbContext db, FileProtector protector, FileBackup backup, Stream output, CancellationToken ct)
        {
            await using var counted = new CountingStream(output);
            await using (var zip = await ZipArchive.CreateAsync(counted, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, ct))
            {
                var items = await db.FileBackupItems.AsNoTracking().Where(i => i.BackupId == backup.Id).OrderBy(i => i.Path).ToListAsync(ct);
                var missing = new HashSet<Guid>();
                foreach (var item in items)
                {
                    var content = await db.StoredFiles.AsNoTracking().Where(f => f.Id == item.FileId && f.ArchivedAtUtc == null)
                        .Select(f => new { f.Content, f.ContentType, f.UploadedAtUtc }).FirstOrDefaultAsync(ct);
                    if (content is null)
                    {
                        missing.Add(item.Id);
                        continue;
                    }
                    // Photos are compressed already; only a PDF may still shrink.
                    var entry = zip.CreateEntry(item.Path, content.ContentType == "application/pdf" ? CompressionLevel.Fastest : CompressionLevel.NoCompression);
                    entry.LastWriteTime = new DateTimeOffset(InstitutionClock.ToLocal(content.UploadedAtUtc), TimeSpan.Zero);
                    await using var stream = await entry.OpenAsync(ct);
                    await stream.WriteAsync(protector.Unprotect(content.Content), ct);
                }
                var index = zip.CreateEntry("Index.xlsx", CompressionLevel.NoCompression);
                await using var sheet = await index.OpenAsync(ct);
                await sheet.WriteAsync(Index(items, missing), ct);
            }
            await counted.FlushAsync(ct);
            return counted.Written;
        }

        private static byte[] Index(List<FileBackupItem> items, HashSet<Guid> missing)
        {
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("Files");
            string[] headings = ["Student no.", "Name", "Program", "Section", "Term", "What it is", "Folder", "File name", "Size (KB)", "Note"];
            for (var c = 0; c < headings.Length; c++) sheet.Cell(1, c + 1).Value = headings[c];
            sheet.Row(1).Style.Font.Bold = true;
            var row = 1;
            foreach (var i in items.OrderBy(i => i.StudentName).ThenBy(i => i.Path))
            {
                row++;
                var slash = i.Path.LastIndexOf('/');
                sheet.Cell(row, 1).SetValue(i.StudentNumber);
                sheet.Cell(row, 2).SetValue(i.StudentName);
                sheet.Cell(row, 3).SetValue(i.Program);
                sheet.Cell(row, 4).SetValue(i.Section);
                sheet.Cell(row, 5).SetValue(i.Term);
                sheet.Cell(row, 6).SetValue(i.Kind);
                sheet.Cell(row, 7).SetValue(i.Path[..slash]);
                sheet.Cell(row, 8).SetValue(i.Path[(slash + 1)..]);
                sheet.Cell(row, 9).Value = Math.Ceiling(i.SizeBytes / 1024.0);
                if (missing.Contains(i.Id)) sheet.Cell(row, 10).SetValue("Deleted before the backup was downloaded");
            }
            sheet.SheetView.FreezeRows(1);
            sheet.Range(1, 1, Math.Max(row, 2), headings.Length).SetAutoFilter();
            double[] widths = [16, 30, 10, 12, 32, 26, 70, 70, 11, 38];
            for (var c = 0; c < widths.Length; c++) sheet.Column(c + 1).Width = widths[c];
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return stream.ToArray();
        }

        /// <summary>Empties the backup's files in the system. Returns the files and bytes freed.</summary>
        public static async Task<(int Files, long Bytes)> ClearAsync(AppDbContext db, FileBackup backup, CancellationToken ct)
        {
            if (backup.Status != FileBackupStatus.Downloaded) throw new InvalidOperationException("Only a downloaded backup's files can be removed.");
            var ids = await db.FileBackupItems.Where(i => i.BackupId == backup.Id).Select(i => i.FileId).ToListAsync(ct);
            var files = 0;
            var now = DateTime.UtcNow;
            byte[] nothing = [];
            foreach (var part in ids.Chunk(100))
            {
                files += await db.StoredFiles.Where(f => part.Contains(f.Id) && f.ArchivedAtUtc == null)
                    .ExecuteUpdateAsync(u => u.SetProperty(f => f.Content, nothing).SetProperty(f => f.ArchivedAtUtc, now), ct);
            }
            backup.Status = FileBackupStatus.Cleared;
            backup.ClearedAtUtc = now;
            backup.RemoveAfterUtc = null;
            return (files, backup.TotalBytes);
        }

        public static string Size(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024.0 * 1024):0.0} MB" : $"{Math.Max(1, bytes / 1024)} KB";

        /// <summary>
        /// Counts what passes through, because a response stream cannot say how long it is. The ZIP writer
        /// still writes its small headers synchronously, which the web server refuses: those are held and
        /// sent ahead of the next asynchronous write.
        /// </summary>
        private sealed class CountingStream(Stream inner) : Stream
        {
            private readonly MemoryStream held = new();

            public long Written { get; private set; }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Flush()
            {
                // Sent by the next asynchronous write or flush.
            }

            public override async Task FlushAsync(CancellationToken ct)
            {
                await SendHeldAsync(ct);
                await inner.FlushAsync(ct);
            }

            private async Task SendHeldAsync(CancellationToken ct)
            {
                if (held.Length == 0) return;
                await inner.WriteAsync(held.GetBuffer().AsMemory(0, (int)held.Length), ct);
                held.SetLength(0);
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                held.Write(buffer, offset, count);
                Written += count;
            }

            public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
            {
                await SendHeldAsync(ct);
                await inner.WriteAsync(buffer, ct);
                Written += buffer.Length;
            }

            public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
        }
    }

    /// <summary>A file that was moved to a backup: what to answer instead of its content.</summary>
    internal static class ArchivedFile
    {
        public static async Task<IResult> AnswerAsync(AppDbContext db, Guid fileId, bool withPath, CancellationToken ct)
        {
            var item = await db.FileBackupItems.AsNoTracking().Where(i => i.FileId == fileId)
                .Select(i => new { i.Path, Backup = i.Backup!.Name }).FirstOrDefaultAsync(ct);
            return Results.Json(new
            {
                code = "archived",
                message = withPath && item is not null
                    ? $"This file is in the school's backup {item.Backup}.zip: {item.Path}"
                    : "This file is in the school's backup. Ask the Academic Head for a copy."
            }, statusCode: StatusCodes.Status410Gone);
        }
    }
}
