using System.Text.Json;
using System.Text.RegularExpressions;
using SENGENSystem.Server.Common;

namespace SENGENSystem.Server.Tests
{
    /// <summary>
    /// One version number for the whole system. Raising it by hand in one file and not the others is
    /// the usual way versions go wrong, so CI refuses it.
    /// </summary>
    public class VersionTests
    {
        private static string Read(string file) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "version", file));

        private static string PackageVersion()
        {
            using var package = JsonDocument.Parse(Read("package.json"));
            return package.RootElement.GetProperty("version").GetString()!;
        }

        [Fact]
        public void The_server_is_built_with_the_version_of_the_website()
        {
            Assert.Matches(@"^\d+\.\d+\.\d+$", AppVersion.Number);
            Assert.Equal(PackageVersion(), AppVersion.Number);
        }

        [Fact]
        public void The_lock_file_has_the_same_version()
        {
            using var locked = JsonDocument.Parse(Read("package-lock.json"));
            Assert.Equal(PackageVersion(), locked.RootElement.GetProperty("version").GetString());
            Assert.Equal(PackageVersion(),
                locked.RootElement.GetProperty("packages").GetProperty("").GetProperty("version").GetString());
        }

        [Fact]
        public void The_newest_version_in_the_changelog_is_this_one_and_the_list_goes_down()
        {
            var versions = Regex.Matches(Read("CHANGELOG.md"), @"(?m)^## (\d+\.\d+\.\d+) - \d{4}-\d{2}-\d{2}\r?$")
                .Select(m => Version.Parse(m.Groups[1].Value)).ToList();

            Assert.Equal(Version.Parse(PackageVersion()), versions.First());
            Assert.Equal(versions.OrderByDescending(v => v), versions);
        }

        [Fact]
        public void Every_heading_in_the_changelog_is_one_the_help_page_can_read()
        {
            var text = Read("CHANGELOG.md");
            var headings = Regex.Matches(text, @"(?m)^(##+) (.+?)\r?$").Select(m => m.Value.Trim()).ToList();

            Assert.Contains("## Unreleased", headings);
            Assert.All(headings, h => Assert.Matches(
                @"^(## Unreleased|## \d+\.\d+\.\d+ - \d{4}-\d{2}-\d{2}|### (Students|Staff|Fixes|For maintainers))$", h));
        }
    }
}
