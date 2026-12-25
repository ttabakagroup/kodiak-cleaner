using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Updates;

/// <summary>
/// Updates inside the app are a Supporter perk (Ted, 2026-12-25: "removing the auto-update functionality unless you're a
/// supporter"; card answer "Limit all in-app updates"). Every copy can still check the website and is told when a new version is
/// out; only a Supporter copy downloads and installs it itself (by hand, automatically, on a schedule or right away as
/// administrator). Free copies download each new version from the website. Store copies are updated by their store either way.
/// The saved switches are kept as they are, so they work again as soon as a Supporter code is entered.
/// </summary>
public static class UpdatePerk
{
    /// <summary>Whether this copy may download and install website updates itself.</summary>
    public static bool InstallsInApp(InstallKind kind, bool isSupporter) => InstallKinds.InstallsUpdates(kind) && isSupporter;

    /// <summary>Whether the reason a copy can't install an update is only that it has no Supporter code.</summary>
    public static bool NeedsSupporter(InstallKind kind, bool isSupporter) => InstallKinds.InstallsUpdates(kind) && !isSupporter;

    /// <summary>The chip beside the switches a free copy can't use.</summary>
    public const string Chip = "Supporter Perk";

    /// <summary>Under Settings › Updates' install switches in a free copy.</summary>
    public static string FreeNote(string app) =>
        $"Updates that download and install inside {app} come with a Supporter code. Without one, {app} still checks and tells you when a new version is out, and you download it from the website.";

    /// <summary>What a free copy says when a check finds a new version.</summary>
    public static string FreeAvailable(string found, string app) => $"{found} Download it from the {app} website.";

    /// <summary>
    /// The one-time notice for a free copy whose saved settings had updates installing themselves before this change, so the
    /// person isn't left waiting for an update that never comes.
    /// </summary>
    public static bool ShowChangeNotice(InstallKind kind, bool isSupporter, bool alreadyShown, bool autoInstall, bool scheduledInstall, bool installWhenAdmin) =>
        !alreadyShown && NeedsSupporter(kind, isSupporter) && (autoInstall || scheduledInstall || installWhenAdmin);

    public static string ChangeNotice(string app) =>
        $"Updates that install themselves are now a Supporter perk. {app} still checks and tells you when a new version is out; download it from the website, or enter a Supporter code in Settings › Supporter to have it install for you again.";
}
