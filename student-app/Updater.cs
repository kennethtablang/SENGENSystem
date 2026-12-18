using System.Security.Cryptography;
using System.Text.Json;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Provider;
using AUri = Android.Net.Uri;

namespace SenGen.StudentApp;

/// <summary>
/// Automatic updates. When the app opens (and at most hourly after that) it asks the server for the
/// newest release, downloads it in the background, checks it, and offers to install it. A release
/// marked "required" has to be installed before the app can be used again.
/// </summary>
internal sealed class Updater(MainActivity activity)
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    private sealed record Release(string Version, long Build, string Sha256, bool Required, string Notes);

    private DateTime _lastCheckUtc = DateTime.MinValue;
    private bool _checking;
    private AlertDialog? _dialog;
    private (Release Release, string Path)? _ready;
    private bool _installAfterSettings;
    private Intent? _confirm;

    /// <param name="asked">The student pressed "Check for updates", so always answer.</param>
    public async void Check(bool asked)
    {
        if (_checking) { if (asked) activity.Toast("Already checking for updates…"); return; }
        if (!asked && DateTime.UtcNow - _lastCheckUtc < CheckEvery) return;
        _checking = true;
        try
        {
            var release = await FindNewerAsync(attempts: asked ? 1 : 4);
            _lastCheckUtc = DateTime.UtcNow;
            if (release is null)
            {
                if (asked) activity.Toast("You have the latest version.");
                return;
            }
            if (asked) activity.Toast($"Downloading version {release.Version}…");
            var path = await Task.Run(() => DownloadAsync(release));
            _ready = (release, path);
            Offer();
        }
        catch (Exception ex)
        {
            // Being offline is normal. The next start tries again.
            Android.Util.Log.Warn("SENGEN", $"Update check failed: {ex.Message} {ex.InnerException?.Message}");
            if (asked) activity.Toast("Could not get the update. Check your connection and try again.");
        }
        finally
        {
            _checking = false;
        }
    }

    /// <summary>Back in the app: finish an install that waited for Android's permission, show an offer not yet seen, or check again.</summary>
    public void Resumed()
    {
        if (_confirm is { } confirm) { _confirm = null; activity.StartActivity(confirm); return; }
        if (_installAfterSettings)
        {
            _installAfterSettings = false;
            if (activity.PackageManager!.CanRequestPackageInstalls()) { Install(); return; }
        }
        if (_ready is { } ready && (ready.Release.Required || _dialog is null)) Offer();
        else Check(asked: false);
    }

    private static async Task<string> ReadReleasesAsync(int attempts)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                return await Http.GetStringAsync($"{AppInfo.ServerUrl}/api/student-app/releases", limit.Token);
            }
            // The phone's connection is often not ready in the first seconds after the app opens.
            catch (Exception ex) when (attempt < attempts && IsConnectionProblem(ex))
            {
                await Task.Delay(TimeSpan.FromSeconds(10 * attempt));
            }
        }
    }

    private async Task<Release?> FindNewerAsync(int attempts)
    {
        using var doc = JsonDocument.Parse(await ReadReleasesAsync(attempts));
        if (!doc.RootElement.TryGetProperty("latest", out var latest) || latest.ValueKind != JsonValueKind.Object) return null;
        var installed = AppInfo.Installed(activity).Build;
        var build = latest.GetProperty("build").GetInt64();
        if (build <= installed) return null;
        // Required if any release newer than the installed one is required, not only the last.
        var required = doc.RootElement.GetProperty("releases").EnumerateArray()
            .Any(r => r.GetProperty("build").GetInt64() > installed && r.GetProperty("required").GetBoolean());
        return new Release(
            latest.GetProperty("version").GetString()!,
            build,
            latest.GetProperty("sha256").GetString()!,
            required,
            string.Join("\n", latest.GetProperty("notes").EnumerateArray().Select(n => $"•  {n.GetString()}")));
    }

    private async Task<string> DownloadAsync(Release release)
    {
        var folder = System.IO.Path.Combine(activity.CacheDir!.AbsolutePath, "updates");
        Directory.CreateDirectory(folder);
        var path = System.IO.Path.Combine(folder, $"{release.Build}.apk");
        foreach (var old in Directory.GetFiles(folder).Where(f => f != path)) System.IO.File.Delete(old);
        if (System.IO.File.Exists(path) && IsGenuine(path, release)) return path;

        var partial = System.IO.Path.Combine(folder, "partial.apk");
        System.IO.File.Delete(partial);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ContinueDownloadAsync($"{AppInfo.ServerUrl}/api/student-app/releases/{release.Build}/download", partial);
                break;
            }
            // A weak connection often breaks off a file this size. Carry on from where it stopped.
            catch (Exception ex) when (attempt < 5 && IsConnectionProblem(ex))
            {
                Android.Util.Log.Warn("SENGEN", $"Download stopped (attempt {attempt}): {ex.Message} {ex.InnerException?.Message}");
                await Task.Delay(TimeSpan.FromSeconds(5 * attempt));
            }
        }
        if (!IsGenuine(partial, release))
        {
            System.IO.File.Delete(partial);
            throw new InvalidDataException("The downloaded update is damaged or is not this app.");
        }
        System.IO.File.Move(partial, path, overwrite: true);
        return path;
    }

    private static async Task ContinueDownloadAsync(string url, string partial)
    {
        await using var target = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.Write);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (target.Length > 0) request.Headers.Range = new(target.Length, null);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        // Everything had already arrived; the checksum decides whether it is good.
        if (response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable) return;
        response.EnsureSuccessStatusCode();
        if (response.StatusCode == System.Net.HttpStatusCode.PartialContent) target.Seek(0, SeekOrigin.End);
        else target.SetLength(0); // the server started over
        await response.Content.CopyToAsync(target);
    }

    private static bool IsConnectionProblem(Exception ex) =>
        ex is HttpRequestException or System.IO.IOException or Java.IO.IOException or System.OperationCanceledException;

    /// <summary>Complete, and really a newer SEN-GEN. Android itself also refuses a different signing key.</summary>
    private bool IsGenuine(string path, Release release)
    {
        using (var stream = System.IO.File.OpenRead(path))
        {
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
        }
        var info = activity.PackageManager!.GetPackageArchiveInfo(path, 0);
        return info is not null && info.PackageName == activity.PackageName && info.LongVersionCode == release.Build;
    }

    private void Offer()
    {
        if (_ready is not { } ready || !activity.IsInFront || _dialog?.IsShowing == true) return;
        var builder = new AlertDialog.Builder(activity);
        builder.SetTitle(ready.Release.Required ? $"Update needed: version {ready.Release.Version}" : $"Version {ready.Release.Version} is ready");
        builder.SetMessage($"{ready.Release.Notes}\n\nThe app closes to update. Open it again when it is done.");
        builder.SetCancelable(!ready.Release.Required);
        builder.SetPositiveButton("Update now", (_, _) => Install());
        if (ready.Release.Required) builder.SetNegativeButton("Close app", (_, _) => activity.Finish());
        else builder.SetNegativeButton("Later", (_, _) => { });
        _dialog = builder.Create();
        _dialog!.Show();
    }

    private void Install()
    {
        if (_ready is not { } ready) return;
        if (!activity.PackageManager!.CanRequestPackageInstalls())
        {
            var ask = new AlertDialog.Builder(activity);
            ask.SetTitle("Allow SEN-GEN to update itself");
            ask.SetMessage("Android asks for this once. On the next screen, turn on “Allow from this source”, then go back to SEN-GEN.");
            ask.SetCancelable(!ready.Release.Required);
            ask.SetPositiveButton("Open settings", (_, _) =>
            {
                _installAfterSettings = true;
                activity.StartActivity(new Intent(Settings.ActionManageUnknownAppSources, AUri.Parse($"package:{activity.PackageName}")));
            });
            _dialog = ask.Create();
            _dialog!.Show();
            return;
        }

        activity.Toast("Installing the update…");
        _ = Task.Run(() =>
        {
            try
            {
                var installer = activity.PackageManager.PackageInstaller;
                var options = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
                options.SetAppPackageName(activity.PackageName);
                // Android 12 and later can update without asking again.
                if (OperatingSystem.IsAndroidVersionAtLeast(31)) options.SetRequireUserAction((int)PackageInstallUserAction.NotRequired);
                var id = installer.CreateSession(options);
                using var session = installer.OpenSession(id);
                using (var target = session.OpenWrite("update.apk", 0, new FileInfo(ready.Path).Length))
                using (var source = System.IO.File.OpenRead(ready.Path))
                {
                    source.CopyTo(target);
                    session.Fsync(target);
                }
                var flags = PendingIntentFlags.UpdateCurrent;
                if (OperatingSystem.IsAndroidVersionAtLeast(31)) flags |= PendingIntentFlags.Mutable; // Android adds its answer to it
                var answer = new Intent(activity, typeof(InstallAnswer));
                session.Commit(PendingIntent.GetBroadcast(activity, id, answer, flags)!.IntentSender);
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("SENGEN", $"Install failed: {ex}");
                activity.Toast("The update could not be installed. Try again later.");
            }
        });
    }

    /// <summary>Android's answer about the install: ask the student to confirm, or say why it failed. Only <see cref="InstallAnswer"/> may call this.</summary>
    public void InstallAnswered(Intent intent)
    {
        var status = (PackageInstallStatus)intent.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
        switch (status)
        {
            case PackageInstallStatus.PendingUserAction:
#pragma warning disable CA1422 // the typed overload needs Android 13
                if (intent.GetParcelableExtra(Intent.ExtraIntent) is not Intent confirm) break;
                if (activity.IsInFront) activity.StartActivity(confirm);
                else _confirm = confirm; // Android only lets the window in front open another
#pragma warning restore CA1422
                break;
            case PackageInstallStatus.Success:
                break;
            case PackageInstallStatus.FailureAborted:
                if (_ready is { Release.Required: true }) Offer();
                break;
            default:
                Android.Util.Log.Error("SENGEN", $"Install refused: {status} {intent.GetStringExtra(PackageInstaller.ExtraStatusMessage)}");
                activity.Toast(status == PackageInstallStatus.FailureStorage
                    ? "There is not enough free space to update. Free some space and try again."
                    : "The update could not be installed. Download the app again from the SEN-GEN website.");
                break;
        }
    }
}
