using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>The school's papers through the real endpoints: who can print which, and what an issued MOA keeps.</summary>
    [Collection(AppCollection.Name)]
    public class OjtPapersFlowTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string AcademicHead = "academichead@stialaminos.local";

        // A real 1 x 1 PNG: the PDF library has to be able to draw it.
        private static readonly byte[] Png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static void IsPdf(HttpResponseMessage response)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        }

        private async Task<(HttpClient Student, Guid OjtId, Guid PlacementId)> OnOjtAsync(EstablishmentReview review)
        {
            var s = new EnlistmentScenario(app);
            var term = await s.ActiveTermAsync();
            var subject = (await s.SubjectsAsync(term, 1))[0];
            var section = await s.SectionAsync(subject, term);
            var (registration, email) = await s.StudentAsync(term);
            await s.RequestAsync(registration, section, SlotRequestStatus.Approved);
            await using var scope = app.Scope(out var db);
            (await db.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
            var placement = new OjtPlacement
            {
                StudentOjt = new StudentOjt { StudentRegistrationId = registration.Id, SemesterId = term.Id, RequiredHours = 320 },
                EstablishmentStatus = review, HteHeadName = "Juan Dela Cruz", HteHeadTitle = "Manager",
                HostEstablishment = new HostEstablishment { Name = $"Papers {Guid.NewGuid():N}"[..20], Address = "Lucap" }
            };
            db.OjtPlacements.Add(placement);
            await db.SaveChangesAsync();
            return (await app.SignedInAsync(email, EnlistmentScenario.StudentPassword), placement.StudentOjtId, placement.Id);
        }

        [SqlFact]
        public async Task The_student_and_the_Academic_Head_print_the_consent_form_and_only_the_head_the_endorsement_letter()
        {
            var (student, ojtId, placementId) = await OnOjtAsync(EstablishmentReview.Draft);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);

            IsPdf(await student.GetAsync("/api/ojt/me/consent/pdf"));
            IsPdf(await head.GetAsync($"/api/ojt/admin/students/{ojtId}/consent/pdf"));

            // No letter for details still being typed; the student never prints one.
            var letter = $"/api/ojt/admin/placements/{placementId}/endorsement/pdf";
            Assert.Equal(HttpStatusCode.Conflict, (await head.GetAsync(letter)).StatusCode);
            await using (var scope = app.Scope(out var db))
            {
                (await db.OjtPlacements.SingleAsync(p => p.Id == placementId)).EstablishmentStatus = EstablishmentReview.Submitted;
                await db.SaveChangesAsync();
            }
            IsPdf(await head.GetAsync(letter));
            Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(letter)).StatusCode);
        }

        [SqlFact]
        public async Task The_resume_keeps_the_forms_fields_and_a_picture_only_its_owner_and_the_head_can_open()
        {
            var (student, ojtId, _) = await OnOjtAsync(EstablishmentReview.Draft);
            var (other, _, _) = await OnOjtAsync(EstablishmentReview.Draft);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var headsCopy = $"/api/ojt/admin/students/{ojtId}/resume/pdf";
            Assert.Equal(HttpStatusCode.NotFound, (await head.GetAsync(headsCopy)).StatusCode);

            async Task<Guid> UploadAsync()
            {
                using var form = new MultipartFormDataContent();
                var file = new ByteArrayContent(Png);
                file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                form.Add(file, "file", "me.png");
                return (await JsonAsync(await student.PostAsync("/api/ojt/me/resume/photo", form))).GetProperty("photoFileId").GetGuid();
            }
            var first = await UploadAsync();
            var photo = await UploadAsync(); // the second replaces the first
            Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/ojt/files/{first}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await student.GetAsync($"/api/ojt/files/{photo}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await head.GetAsync($"/api/ojt/files/{photo}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/ojt/files/{photo}")).StatusCode);

            await JsonAsync(await student.PutAsJsonAsync("/api/ojt/me/resume", new
            {
                objective = "To learn.",
                form = new { seniorHighStrand = "STEM", seniorHighSchool = "Lucap High School", height = "160 cm" },
                items = new[]
                {
                    new { section = "Award", title = "Champion", details = "Essay contest", dateFrom = "2025-11-12", dateTo = (string?)null },
                    new { section = "Certification", title = "Cookery NC II", details = "", dateFrom = (string?)null!, dateTo = (string?)"2029-05-10" }
                }
            }));
            var saved = await JsonAsync(await student.GetAsync("/api/ojt/me/resume"));
            Assert.Equal("Lucap High School", saved.GetProperty("form").GetProperty("seniorHighSchool").GetString());
            Assert.Equal("160 cm", saved.GetProperty("form").GetProperty("height").GetString());
            Assert.Equal(photo, saved.GetProperty("photoFileId").GetGuid()); // saving the text keeps the picture
            Assert.Equal(2, saved.GetProperty("items").GetArrayLength());
            IsPdf(await student.GetAsync("/api/ojt/me/resume/pdf"));
            IsPdf(await head.GetAsync(headsCopy));

            await JsonAsync(await student.DeleteAsync("/api/ojt/me/resume/photo"));
            Assert.Equal(HttpStatusCode.NotFound, (await student.GetAsync($"/api/ojt/files/{photo}")).StatusCode);
            IsPdf(await student.GetAsync("/api/ojt/me/resume/pdf"));
        }

        [SqlFact]
        public async Task An_issued_MOA_keeps_the_names_it_was_made_with()
        {
            var (student, ojtId, placementId) = await OnOjtAsync(EstablishmentReview.Confirmed);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            object Details(string administrator, string email = "ojt@example.com") => new
            {
                schoolAddress = "08 Marcos Ave.", signingPlace = "Alaminos City", schoolAdministrator = administrator, academicHead = "Jose Garcia",
                programHeadItp = "", programHeadHrs = "", programHeadHra = "", contactNumber = "0917", email, usesLetterheadPaper = false
            };
            try
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await student.PutAsJsonAsync("/api/ojt/admin/papers", Details("X"))).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await head.PutAsJsonAsync("/api/ojt/admin/papers", Details("X", "not an email"))).StatusCode);
                await JsonAsync(await head.PutAsJsonAsync("/api/ojt/admin/papers", Details("Maria Cruz")));
                var blank = (await JsonAsync(await head.GetAsync($"/api/ojt/admin/students/{ojtId}"))).GetProperty("blankOnPapers");
                Assert.Equal("ITP Program Head", Assert.Single(blank.EnumerateArray()).GetString());

                IsPdf(await head.PostAsync($"/api/ojt/admin/placements/{placementId}/moa/generate", null));
                await JsonAsync(await head.PutAsJsonAsync("/api/ojt/admin/papers", Details("Someone New")));

                await using var scope = app.Scope(out var db);
                var placement = await db.OjtPlacements.SingleAsync(p => p.Id == placementId);
                Assert.Equal(("Maria Cruz", "Jose Garcia"), (placement.MoaSchoolAdministrator, placement.MoaAcademicHead));
                Assert.Contains("{Signatures}", placement.MoaTemplateText);
                IsPdf(await head.GetAsync($"/api/ojt/admin/placements/{placementId}/moa/pdf"));
            }
            finally
            {
                await using var scope = app.Scope(out var db);
                await db.OjtPaperDetails.ExecuteDeleteAsync();
            }
        }
    }
}
