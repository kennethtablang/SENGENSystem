using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SENGENSystem.Server.Domain;
using static SENGENSystem.Server.Tests.Integration.EnlistmentScenario;

namespace SENGENSystem.Server.Tests.Integration
{
    /// <summary>
    /// The offices' jobs done for many students or classes at once. Each test holds both sides: what one action
    /// does, and what it must leave for a person to decide.
    /// </summary>
    [Collection(AppCollection.Name)]
    public class BulkWorkTests(SengenAppFactory app)
    {
        private const string Admission = "admissionofficer@stialaminos.local";
        private const string AcademicHead = "academichead@stialaminos.local";

        private readonly EnlistmentScenario scenario = new(app);

        private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        private static async Task<JsonElement> OkAsync(HttpResponseMessage response)
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {body}");
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.Clone();
        }

        private async Task<StudentRegistration> StudentAsync(Semester term, Action<StudentRegistration>? change = null)
        {
            var (student, _) = await scenario.StudentAsync(term);
            await using var scope = app.Scope(out var db);
            var tracked = await db.StudentRegistrations.SingleAsync(r => r.Id == student.Id);
            change?.Invoke(tracked);
            await db.SaveChangesAsync();
            return tracked;
        }

        private static JsonElement Outcome(JsonElement result, Guid id) =>
            result.GetProperty("outcomes").EnumerateArray().Single(o => o.GetProperty("id").GetGuid() == id);

        // ---------- #5 Confirm several SIS ----------

        [SqlFact]
        public async Task Several_registrations_are_confirmed_at_once_and_the_rest_are_skipped_with_a_reason()
        {
            var term = await scenario.ActiveTermAsync();
            void Submitted(StudentRegistration r) => (r.Status, r.IsPreAuthorized) = (RegistrationStatus.Submitted, false);
            var first = await StudentAsync(term, Submitted);
            var second = await StudentAsync(term, Submitted);
            var rejected = await StudentAsync(term, r => r.Status = RegistrationStatus.Rejected);
            var twin = await StudentAsync(term, Submitted);
            await StudentAsync(term, r => r.LastName = twin.LastName); // same name and birthday, already confirmed
            Guid[] ids = [first.Id, second.Id, rejected.Id, twin.Id];
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var result = await OkAsync(await registrar.PostAsJsonAsync("/api/registration/bulk-confirm", new { registrationIds = ids }));

            Assert.Equal(2, result.GetProperty("doneCount").GetInt32());
            Assert.Contains("rejected", Outcome(result, rejected.Id).GetProperty("reason").GetString());
            Assert.Contains("Same name and date of birth", Outcome(result, twin.Id).GetProperty("reason").GetString());
            await using var scope = app.Scope(out var db);
            var status = await db.StudentRegistrations.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Status);
            Assert.Equal(RegistrationStatus.Confirmed, status[first.Id]);
            Assert.Equal(RegistrationStatus.Confirmed, status[second.Id]);
            Assert.Equal(RegistrationStatus.Rejected, status[rejected.Id]);
            Assert.Equal(RegistrationStatus.Submitted, status[twin.Id]);
            // The student hears of it and it is audited, as with a single confirmation.
            Assert.Equal(1, await db.Notifications.CountAsync(n => n.UserId == first.UserId && n.Title == "Your registration is confirmed"));
            Assert.Equal(1, await db.AuditEntries.CountAsync(a => a.Action == AuditAction.RegistrationConfirmed && a.EntityId == first.Id.ToString()));
            // REG-01 step 5: and by email, once each.
            Assert.Equal(1, await db.OutboxEmails.CountAsync(o => o.DedupeKey == $"sis-confirmed:{first.Id}" && o.ToEmail == first.Email));
            Assert.Equal(0, await db.OutboxEmails.CountAsync(o => o.DedupeKey == $"sis-confirmed:{twin.Id}"));
        }

        [SqlFact]
        public async Task One_confirmed_registration_emails_the_student()
        {
            var term = await scenario.ActiveTermAsync();
            var student = await StudentAsync(term, r => (r.Status, r.IsPreAuthorized) = (RegistrationStatus.Submitted, false));
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var response = await registrar.PutAsJsonAsync($"/api/registration/{student.Id}", new { status = "Confirmed" });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await using var scope = app.Scope(out var db);
            var mail = await db.OutboxEmails.AsNoTracking().SingleAsync(o => o.DedupeKey == $"sis-confirmed:{student.Id}");
            Assert.Equal((student.Email, "RegistrationConfirmed"), (mail.ToEmail, mail.Kind));
            Assert.Contains("Confirmed", mail.Subject);
        }

        [SqlFact]
        public async Task Confirming_stays_with_the_registrar()
        {
            var student = await StudentAsync(await scenario.ActiveTermAsync(), r => r.Status = RegistrationStatus.Submitted);
            var officer = await app.SignedInAsync(Admission, StaffPassword);

            var refused = await officer.PostAsJsonAsync("/api/registration/bulk-confirm", new { registrationIds = new[] { student.Id } });

            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        // ---------- #6 Validate several term activations ----------

        [SqlFact]
        public async Task Activations_whose_year_level_matches_are_approved_at_once_and_mismatches_wait()
        {
            // Last year's students coming into a new school year: the record gives 2nd Year.
            var past = await scenario.PastTermAsync();
            var term = await scenario.ActiveTermAsync();
            var match = await StudentAsync(past);
            var mismatch = await StudentAsync(past);
            var unstated = await StudentAsync(past);
            var ids = new Dictionary<Guid, Guid>();
            await using (var scope = app.Scope(out var db))
            {
                foreach (var (student, declared) in new (StudentRegistration, int?)[] { (match, 2), (mismatch, 3), (unstated, null) })
                {
                    var activation = new TermActivation { StudentRegistrationId = student.Id, SemesterId = term.Id, Status = TermActivationStatus.Pending, DeclaredYearLevel = declared };
                    db.TermActivations.Add(activation);
                    ids[student.Id] = activation.Id;
                }
                await db.SaveChangesAsync();
            }
            var officer = await app.SignedInAsync(Admission, StaffPassword);

            var listed = (await OkAsync(await officer.GetAsync("/api/registration/term-activation?forBulk=true&pageSize=100&sort=requestedAtUtc&dir=desc")))
                .GetProperty("activations").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetGuid(), a => a.GetProperty("bulkBlock").GetString());
            var result = await OkAsync(await officer.PostAsJsonAsync("/api/registration/term-activation/bulk-approve", new { activationIds = ids.Values }));

            Assert.Null(listed[ids[match.Id]]);
            Assert.Contains("confirmed", listed[ids[mismatch.Id]]);
            Assert.Equal(1, result.GetProperty("doneCount").GetInt32());
            Assert.Equal(listed[ids[mismatch.Id]], Outcome(result, ids[mismatch.Id]).GetProperty("reason").GetString());
            Assert.Contains("not confirmed a year level", Outcome(result, ids[unstated.Id]).GetProperty("reason").GetString());
            await using var check = app.Scope(out var read);
            Assert.Equal(2, await read.StudentRegistrations.Where(r => r.Id == match.Id).Select(r => r.YearLevel).SingleAsync());
            Assert.Equal(1, await read.StudentRegistrations.Where(r => r.Id == mismatch.Id).Select(r => r.YearLevel).SingleAsync());
            Assert.Equal(TermActivationStatus.Validated, (await read.TermActivations.SingleAsync(a => a.Id == ids[match.Id])).Status);
            Assert.Equal(TermActivationStatus.Pending, (await read.TermActivations.SingleAsync(a => a.Id == ids[mismatch.Id])).Status);
            Assert.Equal(1, await read.OutboxEmails.CountAsync(e => e.ToEmail == match.Email));
        }

        // ---------- #7 Mark all received ----------

        [SqlFact]
        public async Task Marking_all_received_fills_the_missing_papers_and_leaves_recorded_ones_alone()
        {
            var student = await StudentAsync(await scenario.ActiveTermAsync());
            var earlier = new DateOnly(2026, 6, 1);
            await using (var scope = app.Scope(out var db))
            {
                var codes = await db.AdmissionRequirements.Where(r => r.IsActive).OrderBy(r => r.SortOrder).Select(r => r.Code).ToListAsync();
                db.RegistrationDocuments.AddRange(codes.Select(code => new RegistrationDocument { StudentRegistrationId = student.Id, RequirementCode = code }));
                await db.SaveChangesAsync();
            }
            var officer = await app.SignedInAsync(Admission, StaffPassword);
            async Task<JsonElement> RowAsync() =>
                (await OkAsync(await officer.GetAsync($"/api/documents?search={student.StudentNumber}"))).GetProperty("checklists").EnumerateArray().Single();
            var papers = (await RowAsync()).GetProperty("documents").EnumerateArray()
                .Where(d => d.GetProperty("statuses").EnumerateArray().Any(s => s.GetString() == "XeroxCopy")).ToList();
            var copy = papers[0].GetProperty("id").GetGuid();
            await OkAsync(await officer.PutAsJsonAsync($"/api/documents/{copy}", new { status = "XeroxCopy", submittedOn = "2026-06-01" }));

            var result = await OkAsync(await officer.PostAsync($"/api/documents/registrations/{student.Id}/receive-all", null));
            var again = await OkAsync(await officer.PostAsync($"/api/documents/registrations/{student.Id}/receive-all", null));

            var row = await RowAsync();
            Assert.True(row.GetProperty("isComplete").GetBoolean());
            Assert.Equal(row.GetProperty("totalCount").GetInt32() - 1, result.GetProperty("received").GetInt32());
            Assert.Equal(0, again.GetProperty("received").GetInt32());
            await using var check = app.Scope(out var read);
            var kept = await read.RegistrationDocuments.SingleAsync(d => d.Id == copy);
            Assert.Equal((DocumentStatus.XeroxCopy, (DateOnly?)earlier), (kept.Status, kept.SubmittedOn));
            Assert.Equal(1, await read.AuditEntries.CountAsync(a => a.EntityId == student.Id.ToString() && a.Summary.StartsWith("Marked every missing paper")));
        }

        // ---------- #8 Copy last year's faculty load ----------

        [SqlFact]
        public async Task Last_years_load_is_copied_and_whatever_does_not_fit_is_listed()
        {
            // Two school years far from the other tests' terms, with the same semester in each.
            var tag = Tag();
            Semester last = Term(2001), now = Term(2002);
            Semester Term(int year) => new()
            {
                Name = $"{year} {tag}",
                Term = SemesterTerm.SecondSemester,
                StartDate = new DateOnly(year + 1, 1, 5),
                EndDate = new DateOnly(year + 1, 5, 30),
                SchoolYear = new SchoolYear { Name = $"AY {year} {tag}", StartDate = new DateOnly(year, 8, 1), EndDate = new DateOnly(year + 1, 6, 30) }
            };
            Guid staying, leaving;
            Subject[] subjects;
            Guid keptSection, heldSubject;
            await using (var scope = app.Scope(out var db))
            {
                db.Semesters.AddRange(last, now);
                var curriculum = new Curriculum { ProgramCode = "ITP", ProgramName = $"Old {tag}", IsArchived = true };
                var newer = new Curriculum { ProgramCode = "ITP", ProgramName = $"New {tag}", IsArchived = true };
                Subject S(Curriculum c, int i, string? code = null) => new()
                {
                    Curriculum = c, ProgramCode = "ITP", Code = code ?? $"C{i}{tag}", Title = $"Copy {i}", Units = 3, Hours = 3, LectureHours = 3,
                    YearLevel = 1, Term = SemesterTerm.SecondSemester, IsArchived = true
                };
                subjects = [S(curriculum, 0), S(curriculum, 1), S(curriculum, 2), S(curriculum, 3), S(curriculum, 4)];
                // The new catalog has every subject but the last, under the same codes.
                Subject[] renewed = [.. subjects.Take(4).Select((s, i) => S(newer, i, s.Code))];
                db.Subjects.AddRange(subjects);
                db.Subjects.AddRange(renewed);
                ClassSection Class(Semester term, Curriculum c, string name) => new() { Semester = term, ProgramCode = "ITP", YearLevel = 1, SectionName = name, Curriculum = c };
                var oldA = Class(last, curriculum, "A");
                var oldB = Class(last, curriculum, "B"); // not opened this year
                var newA = Class(now, newer, "a");
                db.ClassSections.AddRange(oldA, oldB, newA);

                FacultyProfile F(string name, int ceiling, bool active) => new()
                {
                    EmployeeId = $"{name[..2]}{tag}", ProgramCode = "ITP", MaxLoadUnits = ceiling,
                    User = new User { FirstName = name, LastName = tag, Email = $"{name}.{tag}@example.test".ToLowerInvariant(), PasswordHash = "x", Role = UserRole.FacultyMember, IsActive = active }
                };
                var stays = F("Staying", 6, true);
                var left = F("Leaving", 30, false);
                db.FacultyProfiles.AddRange(stays, left);
                FacultyLoadAssignment Load(FacultyProfile f, Subject s, ClassSection c, Semester t) => new() { FacultyProfile = f, Subject = s, ClassSection = c, Semester = t };
                db.FacultyLoadAssignments.AddRange(
                    Load(stays, subjects[0], oldA, last), Load(stays, subjects[1], oldA, last), // both fit the 6-unit ceiling
                    Load(stays, subjects[2], oldA, last),                                       // held by someone else this year
                    Load(stays, subjects[3], oldA, last),                                       // over the ceiling
                    Load(stays, subjects[4], oldA, last),                                       // no longer in the catalog
                    Load(stays, subjects[0], oldB, last),                                       // no such section
                    Load(left, subjects[1], oldB, last),
                    Load(left, renewed[2], newA, now));
                await db.SaveChangesAsync();
                (staying, leaving, keptSection, heldSubject) = (stays.Id, left.Id, newA.Id, renewed[2].Id);
            }
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);

            var preview = await OkAsync(await head.GetAsync($"/api/faculty-load/copy?semesterId={now.Id}"));
            await using (var scope = app.Scope(out var db))
            {
                Assert.Equal(1, await db.FacultyLoadAssignments.CountAsync(l => l.SemesterId == now.Id)); // a preview changes nothing
            }
            var result = await OkAsync(await head.PostAsJsonAsync("/api/faculty-load/copy", new { semesterId = now.Id }));
            var again = await OkAsync(await head.PostAsJsonAsync("/api/faculty-load/copy", new { semesterId = now.Id }));

            Assert.Equal(last.Name, preview.GetProperty("sourceName").GetString());
            Assert.Equal(2, preview.GetProperty("toCopy").GetInt32());
            var reasons = preview.GetProperty("skipped").EnumerateArray().Select(s => s.GetProperty("reason").GetString()!).ToList();
            Assert.Equal(5, reasons.Count);
            Assert.Contains(reasons, r => r.StartsWith("Already assigned to Leaving"));
            Assert.Contains(reasons, r => r.Contains("over the 6-unit ceiling"));
            Assert.Contains(reasons, r => r.Contains("not in this section's curriculum"));
            Assert.Equal(2, reasons.Count(r => r.Contains("no such class section")));
            Assert.Equal(2, result.GetProperty("copied").GetInt32());
            Assert.Equal(0, again.GetProperty("copied").GetInt32());
            await using var check = app.Scope(out var read);
            var loads = await read.FacultyLoadAssignments.Include(l => l.Subject).Where(l => l.SemesterId == now.Id).ToListAsync();
            Assert.Equal([subjects[0].Code, subjects[1].Code], loads.Where(l => l.FacultyProfileId == staying).Select(l => l.Subject!.Code).Order());
            Assert.All(loads, l => Assert.Equal(keptSection, l.ClassSectionId));
            Assert.Equal(leaving, loads.Single(l => l.SubjectId == heldSubject).FacultyProfileId);
        }

        // ---------- #9 Import student numbers ----------

        private static byte[] Sheet(params string[][] rows)
        {
            using var book = new XLWorkbook();
            var sheet = book.AddWorksheet("List");
            for (var r = 0; r < rows.Length; r++)
            {
                for (var c = 0; c < rows[r].Length; c++) sheet.Cell(r + 1, c + 1).Value = rows[r][c];
            }
            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return stream.ToArray();
        }

        private static async Task<JsonElement> ImportAsync(HttpClient client, byte[] file, bool preview)
        {
            using var form = new MultipartFormDataContent();
            var content = new ByteArrayContent(file);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
            form.Add(content, "file", "records.xlsx");
            form.Add(new StringContent(preview ? "true" : "false"), "preview");
            return await OkAsync(await client.PostAsync("/api/registration/student-number/import", form));
        }

        [SqlFact]
        public async Task Student_numbers_are_recorded_from_a_list_and_anything_doubtful_is_left_to_the_officer()
        {
            var term = await scenario.ActiveTermAsync();
            var tag = Tag();
            string No(int i) => $"0200{tag}{i}";
            var byNumber = await StudentAsync(term);
            var byName = await StudentAsync(term);
            var numbered = await StudentAsync(term, r => r.OfficialStudentNumber = No(90));
            var different = await StudentAsync(term, r => r.OfficialStudentNumber = No(91));
            var twinA = await StudentAsync(term);
            var twinB = await StudentAsync(term, r => r.LastName = twinA.LastName);
            var shared1 = await StudentAsync(term);
            var shared2 = await StudentAsync(term);
            var taken = await StudentAsync(term);
            var file = Sheet(
                ["Registration No.", "Student Number", "Last Name", "First Name"],
                [byNumber.StudentNumber, No(1), "", ""],
                ["", No(2), byName.LastName, byName.FirstName],
                [numbered.StudentNumber, No(90), "", ""],
                [different.StudentNumber, No(3), "", ""],
                ["", No(4), twinA.LastName, twinA.FirstName],
                [shared1.StudentNumber, No(5), "", ""],
                [shared2.StudentNumber, No(5), "", ""],
                [taken.StudentNumber, No(91), taken.LastName, taken.FirstName],
                ["", No(6), $"NOBODY{tag}", "ATALL"],
                ["", "", byName.LastName, byName.FirstName]);
            var officer = await app.SignedInAsync(Admission, StaffPassword);

            var preview = await ImportAsync(officer, file, preview: true);
            await using (var scope = app.Scope(out var db))
            {
                Assert.Null((await db.StudentRegistrations.SingleAsync(r => r.Id == byNumber.Id)).OfficialStudentNumber);
            }
            var result = await ImportAsync(officer, file, preview: false);

            var rows = preview.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("result").GetString()).ToList();
            Assert.Equal(["Ready", "Ready", "OnFile", "Skipped", "Skipped", "Skipped", "Skipped", "Skipped", "Skipped", "Skipped"], rows);
            Assert.Equal(2, result.GetProperty("ready").GetInt32());
            await using var check = app.Scope(out var read);
            Guid[] ids = [byNumber.Id, byName.Id, numbered.Id, different.Id, twinA.Id, twinB.Id, shared1.Id, shared2.Id, taken.Id];
            var numbers = await read.StudentRegistrations.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.OfficialStudentNumber);
            Assert.Equal(No(1), numbers[byNumber.Id]);
            Assert.Equal(No(2), numbers[byName.Id]);
            Assert.Equal(No(90), numbers[numbered.Id]);
            Assert.Equal(No(91), numbers[different.Id]);
            Assert.All(new[] { twinA.Id, twinB.Id, shared1.Id, shared2.Id, taken.Id }, id => Assert.Null(numbers[id]));
            Assert.Equal(1, await read.AuditEntries.CountAsync(a => a.Action == AuditAction.StudentNumberAssigned && a.EntityId == byName.Id.ToString()));
        }

        [SqlFact]
        public async Task The_template_is_a_list_the_import_accepts()
        {
            var officer = await app.SignedInAsync(Admission, StaffPassword);
            using var book = new XLWorkbook(new MemoryStream(await officer.GetByteArrayAsync("/api/registration/student-number/template")));
            var student = await StudentAsync(await scenario.ActiveTermAsync());
            var sheet = book.Worksheets.First();
            sheet.Cell(2, 1).Value = student.StudentNumber;
            sheet.Cell(2, 2).Value = $"0200{Tag()}";
            using var stream = new MemoryStream();
            book.SaveAs(stream);

            var preview = await ImportAsync(officer, stream.ToArray(), preview: true);

            Assert.Equal(1, preview.GetProperty("ready").GetInt32());
        }

        // ---------- #10 Your work today ----------

        [SqlFact]
        public async Task Work_counts_match_the_pages_they_link_to_and_stay_within_the_role()
        {
            await StudentAsync(await scenario.ActiveTermAsync(), r => r.IsPreAuthorized = false); // ready to authorize, and has no number
            var officer = await app.SignedInAsync(Admission, StaffPassword);
            var head = await app.SignedInAsync(AcademicHead, StaffPassword);

            var counts = await OkAsync(await officer.GetAsync("/api/nav/badges"));
            var ready = await OkAsync(await officer.GetAsync("/api/pre-authorization?pageSize=1"));
            var numbers = await OkAsync(await officer.GetAsync("/api/registration/student-number?pageSize=1"));
            var others = await OkAsync(await head.GetAsync("/api/nav/badges"));

            Assert.True(counts.GetProperty("readyToAuthorize").GetInt32() > 0);
            Assert.Equal(ready.GetProperty("eligibleCount").GetInt32(), counts.GetProperty("readyToAuthorize").GetInt32());
            Assert.Equal(numbers.GetProperty("pendingCount").GetInt32(), counts.GetProperty("studentNumbers").GetInt32());
            Assert.Equal(0, counts.GetProperty("registrations").GetInt32()); // the Registrar's
            Assert.Equal(0, others.GetProperty("readyToAuthorize").GetInt32());
            Assert.Equal(0, others.GetProperty("studentNumbers").GetInt32());
        }

        [SqlFact]
        public async Task The_evaluations_count_matches_the_not_completed_view_it_opens()
        {
            var term = await scenario.ActiveTermAsync();
            var waiting = await StudentAsync(term, r => r.StudentType = StudentType.Transferee);
            var done = await StudentAsync(term, r => r.StudentType = StudentType.Transferee);
            await using (var scope = app.Scope(out var db))
            {
                db.TransfereeEvaluations.Add(new TransfereeEvaluation { StudentRegistrationId = done.Id, Status = TransfereeEvaluationStatus.Completed });
                await db.SaveChangesAsync();
            }
            var registrar = await app.SignedInAsync(Registrar, StaffPassword);

            var counts = await OkAsync(await registrar.GetAsync("/api/nav/badges"));
            var open = await OkAsync(await registrar.GetAsync("/api/transferee-evaluations?status=Open&pageSize=200"));

            Assert.Equal(counts.GetProperty("evaluations").GetInt32(), open.GetProperty("total").GetInt32());
            var ids = open.GetProperty("evaluations").EnumerateArray().Select(e => e.GetProperty("registrationId").GetGuid()).ToList();
            Assert.Contains(waiting.Id, ids);
            Assert.DoesNotContain(done.Id, ids);
        }
    }
}
