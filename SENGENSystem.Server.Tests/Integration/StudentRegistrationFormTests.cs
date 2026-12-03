using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The public SIS form must answer every submission with either a registration or a field
    /// error — never a bare 500 that loses the form. Two ways it used to: an entry longer than its
    /// column, and two submissions at once being issued the same registration number.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class StudentRegistrationFormTests(SengenAppFactory app)
    {
        // The public form is rate-limited per client address. Each test speaks from its own address
        // so it neither spends nor depends on the budget other tests (which exhaust it on purpose) use.
        private static int nextAddress;

        [SqlFact]
        public async Task An_over_long_entry_is_a_field_error_not_a_server_error()
        {
            await new EnlistmentScenario(app).ActiveTermAsync(); // a term open for registration
            var form = Form(Unique());
            form["mobileNumber"] = "0917 123 4567 / 0918 765 4321"; // two numbers in a 20-character box

            var (status, body) = await SubmitAsync(form, Address());

            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.True(body.GetProperty("errors").TryGetProperty("mobileNumber", out _), body.ToString());
        }

        [SqlFact]
        public async Task Simultaneous_submissions_each_get_their_own_registration_number()
        {
            await new EnlistmentScenario(app).ActiveTermAsync();
            var address = Address();
            var emails = Enumerable.Range(0, 8).Select(_ => Unique()).ToList();

            var results = await Task.WhenAll(emails.Select(e => SubmitAsync(Form(e), address)));

            Assert.All(results, r => Assert.True(r.Status == HttpStatusCode.Created, $"{(int)r.Status}: {r.Body}"));
            var numbers = results.Select(r => r.Body.GetProperty("studentNumber").GetString()).ToList();
            Assert.Equal(numbers.Count, numbers.Distinct().Count());

            await using var scope = app.Scope(out var db);
            var upper = emails.Select(e => e.ToUpperInvariant()).ToList();
            Assert.Equal(emails.Count, await db.StudentRegistrations.CountAsync(r => upper.Contains(r.Email)));
        }

        private sealed class HasBody : Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature
        {
            public bool CanHaveBody => true;
        }

        private static string Unique() => $"sis.{Guid.NewGuid():N}@example.test";

        private static IPAddress Address()
        {
            var n = Interlocked.Increment(ref nextAddress);
            return IPAddress.Parse($"10.77.{n / 250}.{n % 250 + 1}");
        }

        private static Dictionary<string, object> Form(string email) => new()
        {
            ["studentType"] = "NewStudent",
            ["program"] = "ITP",
            ["lastName"] = "Formtest",
            ["firstName"] = $"Student{Guid.NewGuid():N}"[..20],
            ["dateOfBirth"] = "2007-05-05",
            ["birthplace"] = "Alaminos",
            ["citizenship"] = "Filipino",
            ["civilStatus"] = "Single",
            ["gender"] = "Male",
            ["email"] = email,
            ["mobileNumber"] = "09171234567",
            ["addressLine"] = "1 Test Street",
            ["barangay"] = "Poblacion",
            ["cityMunicipality"] = "Alaminos",
            ["province"] = "Pangasinan",
            ["lastSchoolLevel"] = "HighSchool",
            ["schoolName"] = "Test High School",
            ["yearGradeLastAttended"] = "Grade12",
            ["lastTerm"] = "First",
            ["guardianRelationship"] = "Father",
            ["guardianName"] = "Test Guardian",
            ["guardianMobile"] = "09181234567",
            ["acceptedTerms"] = true
        };

        private async Task<(HttpStatusCode Status, JsonElement Body)> SubmitAsync(
            Dictionary<string, object> form, IPAddress address)
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(form);
            var context = await app.Server.SendAsync(c =>
            {
                c.Request.Method = HttpMethods.Post;
                c.Request.Path = "/api/registration";
                c.Request.ContentType = "application/json";
                c.Request.Body = new MemoryStream(json);
                c.Request.ContentLength = json.Length;
                // TestServer decides "no body" before this callback runs; say there is one.
                c.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>(new HasBody());
                c.Connection.RemoteIpAddress = address;
            });

            using var reader = new StreamReader(context.Response.Body, Encoding.UTF8);
            var text = await reader.ReadToEndAsync();
            var body = text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
            return ((HttpStatusCode)context.Response.StatusCode, body);
        }
    }
}
