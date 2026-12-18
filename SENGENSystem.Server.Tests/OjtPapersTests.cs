using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.Ojt;

namespace SENGENSystem.Server.Tests
{
    /// <summary>The school's papers (MOA, endorsement letter, consent form, resume).</summary>
    public class OjtPapersTests
    {
        // The app declares this at startup, which a unit test never runs.
        static OjtPapersTests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

        private static StudentRegistration Student() => new()
        {
            FirstName = "MARIA", MiddleName = "SANTOS", LastName = "REYES", Program = ProgramTrack.ITP, DateOfBirth = new DateOnly(2006, 5, 10),
            Birthplace = "ALAMINOS CITY", Citizenship = "FILIPINO", Gender = Gender.Female, CivilStatus = CivilStatus.Single,
            AddressLine = "12 RIZAL ST.", Barangay = "POBLACION", CityMunicipality = "ALAMINOS CITY", Province = "PANGASINAN",
            MobileNumber = "0917 000 0001", Email = "maria@example.com", GuardianName = "ELENA SANTOS REYES",
            LastSchoolLevel = LastSchoolLevel.SeniorHighSchool, SchoolName = "ALAMINOS NATIONAL HIGH SCHOOL", SchoolProgram = "STEM", SchoolYear = "2024-2025"
        };

        private static bool IsPdf(byte[] bytes) => bytes.Length > 1000 && bytes.AsSpan(0, 4).SequenceEqual("%PDF"u8);

        [Fact]
        public void The_built_in_MOA_is_the_schools_paper_with_every_field_known()
        {
            Assert.Null(MoaTemplate.Validate(MoaTemplate.Default));
            Assert.True(MoaTemplate.UsesSchoolLayout(MoaTemplate.Default));
            var lines = MoaTemplate.Fill(MoaTemplate.Default, MoaTemplate.SampleValues());
            var text = string.Join("\n", lines.Select(l => string.Concat(l.Spans.Select(s => s.Text))));
            Assert.DoesNotContain("{", text);
            Assert.DoesNotContain("**", text);
            Assert.Contains("ARTICLE VI", text);
            Assert.Equal(1, lines.Count(l => l.Kind == MoaLineKind.Signatures));
            Assert.Equal(1, lines.Count(l => l.Kind == MoaLineKind.Acknowledgment));
            // Six responsibilities of STI's adviser and the company's supervisor lists are numbered under their item.
            Assert.Equal(18, lines.Count(l => l.Kind == MoaLineKind.SubItem));
            Assert.True(IsPdf(OjtPapers.Moa(MoaTemplate.Default, MoaTemplate.SampleValues())));
        }

        [Fact]
        public void Wording_without_signature_blocks_keeps_the_plain_layout()
        {
            Assert.False(MoaTemplate.UsesSchoolLayout(MoaTemplate.Legacy));
            Assert.True(IsPdf(OjtPapers.Moa(MoaTemplate.Legacy, MoaTemplate.SampleValues())));
            Assert.All(MoaTemplate.Fill("For {StudentName}.", MoaTemplate.SampleValues())[0].Spans.Where(s => s.Text == "Maria Santos Reyes"), s => Assert.True(s.Bold));
        }

        [Theory]
        [InlineData("Sign here: {Signatures}")]
        [InlineData("{Signatures}\n{Signatures}")]
        public void The_signature_blocks_go_once_on_their_own_line(string text) => Assert.NotNull(MoaTemplate.Validate(text));

        [Theory]
        [InlineData(1, "1st")]
        [InlineData(2, "2nd")]
        [InlineData(3, "3rd")]
        [InlineData(11, "11th")]
        [InlineData(12, "12th")]
        [InlineData(13, "13th")]
        [InlineData(22, "22nd")]
        [InlineData(30, "30th")]
        public void The_MOA_date_reads_as_the_paper_writes_it(int day, string expected) =>
            Assert.Equal($"{expected} day of December 2026", OjtPapers.DayOf(new DateOnly(2026, 12, day)));

        [Fact]
        public void The_resume_starts_with_the_last_school_in_the_SIS_until_the_student_enters_their_own()
        {
            var student = Student();
            var first = OjtPapers.FormOf(null, student);
            Assert.Equal(("STEM", "ALAMINOS NATIONAL HIGH SCHOOL", "2024-2025"), (first.SeniorHighStrand, first.SeniorHighSchool, first.SeniorHighYears));

            var saved = OjtPapers.FormOf(new ResumeProfile { JuniorHighSchool = "Lucap High School" }, student);
            Assert.Equal((string.Empty, "Lucap High School"), (saved.SeniorHighSchool, saved.JuniorHighSchool));
        }

        [Fact]
        public void One_day_events_and_ongoing_work_print_their_dates_plainly()
        {
            var day = new DateOnly(2026, 9, 10);
            Assert.Equal("September 10, 2026", OjtPapers.Dates(new ResumeItem { DateFrom = day, DateTo = day }));
            Assert.Equal("September 10, 2026", OjtPapers.Dates(new ResumeItem { DateFrom = day }));
            Assert.Equal("September 10, 2026 to present", OjtPapers.Dates(new ResumeItem { DateFrom = day }, ongoing: true));
        }

        [Fact]
        public void Papers_print_with_everything_filled_in_and_with_nothing_known()
        {
            var placement = new OjtPlacement
            {
                HteHeadName = "Juan Dela Cruz", HteHeadTitle = "General Manager",
                HostEstablishment = new HostEstablishment { Name = "Sample Hotel", Address = "Poblacion, Alaminos City" }
            };
            var details = new OjtPaperDetails { AcademicHead = "Jose Garcia", ProgramHeadItp = "Ana Lopez", ContactNumber = "0917", Email = "ojt@example.com" };
            Assert.True(IsPdf(OjtPapers.Endorsement(placement, Student(), 320, details, "STI College Alaminos")));
            Assert.True(IsPdf(OjtPapers.Endorsement(new OjtPlacement(), Student(), 320, new OjtPaperDetails { UsesLetterheadPaper = true }, "STI College Alaminos")));
            Assert.True(IsPdf(OjtPapers.Consent(Student(), "Sample Hotel", 320, "AY 2026-2027 First Semester", "STI College Alaminos")));
            Assert.True(IsPdf(OjtPapers.Consent(new StudentRegistration(), null, 0, string.Empty, "STI College Alaminos")));
            Assert.True(IsPdf(OjtPapers.Resume(Student(), null, null, "STI College Alaminos", "Alaminos City", "2026-2027")));

            Assert.Equal(["School Administrator"], OjtPapers.Missing(details, ProgramTrack.ITP));
            Assert.Contains("HRS Program Head", OjtPapers.Missing(details, ProgramTrack.HRS));
        }
    }
}
