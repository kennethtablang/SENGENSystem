using System.Net;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>The dashboard's OJT and clearance cards, and the audit trail by date and student, with its export.</summary>
    [Collection(AppCollection.Name)]
    public class SubsystemSummaryTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";

        private static async Task<JsonElement> GetAsync(HttpClient client, string url)
        {
            var response = await client.GetAsync(url);
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static async Task<Dictionary<string, JsonElement>> CardsAsync(HttpClient client, string? subsystem = null) =>
            (await GetAsync(client, "/api/dashboard/subsystems" + (subsystem is null ? "" : $"?subsystem={subsystem}"))).GetProperty("cards").EnumerateArray()
                .ToDictionary(c => c.GetProperty("title").GetString()!);

        [SqlFact]
        public async Task Each_role_sees_its_own_OJT_and_clearance_work_on_the_dashboard()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var past = await s.PastTermAsync();
            var (registration, email) = await s.StudentAsync(term);
            await using (var scope = app.Scope(out var db))
            {
                var cashier = await db.ClearanceOffices.SingleAsync(o => o.Kind == ClearanceOfficeKind.Cashier);
                // Of an earlier term, so nothing here depends on the periods other tests open.
                var period = new ClearancePeriod { SemesterId = past.Id, OpenDate = past.EndDate.AddDays(-20), CloseDate = past.EndDate };
                var clearance = new Clearance { StudentRegistrationId = registration.Id, Period = period, Status = ClearanceStatus.Open };
                clearance.Items.Add(new ClearanceItem { OfficeId = cashier.Id, SignOrder = 1, Status = ClearanceItemStatus.OnHold });
                db.Clearances.Add(clearance);
                db.OjtPlacements.Add(new OjtPlacement
                {
                    StudentOjt = new StudentOjt { StudentRegistrationId = registration.Id, SemesterId = past.Id, RequiredHours = 320 },
                    EstablishmentStatus = EstablishmentReview.Confirmed, MoaStatus = MoaStatus.AgencySubmitted, MoaFromAgency = true,
                    HostEstablishment = new HostEstablishment { Name = $"Cards {Guid.NewGuid():N}"[..20], Address = "Lucap" }
                });
                await db.SaveChangesAsync();
            }

            var mine = await CardsAsync(await app.SignedInAsync(email, EnlistmentScenario.StudentPassword));
            Assert.Equal("0 of 320 hours", mine["My OJT"].GetProperty("value").GetString());
            Assert.Equal("The Academic Head is checking your agency's MOA.", mine["My OJT"].GetProperty("detail").GetString());
            var clearanceCard = mine[$"Finish before you enroll: {past.Name}"];
            Assert.Equal("0 of 1 signed", clearanceCard.GetProperty("value").GetString());
            Assert.True(clearanceCard.GetProperty("needsYou").GetBoolean());

            var head = await CardsAsync(await app.SignedInAsync("academichead@stialaminos.local", StaffPassword));
            Assert.True(head["OJT monitoring"].GetProperty("needsYou").GetBoolean());
            Assert.Contains("agency MOA", head["OJT monitoring"].GetProperty("detail").GetString());
            Assert.Equal("/clearance/requests?tab=holds", head["Cannot enroll yet"].GetProperty("to").GetString());

            // Each subsystem's overview asks for its own cards only: OJT and clearance are separate.
            var headOjt = await CardsAsync(await app.SignedInAsync("academichead@stialaminos.local", StaffPassword), "ojt");
            Assert.Contains("OJT monitoring", headOjt.Keys);
            Assert.All(headOjt.Values, c => Assert.DoesNotContain("/clearance", c.GetProperty("to").GetString()));
            var headClearance = await CardsAsync(await app.SignedInAsync("academichead@stialaminos.local", StaffPassword), "clearance");
            Assert.Contains("Cannot enroll yet", headClearance.Keys);
            Assert.All(headClearance.Values, c => Assert.StartsWith("/clearance", c.GetProperty("to").GetString()));
            var mineOjt = await CardsAsync(await app.SignedInAsync(email, EnlistmentScenario.StudentPassword), "ojt");
            Assert.Equal(["My OJT"], mineOjt.Keys);

            // The Cashier signs, and sees nothing of the OJT. The Super Admin only watches it; the School
            // Admin has no OJT at all (the user's decision, Dec 23 2026).
            var cashierCards = await CardsAsync(await app.SignedInAsync("cashier@stialaminos.local", StaffPassword));
            Assert.Equal(["Signing queue"], cashierCards.Keys);
            var superAdmin = await CardsAsync(await app.SignedInAsync("superadmin@stialaminos.local", SengenAppFactory.SuperAdminPassword));
            Assert.False(superAdmin["OJT monitoring"].GetProperty("needsYou").GetBoolean());
            Assert.DoesNotContain("Clearance requests", superAdmin.Keys);
            var schoolAdmin = await app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");
            var schoolAdminCards = await CardsAsync(schoolAdmin);
            Assert.DoesNotContain("OJT monitoring", schoolAdminCards.Keys);
            Assert.DoesNotContain("File backups", schoolAdminCards.Keys);
            Assert.Empty(await CardsAsync(schoolAdmin, "ojt"));
            Assert.Equal(HttpStatusCode.Forbidden, (await schoolAdmin.GetAsync("/api/ojt/admin/students")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await schoolAdmin.GetAsync("/api/ojt/admin/setup")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await schoolAdmin.GetAsync("/api/file-backups")).StatusCode);
            Assert.Equal(0, (await GetAsync(schoolAdmin, "/api/nav/badges")).GetProperty("ojtReview").GetInt32());
        }

        [SqlFact]
        public async Task The_audit_trail_is_found_by_date_and_student_number_and_exports_to_Excel()
        {
            var s = new EnlistmentScenario(app);
            var (registration, email) = await s.StudentAsync(await s.ActiveTermAsync());
            var marker = $"Marker {Guid.NewGuid():N}";
            // 23:30 in Manila on March 3 is still March 3 there, though it is 15:30 UTC.
            var lateInTheDay = InstitutionClock.ToUtc(new DateTime(2026, 3, 3, 23, 30, 0));
            await using (var scope = app.Scope(out var db))
            {
                void Add(DateTime at, string summary, string? entityId = null, Guid? actor = null) => db.AuditEntries.Add(new AuditEntry
                {
                    OccurredAtUtc = at, Action = AuditAction.SensitiveFileViewed, ActorName = "Someone", ActorRole = "AcademicHead",
                    Summary = summary, EntityId = entityId, ActorUserId = actor
                });
                Add(lateInTheDay, $"{marker} A, about {registration.FullName}");
                Add(lateInTheDay, $"{marker} B, on the record", registration.Id.ToString());
                Add(lateInTheDay, $"{marker} C, by the student", actor: (await db.Users.SingleAsync(u => u.Email == email)).Id);
                Add(lateInTheDay, $"{marker} D, someone else's");
                Add(lateInTheDay.AddDays(1), $"{marker} E, the next day, about {registration.FullName}");
                await db.SaveChangesAsync();
            }
            var admin = await app.SignedInAsync("admin@stialaminos.local", "Admin@Sengen2026");

            async Task<int> TotalAsync(string query) => (await GetAsync(admin, "/api/audit?" + query)).GetProperty("total").GetInt32();
            Assert.Equal(5, await TotalAsync($"search={Uri.EscapeDataString(marker)}"));
            Assert.Equal(4, await TotalAsync($"search={Uri.EscapeDataString(marker)}&from=2026-03-03&to=2026-03-03"));
            Assert.Equal(1, await TotalAsync($"search={Uri.EscapeDataString(marker)}&from=2026-03-04&to=2026-03-04"));
            var byStudent = $"search={registration.StudentNumber}&from=2026-03-03&to=2026-03-03";
            Assert.Equal(3, await TotalAsync(byStudent)); // A, B and C

            var export = await admin.GetAsync("/api/audit/export?" + byStudent);
            Assert.Equal(HttpStatusCode.OK, export.StatusCode);
            using var book = new XLWorkbook(await export.Content.ReadAsStreamAsync());
            var sheet = book.Worksheet(1);
            Assert.Equal(4, sheet.LastRowUsed()!.RowNumber());
            Assert.Equal(new DateTime(2026, 3, 3, 23, 30, 0), sheet.Cell(2, 1).GetDateTime());

            // The export is itself on the trail, and only the School Admin may take it.
            Assert.True(await TotalAsync($"action=AuditTrailExported&search={registration.StudentNumber}") >= 1);
            var registrar = await app.SignedInAsync("registrar@stialaminos.local", StaffPassword);
            Assert.Equal(HttpStatusCode.Forbidden, (await registrar.GetAsync("/api/audit/export")).StatusCode);
        }
    }
}
