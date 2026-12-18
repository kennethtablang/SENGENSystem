using SENGENSystem.Server.Domain;

namespace SENGENSystem.Server.Features.StudentApp
{
    /// <summary>
    /// Vertical slice: the installable student app. Lists and serves its releases — for the download
    /// page and for the app's own update check — and says whether a request came from the app.
    /// Anonymous on purpose: a student downloads the app before signing in, and an installed copy
    /// must be able to update itself even when nobody is signed in.
    /// </summary>
    public static class StudentAppEndpoints
    {
        private const string ApkType = "application/vnd.android.package-archive";

        /// <summary>What the app adds to its browser identity (student-app\MainActivity.cs).</summary>
        private const string AppMarker = "SENGENStudentApp/";

        public const string StudentsOnly = "The SEN-GEN app is for students only. Faculty and staff sign in on the SEN-GEN website.";

        public static IEndpointRouteBuilder MapStudentApp(this IEndpointRouteBuilder app)
        {
            app.MapGet("/api/student-app/releases", ListAsync).AllowAnonymous();
            app.MapGet("/api/student-app/releases/{build:int}/download", DownloadAsync).AllowAnonymous();
            return app;
        }

        /// <summary>
        /// Whether this account may not sign in here because the request comes from the student app.
        /// It keeps the app to its purpose; it is not what protects staff functions — every endpoint
        /// checks the role itself.
        /// </summary>
        public static bool Refuses(HttpRequest request, User user) =>
            user.Role != UserRole.Student && request.Headers.UserAgent.ToString().Contains(AppMarker, StringComparison.Ordinal);

        private static async Task<IResult> ListAsync(StudentAppReleases releases, HttpResponse response, CancellationToken ct)
        {
            // Never an old answer from a cache: this is how a phone learns there is an update.
            response.Headers.CacheControl = "no-store";
            var all = await releases.AllAsync(ct);
            var latest = all.FirstOrDefault(r => releases.FilePath(r) is not null);
            return Results.Ok(new { latest = latest is null ? null : Dto(latest), releases = all.Select(Dto).ToList() });
        }

        private static async Task<IResult> DownloadAsync(int build, StudentAppReleases releases, CancellationToken ct)
        {
            var release = (await releases.AllAsync(ct)).FirstOrDefault(r => r.Build == build);
            return release is not null && releases.FilePath(release) is { } path
                ? Results.File(path, ApkType, release.File, enableRangeProcessing: true)
                : Results.NotFound(new { message = "That version of the app is not available. Download the latest one." });
        }

        private static object Dto(StudentAppRelease r) => new
        {
            version = r.Version,
            build = r.Build,
            sha256 = r.Sha256,
            size = r.Size,
            releasedOn = r.ReleasedOn.ToString("yyyy-MM-dd"),
            required = r.Required,
            notes = r.Notes ?? []
        };
    }
}
