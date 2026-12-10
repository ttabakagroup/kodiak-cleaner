namespace KodiakCleaner.Core.Updates;

/// <summary>What Check for Updates in the tray icon's menu does next (Ted, 2026-12-10: "an option that checks for and installs updates").</summary>
public enum TrayUpdateStep
{
    /// <summary>Ask the website, then download and install whatever it finds.</summary>
    CheckAndInstall,
    /// <summary>An update is already downloaded and checked: install it now.</summary>
    InstallNow,
    /// <summary>A check or download is already running; the item waits for it.</summary>
    Wait,
    /// <summary>The Microsoft Store copy: open the Store, which installs Kodiak Cleaner's updates.</summary>
    OpenStore,
}

/// <summary>
/// The tray menu's one-click update: one item that checks, downloads, checks the download and installs, then Kodiak Cleaner opens
/// again (Ted, 2026-12-10). Its label follows the update banner's stage, so the menu shows how far it has got.
/// </summary>
public static class TrayUpdate
{
    public const string CheckLabel = "Check for Updates";
    public const string InstallLabel = "Restart to Update";

    /// <summary>
    /// The heading of the pop-up by the clock that answers the tray menu's Check for Updates (Ted, 2026-12-10: "a pop-up appears with
    /// the green check mark"): good news says so outright, a problem says what failed, anything else is about the update.
    /// </summary>
    public static string ResultTitle(KodiakCleaner.Core.Util.NoticeKind kind) => kind switch
    {
        KodiakCleaner.Core.Util.NoticeKind.Good => "You're Up to Date",
        KodiakCleaner.Core.Util.NoticeKind.Warning => "Couldn't Update",
        _ => "Kodiak Cleaner Update",
    };

    public static TrayUpdateStep Step(UpdateStage stage, bool store) =>
        store ? TrayUpdateStep.OpenStore
        : stage switch
        {
            UpdateStage.Ready => TrayUpdateStep.InstallNow,
            UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Verifying => TrayUpdateStep.Wait,
            _ => TrayUpdateStep.CheckAndInstall,
        };

    /// <summary>The item's words: "Check for Updates", "Checking for Updates…", "Downloading Update (42%)…", "Restart to Update".</summary>
    public static string Label(UpdateStage stage, double progress, bool store) =>
        store ? CheckLabel
        : stage switch
        {
            UpdateStage.Checking => "Checking for Updates…",
            UpdateStage.Downloading => progress > 0 && progress < 1
                ? $"Downloading Update ({(int)Math.Clamp(Math.Floor(progress * 100), 0, 99)}%)…"
                : "Downloading Update…",
            UpdateStage.Verifying => "Checking the Download…",
            UpdateStage.Ready => InstallLabel,
            _ => CheckLabel,
        };

    /// <summary>Said by the clock when the download starts, so a restart a minute later isn't a surprise.</summary>
    public static string Downloading(string app, string version, string shortName) =>
        $"Downloading {app} {version}. When it's ready, {shortName} closes, installs it and opens again.";

    /// <summary>The update is downloaded but the person chose to keep something running.</summary>
    public static string Waiting(string app, string version, string shortName) =>
        $"{app} {version} is ready. It installs the next time you close {shortName}, or choose Restart to Update in the tray menu.";

}
