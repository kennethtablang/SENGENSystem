using System.Text.Json;

namespace SENGENSystem.Server.Features.StudentApp
{
    /// <summary>One entry of <c>app-releases\releases.json</c>, written by <c>student-app\release.ps1</c>.</summary>
    public record StudentAppRelease(
        string Version, int Build, string File, string Sha256, long Size, DateOnly ReleasedOn, bool Required, List<string> Notes);

    /// <summary>
    /// The student app's releases: the <c>app-releases</c> folder, which holds the APK files and the
    /// list that describes them. Read on every request, so a release copied onto the server is
    /// offered to students at once, with no restart.
    /// </summary>
    public sealed class StudentAppReleases(IConfiguration configuration, IWebHostEnvironment environment, ILogger<StudentAppReleases> logger)
    {
        public const string FolderName = "app-releases";

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        /// <summary>
        /// Next to the server's own files on a live site, beside the project folder in development,
        /// or wherever <c>StudentApp:ReleasesFolder</c> says.
        /// </summary>
        public string Folder
        {
            get
            {
                var configured = configuration["StudentApp:ReleasesFolder"];
                if (!string.IsNullOrWhiteSpace(configured)) return Path.GetFullPath(configured, environment.ContentRootPath);
                var published = Path.Combine(environment.ContentRootPath, FolderName);
                return Directory.Exists(published) ? published : Path.GetFullPath(Path.Combine("..", FolderName), environment.ContentRootPath);
            }
        }

        /// <summary>Every release, newest first.</summary>
        public async Task<List<StudentAppRelease>> AllAsync(CancellationToken ct)
        {
            var list = Path.Combine(Folder, "releases.json");
            if (!File.Exists(list)) return [];
            try
            {
                await using var stream = File.OpenRead(list);
                var releases = await JsonSerializer.DeserializeAsync<List<StudentAppRelease>>(stream, Json, ct) ?? [];
                return releases.OrderByDescending(r => r.Build).ToList();
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // A hand-edited list with a mistake must not break the page; the app keeps its version.
                logger.LogError(ex, "app-releases/releases.json could not be read.");
                return [];
            }
        }

        /// <summary>
        /// The release's file, or null when it is not in the folder. The size must match too, so an
        /// upload still in progress is never handed out as finished.
        /// </summary>
        public string? FilePath(StudentAppRelease release)
        {
            // The list names a file in this folder and nothing else.
            if (release.File != Path.GetFileName(release.File) || !release.File.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) return null;
            var file = new FileInfo(Path.Combine(Folder, release.File));
            return file.Exists && file.Length == release.Size ? file.FullName : null;
        }
    }
}
