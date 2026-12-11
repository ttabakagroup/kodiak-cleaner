using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Updates;

/// <summary>What the update banner at the top of the window is showing (Ted, 2026-12-10).</summary>
public enum UpdateStage
{
    /// <summary>Nothing to show.</summary>
    None,
    /// <summary>Asking the website whether there's a new version (only a check the person started).</summary>
    Checking,
    /// <summary>A new version was found and isn't downloaded yet.</summary>
    Available,
    Downloading,
    /// <summary>The download is checked against its published SHA-256.</summary>
    Verifying,
    /// <summary>Downloaded and checked: Restart to Update installs it now, or it installs when Kodiak Cleaner closes.</summary>
    Ready,
    Failed,
    /// <summary>
    /// A check the person started is over and found nothing to install (Ted, 2026-12-11: the banner "briefly appears and then
    /// disappears"): the banner keeps the answer, "You have the latest version" with the green checkmark (or what went wrong),
    /// until Dismiss or the Notifications time.
    /// </summary>
    Checked,
}

/// <summary>
/// The update banner's words (Ted, 2026-12-10: "extend the existing banner system, used to indicate that an update is available,
/// to also display the current action, such as downloading, with a small progress bar at the top and the full text"). Every
/// stage says in full what is happening and what happens next; the banner's buttons say the rest (Download Update, Restart to
/// Update, Try Again, Dismiss).
/// </summary>
public static class UpdateBanner
{
    public static string Checking(string app) => $"Checking the {app} website for a new version…";

    public static string Available(string found, bool canInstall, string app) => canInstall
        ? $"{found} Click Download Update to get it now. It installs when you restart {app}."
        : $"{found} Download it from the {app} website.";

    /// <summary>"Downloading Kodiak Cleaner 0.9.61: 12.3 MB of 61.0 MB (20%)." When the size isn't known: how much so far.</summary>
    public static string Downloading(string app, string version, long done, long total)
    {
        var head = $"Downloading {app} {version}: ";
        if (total <= 0) return head + $"{ByteSize.Format(Math.Max(0, done))} so far.";
        return head + $"{ByteSize.Format(Math.Clamp(done, 0, total))} of {ByteSize.Format(total)} ({Percent(done, total)}%).";
    }

    /// <summary>Whole percent, 0 to 100 (100 only once it is all there).</summary>
    public static int Percent(long done, long total)
    {
        if (total <= 0) return 0;
        if (done >= total) return 100;
        return (int)Math.Clamp(Math.Floor(done * 100.0 / total), 0, 99);
    }

    public static string Verifying(string app, string version) =>
        $"Checking the {app} {version} download against its published checksum…";

    public static string Ready(string app, string shortName, string version, bool portable) =>
        $"{app} {version} is downloaded and checked. Click Restart to Update to install it now, or it installs the next time you close {shortName}, which then opens again." +
        (portable ? " Your settings and backups stay." : "");

    public static string Failed(string app, string version, string why) =>
        $"{app} {version} couldn't be downloaded: {why.Trim().TrimEnd('.')}. Click Try Again, or download it from the website.";

    /// <summary>
    /// Whether the banner shows at all: something to say, not dismissed, and not on Settings › Updates or About, where the Check
    /// for Updates button does the work and shows it (Ted, 2026-12-10: "the button should handle all the work").
    /// </summary>
    public static bool Shows(UpdateStage stage, bool dismissed, bool onUpdatePage) => stage != UpdateStage.None && !dismissed && !onUpdatePage;

    /// <summary>The Settings section with its own Check for Updates button (About, the other one, is a page of its own).</summary>
    public static bool IsUpdatePage(string? settingsSection) => settingsSection == "updates";

    /// <summary>Whether the banner shows its thin progress bar along its top edge.</summary>
    public static bool ShowsBar(UpdateStage stage) => stage is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Verifying;

    /// <summary>Whether that bar just moves (no percentage to show yet).</summary>
    public static bool BarMoves(UpdateStage stage, long total) =>
        stage is UpdateStage.Checking or UpdateStage.Verifying || (stage == UpdateStage.Downloading && total <= 0);
}
