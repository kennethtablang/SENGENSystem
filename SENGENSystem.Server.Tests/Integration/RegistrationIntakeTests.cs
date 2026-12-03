using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using SENGENSystem.Server.Features.PreEnrollment.Import;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The staff-side ways a registration comes in or is corrected: the pre-enrollment workbook
    /// import, and the Registrar's edit. Both must turn a bad entry into a reason, not a 500.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class RegistrationIntakeTests(SengenAppFactory app)
    {
        [SqlFact]
        public async Task An_over_long_cell_fails_its_own_row_and_the_rest_of_the_file_still_loads()
        {
            await new EnlistmentScenario(app).ActiveTermAsync();
            var good = Row($"good.{Guid.NewGuid():N}@example.test", "1 Short Street");
            var bad = Row($"bad.{Guid.NewGuid():N}@example.test", new string('X', 260)); // AddressLine holds 200

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            using var content = new MultipartFormDataContent
            {
                { new ByteArrayContent(Workbook(good, bad)), "file", "intake.xlsx" }
            };
            var response = await registrar.PostAsync("/api/pre-enrollment/import", content);

            Assert.True(response.StatusCode == HttpStatusCode.OK,
                $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            var report = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(1, report.GetProperty("loaded").GetInt32());
            Assert.Equal(1, report.GetProperty("failed").GetInt32());
            Assert.Contains(report.GetProperty("rows").EnumerateArray(), r =>
                r.GetProperty("errors").EnumerateArray().Any(e => e.GetString()!.Contains("AddressLine")));
        }

        [SqlFact]
        public async Task A_registrar_edit_cannot_move_a_record_onto_another_students_email()
        {
            var scenario = new EnlistmentScenario(app);
            var term = await scenario.ActiveTermAsync();
            var (first, _) = await scenario.StudentAsync(term);
            var (second, _) = await scenario.StudentAsync(term);

            var registrar = await app.SignedInAsync(Registrar, StaffPassword);
            var response = await registrar.PutAsJsonAsync($"/api/registration/{second.Id}",
                new { email = first.Email.ToLowerInvariant() });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(body.GetProperty("errors").TryGetProperty("email", out _), body.ToString());
        }

        private static Dictionary<string, string> Row(string email, string addressLine) => new()
        {
            ["StudentType"] = "NewStudent",
            ["Program"] = "ITP",
            ["LastName"] = $"Import{Guid.NewGuid():N}"[..20],
            ["FirstName"] = "Intake",
            ["DateOfBirth"] = "2007-05-05",
            ["Gender"] = "Male",
            ["Email"] = email,
            ["MobileNumber"] = "09171234567",
            ["AddressLine"] = addressLine,
            ["Barangay"] = "Poblacion",
            ["CityMunicipality"] = "Alaminos",
            ["Province"] = "Pangasinan",
            ["SchoolName"] = "Test High School",
            ["GuardianName"] = "Test Guardian",
            ["GuardianMobile"] = "09181234567"
        };

        private static byte[] Workbook(params Dictionary<string, string>[] rows)
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.AddWorksheet("Students");
            var columns = XlsxStudentImporter.Columns;
            for (var c = 0; c < columns.Length; c++) sheet.Cell(1, c + 1).SetValue(columns[c]);
            for (var r = 0; r < rows.Length; r++)
            {
                for (var c = 0; c < columns.Length; c++)
                {
                    if (rows[r].TryGetValue(columns[c], out var value)) sheet.Cell(r + 2, c + 1).SetValue(value);
                }
            }
            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }
    }
}
