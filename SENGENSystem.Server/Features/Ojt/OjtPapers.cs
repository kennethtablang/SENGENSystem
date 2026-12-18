using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SENGENSystem.Server.Common;
using SENGENSystem.Server.Common.Persistence;
using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.Ojt
{
    /// <summary>The resume fields the SIS does not hold, as the page edits them and the form prints them.</summary>
    public sealed record ResumeForm(
        string TertiaryYears, string SeniorHighStrand, string SeniorHighSchool, string SeniorHighAddress, string SeniorHighYears,
        string JuniorHighSchool, string JuniorHighAddress, string JuniorHighYears, string Religion, string Weight, string Height);

    /// <summary>
    /// The school's own OJT papers, laid out as STI's templates: the MOA, the endorsement letter
    /// (FT-CRD-135-01), the parent or guardian consent form (FT-CRD-131-00), and the resume. They carry
    /// no SEN-GEN header, since they are signed and handed to other people. Anything not known prints
    /// as a line to fill in by hand.
    /// </summary>
    internal static partial class OjtPapers
    {
        private const string Line = "____________________";

        public static string OrLine(string? value) => string.IsNullOrWhiteSpace(value) ? Line : value;

        /// <summary>"17th day of December 2026", as the MOA states its date.</summary>
        public static string DayOf(DateOnly d)
        {
            var suffix = d.Day is 11 or 12 or 13 ? "th" : (d.Day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
            return $"{d.Day}{suffix} day of {d.ToString("MMMM yyyy", CultureInfo.InvariantCulture)}";
        }

        public static async Task<OjtPaperDetails> DetailsAsync(AppDbContext db, CancellationToken ct) =>
            await db.OjtPaperDetails.AsNoTracking().FirstOrDefaultAsync(ct) ?? new OjtPaperDetails();

        /// <summary>What would print as a blank line on this program's MOA and endorsement letter.</summary>
        public static List<string> Missing(OjtPaperDetails d, ProgramTrack program) =>
            new (string Label, string Value)[]
            {
                ("School Administrator", d.SchoolAdministrator), ("Academic Head", d.AcademicHead),
                ($"{program} Program Head", d.ProgramHead(program)), ("contact number", d.ContactNumber), ("email", d.Email)
            }.Where(x => x.Value.Length == 0).Select(x => x.Label).ToList();

        private static string Long(DateOnly d) => d.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ MOA

        /// <summary>The MOA as a PDF: STI's layout when the wording carries its signature blocks, else the plain one.</summary>
        public static byte[] Moa(string text, IReadOnlyDictionary<string, string> v)
        {
            var lines = MoaTemplate.Fill(text, v);
            return MoaTemplate.UsesSchoolLayout(text)
                ? StiMoa(lines, v)
                : new MoaPdfDocument(v["MoaNo"], v["HeadName"], v["HeadTitle"], v["StudentName"], lines, v["School"]).GeneratePdf();
        }

        private static byte[] StiMoa(IReadOnlyList<MoaLine> lines, IReadOnlyDictionary<string, string> v) => Document.Create(c => c.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.MarginHorizontal(72);
            page.MarginTop(72);
            page.MarginBottom(50);
            page.DefaultTextStyle(t => t.FontFamily(Fonts.TimesNewRoman).FontSize(11));
            page.Content().PaddingBottom(14).Column(col =>
            {
                for (var i = 0; i < lines.Count; i++)
                {
                    var line = lines[i];
                    if (line.Kind == MoaLineKind.Signatures)
                    {
                        col.Item().PaddingTop(16).ShowEntire().Element(x => MoaSignatures(x, v));
                        continue;
                    }
                    if (line.Kind == MoaLineKind.Acknowledgment)
                    {
                        col.Item().PaddingTop(22).ShowEntire().Element(MoaAcknowledgment);
                        continue;
                    }
                    // Two headings in a row are one: "ARTICLE I" and its name. Neither may end a page alone.
                    var title = line.Kind == MoaLineKind.Title;
                    var follows = title && i > 0 && lines[i - 1].Kind == MoaLineKind.Title;
                    var item = col.Item().PaddingTop(title ? (follows ? 0 : 12) : line.Kind == MoaLineKind.SubItem ? 2 : 7);
                    if (title) item = item.EnsureSpace(60);
                    if (line.Kind is MoaLineKind.Item or MoaLineKind.SubItem)
                    {
                        // The number hangs outside its paragraph, as on the paper.
                        var sub = line.Kind == MoaLineKind.SubItem;
                        var head = line.Spans[0].Text;
                        var cut = head.IndexOf(' ');
                        item.PaddingLeft(sub ? 36 : 18).Row(row =>
                        {
                            row.ConstantItem(sub ? 28 : 18).Text(head[..cut]);
                            row.RelativeItem().Text(t =>
                            {
                                t.Justify();
                                Write(t, [new MoaSpan(head[(cut + 1)..], line.Spans[0].Bold), .. line.Spans.Skip(1)], false);
                            });
                        });
                        continue;
                    }
                    // A line that introduces 6.1, 6.2… belongs to item 6, so it is indented with it.
                    if (line.Kind == MoaLineKind.Paragraph && i + 1 < lines.Count && lines[i + 1].Kind == MoaLineKind.SubItem)
                    {
                        item = item.PaddingLeft(36);
                    }
                    var first = title && i == 0;
                    item.Text(t =>
                    {
                        if (title || line.Kind == MoaLineKind.Centered) t.AlignCenter(); else t.Justify();
                        if (first) t.DefaultTextStyle(s => s.FontSize(14));
                        Write(t, line.Spans, title || line.Kind == MoaLineKind.Heading);
                    });
                }
            });
            page.Footer().AlignCenter().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(9));
                t.Span($"{v["MoaNo"]}  ·  Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        })).GeneratePdf();

        private static void Write(TextDescriptor t, IEnumerable<MoaSpan> spans, bool bold)
        {
            foreach (var span in spans)
            {
                var s = t.Span(span.Text);
                if (bold || span.Bold) s.Bold();
            }
        }

        private static void MoaSignatures(IContainer c, IReadOnlyDictionary<string, string> v) => c.Column(col =>
        {
            static void Side(IContainer c, string? party, string name, string role) => c.Column(s =>
            {
                if (party is not null) s.Item().Text(party).Bold();
                s.Item().PaddingTop(10).Text("By");
                s.Item().PaddingTop(30).LineHorizontal(0.75f);
                // A name not on file is left for the signer to print under the line.
                s.Item().Text(name == Line ? " " : name);
                s.Item().Text(role);
            });
            col.Item().Row(row =>
            {
                row.RelativeItem().Element(x => Side(x, v["School"], v["SchoolAdministrator"], "School Administrator"));
                row.ConstantItem(40);
                row.RelativeItem().Element(x => Side(x, v["HteName"], v["HeadName"], v["HeadTitle"]));
            });
            col.Item().PaddingTop(20).AlignCenter().Text("Signed in the Presence of").Bold();
            col.Item().Row(row =>
            {
                row.RelativeItem().Element(x => Side(x, null, v["AcademicHead"], "Academic Head/OJT Coordinator"));
                row.ConstantItem(40);
                row.RelativeItem().Element(x => Side(x, null, " ", " "));
            });
        });

        private static void MoaAcknowledgment(IContainer c) => c.Column(col =>
        {
            col.Spacing(7);
            col.Item().AlignCenter().Text("A C K N O W L E D G M E N T");
            col.Item().PaddingTop(8).Row(row =>
            {
                row.ConstantItem(210).Text("REPUBLIC OF THE PHILIPPINES");
                row.RelativeItem().Text(")\n) S.S.");
            });
            col.Item().PaddingTop(6).Text("BEFORE ME, a Notary Public for and in the city of ______, this ____ day of ____________, personally appeared:");
            col.Item().Table(table =>
            {
                table.ColumnsDefinition(d => { for (var i = 0; i < 4; i++) d.RelativeColumn(); });
                foreach (var label in new[] { "Name", "Community Tax Certificate No.", "Place Issued", "Date Issued" })
                {
                    table.Cell().Border(0.5f).Padding(4).AlignCenter().Text(label);
                }
                for (var i = 0; i < 8; i++) table.Cell().Border(0.5f).MinHeight(22);
            });
            col.Item().Text(t =>
            {
                t.Justify();
                t.Span("Known to me to be the same persons who executed the foregoing Memorandum of Agreement, and they acknowledged to me that "
                    + "the same is their free and voluntary act and deed, as well as of the corporation herein represented.");
            });
            col.Item().Text("This Agreement consists of ____ (__) pages, including this page.");
            col.Item().Text("WITNESS MY HAND AND SEAL.");
            col.Item().PaddingTop(6).Text("Doc. No. ______:\nPage No. ______:\nBook No. ______:\nSeries of ______.");
        });

        // ------------------------------------------------------------------ letters and forms

        private static byte[] Paper(Action<ColumnDescriptor> body) => Document.Create(c => c.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(72);
            page.DefaultTextStyle(t => t.FontFamily(Fonts.Calibri).FontSize(11));
            page.Content().Column(body);
        })).GeneratePdf();

        private static void Paragraph(ColumnDescriptor col, string text) =>
            col.Item().PaddingTop(12).Text(t => { t.Justify(); t.Span(text); });

        /// <summary>STI's endorsement letter: the Program Head asks the company to host the student (FT-CRD-135-01).</summary>
        public static byte[] Endorsement(OjtPlacement p, StudentRegistration r, int hours, OjtPaperDetails d, string institution) => Paper(col =>
        {
            var program = OjtCommon.ProgramName(r.Program);
            var article = "AEIOU".Contains(program[0]) ? "an" : "a";
            if (d.UsesLetterheadPaper)
            {
                col.Item().Height(60);
            }
            else
            {
                col.Item().AlignCenter().Text(institution).FontSize(15).Bold();
                col.Item().AlignCenter().Text(d.SchoolAddress).FontSize(10);
                col.Item().PaddingTop(6).PaddingBottom(18).LineHorizontal(0.75f);
            }
            var addressee = $"Mr./Ms. {OrLine(p.HteHeadName)}";
            col.Item().Text(Long(InstitutionClock.Today));
            col.Item().PaddingTop(14).Text(
                $"{addressee}\n{OrLine(p.HteHeadTitle)}\n{OrLine(p.HostEstablishment?.Name)}\n{OrLine(p.HostEstablishment?.Address)}");
            Paragraph(col, $"Dear {addressee},");
            Paragraph(col, "In its dedication to enhancing the development of our students, STI requires them to undergo the On-the-Job Training (OJT) "
                + "Program. This program aims to help our students develop competency in their chosen field by arming them with the primary "
                + "experience, knowledge, and attitude essential to aid their transition from being a student to being part of the workforce.");
            Paragraph(col, "With this, we request your good office to be our partner in achieving this goal by agreeing to be the Host Training "
                + $"Establishment for {OjtPdfStyle.FullName(r)}, {article} {program} student, for a total of {hours} hours.");
            Paragraph(col, "We believe that the experiences and learnings he/she will receive from your office will significantly complement the "
                + "knowledge, skills, and attitude that he/she has acquired from our school.");
            Paragraph(col, $"Should you have any questions, kindly contact me at {OrLine(d.ContactNumber)} and/or {OrLine(d.Email)}.");
            Paragraph(col, "Thank you.");
            col.Item().PaddingTop(26).Text("Respectfully yours,");
            Signed(col, d.ProgramHead(r.Program), "Program Head");
            col.Item().PaddingTop(26).Text("Noted by:");
            Signed(col, d.AcademicHead, "Academic Head");

            static void Signed(ColumnDescriptor col, string name, string role)
            {
                col.Item().PaddingTop(32).Width(220).LineHorizontal(0.75f);
                if (name.Length > 0) col.Item().Text(name);
                col.Item().Text(role);
            }
        });

        /// <summary>The consent form for one student, with the agency they are placed at now (or last).</summary>
        public static async Task<IResult> ConsentFileAsync(AppDbContext db, StudentRegistration r, StudentOjt ojt, CancellationToken ct)
        {
            var settings = await db.GetSettingsAsync(ct);
            var term = await db.Semesters.AsNoTracking().Where(s => s.Id == ojt.SemesterId).Select(s => s.Name).FirstOrDefaultAsync(ct);
            var agency = (OjtCommon.Live(ojt) ?? ojt.Placements.OrderByDescending(p => p.PlacementNo).FirstOrDefault())?.HostEstablishment?.Name;
            return Results.File(Consent(r, agency, ojt.RequiredHours, term ?? string.Empty, settings.InstitutionName),
                "application/pdf", $"parent-consent-{r.LastName.ToLowerInvariant()}.pdf");
        }

        /// <summary>The parent or guardian consent form, without a training fee (FT-CRD-131-00).</summary>
        public static byte[] Consent(StudentRegistration r, string? agency, int hours, string term, string institution) => Paper(col =>
        {
            var student = OjtPdfStyle.FullName(r);
            var guardian = string.IsNullOrWhiteSpace(r.GuardianName) ? Line + Line : r.GuardianName;
            col.Item().AlignCenter().Text("PARENT/GUARDIAN CONSENT FORM").FontSize(18).Bold();
            col.Item().PaddingTop(30).AlignRight().Text(OrLine(term));
            Paragraph(col, $"I, {guardian}, the parent/legal guardian of {student}, hereby expressly state that I agree to the following:");
            string[] terms =
            [
                $"To allow my son/daughter, {student} to take his/her On-the-Job Training (OJT) at {OrLine(agency)} for "
                    + $"{(hours > 0 ? hours.ToString(CultureInfo.InvariantCulture) : "______")} hours in partial fulfillment of the requirements "
                    + $"for the degree in {OjtCommon.ProgramName(r.Program)};",
                "I have read the rules and regulations set by the STI OJT Course Policy and the Host Training Establishment and commit my "
                    + "son/daughter to abide by the said rules and regulations.",
                $"I fully and voluntarily waive my right to hold {institution} and/or any of its officers, employees, or representatives "
                    + "responsible for any case of an untoward incident that may happen to my son/daughter during the duration of his/her training."
            ];
            for (var i = 0; i < terms.Length; i++)
            {
                var (number, text) = (i + 1, terms[i]);
                col.Item().PaddingTop(12).PaddingLeft(18).Row(row =>
                {
                    row.ConstantItem(18).Text($"{number}.");
                    row.RelativeItem().Text(t => { t.Justify(); t.Span(text); });
                });
            }
            Signed(col, "Signature over Printed Name of Parent or Guardian");
            col.Item().PaddingTop(36).Text("Received by:");
            Signed(col, "Signature over Printed Name of OJT Adviser");

            static void Signed(ColumnDescriptor col, string label) => col.Item().PaddingTop(48).Row(row =>
            {
                row.ConstantItem(290).Column(s => { s.Item().LineHorizontal(0.75f); s.Item().AlignCenter().Text(label); });
                row.RelativeItem();
                row.ConstantItem(130).Column(s => { s.Item().LineHorizontal(0.75f); s.Item().AlignCenter().Text("Date Signed"); });
            });
        });

        // ------------------------------------------------------------------ resume

        [GeneratedRegex(@"\d{4}\s*-\s*\d{4}")]
        private static partial Regex SchoolYearPattern();

        /// <summary>What the student saved; until they save any schooling, the last school in their SIS fills the form in.</summary>
        public static ResumeForm FormOf(ResumeProfile? p, StudentRegistration r)
        {
            var form = p is null
                ? new ResumeForm("", "", "", "", "", "", "", "", "", "", "")
                : new ResumeForm(p.TertiaryYears, p.SeniorHighStrand, p.SeniorHighSchool, p.SeniorHighAddress, p.SeniorHighYears,
                    p.JuniorHighSchool, p.JuniorHighAddress, p.JuniorHighYears, p.Religion, p.Weight, p.Height);
            string[] schooling =
            [
                form.SeniorHighStrand, form.SeniorHighSchool, form.SeniorHighAddress, form.SeniorHighYears,
                form.JuniorHighSchool, form.JuniorHighAddress, form.JuniorHighYears
            ];
            if (schooling.Any(s => s.Length > 0)) return form;
            return r.LastSchoolLevel switch
            {
                LastSchoolLevel.SeniorHighSchool => form with
                {
                    SeniorHighStrand = r.SchoolProgram, SeniorHighSchool = r.SchoolName, SeniorHighYears = r.SchoolYear
                },
                LastSchoolLevel.JuniorHighSchool or LastSchoolLevel.HighSchool => form with
                {
                    JuniorHighSchool = r.SchoolName, JuniorHighYears = r.SchoolYear
                },
                _ => form
            };
        }

        public static async Task<IResult> ResumeFileAsync(AppDbContext db, StudentRegistration r, CancellationToken ct)
        {
            var profile = await db.ResumeProfiles.AsNoTracking().Include(p => p.Items).FirstOrDefaultAsync(p => p.StudentRegistrationId == r.Id, ct);
            var photo = profile?.PhotoFileId is { } id
                ? await db.StoredFiles.AsNoTracking().Where(f => f.Id == id).Select(f => f.Content).FirstOrDefaultAsync(ct)
                : null;
            var settings = await db.GetSettingsAsync(ct);
            var details = await DetailsAsync(db, ct);
            var term = await db.Semesters.AsNoTracking().Where(s => s.IsActive).Select(s => s.Name).FirstOrDefaultAsync(ct);
            var bytes = Resume(r, profile, photo, settings.InstitutionName, details.SchoolAddress, SchoolYearPattern().Match(term ?? string.Empty).Value);
            return Results.File(bytes, "application/pdf", $"resume-{r.LastName.ToLowerInvariant()}.pdf");
        }

        public static byte[] Resume(StudentRegistration r, ResumeProfile? profile, byte[]? photo, string institution, string schoolAddress, string schoolYear)
        {
            var form = FormOf(profile, r);
            var items = (profile?.Items ?? []).OrderBy(i => i.SortOrder).ToLookup(i => i.Section);
            return Document.Create(c => c.Page(page =>
            {
                // The school's form is on 8.5 x 14 inch paper.
                page.Size(PageSizes.Legal);
                page.MarginHorizontal(72);
                page.MarginVertical(60);
                page.DefaultTextStyle(t => t.FontFamily(Fonts.Calibri).FontSize(11));
                page.Content().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().AlignBottom().Column(h =>
                        {
                            h.Item().Text(OjtPdfStyle.FullName(r)).FontSize(16).Bold();
                            h.Item().Text(string.Join(", ",
                                new[] { r.AddressLine, r.Barangay, r.CityMunicipality, r.Province }.Where(x => !string.IsNullOrWhiteSpace(x))));
                            h.Item().Text(r.MobileNumber);
                            h.Item().Text(r.Email);
                        });
                        row.ConstantItem(14);
                        var box = row.ConstantItem(144).Height(144);
                        if (photo is { Length: > 0 }) box.AlignCenter().AlignMiddle().Image(photo).FitArea();
                        else box.Border(0.75f).Padding(12).AlignMiddle().Text("2 x 2 picture with white background").FontSize(9).AlignCenter();
                    });
                    col.Item().PaddingTop(8).LineHorizontal(1);

                    if (!string.IsNullOrWhiteSpace(profile?.Objective))
                    {
                        Heading(col, "CAREER OBJECTIVE:");
                        Body(col).Text(t => { t.Justify(); t.Span(profile!.Objective); });
                    }

                    Heading(col, "EDUCATIONAL BACKGROUND:");
                    Labelled(col, "Tertiary", OjtCommon.ProgramName(r.Program), institution, schoolAddress,
                        form.TertiaryYears.Length > 0 ? form.TertiaryYears : schoolYear);
                    Labelled(col, "Senior High School", form.SeniorHighStrand, form.SeniorHighSchool, form.SeniorHighAddress, form.SeniorHighYears);
                    Labelled(col, "Junior High School", form.JuniorHighSchool, form.JuniorHighAddress, form.JuniorHighYears);
                    // Resumes written before this form listed the college here too; Tertiary already says it.
                    foreach (var i in items[ResumeSection.Education].Where(i => !i.Title.Equals(institution, StringComparison.OrdinalIgnoreCase)))
                    {
                        Labelled(col, "Other", i.Title, i.Details, Dates(i));
                    }

                    Entries(col, "AWARDS AND ACHIEVEMENTS", items[ResumeSection.Award]);
                    Bullets(col, "SKILLS AND QUALIFICATIONS:", items[ResumeSection.Skill], i => Join(i.Title, i.Details));
                    Bullets(col, "CERTIFICATIONS:", items[ResumeSection.Certification],
                        i => Join(i.Title, i.Details) + (i.DateTo is { } until ? $" (Valid until {Long(until)})" : string.Empty));
                    Entries(col, "SEMINARS AND TRAININGS ATTENDED", items[ResumeSection.Training]);
                    Entries(col, "RELATED EXPERIENCE", items[ResumeSection.Experience], ongoing: true);
                    Entries(col, "AFFILIATIONS", items[ResumeSection.Affiliation], ongoing: true);

                    Heading(col, "PERSONAL DATA:");
                    Labelled(col, "Date of Birth", Long(r.DateOfBirth));
                    Labelled(col, "Place of Birth", r.Birthplace);
                    Labelled(col, "Gender", r.Gender.ToString());
                    Labelled(col, "Civil Status", r.CivilStatus.ToString());
                    Labelled(col, "Nationality", r.Citizenship);
                    Labelled(col, "Religion", form.Religion);
                    Labelled(col, "Weight", form.Weight);
                    Labelled(col, "Height", form.Height);

                    References(col, items[ResumeSection.Reference].ToList());

                    col.Item().PaddingTop(20).ShowEntire().Column(end =>
                    {
                        end.Item().Text("I hereby certify that the above information is true and correct in the best of my knowledge and belief.");
                        end.Item().PaddingTop(40).AlignRight().Width(230).Column(s =>
                        {
                            s.Item().LineHorizontal(0.75f);
                            s.Item().AlignCenter().Text(OjtPdfStyle.FullName(r)).Bold();
                            s.Item().AlignCenter().Text("Student-Trainee");
                        });
                    });
                });
            })).GeneratePdf();
        }

        private static string Join(string title, string details) => string.IsNullOrWhiteSpace(details) ? title : $"{title}, {details}";

        private static void Heading(ColumnDescriptor col, string title) => col.Item().PaddingTop(14).EnsureSpace(50).Text(title).Bold();

        private static IContainer Body(ColumnDescriptor col) => col.Item().PaddingTop(4).PaddingLeft(36);

        /// <summary>One labelled block. Blank lines are left out, and so is a label with nothing to say.</summary>
        private static void Labelled(ColumnDescriptor col, string label, params string[] lines)
        {
            var filled = lines.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            if (filled.Count == 0) return;
            Body(col).ShowEntire().Row(row =>
            {
                row.ConstantItem(130).Text(label).Bold();
                row.ConstantItem(16).Text(":");
                row.RelativeItem().Text(string.Join("\n", filled));
            });
        }

        private static void Bullets(ColumnDescriptor col, string title, IEnumerable<ResumeItem> rows, Func<ResumeItem, string> text)
        {
            if (!rows.Any()) return;
            Heading(col, title);
            foreach (var i in rows)
            {
                Body(col).Row(row => { row.ConstantItem(14).Text("•"); row.RelativeItem().Text(text(i)); });
            }
        }

        private static void Entries(ColumnDescriptor col, string title, IEnumerable<ResumeItem> rows, bool ongoing = false)
        {
            if (!rows.Any()) return;
            Heading(col, title);
            foreach (var i in rows)
            {
                Body(col).ShowEntire().Column(x =>
                {
                    x.Item().Text(i.Title).Bold();
                    if (!string.IsNullOrWhiteSpace(i.Details)) x.Item().Text(i.Details);
                    if (Dates(i, ongoing) is { Length: > 0 } dates) x.Item().Text(dates);
                });
            }
        }

        private static void References(ColumnDescriptor col, List<ResumeItem> references)
        {
            if (references.Count == 0) return;
            Heading(col, "CHARACTER REFERENCES:");
            foreach (var three in references.Chunk(3))
            {
                Body(col).ShowEntire().Row(row =>
                {
                    row.Spacing(14);
                    for (var n = 0; n < 3; n++)
                    {
                        var cell = row.RelativeItem();
                        if (n >= three.Length) continue;
                        var reference = three[n];
                        cell.Column(x =>
                        {
                            x.Item().Text(reference.Title).Bold();
                            if (reference.Details.Length > 0) x.Item().Text(reference.Details);
                        });
                    }
                });
            }
        }

        /// <summary>"November 7, 2019 to February 16, 2020", one date for a one-day event, "to present" where work goes on.</summary>
        internal static string Dates(ResumeItem i, bool ongoing = false) => (i.DateFrom, i.DateTo) switch
        {
            ({ } from, { } to) => from == to ? Long(from) : $"{Long(from)} to {Long(to)}",
            ({ } from, null) => ongoing ? $"{Long(from)} to present" : Long(from),
            (null, { } to) => Long(to),
            _ => string.Empty
        };
    }
}
