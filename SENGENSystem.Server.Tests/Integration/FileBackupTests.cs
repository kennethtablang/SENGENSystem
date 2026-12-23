using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Files;
using SENGENSystem.Server.Common.Notifications;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.FileBackups;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>Finished files leave the system in a ZIP, and only after that ZIP was downloaded whole.</summary>
    [Collection(AppCollection.Name)]
    public class FileBackupTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string Url = "/api/file-backups";

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

        private sealed record Setup(HttpClient Student, string Number, Guid OjtId, Guid Photo, Guid PhotoInReview, Guid Consent, Guid Medical, Guid Dtr, Guid Proof, Guid OpenProof);

        /// <summary>A student on OJT with one file of each kind: some finished, some still needed.</summary>
        private async Task<Setup> FilesAsync()
        {
            var s = new EnlistmentScenario(app);
            var active = await s.ActiveTermAsync();
            var (registration, email) = await s.StudentAsync(active);
            await using var scope = app.Scope(out var db);
            var protector = scope.ServiceProvider.GetRequiredService<FileProtector>();
            var user = registration.UserId!.Value;
            StoredFile File(string content, string type = "application/pdf", bool sensitive = false)
            {
                var bytes = sensitive ? protector.Protect(Text(content)) : Text(content);
                var file = new StoredFile { FileName = "upload", ContentType = type, SizeBytes = content.Length, Content = bytes, UploadedByUserId = user, IsSensitive = sensitive };
                db.StoredFiles.Add(file);
                return file;
            }
            StoredFile photo = File("photo", "image/png"), inReview = File("photo in review", "image/png"), consent = File("consent"),
                medical = File("medical", sensitive: true), dtr = File("dtr"), proof = File("proof", "image/jpeg"), openProof = File("open proof");
            var today = InstitutionClock.Today;
            DutyDay Day(int ago, DutyDayStatus status, StoredFile file) =>
                new() { WorkDate = today.AddDays(-ago), Status = status, Images = { new JournalImage { FileId = file.Id, SortOrder = 1, Caption = "At work" } } };
            OjtDocument Paper(OjtDocumentType type, StoredFile file) => new() { Type = type, FileId = file.Id, UploadedByUserId = user };
            var ojt = new StudentOjt { StudentRegistrationId = registration.Id, SemesterId = active.Id, RequiredHours = 320, Status = OjtStatus.InProgress };
            db.OjtPlacements.Add(new OjtPlacement
            {
                StudentOjt = ojt, Status = PlacementStatus.Ready, MoaStatus = MoaStatus.Signed, EstablishmentStatus = EstablishmentReview.Confirmed,
                HostEstablishment = new HostEstablishment { Name = $"Agency {Guid.NewGuid():N}"[..20], Address = "Lucap" },
                DutyDays = { Day(3, DutyDayStatus.Approved, photo), Day(2, DutyDayStatus.Submitted, inReview) },
                Documents = { Paper(OjtDocumentType.ParentalConsent, consent), Paper(OjtDocumentType.MedicalCertificate, medical), Paper(OjtDocumentType.SignedDtr, dtr) }
            });
            var office = await db.ClearanceOffices.Where(o => o.Kind == ClearanceOfficeKind.Cashier).Select(o => o.Id).SingleAsync();
            foreach (var (file, status) in new[] { (proof, DeficiencyStatus.Settled), (openProof, DeficiencyStatus.ProofSubmitted) })
            {
                db.Deficiencies.Add(new Deficiency
                {
                    StudentRegistrationId = registration.Id, OfficeId = office, SemesterId = active.Id, Category = "Unpaid balance", Details = "Tuition",
                    Status = status, ProofFileId = file.Id, ProofSubmittedAtUtc = DateTime.UtcNow, CreatedByUserId = user
                });
            }
            inReview.Content = Convert.FromBase64String( // a real picture: the journal PDF draws it
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
            await db.SaveChangesAsync();
            return new(await app.SignedInAsync(email, EnlistmentScenario.StudentPassword), registration.StudentNumber, ojt.Id,
                photo.Id, inReview.Id, consent.Id, medical.Id, dtr.Id, proof.Id, openProof.Id);
        }

        private static async Task<List<(string Path, string Backup)>> FindAsync(HttpClient head, string number) =>
            (await JsonAsync(await head.GetAsync($"{Url}/find?q={number}"))).GetProperty("files").EnumerateArray()
                .Select(f => (f.GetProperty("path").GetString()!, f.GetProperty("backup").GetString()!)).ToList();

        private static async Task<JsonElement> BackupAsync(HttpClient head, string name) =>
            (await JsonAsync(await head.GetAsync(Url))).GetProperty("backups").EnumerateArray().Single(b => b.GetProperty("name").GetString() == name);

        private static async Task<Dictionary<string, string>> ReadZipAsync(byte[] zip)
        {
            var files = new Dictionary<string, string>();
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            foreach (var entry in archive.Entries)
            {
                using var reader = new StreamReader(await entry.OpenAsync());
                files[entry.FullName] = entry.FullName.EndsWith(".xlsx", StringComparison.Ordinal) ? "index" : await reader.ReadToEndAsync();
            }
            return files;
        }

        private async Task SweepAsync()
        {
            await using var scope = app.Scope(out var db);
            await FileBackupSchedule.SweepAsync(db, scope.ServiceProvider.GetRequiredService<EmailOutbox>(), scope.ServiceProvider.GetRequiredService<Notifier>(),
                "https://sengen.test", InstitutionClock.Today, CancellationToken.None);
        }

        [SqlFact]
        public async Task The_Super_Admin_can_open_File_backups_and_use_it()
        {
            var super = await app.SignedInAsync("superadmin@stialaminos.local", SengenAppFactory.SuperAdminPassword);

            var list = await super.GetAsync(Url);
            Assert.True(list.IsSuccessStatusCode, $"{(int)list.StatusCode}: {await list.Content.ReadAsStringAsync()}");
            var find = await super.GetAsync($"{Url}/find?q=test");
            Assert.True(find.IsSuccessStatusCode, $"{(int)find.StatusCode}: {await find.Content.ReadAsStringAsync()}");
        }

        [SqlFact]
        public async Task Finished_files_are_named_zipped_downloaded_and_only_then_removed()
        {
            var of = await FilesAsync();
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            var cashier = await app.SignedInAsync("cashier@stialaminos.local", StaffPassword);
            Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync(Url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await of.Student.GetAsync(Url)).StatusCode);

            // Only what nobody still has to act on: not the day in review, the DTR of an OJT still running,
            // the proof not checked yet, or the medical certificate, which is left out unless asked for.
            await JsonAsync(await head.PostAsync(Url, null));
            var mine = await FindAsync(head, of.Number);
            Assert.Equal(3, mine.Count);
            Assert.All(mine, f => Assert.Contains($"({of.Number})/", f.Path));
            Assert.Contains(mine, f => f.Path.Contains("/OJT/Journal photos/TEST") && f.Path.EndsWith(" journal photo 1.png"));
            Assert.Contains(mine, f => f.Path.Contains("/OJT/Papers/TEST") && f.Path.Contains("Parental consent"));
            Assert.Contains(mine, f => f.Path.Contains("/Clearance/TEST") && f.Path.EndsWith(".jpg"));
            var name = mine[0].Backup;
            var id = (await BackupAsync(head, name)).GetProperty("id").GetGuid();

            // Nothing can be removed before the whole ZIP has arrived.
            Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsync($"{Url}/{id}/remove-files", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsJsonAsync($"{Url}/{id}/confirm", new { bytes = 0 })).StatusCode);
            var zip = await (await head.GetAsync($"{Url}/{id}/zip")).Content.ReadAsByteArrayAsync();
            Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsJsonAsync($"{Url}/{id}/confirm", new { bytes = zip.Length - 1 })).StatusCode);
            var content = await ReadZipAsync(zip);
            Assert.Contains("Index.xlsx", content.Keys);
            Assert.Equal(["consent", "photo", "proof"], mine.Select(f => content[f.Path]).Order());

            // A file that finishes after the download began waits for another backup.
            var later = await FilesAsync();
            await JsonAsync(await head.PostAsync(Url, null));
            Assert.All(await FindAsync(head, later.Number), f => Assert.NotEqual(name, f.Backup));

            await JsonAsync(await head.PostAsJsonAsync($"{Url}/{id}/confirm", new { bytes = zip.Length }));
            Assert.Equal("Downloaded", (await BackupAsync(head, name)).GetProperty("status").GetString());
            await SweepAsync(); // a week is left to check the ZIP
            Assert.Equal(HttpStatusCode.OK, (await of.Student.GetAsync($"/api/ojt/files/{of.Photo}")).StatusCode);

            await using (var scope = app.Scope(out var db))
            {
                var backup = await db.FileBackups.SingleAsync(b => b.Id == id);
                Assert.InRange(backup.RemoveAfterUtc!.Value, DateTime.UtcNow.AddDays(6.9), DateTime.UtcNow.AddDays(7.1));
                backup.RemoveAfterUtc = DateTime.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
            }
            await SweepAsync();
            await using (var scope = app.Scope(out var db))
            {
                Assert.Equal(FileBackupStatus.Cleared, (await db.FileBackups.SingleAsync(b => b.Id == id)).Status);
                foreach (var gone in new[] { of.Photo, of.Consent, of.Proof }) Assert.Empty((await db.StoredFiles.SingleAsync(f => f.Id == gone)).Content);
                foreach (var kept in new[] { of.PhotoInReview, of.Medical, of.Dtr, of.OpenProof }) Assert.NotEmpty((await db.StoredFiles.SingleAsync(f => f.Id == kept)).Content);
            }

            // What is left behind: the record, and where the file went. The journal still prints.
            var answer = await of.Student.GetAsync($"/api/ojt/files/{of.Photo}");
            Assert.Equal(HttpStatusCode.Gone, answer.StatusCode);
            Assert.DoesNotContain(".zip", await answer.Content.ReadAsStringAsync());
            Assert.Contains($"{name}.zip", await (await head.GetAsync($"/api/ojt/files/{of.Photo}")).Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Gone, (await cashier.GetAsync($"/api/clearance/staff/files/{of.Proof}")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await head.GetAsync($"{Url}/{id}/zip")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await head.DeleteAsync($"{Url}/{id}")).StatusCode);
            Assert.Equal(3, (await FindAsync(head, of.Number)).Count);
        }

        [SqlFact]
        public async Task The_settings_choose_how_often_and_what_and_files_can_be_kept()
        {
            var of = await FilesAsync();
            var head = await app.SignedInAsync("academichead@stialaminos.local", StaffPassword);
            Assert.Equal(HttpStatusCode.BadRequest, (await head.PutAsJsonAsync($"{Url}/settings", new { frequency = "Hourly", removeAfterDays = 7 })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await head.PutAsJsonAsync($"{Url}/settings", new { frequency = "Daily", removeAfterDays = 900 })).StatusCode);
            try
            {
                await JsonAsync(await head.PutAsJsonAsync($"{Url}/settings", new { frequency = "Daily", removeAfterDays = 1, medicalCertificates = true, clearanceProofs = false }));
                await using (var scope = app.Scope(out var db))
                {
                    (await db.GetSettingsForUpdateAsync()).BackupLastRunOn = InstitutionClock.Today.AddDays(-1);
                    await db.SaveChangesAsync();
                }
                await SweepAsync(); // the schedule prepares it and tells the Academic Head
                var mine = await FindAsync(head, of.Number);
                Assert.Equal(3, mine.Count);
                Assert.DoesNotContain(mine, f => f.Path.Contains("/Clearance/"));
                var medical = Assert.Single(mine, f => f.Path.Contains("Medical certificate"));
                var backup = await BackupAsync(head, medical.Backup);
                Assert.True(backup.GetProperty("hasMedical").GetBoolean());
                var id = backup.GetProperty("id").GetGuid();
                Assert.Contains("File backup ready", (await JsonAsync(await head.GetAsync("/api/notifications"))).ToString());

                // Encrypted in the system, readable in the ZIP.
                var zip = await (await head.GetAsync($"{Url}/{id}/zip")).Content.ReadAsByteArrayAsync();
                Assert.Equal("medical", (await ReadZipAsync(zip))[medical.Path]);
                await JsonAsync(await head.PostAsJsonAsync($"{Url}/{id}/confirm", new { bytes = zip.Length }));
                await JsonAsync(await head.PostAsync($"{Url}/{id}/keep", null));
                Assert.Equal(JsonValueKind.Null, (await BackupAsync(head, medical.Backup)).GetProperty("removeAfterUtc").ValueKind);

                // Discarded: the files are free again for the next backup.
                await JsonAsync(await head.DeleteAsync($"{Url}/{id}"));
                Assert.Empty(await FindAsync(head, of.Number));
                await JsonAsync(await head.PostAsync(Url, null));
                var again = await FindAsync(head, of.Number);
                Assert.Equal(3, again.Count);
                id = (await BackupAsync(head, again[0].Backup)).GetProperty("id").GetGuid();
                zip = await (await head.GetAsync($"{Url}/{id}/zip")).Content.ReadAsByteArrayAsync();
                await JsonAsync(await head.PostAsJsonAsync($"{Url}/{id}/confirm", new { bytes = zip.Length }));
                await JsonAsync(await head.PostAsync($"{Url}/{id}/remove-files", null));
                Assert.Equal(HttpStatusCode.Gone, (await of.Student.GetAsync($"/api/ojt/files/{of.Medical}")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await head.GetAsync($"/api/ojt/admin/students/{of.OjtId}/journal/pdf")).StatusCode);
            }
            finally
            {
                await JsonAsync(await head.PutAsJsonAsync($"{Url}/settings", new { frequency = "Weekly", removeAfterDays = 7, medicalCertificates = false, clearanceProofs = true }));
            }
        }
    }
}
