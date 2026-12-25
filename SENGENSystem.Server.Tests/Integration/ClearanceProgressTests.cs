using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// Clearance status's student progress: searched by name, a student's clearance says what they
    /// still have to do, each office's step with its hold note, and the deficiencies an office posted
    /// with their notes — for the School Admin, Academic Head, Super Admin and the offices, never a
    /// student.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class ClearanceProgressTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string AcademicHead = "academichead@stialaminos.local";
        private const string Cashier = "cashier@stialaminos.local";
        private const string SchoolAdmin = "admin@stialaminos.local";
        private const string SuperAdmin = "superadmin@stialaminos.local";

        private static string Day(int offset) => InstitutionClock.Today.AddDays(offset).ToString("yyyy-MM-dd");

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private async Task OpenPeriodAsync(Semester term)
        {
            await using var scope = app.Scope(out var db);
            var period = await db.ClearancePeriods.FirstOrDefaultAsync(p => p.SemesterId == term.Id);
            if (period is null)
            {
                period = new ClearancePeriod { SemesterId = term.Id };
                db.ClearancePeriods.Add(period);
            }
            period.OpenDate = InstitutionClock.Today.AddDays(-1);
            period.CloseDate = InstitutionClock.Today.AddDays(30);
            await db.SaveChangesAsync();
        }

        private async Task<Guid> WaitingRequestIdAsync(Guid itemId)
        {
            await using var scope = app.Scope(out var db);
            return await db.SigningRequests.Where(r => r.ItemId == itemId && r.Status == SigningRequestStatus.Waiting)
                .Select(r => r.Id).SingleAsync();
        }

        [SqlFact]
        public async Task A_students_progress_shows_what_is_left_each_offices_note_and_who_may_see_it()
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            await OpenPeriodAsync(term);
            var (registration, email) = await s.StudentAsync(term);
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var cashier = await app.SignedInAsync(Cashier, StaffPassword);

            await JsonAsync(await student.PostAsync("/api/clearance/me/request", null));
            var clearanceId = (await JsonAsync(await student.GetAsync("/api/clearance/me")))
                .GetProperty("clearance").GetProperty("id").GetGuid();

            // Found by name on Clearance status.
            var lastName = registration.LastName;
            var found = await JsonAsync(await head.GetAsync($"/api/clearance/staff/overview?q={Uri.EscapeDataString(lastName)}"));
            Assert.Contains(found.GetProperty("rows").EnumerateArray(), r => r.GetProperty("id").GetGuid() == clearanceId);

            // Requested: the one thing left is the Academic Head's approval.
            var progress = await JsonAsync(await head.GetAsync($"/api/clearance/staff/overview/{clearanceId}/progress"));
            Assert.Equal("Requested", progress.GetProperty("status").GetString());
            Assert.Equal("request", progress.GetProperty("toDo")[0].GetProperty("kind").GetString());

            // Approved, sent to the Cashier, held with a note.
            await JsonAsync(await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { clearanceId }, action = "approve" }));
            var mine = await JsonAsync(await student.GetAsync("/api/clearance/me"));
            var first = mine.GetProperty("clearance").GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("signOrder").GetInt32() == 1);
            var firstItem = first.GetProperty("id").GetGuid();
            await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{firstItem}/request-signing", null));
            var requestId = await WaitingRequestIdAsync(firstItem);
            await JsonAsync(await cashier.PostAsJsonAsync($"/api/clearance/staff/signing/{requestId}/hold",
                new { message = "Unpaid laboratory fee of PHP 500. Pay at the Cashier.", dueDate = Day(5) }));

            progress = await JsonAsync(await head.GetAsync($"/api/clearance/staff/overview/{clearanceId}/progress"));
            Assert.Equal("Open", progress.GetProperty("status").GetString());
            Assert.Equal(0, progress.GetProperty("signed").GetInt32());

            var step = progress.GetProperty("steps")[0];
            Assert.Equal("OnHold", step.GetProperty("status").GetString());
            var hold = step.GetProperty("hold");
            Assert.Contains("laboratory fee", hold.GetProperty("message").GetString());
            Assert.Equal(Day(5), hold.GetProperty("dueDate").GetString());
            Assert.False(string.IsNullOrWhiteSpace(hold.GetProperty("heldBy").GetString()));

            // Still to do: settle the hold first, then the later offices in order. The deficiency the
            // hold raised is the same thing, so it is said once.
            var toDo = progress.GetProperty("toDo").EnumerateArray().ToList();
            Assert.Equal("held", toDo[0].GetProperty("kind").GetString());
            Assert.Contains("laboratory fee", toDo[0].GetProperty("text").GetString());
            Assert.Equal(Day(5), toDo[0].GetProperty("dueDate").GetString());
            Assert.Contains(toDo, t => t.GetProperty("kind").GetString() == "locked");
            Assert.Single(toDo, t => t.GetProperty("text").GetString()!.Contains("laboratory fee"));

            // The hold raised a deficiency, listed with the office's notes.
            var deficiency = progress.GetProperty("deficiencies").EnumerateArray().Single();
            Assert.True(deficiency.GetProperty("isOpen").GetBoolean());
            Assert.True(deficiency.GetProperty("fromHold").GetBoolean());
            Assert.Equal(step.GetProperty("office").GetString(), deficiency.GetProperty("office").GetString());

            // The Cashier signed the hold and sees its own note. The Registrar, who does not sign for the
            // Cashier, sees that the step is held and by whom, but not why.
            Assert.False(progress.GetProperty("notesLimited").GetBoolean());
            var own = await JsonAsync(await cashier.GetAsync($"/api/clearance/staff/overview/{clearanceId}/progress"));
            Assert.Contains("laboratory fee", own.GetProperty("steps")[0].GetProperty("hold").GetProperty("message").GetString());
            var registrar = await app.SignedInAsync("registrar@stialaminos.local", StaffPassword);
            var other = await JsonAsync(await registrar.GetAsync($"/api/clearance/staff/overview/{clearanceId}/progress"));
            Assert.True(other.GetProperty("notesLimited").GetBoolean());
            Assert.Equal("OnHold", other.GetProperty("steps")[0].GetProperty("status").GetString());
            Assert.DoesNotContain("laboratory fee", other.GetRawText());
            var hidden = other.GetProperty("deficiencies")[0];
            Assert.Equal(JsonValueKind.Null, hidden.GetProperty("howToSettle").ValueKind);
            Assert.Equal(JsonValueKind.Null, hidden.GetProperty("amount").ValueKind);

            // The same rule on the other pages that show notes. The Registrar posts a fee of its own: the Cashier,
            // checking the student, sees that the Registrar has an item but not its details or amount; on
            // Clearance status (and its export) the amount is the Registrar's and the Academic Head's to see.
            var registrarOffice = (await JsonAsync(await registrar.GetAsync("/api/clearance/staff/offices")))
                .GetProperty("offices").EnumerateArray().First(o => o.GetProperty("kind").GetString() == "Registrar").GetProperty("id").GetGuid();
            await JsonAsync(await registrar.PostAsJsonAsync("/api/clearance/staff/deficiencies", new
            {
                officeId = registrarOffice, studentRegistrationId = registration.Id, category = "Transcript fee",
                details = "Transcript request fee not yet paid.", amount = 150m, howToSettle = "Pay at the Registrar's window."
            }));

            var signing = await JsonAsync(await cashier.GetAsync($"/api/clearance/staff/signing/{requestId}"));
            var theirs = signing.GetProperty("deficiencies").EnumerateArray().Single(d => d.GetProperty("officeId").GetGuid() == registrarOffice);
            Assert.Equal("Transcript fee", theirs.GetProperty("category").GetString());
            Assert.Equal(JsonValueKind.Null, theirs.GetProperty("amount").ValueKind);
            Assert.DoesNotContain("not yet paid", signing.GetRawText());
            Assert.DoesNotContain("Registrar's window", signing.GetRawText());
            var cashierOwn = signing.GetProperty("deficiencies").EnumerateArray().Single(d => d.GetProperty("officeId").GetGuid() != registrarOffice);
            Assert.Contains("laboratory fee", cashierOwn.GetProperty("details").GetString());

            decimal? AmountOn(JsonElement overview) => overview.GetProperty("rows").EnumerateArray()
                .Single(r => r.GetProperty("id").GetGuid() == clearanceId).GetProperty("openDeficiencies").EnumerateArray()
                .Single(d => d.GetProperty("category").GetString() == "Transcript fee").GetProperty("amount") is { ValueKind: JsonValueKind.Number } a
                ? a.GetDecimal() : null;
            var byName = $"/api/clearance/staff/overview?q={Uri.EscapeDataString(lastName)}";
            Assert.Null(AmountOn(await JsonAsync(await cashier.GetAsync(byName))));
            Assert.Equal(150m, AmountOn(await JsonAsync(await registrar.GetAsync(byName))));
            Assert.Equal(150m, AmountOn(await JsonAsync(await head.GetAsync(byName))));

            // The School Admin and the Super Admin see it too; a student never does.
            var admin = await app.SignedInAsync(SchoolAdmin, "Admin@Sengen2026");
            var super = await app.SignedInAsync(SuperAdmin, SengenAppFactory.SuperAdminPassword);
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/clearance/staff/overview/{clearanceId}/progress")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await super.GetAsync($"/api/clearance/staff/overview/{clearanceId}/progress")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync($"/api/clearance/staff/overview/{clearanceId}/progress")).StatusCode);

            Assert.Equal(HttpStatusCode.NotFound, (await head.GetAsync($"/api/clearance/staff/overview/{Guid.NewGuid()}/progress")).StatusCode);
        }
    }
}
