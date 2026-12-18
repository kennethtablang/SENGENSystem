using System.Reflection;
using Android.Content;

namespace SenGen.StudentApp;

/// <summary>Which version this is and which server it talks to.</summary>
internal static class AppInfo
{
    public static string ServerUrl { get; } = typeof(AppInfo).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .First(a => a.Key == "ServerUrl").Value!.TrimEnd('/');

    /// <summary>True only in builds made for trying the app against a local server.</summary>
    public static bool IsTestBuild => ServerUrl.StartsWith("http://", StringComparison.Ordinal);

    public static (string Version, long Build) Installed(Context context)
    {
        var info = context.PackageManager!.GetPackageInfo(context.PackageName!, 0)!;
        return (info.VersionName ?? "", info.LongVersionCode);
    }

    /// <summary>Whether a page belongs to SEN-GEN. Anything else opens in the phone's browser.</summary>
    public static bool IsOurs(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var page)
        && Uri.TryCreate(ServerUrl, UriKind.Absolute, out var server)
        && page.Scheme == server.Scheme && page.Host == server.Host && page.Port == server.Port;
}
