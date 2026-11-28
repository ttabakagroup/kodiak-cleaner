using System.Runtime.Versioning;
using KodiakCleaner.Core.RegistryTools;

namespace KodiakCleaner.Core.Cleaning;

/// <summary>
/// Deep Cleaning (Ted, 0.9.14 Beta): one preset that cleans the items on Ted's deep-clean list, cautions included, and then
/// fixes the registry with every check ticked (backed up first, as always). The Cleaner page's Deep Cleaning button and the
/// /deepcleaning switch both use it. The Downloads folder is only added when asked for (/downloads), because those are
/// the person's own files and aren't sent to the Recycle Bin.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DeepCleaning
{
    /// <summary>The command-line switch.</summary>
    public const string Switch = "/deepcleaning";

    /// <summary>The items, by id. An item that isn't on this PC (a browser or program that isn't installed) is simply skipped.</summary>
    public static readonly IReadOnlyList<string> Ids = new[]
    {
        // Windows
        "win.d3dcache", "win.deliveryopt", "win.dumps", "win.gameexplorer", "win.recent", "win.recyclebin", "win.systemtemp",
        "win.thumbcache", "win.update", "win.usertemp", "win.wer",
        // Browsers: every browser's Internet Cache, plus what Ted ticked for Chrome, Edge, Firefox and Brave
        "brave.cache", "brave.metrics", "chrome.cache", "chrome.cookies", "chrome.history", "chrome.metrics", "firefox.cache",
        "firefox.cookies", "floorp.cache", "helium.cache", "msedge.cache", "msedge.cookies", "msedge.history", "msedge.metrics",
        "mullvad.cache", "opera.cache", "operagx.cache", "vivaldi.cache", "waterfox.cache",
        // Programs
        "filezilla.cache", "filezilla.recent", "nvidia.installers", "onedrive.logs", "steam.cache", "steam.dumps", "steam.logs", "vlc.art",
        // Advanced Cleaning: files
        "adv.activesetup", "adv.apple", "adv.chkdsk", "adv.downloadedprograms", "adv.driverlogs", "adv.etl", "adv.foxit", "adv.iconcache",
        "adv.indexdat", "adv.inetcache", "adv.inetcookies", "adv.inethistory", "adv.installercache", "adv.livekernel", "adv.logs",
        "adv.mmc", "adv.mssearch", "adv.offlinepages", "adv.officepictures", "adv.prefetch", "adv.printqueue", "adv.rdpcache",
        "adv.servicetemp", "adv.sidebar", "adv.store.bingnews", "adv.store.snip", "adv.store.todo", "adv.storeapps", "adv.webcache", "adv.wmp",
        // Advanced Cleaning: Windows tasks and registry lists
        "task.7zip", "task.branchcache", "task.clipboard", "task.components", "task.dc.defender", "task.dc.filehistory", "task.dns",
        "task.fontcache", "task.hibernate", "task.ielastdownload", "task.muicache", "task.rdpmru", "task.regedit", "task.runmru",
        "task.shadows", "task.typedurls",
    };

    /// <summary>The Downloads folder items, added only with /downloads.</summary>
    public static bool IsDownloads(string id) => id.StartsWith("downloads.", StringComparison.Ordinal);

    /// <summary>The preset's items that are on this PC, in the catalog's order.</summary>
    public static IReadOnlyList<CleanTarget> Pick(IEnumerable<CleanTarget> catalog, bool withDownloads = false)
    {
        var wanted = Ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return catalog.Where(t => wanted.Contains(t.Id) || (withDownloads && IsDownloads(t.Id))).ToList();
    }

    /// <summary>Every registry check runs (the full list on the Registry page).</summary>
    public static IReadOnlyList<string> RegistryChecks => RegistryScanner.Categories;
}
