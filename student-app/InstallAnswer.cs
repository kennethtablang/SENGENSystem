using Android.Content;

namespace SenGen.StudentApp;

/// <summary>
/// Receives Android's answer about an update being installed. It is not exported, so only Android and
/// this app can reach it: the answer can carry a screen to open, and the main window, which any app
/// may start, must never take that from someone else.
/// </summary>
[BroadcastReceiver(Name = "ph.sengen.student.InstallAnswer", Exported = false)]
public class InstallAnswer : BroadcastReceiver
{
    /// <summary>The open window's updater, if there is one.</summary>
    internal static Updater? Listener { get; set; }

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent is not null) Listener?.InstallAnswered(intent);
    }
}
