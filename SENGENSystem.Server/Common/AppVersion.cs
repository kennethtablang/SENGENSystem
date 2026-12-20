using System.Reflection;

namespace SENGENSystem.Server.Common
{
    /// <summary>
    /// The version this server was built as. The number comes from the client's package.json (see the
    /// project file), so the server and the website can never disagree; the build is the git commit.
    /// </summary>
    public static class AppVersion
    {
        private static readonly string[] Parts = (typeof(AppVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+', 2);

        /// <summary>For example "2.0.0".</summary>
        public static string Number => Parts[0];

        /// <summary>The start of the commit it was built from, or null when git was not available.</summary>
        public static string? Build { get; } = Parts.Length < 2 ? null : Parts[1][..Math.Min(7, Parts[1].Length)];
    }
}
