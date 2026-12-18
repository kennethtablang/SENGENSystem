using SENGENSystem.Server.Domain;
using SENGENSystem.Server.Features.FileBackups;

namespace SENGENSystem.Server.Tests
{
    /// <summary>Names inside a backup's ZIP, and when the schedule is due.</summary>
    public class FileBackupNamesTests
    {
        [Fact]
        public void A_file_says_whose_it_is_and_sits_in_term_program_section_and_student_folders()
        {
            Assert.Equal("AY 2026-2027 - First Semester/ITP/4A/DELA CRUZ, JUAN (2026000001)/OJT/Papers/DELA CRUZ, JUAN - Signed DTR 2026-11.pdf",
                FileBackupNames.Path("AY 2026-2027 — First Semester", "ITP", "4A", "DELA CRUZ", "JUAN", "2026000001", "OJT/Papers", "Signed DTR 2026-11", "application/pdf"));
        }

        [Theory]
        [InlineData("ROOM: A/B\\C*?", "ROOM A B C")]
        [InlineData("  PEÑA\t JR. ", "PEÑA JR")]
        [InlineData("...", "Unnamed")]
        [InlineData(null, "Unnamed")]
        public void Text_Windows_cannot_use_in_a_name_is_cleaned(string? text, string expected) =>
            Assert.Equal(expected, FileBackupNames.Safe(text, 50));

        [Fact]
        public void The_longest_names_still_open_on_Windows()
        {
            var x = new string('X', 300);
            var path = FileBackupNames.Path(x, "ITP", "4A", x, x, "02000123456789", "OJT/Journal photos", x, "image/jpeg");
            Assert.True(path.Length <= 215, $"{path.Length}"); // leaves room for C:\Users\...\Downloads\
        }

        [Fact]
        public void Files_of_one_name_are_numbered_whatever_their_capitals()
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Assert.Equal(["a/b.pdf", "a/B (2).pdf", "a/b (3).pdf"],
                new[] { "a/b.pdf", "a/B.pdf", "a/b.pdf" }.Select(p => FileBackupNames.Unique(p, taken)));
        }

        [Theory]
        [InlineData(FileBackupFrequency.Off, null, "2026-12-19", false)]
        [InlineData(FileBackupFrequency.Daily, null, "2026-12-19", true)]
        [InlineData(FileBackupFrequency.Daily, "2026-12-19", "2026-12-19", false)]
        [InlineData(FileBackupFrequency.Daily, "2026-12-18", "2026-12-19", true)]
        [InlineData(FileBackupFrequency.Weekly, "2026-12-14", "2026-12-20", false)] // Monday to Sunday of one week
        [InlineData(FileBackupFrequency.Weekly, "2026-12-20", "2026-12-21", true)]
        [InlineData(FileBackupFrequency.Weekly, "2026-12-10", "2026-12-19", true)]  // the server was off on Monday
        [InlineData(FileBackupFrequency.Monthly, "2026-12-01", "2026-12-31", false)]
        [InlineData(FileBackupFrequency.Monthly, "2026-12-31", "2027-01-01", true)]
        public void A_backup_is_due_once_each_day_week_or_month(FileBackupFrequency frequency, string? last, string today, bool due) =>
            Assert.Equal(due, FileBackupSchedule.IsDue(frequency, last is null ? null : DateOnly.Parse(last), DateOnly.Parse(today)));
    }
}
