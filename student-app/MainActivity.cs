using System.Text.Json;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using PH.Sengen.Student;
using AFile = Java.IO.File;
using AUri = Android.Net.Uri;

namespace SenGen.StudentApp;

/// <summary>
/// The one screen: the SEN-GEN site in a web view, with what a browser tab would otherwise supply —
/// the camera and file picker, downloads, a no-connection page, the Back button and updates.
/// </summary>
[Activity(Name = "ph.sengen.student.MainActivity", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize
        | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.UiMode | ConfigChanges.Density,
    WindowSoftInputMode = SoftInput.AdjustResize)]
public class MainActivity : Activity
{
    private const int PickFileRequest = 1;
    private const int CameraRequest = 2;

    private FrameLayout _root = null!;
    private WebView? _web;
    private ProgressBar _progress = null!;
    private View _offline = null!;
    private Updater _updater = null!;
    private IValueCallback? _fileWanted;
    private (AFile File, AUri Uri)? _photo;

    internal bool IsInFront { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (savedInstanceState is null) PrivateFiles.Clear(this);
        _updater = new Updater(this);
        InstallAnswer.Listener = _updater;

        _root = new FrameLayout(this);
        _root.SetBackgroundResource(Resource.Color.sti_blue);
        _root.SetOnApplyWindowInsetsListener(new KeepClearOfBars());
        _progress = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal) { Max = 100 };
        _offline = BuildOfflineView();
        AddWebView();
        SetContentView(_root);
        _web!.LoadUrl($"{AppInfo.ServerUrl}/login"); // a signed-in student goes straight to the dashboard
    }

    private void AddWebView()
    {
        _root.RemoveAllViews();
        _web = new WebView(this);
        var settings = _web.Settings!;
        settings.JavaScriptEnabled = true;
        settings.DomStorageEnabled = true; // the sign-in and preferences live there
        settings.AllowFileAccess = false;
        settings.AllowContentAccess = false;
        settings.MixedContentMode = MixedContentHandling.NeverAllow;
        var (version, build) = AppInfo.Installed(this);
        // The server reads this to keep the app to student accounts.
        settings.UserAgentString += $" SENGENStudentApp/{version} (build {build})";
        _web.SetWebViewClient(new Pages(this));
        _web.SetWebChromeClient(new Chrome(this));
        _web.AddJavascriptInterface(new WebBridge(new BridgeHandler(this)), "SenGenApp");
        _web.Download += (_, e) => OpenOutside(e.Url);
        WebView.SetWebContentsDebuggingEnabled(AppInfo.IsTestBuild);

        _root.AddView(_web, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        _root.AddView(_offline, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        _root.AddView(_progress, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(4), GravityFlags.Top));
        _offline.Visibility = ViewStates.Gone;
    }

    private View BuildOfflineView()
    {
        var box = new LinearLayout(this) { Orientation = Orientation.Vertical, Clickable = true };
        box.SetGravity(GravityFlags.Center);
        box.SetBackgroundColor(Color.White);
        box.SetPadding(Dp(32), Dp(32), Dp(32), Dp(32));
        var logo = new ImageView(this);
        logo.SetImageResource(Resource.Drawable.ic_mark);
        box.AddView(logo, new LinearLayout.LayoutParams(Dp(140), Dp(140)));
        box.AddView(Text("Can’t reach SEN-GEN", 20, bold: true));
        box.AddView(Text("Check your internet connection, then try again. Your time in and time out are only recorded when you are connected.", 15, bold: false));
        var retry = new Button(this) { Text = "Try again" };
        retry.SetAllCaps(false);
        var gold = new Android.Graphics.Drawables.GradientDrawable();
        gold.SetColor(Color.ParseColor("#FFD700"));
        gold.SetCornerRadius(Dp(26));
        retry.Background = new Android.Graphics.Drawables.RippleDrawable(Android.Content.Res.ColorStateList.ValueOf(Color.ParseColor("#33003399")), gold, null);
        retry.SetTextColor(Color.ParseColor("#003399"));
        retry.SetTypeface(null, TypefaceStyle.Bold);
        retry.SetPadding(Dp(28), 0, Dp(28), 0);
        retry.StateListAnimator = null;
        retry.Click += (_, _) => { _offline.Visibility = ViewStates.Gone; _web?.Reload(); };
        box.AddView(retry, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(52)) { TopMargin = Dp(16) });
        return box;
    }

    private TextView Text(string text, float size, bool bold)
    {
        var view = new TextView(this) { Text = text, TextSize = size, Gravity = GravityFlags.Center };
        view.SetTextColor(Color.ParseColor("#003399"));
        if (bold) view.SetTypeface(null, TypefaceStyle.Bold);
        view.SetPadding(0, Dp(6), 0, Dp(6));
        return view;
    }

    private int Dp(int value) => (int)(value * Resources!.DisplayMetrics!.Density);

    protected override void OnResume()
    {
        base.OnResume();
        IsInFront = true;
        _web?.OnResume();
        _updater.Resumed();
    }

    protected override void OnPause()
    {
        IsInFront = false;
        _web?.OnPause();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        if (InstallAnswer.Listener == _updater) InstallAnswer.Listener = null;
        base.OnDestroy();
    }

#pragma warning disable CA1422, CS0672, CS0618 // the manifest keeps the classic Back button, which is this method
    public override void OnBackPressed()
    {
        if (_offline.Visibility != ViewStates.Visible && _web?.CanGoBack() == true) _web.GoBack();
        else base.OnBackPressed();
    }
#pragma warning restore CA1422, CS0672, CS0618

    internal void Toast(string message) =>
        RunOnUiThread(() => Android.Widget.Toast.MakeText(this, message, ToastLength.Long)!.Show());

    private void OpenOutside(string? url)
    {
        // Only ordinary links: a page must not be able to start other apps through other schemes.
        var uri = AUri.Parse(url ?? "");
        if (uri?.Scheme?.ToLowerInvariant() is not ("http" or "https" or "mailto" or "tel")) return;
        try { StartActivity(new Intent(Intent.ActionView, uri)); }
        catch (ActivityNotFoundException) { Toast("No app on this phone can open that link."); }
    }

    internal void OpenDocument(AUri uri, string type)
    {
        var view = new Intent(Intent.ActionView).SetDataAndType(uri, type).AddFlags(ActivityFlags.GrantReadUriPermission);
        try { StartActivity(view); }
        catch (ActivityNotFoundException) { Toast("No app on this phone can open this file."); }
    }

    // ------------------------------------------------------------------ choosing a file

    private void ChooseFile(IValueCallback wanted, string[] accepts)
    {
        AnswerFile(null);
        _fileWanted = wanted;
        var types = accepts.SelectMany(a => a.Split(',')).Select(a => a.Trim()).Where(a => a.Length > 0)
            .Select(a => a.StartsWith('.') ? MimeTypeMap.Singleton!.GetMimeTypeFromExtension(a[1..].ToLowerInvariant()) : a)
            .OfType<string>().Distinct().ToArray();
        var onlyPictures = types.Length > 0 && types.All(t => t.StartsWith("image/", StringComparison.Ordinal));
        var takesPhotos = types.Any(t => t.StartsWith("image/", StringComparison.Ordinal));
        if (!takesPhotos || !PackageManager!.HasSystemFeature(PackageManager.FeatureCameraAny)) { PickFile(types); return; }

        var choose = new AlertDialog.Builder(this);
        choose.SetItems(["Take a photo", onlyPictures ? "Choose a picture" : "Choose a file"],
            (_, e) => { if (e.Which == 0) TakePhoto(); else PickFile(types); });
        choose.SetOnCancelListener(new WhenCancelled(() => AnswerFile(null)));
        choose.Show();
    }

    private void PickFile(string[] types)
    {
        var pick = new Intent(Intent.ActionGetContent).AddCategory(Intent.CategoryOpenable).SetType(types.Length == 1 ? types[0] : "*/*");
        if (types.Length > 1) pick.PutExtra(Intent.ExtraMimeTypes, types);
        Launch(pick, PickFileRequest, "No app on this phone can choose a file.");
    }

    private void TakePhoto()
    {
        _photo = PrivateFiles.Create(this, $"photo-{DateTime.Now:yyyyMMdd-HHmmss}.jpg");
        var take = new Intent(MediaStore.ActionImageCapture)
            .PutExtra(MediaStore.ExtraOutput, _photo.Value.Uri)
            .AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
        take.ClipData = ClipData.NewRawUri("photo", _photo.Value.Uri);
        Launch(take, CameraRequest, "No camera app was found on this phone.");
    }

    private void Launch(Intent intent, int request, string ifMissing)
    {
        try { StartActivityForResult(intent, request); }
        catch (ActivityNotFoundException) { Toast(ifMissing); AnswerFile(null); }
    }

    protected override async void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == PickFileRequest)
        {
            AnswerFile(resultCode == Result.Ok ? data?.Data : null);
        }
        else if (requestCode == CameraRequest)
        {
            if (resultCode != Result.Ok || _photo is not { } photo || photo.File.Length() == 0) { AnswerFile(null); return; }
            try { await Task.Run(() => Photos.Shrink(photo.File)); }
            catch (Exception ex) { Android.Util.Log.Warn("SENGEN", $"Photo kept as taken: {ex.Message}"); }
            AnswerFile(photo.Uri);
        }
    }

    /// <summary>The page waits for an answer every time, also for "nothing chosen".</summary>
    private void AnswerFile(AUri? uri)
    {
        var wanted = _fileWanted;
        _fileWanted = null;
        if (wanted is null) return;
        if (uri is null) { wanted.OnReceiveValue(null); return; }
        var answer = Java.Lang.Reflect.Array.NewInstance(Java.Lang.Class.FromType(typeof(AUri)), 1)!;
        Java.Lang.Reflect.Array.Set(answer, 0, uri);
        wanted.OnReceiveValue(answer);
    }

    // ------------------------------------------------------------------ helpers the web view calls

    private sealed class Pages(MainActivity activity) : WebViewClient
    {
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
        {
            var url = request?.Url?.ToString();
            if (AppInfo.IsOurs(url)) return false;
            activity.OpenOutside(url);
            return true;
        }

        public override void OnPageStarted(WebView? view, string? url, Bitmap? favicon) => activity._progress.Visibility = ViewStates.Visible;

        public override void OnPageFinished(WebView? view, string? url) => activity._progress.Visibility = ViewStates.Gone;

        public override void OnReceivedError(WebView? view, IWebResourceRequest? request, WebResourceError? error)
        {
            if (request?.IsForMainFrame == true) activity._offline.Visibility = ViewStates.Visible;
        }

        public override void OnReceivedSslError(WebView? view, SslErrorHandler? handler, Android.Net.Http.SslError? error)
        {
            // Never continue past a bad certificate: the page asks for a password.
            handler?.Cancel();
            activity._offline.Visibility = ViewStates.Visible;
        }

        public override bool OnRenderProcessGone(WebView? view, RenderProcessGoneDetail? detail)
        {
            // Android can end the page to free memory. Start it again instead of closing the app.
            activity._root.RemoveAllViews();
            activity._web?.Destroy();
            activity.AddWebView();
            activity._web!.LoadUrl($"{AppInfo.ServerUrl}/login");
            return true;
        }
    }

    private sealed class Chrome(MainActivity activity) : WebChromeClient
    {
        public override void OnProgressChanged(WebView? view, int newProgress) => activity._progress.Progress = newProgress;

        public override bool OnShowFileChooser(WebView? webView, IValueCallback? filePathCallback, FileChooserParams? fileChooserParams)
        {
            if (filePathCallback is null) return false;
            activity.ChooseFile(filePathCallback, fileChooserParams?.GetAcceptTypes() ?? []);
            return true;
        }
    }

    /// <summary>Answers window.SenGenApp.call(method, argument). Runs on a background thread.</summary>
    private sealed class BridgeHandler(MainActivity activity) : Java.Lang.Object, WebBridge.IHandler
    {
        private readonly PageFiles _files = new(activity);

        public string? OnCall(string? method, string? argument)
        {
            try
            {
                switch (method)
                {
                    case "info":
                        var (version, build) = AppInfo.Installed(activity);
                        return $"{{\"version\":\"{JsonEncodedText.Encode(version)}\",\"build\":{build}}}";
                    case "checkForUpdates":
                        activity.RunOnUiThread(() => activity._updater.Check(asked: true));
                        return "ok";
                    case "fileStart": return _files.Start(argument ?? "{}");
                    case "fileChunk": return _files.Chunk(argument ?? "");
                    case "fileEnd": return _files.End(argument ?? "");
                    default: return "unknown";
                }
            }
            catch (Exception ex)
            {
                Android.Util.Log.Error("SENGEN", $"{method} failed: {ex}");
                return "error";
            }
        }
    }

    /// <summary>Keeps pages clear of the status bar, the navigation bar and the keyboard.</summary>
    private sealed class KeepClearOfBars : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var bars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
                v.SetPadding(bars.Left, bars.Top, bars.Right, bars.Bottom);
                return WindowInsets.Consumed;
            }
#pragma warning disable CA1422, CS0618
            v.SetPadding(insets.SystemWindowInsetLeft, insets.SystemWindowInsetTop, insets.SystemWindowInsetRight, insets.SystemWindowInsetBottom);
            return insets.ConsumeSystemWindowInsets()!;
#pragma warning restore CA1422, CS0618
        }
    }

    private sealed class WhenCancelled(Action action) : Java.Lang.Object, IDialogInterfaceOnCancelListener
    {
        public void OnCancel(IDialogInterface? dialog) => action();
    }
}
