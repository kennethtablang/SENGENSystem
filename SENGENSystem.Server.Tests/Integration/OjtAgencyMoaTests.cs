using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>An agency with its own MOA instead of the school's, and OJTs and clearances that outlive their term.</summary>
    [Collection(AppCollection.Name)]
    public class OjtAgencyMoaTests(SengenAppFactory app)
    {
        private const string StaffPassword = "Staff@Sengen2026";
        private const string AcademicHead = "academichead@stialaminos.local";

        private static readonly byte[] Png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n% scanned MOA\n");

        private static string Today => InstitutionClock.Today.ToString("yyyy-MM-dd");

        private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, string url, string? signedOn, params (byte[] Bytes, string Name)[] files)
        {
            using var form = new MultipartFormDataContent();
            if (url.EndsWith("?termsAccepted=true", StringComparison.Ordinal))
            {
                url = url[..url.IndexOf('?')];
                form.Add(new StringContent("true"), "termsAccepted");
            }
            if (signedOn is not null) form.Add(new StringContent(signedOn), "signedOn");
            foreach (var (bytes, name) in files)
            {
                var file = new ByteArrayContent(bytes);
                file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                form.Add(file, "files", name);
            }
            return await client.PostAsync(url, form);
        }

        private async Task<(HttpClient Student, Guid OjtId, Guid PlacementId)> OnOjtAsync(Semester? term = null, Action<OjtPlacement>? change = null)
        {
            var s = new EnlistmentScenario(app);
            var active = await s.ActiveTermAsync();
            var (registration, email) = await s.StudentAsync(active);
            if (term is null)
            {
                var subject = (await s.SubjectsAsync(active, 1))[0];
                var section = await s.SectionAsync(subject, active);
                await s.RequestAsync(registration, section, SlotRequestStatus.Approved);
                await using var first = app.Scope(out var write);
                (await write.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
                await write.SaveChangesAsync();
            }
            await using var scope = app.Scope(out var db);
            var placement = new OjtPlacement
            {
                StudentOjt = new StudentOjt { StudentRegistrationId = registration.Id, SemesterId = (term ?? active).Id, RequiredHours = 320 },
                EstablishmentStatus = EstablishmentReview.Confirmed, HteHeadName = "Juan Dela Cruz", HteHeadTitle = "Manager",
                HostEstablishment = new HostEstablishment { Name = $"Agency {Guid.NewGuid():N}"[..20], Address = "Lucap" }
            };
            change?.Invoke(placement);
            db.OjtPlacements.Add(placement);
            await db.SaveChangesAsync();
            return (await app.SignedInAsync(email, EnlistmentScenario.StudentPassword), placement.StudentOjtId, placement.Id);
        }

        private async Task<OjtPlacement> PlacementAsync(Guid id)
        {
            await using var scope = app.Scope(out var db);
            return await db.OjtPlacements.AsNoTracking().SingleAsync(p => p.Id == id);
        }

        [SqlFact]
        public async Task The_student_sends_the_agencys_MOA_and_the_Academic_Head_returns_then_accepts_it()
        {
            var (student, ojtId, id) = await OnOjtAsync();
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            const string mine = "/api/ojt/me/moa";
            var agency = $"/api/ojt/admin/placements/{id}/moa/agency";

            // The school accepts the terms before anyone signs, so a signed copy cannot come first.
            Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(student, mine, Today, (Pdf, "moa.pdf"))).StatusCode);
            await AcceptTermsAsync(student, head, id);

            // Refused: no date, a future date, no file, a PDF mixed with photos, something that is neither.
            Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(student, mine, null, (Pdf, "moa.pdf"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(student, mine, InstitutionClock.Today.AddDays(1).ToString("yyyy-MM-dd"), (Pdf, "moa.pdf"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(student, mine, Today)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(student, mine, Today, (Pdf, "moa.pdf"), (Png, "2.png"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(student, mine, Today, (Encoding.ASCII.GetBytes("MZ program"), "moa.pdf"))).StatusCode);

            // Photos of the pages become one PDF, which the student and the Academic Head can open.
            await JsonAsync(await UploadAsync(student, mine, Today, (Png, "1.png"), (Png, "2.png")));
            var sent = await PlacementAsync(id);
            Assert.Equal(MoaStatus.AgencySubmitted, sent.MoaStatus);
            foreach (var client in new[] { student, head })
            {
                var file = await client.GetAsync($"/api/ojt/files/{sent.MoaSignedFileId}");
                Assert.Equal(HttpStatusCode.OK, file.StatusCode);
                Assert.Equal("application/pdf", file.Content.Headers.ContentType?.MediaType);
            }
            var needs = await JsonAsync(await head.GetAsync("/api/ojt/admin/students?status=NeedsAction"));
            Assert.Contains(ojtId.ToString(), needs.ToString());

            // Not signed yet: the student cannot start, cannot decide, and the school's MOA waits.
            Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsJsonAsync($"{agency}/accept", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsJsonAsync($"/api/ojt/admin/placements/{id}/ready", new { startDate = Today })).StatusCode);

            Assert.Equal(HttpStatusCode.BadRequest, (await head.PostAsJsonAsync($"{agency}/return", new { remarks = " " })).StatusCode);
            await JsonAsync(await head.PostAsJsonAsync($"{agency}/return", new { remarks = "Page 2 has no signature." }));
            var returned = await PlacementAsync(id);
            Assert.Equal((MoaStatus.AgencyTermsAccepted, (Guid?)null, true), (returned.MoaStatus, returned.MoaSignedFileId, returned.MoaFromAgency)); // the terms stand
            Assert.Contains("Page 2 has no signature.", (await JsonAsync(await student.GetAsync("/api/ojt/me"))).ToString());

            await JsonAsync(await UploadAsync(student, mine, Today, (Pdf, "moa.pdf")));
            await JsonAsync(await head.PostAsJsonAsync($"{agency}/accept", new { }));
            var accepted = await PlacementAsync(id);
            Assert.Equal((MoaStatus.Signed, true, (string?)null, (string?)null), (accepted.MoaStatus, accepted.MoaFromAgency, accepted.MoaNo, accepted.MoaRemarks));

            // Signed: it cannot be replaced by the student, and the OJT can start.
            Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(student, mine, Today, (Pdf, "moa.pdf"))).StatusCode);
            await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/placements/{id}/ready", new { startDate = Today }));
        }

        /// <summary>The student sends the agency's terms and the Academic Head accepts them.</summary>
        private static async Task AcceptTermsAsync(HttpClient student, HttpClient head, Guid placement)
        {
            await JsonAsync(await UploadAsync(student, "/api/ojt/me/moa/terms", null, (Pdf, "terms.pdf")));
            await JsonAsync(await head.PostAsync($"/api/ojt/admin/placements/{placement}/moa/agency/terms/accept", null));
        }

        [SqlFact]
        public async Task The_school_reads_the_agencys_terms_and_accepts_returns_or_withdraws_them()
        {
            var (student, ojtId, id) = await OnOjtAsync();
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var agency = $"/api/ojt/admin/placements/{id}/moa/agency";
            const string terms = "/api/ojt/me/moa/terms";

            Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsync($"{agency}/terms/accept", null)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(student, terms, null)).StatusCode);
            await JsonAsync(await UploadAsync(student, terms, null, (Png, "1.png"), (Png, "2.png")));
            var sent = await PlacementAsync(id);
            Assert.Equal((MoaStatus.AgencyTermsSubmitted, true), (sent.MoaStatus, sent.MoaFromAgency));
            Assert.Equal(HttpStatusCode.OK, (await head.GetAsync($"/api/ojt/files/{sent.MoaTermsFileId}")).StatusCode);
            Assert.Contains(ojtId.ToString(), (await JsonAsync(await head.GetAsync("/api/ojt/admin/students?status=NeedsAction"))).ToString());

            // While the school reads them: no signing, no school MOA beside them, and not the student's decision.
            Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(student, "/api/ojt/me/moa", Today, (Pdf, "moa.pdf"))).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await head.PostAsync($"/api/ojt/admin/placements/{id}/moa/generate", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsync($"{agency}/terms/accept", null)).StatusCode);

            await JsonAsync(await head.PostAsJsonAsync($"{agency}/return", new { remarks = "The school cannot pay for insurance." }));
            var returned = await PlacementAsync(id);
            Assert.Equal((MoaStatus.None, false, (Guid?)null), (returned.MoaStatus, returned.MoaFromAgency, returned.MoaTermsFileId));
            Assert.Contains("cannot pay for insurance", (await JsonAsync(await student.GetAsync("/api/ojt/me"))).ToString());

            await AcceptTermsAsync(student, head, id);
            var accepted = await PlacementAsync(id);
            Assert.Equal(MoaStatus.AgencyTermsAccepted, accepted.MoaStatus);
            Assert.NotNull(accepted.MoaTermsAcceptedAtUtc);
            Assert.False(string.IsNullOrWhiteSpace(accepted.MoaTermsAcceptedByName));
            Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(student, terms, null, (Pdf, "other.pdf"))).StatusCode); // accepted terms are not swapped

            // Withdrawn: the school's own MOA can be used again.
            await JsonAsync(await head.PostAsJsonAsync($"{agency}/return", new { remarks = "The agency changed its mind." }));
            Assert.Null((await PlacementAsync(id)).MoaTermsAcceptedAtUtc);
            Assert.Equal(HttpStatusCode.OK, (await head.PostAsync($"/api/ojt/admin/placements/{id}/moa/generate", null)).StatusCode);
        }

        [SqlFact]
        public async Task The_Academic_Head_records_the_agencys_MOA_in_place_of_a_generated_one()
        {
            var (student, _, id) = await OnOjtAsync(change: p => { p.MoaStatus = MoaStatus.Generated; p.MoaNo = $"MOA-T-{Guid.NewGuid():N}"[..20]; });
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var url = $"/api/ojt/admin/placements/{id}/moa/agency";

            Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(student, url, Today, (Pdf, "moa.pdf"))).StatusCode);
            // Already signed when it reached the school: the Academic Head also states that the terms are accepted.
            Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(head, url, Today, (Pdf, "moa.pdf"))).StatusCode);
            await JsonAsync(await UploadAsync(head, $"{url}?termsAccepted=true", Today, (Pdf, "moa.pdf")));
            var p = await PlacementAsync(id);
            Assert.NotNull(p.MoaTermsAcceptedAtUtc);
            Assert.Equal((MoaStatus.Signed, true, (string?)null), (p.MoaStatus, p.MoaFromAgency, p.MoaNo));
            Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(head, url, Today, (Pdf, "again.pdf"))).StatusCode);

            // Cancelling it clears the scan, so a school MOA made later never shows the agency's paper as its own.
            await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/placements/{id}/moa/cancel", new { remarks = "Wrong agency name." }));
            var cancelled = await PlacementAsync(id);
            Assert.Equal((MoaStatus.Cancelled, false, (Guid?)null), (cancelled.MoaStatus, cancelled.MoaFromAgency, cancelled.MoaSignedFileId));
        }

        [SqlFact]
        public async Task A_returned_agency_MOA_leaves_the_schools_as_it_was_and_needs_confirmed_details()
        {
            var no = $"MOA-T-{Guid.NewGuid():N}"[..20];
            var (student, _, id) = await OnOjtAsync(change: p => { p.MoaStatus = MoaStatus.ReleasedAtAdminOffice; p.MoaNo = no; p.MoaReleasedAtUtc = DateTime.UtcNow; });
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            await JsonAsync(await UploadAsync(student, "/api/ojt/me/moa/terms", null, (Pdf, "terms.pdf")));
            await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/placements/{id}/moa/agency/return", new { remarks = "Use the school's MOA." }));
            var p = await PlacementAsync(id);
            Assert.Equal((MoaStatus.ReleasedAtAdminOffice, no), (p.MoaStatus, p.MoaNo));

            var (early, _, _) = await OnOjtAsync(change: x => x.EstablishmentStatus = EstablishmentReview.Submitted);
            Assert.Equal(HttpStatusCode.Conflict, (await UploadAsync(early, "/api/ojt/me/moa/terms", null, (Pdf, "terms.pdf"))).StatusCode);
        }

        [SqlFact]
        public async Task An_unfinished_OJT_of_an_earlier_term_stays_open_to_the_student_and_the_Academic_Head()
        {
            var past = await new EnlistmentScenario(app).PastTermAsync();
            var (student, ojtId, _) = await OnOjtAsync(past, p =>
            {
                p.Status = PlacementStatus.Ready; p.MoaStatus = MoaStatus.Signed; p.StartDate = InstitutionClock.Today.AddDays(-30);
            });
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);

            var me = await JsonAsync(await student.GetAsync("/api/ojt/me"));
            Assert.True(me.GetProperty("enrolled").GetBoolean());
            Assert.True(me.GetProperty("isEarlierTerm").GetBoolean());
            Assert.Equal(past.Name, me.GetProperty("semester").GetProperty("name").GetString());
            Assert.Equal(1, (await JsonAsync(await student.GetAsync("/api/nav/badges"))).GetProperty("ojt").GetInt32());

            async Task<List<JsonElement>> RowsAsync(string query) =>
                (await JsonAsync(await head.GetAsync("/api/ojt/admin/students" + query))).GetProperty("students").EnumerateArray()
                    .Where(r => r.ToString().Contains(ojtId.ToString())).ToList();
            Assert.Equal(past.Name, Assert.Single(await RowsAsync("")).GetProperty("carriedOverFrom").GetString());
            Assert.Equal(JsonValueKind.Null, Assert.Single(await RowsAsync($"?semesterId={past.Id}")).GetProperty("carriedOverFrom").ValueKind);

            // Finished: off the active list, still in its own term and still the student's to read.
            await using (var scope = app.Scope(out var db))
            {
                (await db.StudentOjts.SingleAsync(o => o.Id == ojtId)).Status = OjtStatus.Completed;
                await db.SaveChangesAsync();
            }
            Assert.Empty(await RowsAsync(""));
            Assert.Single(await RowsAsync($"?semesterId={past.Id}"));
            Assert.True((await JsonAsync(await student.GetAsync("/api/ojt/me"))).GetProperty("isEarlierTerm").GetBoolean());
        }

        [SqlFact]
        public async Task OJT_is_taken_once_so_enrolling_again_continues_the_same_one()
        {
            var s = new EnlistmentScenario(app);
            var past = await s.PastTermAsync();
            var active = await s.ActiveTermAsync();
            var subject = (await s.SubjectsAsync(active, 1))[0];
            await using (var scope = app.Scope(out var db))
            {
                (await db.Subjects.SingleAsync(x => x.Id == subject.Id)).IsInternship = true;
                await db.SaveChangesAsync();
            }
            var section = await s.SectionAsync(subject, active);

            foreach (var status in new[] { OjtStatus.InProgress, OjtStatus.Completed })
            {
                var (student, ojtId, placement) = await OnOjtAsync(past, p => { p.Status = PlacementStatus.Ready; p.MoaStatus = MoaStatus.Signed; p.StartDate = past.StartDate; });
                Guid registrationId;
                await using (var scope = app.Scope(out var db))
                {
                    var ojt = await db.StudentOjts.Include(o => o.StudentRegistration).SingleAsync(o => o.Id == ojtId);
                    ojt.Status = status;
                    registrationId = ojt.StudentRegistrationId;
                    db.StudentOjts.Add(new StudentOjt { StudentRegistrationId = registrationId, SemesterId = active.Id }); // an empty one made before this rule
                    db.Deficiencies.Add(new Deficiency
                    {
                        StudentRegistrationId = registrationId, SemesterId = past.Id, Category = "OJT incomplete", Details = "Hours remaining", Source = DeficiencySource.Ojt,
                        OfficeId = await db.ClearanceOffices.Where(o => o.Kind == ClearanceOfficeKind.AcademicHead).Select(o => o.Id).SingleAsync(),
                        CreatedByUserId = ojt.StudentRegistration!.UserId!.Value
                    });
                    await db.SaveChangesAsync();
                    await s.RequestAsync(ojt.StudentRegistration!, section, SlotRequestStatus.Approved);
                }

                // The same OJT and agency, in this term while unfinished and in its own once completed.
                var me = await JsonAsync(await student.GetAsync("/api/ojt/me"));
                Assert.Equal(ojtId, me.GetProperty("ojt").GetProperty("id").GetGuid());
                Assert.Equal(placement, Assert.Single(me.GetProperty("placements").EnumerateArray()).GetProperty("id").GetGuid());
                Assert.Equal(status == OjtStatus.Completed, me.GetProperty("isEarlierTerm").GetBoolean());

                var head = await app.SignedInAsync(AcademicHead, StaffPassword);
                var listed = (await JsonAsync(await head.GetAsync("/api/ojt/admin/students"))).GetProperty("students").EnumerateArray()
                    .Count(r => r.GetProperty("id").GetGuid() == ojtId);
                Assert.Equal(status == OjtStatus.Completed ? 0 : 1, listed);
                await using (var scope = app.Scope(out var db))
                {
                    Assert.Equal(ojtId, (await db.StudentOjts.SingleAsync(o => o.StudentRegistrationId == registrationId)).Id);
                    if (status == OjtStatus.Completed) continue;
                    (await db.StudentOjts.SingleAsync(o => o.Id == ojtId)).RequiredHours = 1;
                    db.DutyDays.Add(new DutyDay { PlacementId = placement, WorkDate = past.StartDate, Status = DutyDayStatus.Approved, ApprovedMinutes = 480 });
                    await db.SaveChangesAsync();
                }

                // Completing it clears what it left open in the earlier term's clearance.
                await JsonAsync(await head.PostAsJsonAsync($"/api/ojt/admin/students/{ojtId}/complete", new { finalGrade = "1.25" }));
                await using (var scope = app.Scope(out var db))
                {
                    Assert.Equal(DeficiencyStatus.Settled, (await db.Deficiencies.SingleAsync(d => d.StudentRegistrationId == registrationId)).Status);
                }
            }
        }

        [SqlFact]
        public async Task An_unfinished_clearance_of_an_earlier_term_is_still_approved_queued_and_signed()
        {
            var s = new EnlistmentScenario(app);
            var active = await s.ActiveTermAsync();
            var past = await s.PastTermAsync();
            var (registration, email) = await s.StudentAsync(active);
            Guid clearanceId, periodId, cashierOffice;
            await using (var scope = app.Scope(out var db))
            {
                var period = new ClearancePeriod { SemesterId = past.Id, OpenDate = past.EndDate.AddDays(-20), CloseDate = past.EndDate };
                var clearance = new Clearance { StudentRegistrationId = registration.Id, Period = period, Status = ClearanceStatus.Requested, RequestedAtUtc = DateTime.UtcNow };
                db.Clearances.Add(clearance);
                await db.SaveChangesAsync();
                (clearanceId, periodId) = (clearance.Id, period.Id);
                cashierOffice = await db.ClearanceOffices.Where(o => o.Kind == ClearanceOfficeKind.Cashier).Select(o => o.Id).SingleAsync();
            }
            var student = await app.SignedInAsync(email, EnlistmentScenario.StudentPassword);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);
            var cashier = await app.SignedInAsync("cashier@stialaminos.local", StaffPassword);

            var request = Assert.Single((await JsonAsync(await head.GetAsync("/api/clearance/requests"))).GetProperty("requests").EnumerateArray(),
                r => r.GetProperty("id").GetGuid() == clearanceId);
            Assert.Equal(past.Name, request.GetProperty("type").GetString());
            await JsonAsync(await head.PostAsJsonAsync("/api/clearance/requests/decide", new { clearanceIds = new[] { clearanceId }, action = "approve" }));

            // It comes first on the student's page, because it is the one still in progress.
            var mine = await JsonAsync(await student.GetAsync("/api/clearance/me"));
            Assert.Equal(periodId, mine.GetProperty("periodId").GetGuid());
            Assert.True(mine.GetProperty("isEarlierTerm").GetBoolean());
            Assert.True(mine.GetProperty("clearance").GetProperty("isLate").GetBoolean());
            Assert.False(mine.GetProperty("canRequest").GetBoolean());
            var item = mine.GetProperty("clearance").GetProperty("items")[0].GetProperty("id").GetGuid();
            await JsonAsync(await student.PostAsync($"/api/clearance/me/items/{item}/request-signing", null));

            var queue = await JsonAsync(await cashier.GetAsync($"/api/clearance/staff/queue?officeId={cashierOffice}"));
            var waiting = Assert.Single(queue.GetProperty("waiting").EnumerateArray(), w => w.GetProperty("type").GetString() == past.Name);
            await JsonAsync(await cashier.PostAsync($"/api/clearance/staff/signing/{waiting.GetProperty("id").GetGuid()}/sign", null));
            var after = await JsonAsync(await student.GetAsync($"/api/clearance/me?period={periodId}"));
            Assert.Equal("Signed", after.GetProperty("clearance").GetProperty("items")[0].GetProperty("status").GetString());
        }
    }
}
