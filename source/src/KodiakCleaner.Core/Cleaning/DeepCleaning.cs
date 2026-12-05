using System.Runtime.Versioning;
using KodiakCleaner.Core.RegistryTools;

namespace KodiakCleaner.Core.Cleaning;

/// <summary>
/// Deep Cleaning (Ted, 0.9.14 Beta; every safe item since 0.9.23): one preset that cleans every Cleaner item that's safe to clean, cautions included, and then
/// fixes the registry with every check ticked (backed up first, as always). The Cleaner page's Deep Cleaning button and the
/// /deepcleaning switch both use it. The Downloads folder is only added when asked for (/downloads), because those are
/// the person's own files and aren't sent to the Recycle Bin.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DeepCleaning
{
    /// <summary>The command-line switch.</summary>
    public const string Switch = "/deepcleaning";

    /// <summary>Not a Cleaner item: every registry check at once, for /add: and /remove: (and the recommended list).</summary>
    public const string RegistryId = "registry";

    /// <summary>One registry check's ID (Ted, 0.9.23): "registry." and its name's letters, "Help Files" = registry.helpfiles.</summary>
    public static string RegistryIdFor(string category) =>
        RegistryId + "." + new string(category.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Every registry check's ID, A to Z by check name like the Registry page.</summary>
    public static IReadOnlyList<string> RegistryIds => RegistryScanner.Categories.Select(RegistryIdFor).ToList();

    /// <summary>The registry check names behind the registry IDs in <paramref name="ids"/> ("registry" = all of them).</summary>
    public static IReadOnlyList<string> RegistryCategoriesIn(IEnumerable<string> ids)
    {
        var set = Expand(ids);
        return RegistryScanner.Categories.Where(c => set.Contains(RegistryIdFor(c))).ToList();
    }

    /// <summary>The ids with "registry" replaced by every registry check's own ID.</summary>
    public static HashSet<string> Expand(IEnumerable<string> ids)
    {
        var set = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (set.Remove(RegistryId)) set.UnionWith(RegistryIds);
        return set;
    }

    /// <summary>
    /// The items, by id. An item that isn't on this PC (a browser or program that isn't installed) is simply skipped.
    /// Since 0.9.23 (Ted: "everything that can and should be cleaned") this is every Cleaner item except the ones in
    /// <see cref="LeftOut"/>, which cost the person something they'd want to keep. A test checks every catalog item is in one list or the other.
    /// </summary>
    public static readonly IReadOnlyList<string> Ids = new[]
    {
        // The registry (Ted, 0.9.23: an option like the items): every registry check, each fix backed up first.
        RegistryId,
        // Windows: every item
        "win.d3dcache", "win.deliveryopt", "win.desktoplinks", "win.dumps", "win.gameexplorer", "win.notifications", "win.recent",
        "win.recyclebin", "win.startmenulinks", "win.systemtemp", "win.thumbcache", "win.update", "win.usertemp", "win.wer", "win.widgets",
        // Browsers: caches, metrics, crash reports and history everywhere; cookies only where Ted chose them (Chrome, Edge, Firefox)
        "brave.cache", "brave.history", "brave.metrics", "chrome.cache", "chrome.cookies", "chrome.history", "chrome.metrics",
        "firefox.cache", "firefox.cookies", "firefox.crashreports", "floorp.cache", "floorp.crashreports", "helium.cache", "helium.history",
        "helium.metrics", "msedge.cache", "msedge.cookies", "msedge.history", "msedge.metrics", "mullvad.cache", "mullvad.crashreports",
        "opera.cache", "operagx.cache", "vivaldi.cache", "vivaldi.history", "vivaldi.metrics", "waterfox.cache", "waterfox.crashreports",
        // Browsers (0.9.23, Ted's screenshots): download history, last download folder and compacted databases everywhere, and
        // Firefox-family history row by row (bookmarks are kept)
        "brave.compact", "brave.downloads", "brave.lastdownload", "chrome.compact", "chrome.downloads", "chrome.lastdownload",
        "firefox.compact", "firefox.downloads", "firefox.history", "firefox.lastdownload", "floorp.compact", "floorp.downloads",
        "floorp.history", "floorp.lastdownload", "helium.compact", "helium.downloads", "helium.lastdownload", "msedge.compact",
        "msedge.downloads", "msedge.lastdownload", "mullvad.compact", "mullvad.downloads", "mullvad.history", "mullvad.lastdownload",
        "vivaldi.compact", "vivaldi.downloads", "vivaldi.lastdownload", "waterfox.compact", "waterfox.downloads", "waterfox.history",
        "waterfox.lastdownload",
        // Programs: caches, logs and installer leftovers
        "amd.installers", "anydesk.logs", "anydesk.thumbnails", "discord.cache", "discord.logs", "filezilla.cache", "filezilla.recent",
        "node.npmcache", "nvidia.installers", "onedrive.logs", "steam.cache", "steam.dumps", "steam.logs", "vlc.art", "whatsapp.cache",
        "zoom.cache", "zoom.logs",
        // Advanced Cleaning: files
        "adv.activesetup", "adv.apple", "adv.boxdrive", "adv.chkdsk", "adv.downloadedprograms", "adv.driverlogs", "adv.etl", "adv.foxit",
        "adv.gpucache", "adv.iconcache", "adv.iislogs", "adv.indexdat", "adv.inetcache", "adv.inetcookies", "adv.inethistory",
        "adv.installercache", "adv.livekernel", "adv.logs", "adv.mmc", "adv.mssearch", "adv.nextcloud", "adv.offlinepages",
        "adv.officepictures", "adv.oldprefetch", "adv.printqueue", "adv.rdpcache", "adv.servicetemp", "adv.sidebar", "adv.storeapps",
        "adv.store.bingnews", "adv.store.clipchamp", "adv.store.netflix", "adv.store.photos", "adv.store.snip", "adv.store.stickynotes",
        "adv.store.todo", "adv.store.whatsapp", "adv.vmware", "adv.webcache", "adv.webdav", "adv.whatsapplogs", "adv.wmp",
        // Advanced Cleaning: Windows' own cleanups (Storage Sense, then Disk Cleanup's handlers for what Storage Sense's run leaves),
        // other Windows tasks and registry history lists (each backed up to a .reg file first)
        "task.7zip", "task.branchcache", "task.clipboard", "task.components", "task.dc.defender", "task.dc.diagviewer", "task.dc.feedbackhub",
        "task.dc.filehistory", "task.dc.language", "task.dc.retaildemo", "task.dc.setup", "task.dc.setuplogs",
        "task.dc.updatecleanup", "task.dc.upgradelogs", "task.dc.wininstall", "task.dns",
        "task.explorermru", "task.fontcache", "task.hibernate", "task.ieforms", "task.ielastdownload", "task.menuorder", "task.muicache",
        "task.rdpmru", "task.regedit", "task.runmru", "task.shadows", "task.storagesense", "task.typedurls", "task.userassist",
    };

    /// <summary>
    /// What Deep Cleaning leaves out on purpose, and why. Each of these costs the person something they would want to keep
    /// (sign-ins, saved passwords, open tabs, settings, history they look things up in) or isn't cleaning at all.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> LeftOut = new Dictionary<string, string>
    {
        ["cookies"] = "Cookies in browsers other than Chrome, Edge and Firefox: they sign you out of every website.",
        ["session"] = "Browser Session: the tabs and windows a browser reopens are lost.",
        ["bookmarksbackup"] = "Bookmarks Backup: the browser's own way to bring back bookmarks you deleted by mistake.",
        ["siteprefs"] = "Site Preferences: every site's zoom, camera, microphone and notification choices are forgotten.",
        ["formdata"] = "Saved Form Information: saved addresses (and, in Chromium browsers, payment cards and search engines) are lost.",
        ["passwords"] = "Saved Passwords: you'd have to type or reset every password.",
        ["telegram.cache"] = "Telegram Cache Files: pictures and files from your chats, including secret chats that only live on this PC.",
        ["adv.prefetch"] = "Prefetch Data: Windows and programs start more slowly until Windows rebuilds it. Old Prefetch Data (programs not run for a while) is cleaned instead.",
        ["adv.jumplists"] = "Taskbar Jump Lists: files you pinned in them are removed.",
        ["adv.notepadpp"] = "Notepad++ Session: Notepad++ forgets the files you had open.",
        ["task.eventlogs"] = "Windows Event Viewer Logs: they're how you find out what went wrong.",
        ["task.shellbags"] = "Window Size and Location Cache: every folder goes back to the standard view.",
        ["task.envpath"] = "Environment Path: a program that expects a missing folder back can stop being found.",
        ["task.iepasswords"] = "Internet Explorer Saved Passwords: passwords.",
        ["task.netpasswords"] = "Network Passwords: shared folders and network drives ask for their password again.",
        ["task.netusage"] = "Network Data Usage: Settings' data and battery usage start again from zero.",
        ["task.traynotify"] = "Tray Notifications Cache: your choices of which icons show next to the clock go back to Windows' defaults.",
        ["whatsapp.storage"] = "WhatsApp Storage Files: WhatsApp signs out and anything only on this PC is lost.",
        ["task.compactos"] = "Compress System Installation: compresses Windows rather than cleaning it, and can slow older PCs.",
        ["downloads"] = "Downloads folder: your own files, not sent to the Recycle Bin. Only with /downloads.",
    };

    /// <summary>The <see cref="LeftOut"/> entry that covers an item: its full id, else the part after the program's name.</summary>
    public static string? LeftOutReason(string id)
    {
        if (Ids.Contains(id, StringComparer.OrdinalIgnoreCase)) return null; // Ted's own picks (Chrome, Edge and Firefox cookies)
        if (LeftOut.TryGetValue(id, out var why)) return why;
        if (IsDownloads(id)) return LeftOut["downloads"];
        var dot = id.IndexOf('.');
        return dot > 0 && LeftOut.TryGetValue(id[(dot + 1)..], out why) ? why : null;
    }

    /// <summary>The Downloads folder items, added only with /downloads.</summary>
    public static bool IsDownloads(string id) => id.StartsWith("downloads.", StringComparison.Ordinal);

    /// <summary>The person's Deep Cleaning ticks ([Deep Cleaning] Items), or the recommended list when they never saved any.</summary>
    public static HashSet<string> Chosen(IEnumerable<string>? saved) => Expand(saved ?? Ids);

    /// <summary>"Cookies in ...: they sign you out" gives "they sign you out" (the reason without the item's name).</summary>
    public static string ShortReason(string reason)
    {
        var cut = reason.IndexOf(": ", StringComparison.Ordinal);
        if (cut < 0) return reason;
        var rest = reason[(cut + 2)..];
        return rest.Length == 0 ? reason : char.ToUpperInvariant(rest[0]) + rest[1..];
    }

    /// <summary>
    /// What /deepcleaning cleans (Ted, 0.9.23): the person's Deep Cleaning ticks, or with /all every Cleaner item and every registry
    /// check; then /add: items are added and /remove: items taken out (remove wins). Each registry check has its own ID
    /// (<see cref="RegistryIdFor"/>), and "registry" stands for all of them. Downloads
    /// items only with /downloads (or named in /add:). Unknown ids in /add: or /remove: are returned so the caller can refuse the run.
    /// </summary>
    /// <summary>
    /// Item ids that were removed from the Cleaner: task.wipefree (Wipe Free Space, Ted 0.9.37: free-space wiping is Drive Wiper's job).
    /// /remove: accepts them quietly; /add: still reports them as unknown.
    /// </summary>
    public static readonly IReadOnlySet<string> Retired = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "task.wipefree" };

    public static (IReadOnlyList<CleanTarget> Items, IReadOnlyList<string> RegistryChecks, IReadOnlyList<string> Unknown) Resolve(
        IReadOnlyList<CleanTarget> catalog, IEnumerable<string>? saved, bool all, IEnumerable<string>? add, IEnumerable<string>? remove, bool withDownloads)
    {
        var known = catalog.Select(t => t.Id).Append(RegistryId).Concat(RegistryIds).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var adds = (add ?? Array.Empty<string>()).ToList();
        var removes = (remove ?? Array.Empty<string>()).ToList();
        // A retired id in /remove: is already gone, so it's ignored rather than refused (scripts written for older versions keep working).
        removes.RemoveAll(id => Retired.Contains(id));
        var unknown = adds.Concat(removes).Where(id => !known.Contains(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var wanted = all
            ? catalog.Where(t => !IsDownloads(t.Id)).Select(t => t.Id).Concat(RegistryIds).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : Chosen(saved);
        if (withDownloads) wanted.UnionWith(catalog.Where(t => IsDownloads(t.Id)).Select(t => t.Id));
        wanted.UnionWith(Expand(adds));
        wanted.ExceptWith(Expand(removes));
        return (catalog.Where(t => wanted.Contains(t.Id)).ToList(), RegistryCategoriesIn(wanted), unknown);
    }

    /// <summary>Splits "a,b, c" from /add: or /remove:.</summary>
    public static List<string> SplitIds(string? value) =>
        (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>The preset's items that are on this PC, in the catalog's order.</summary>
    public static IReadOnlyList<CleanTarget> Pick(IEnumerable<CleanTarget> catalog, bool withDownloads = false)
    {
        var wanted = Ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return catalog.Where(t => wanted.Contains(t.Id) || (withDownloads && IsDownloads(t.Id))).ToList();
    }

    /// <summary>Every registry check runs (the full list on the Registry page).</summary>
    public static IReadOnlyList<string> RegistryChecks => RegistryScanner.Categories;
}
