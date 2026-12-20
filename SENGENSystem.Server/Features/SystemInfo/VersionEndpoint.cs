using SENGENSystem.Server.Common;

namespace SENGENSystem.Server.Features.SystemInfo
{
    /// <summary>
    /// Which version is running. Open to anyone, like the health checks: it is how a deployment is
    /// checked from outside, and the same number is on the Help page.
    /// </summary>
    public static class VersionEndpoint
    {
        public static void MapVersion(this IEndpointRouteBuilder app)
        {
            app.MapGet("/api/version", () => Results.Ok(new { version = AppVersion.Number, build = AppVersion.Build }))
                .AllowAnonymous();
        }
    }
}
