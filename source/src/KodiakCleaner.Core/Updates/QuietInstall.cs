using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Updates;

/// <summary>
/// Install Right Away When Running as Administrator (Ted, 2026-12-14: "install updates automatically, turned off by default, and
/// without needing admin ... only if it starts and runs as admin"). An installer started by a copy that already runs as
/// administrator gets the same rights, so Windows asks nothing. With the switch on, a downloaded update installs without waiting
/// for Kodiak Cleaner to close, but only when no tool is running and the person isn't using the window: it is in the tray or
/// minimized, or nothing on the PC has been touched for <see cref="IdleMinutes"/> minutes. It then opens again the way it was.
/// A copy that isn't running as administrator keeps the old way: the update installs when it closes.
/// </summary>
public static class QuietInstall
{
    /// <summary>How long the PC must go untouched before an update installs while the window is open.</summary>
    public const int IdleMinutes = 10;

    /// <summary>How often a waiting update looks again whether now is a good time.</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(1);

    /// <summary>Whether this copy may install a downloaded update on its own: all three switches on, running as administrator,
    /// and a Supporter copy (updates inside the app are a Supporter perk, Ted 2026-12-25).</summary>
    public static bool Allowed(bool autoUpdate, bool autoInstall, bool installWhenAdmin, bool isAdministrator, InstallKind kind, bool isSupporter) =>
        autoUpdate && autoInstall && installWhenAdmin && isAdministrator && UpdatePerk.InstallsInApp(kind, isSupporter);

    /// <summary>Whether to install now: allowed, nothing running, and the window away (tray or minimized) or the PC idle long enough.</summary>
    public static bool InstallNow(bool allowed, bool toolsRunning, OpenMode window, TimeSpan idle) =>
        allowed && !toolsRunning && (window != OpenMode.Window || idle >= TimeSpan.FromMinutes(IdleMinutes));

    /// <summary>The switch that reopens Kodiak Cleaner the way it was: in the tray, minimized, or as a window.</summary>
    public static string ReopenSwitch(OpenMode window) => window switch
    {
        OpenMode.Tray => "--tray",
        OpenMode.Minimized => "--minimized",
        _ => "--window",
    };

    /// <summary>The tray notice the reopened copy shows.</summary>
    public static string UpdatedNotice(string appName, string version) => $"{appName} updated itself to {version}.";
}
