using Microsoft.Win32;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// One step of Windows Update Repair (Ted's audit, 2026-12-16). Steps run in the order of <see cref="WindowsUpdateRepair.Steps"/>
/// (services stop first and start again last), never A to Z.
/// </summary>
/// <param name="Key">Stable name, also the command line's /steps: word.</param>
/// <param name="Recommended">Ticked out of the box: Repair Windows Update runs these.</param>
/// <param name="Caution">Said before it runs; "" for none.</param>
public sealed record UpdateRepairStep(string Key, string Title, string Explain, bool Recommended, string Caution);

/// <summary>One of the services Windows Update needs, and whether it's running.</summary>
public sealed record UpdateServiceInfo(string Name, string Title, string State)
{
    public bool IsRunning => State.Equals("Running", StringComparison.OrdinalIgnoreCase);
}

/// <summary>What the page shows before anything changes: the services, the download cache and whether Windows waits for a restart.</summary>
public sealed record WindowsUpdateStatus(IReadOnlyList<UpdateServiceInfo> Services, long CacheBytes, long OldCopyBytes, bool RestartPending);

/// <summary>
/// Windows Update Repair: Windows' usual fix for updates that won't download or install. The update services are stopped, the
/// download cache (SoftwareDistribution) and the signature store (catroot2) are renamed to "*.kodiak-old" so Windows makes fresh
/// ones, and the services start again. Nothing is deleted: Remove Old Copies deletes the renamed folders later, and a repair removes
/// the copies from the repair before it. Advanced can also run DISM's image repair.
/// </summary>
public static class WindowsUpdateRepair
{
    /// <summary>The folder name a renamed cache gets.</summary>
    public const string OldSuffix = ".kodiak-old";

    /// <summary>The services Windows Update uses, stopped in this order and started in reverse.</summary>
    public static readonly IReadOnlyList<(string Name, string Title)> Services =
    [
        ("usosvc", "Update Orchestrator"), // first: it starts Windows Update again
        ("wuauserv", "Windows Update"),
        ("bits", "Background Intelligent Transfer"),
        ("cryptsvc", "Cryptographic Services"),
        ("msiserver", "Windows Installer"),
    ];

    /// <summary>Every step, in the order they run.</summary>
    public static readonly IReadOnlyList<UpdateRepairStep> Steps =
    [
        new("stop", "Stop the Update Services",
            "Stops Update Orchestrator, Windows Update, Background Intelligent Transfer, Cryptographic Services and Windows Installer so their files can be moved.",
            Recommended: true, ""),
        new("cache", "Clear the Download Cache",
            "Renames the folder Windows Update downloads into (SoftwareDistribution), so Windows starts it again empty. A broken or half-finished download is the usual cause of a stuck update.",
            Recommended: true, "Update History in Windows Settings starts empty again; Kodiak Cleaner's Update History keeps its own list."),
        new("catroot", "Reset the Signature Store",
            "Renames the folder where Windows keeps the signatures it checks updates against (catroot2), so Windows builds it again.",
            Recommended: true, ""),
        new("uso", "Reset the Update Schedule",
            "Clears the list Windows' Update Orchestrator keeps of updates it found and planned (UpdateStore), so it looks again from scratch. For updates that stay listed or keep failing the same way.",
            Recommended: true, ""),
        new("start", "Start the Update Services",
            "Starts the services again and has Windows read its update settings afresh, so Windows Update can check for updates straight away.",
            Recommended: true, ""),
        new("dism", "Repair the Windows Image",
            "Runs Windows' own DISM repair, which compares Windows' files with fresh copies and fixes damaged ones. For updates that still fail after the steps above.",
            Recommended: false, "Takes 10 to 30 minutes and may download repair files from Windows Update."),
    ];

    /// <summary>The steps one click runs.</summary>
    public static IEnumerable<UpdateRepairStep> Recommended => Steps.Where(s => s.Recommended);

    /// <summary>
    /// The steps for these keys, in running order (unknown keys left out). A step that moves a folder needs the services stopped
    /// and started around it, so those two are added when one of those steps is asked for.
    /// </summary>
    public static IReadOnlyList<UpdateRepairStep> Plan(IEnumerable<string> keys)
    {
        var set = keys.Select(k => k.Trim().ToLowerInvariant()).ToHashSet();
        if (set.Any(NeedsServicesStopped)) { set.Add("stop"); set.Add("start"); }
        return Steps.Where(s => set.Contains(s.Key)).ToList();
    }

    /// <summary>The steps that touch files the services hold open.</summary>
    public static bool NeedsServicesStopped(string key) => key is "cache" or "catroot" or "uso";

    /// <summary>The Update Orchestrator's own list of updates (C:\ProgramData\USOPrivate\UpdateStore).</summary>
    public static string UpdateStore(string programData) => Path.Combine(programData, "USOPrivate", "UpdateStore");

    /// <summary>
    /// Empties the orchestrator's store (Ted's script, 2026-12-16). Administrators may delete its files but not rename the folder, so the
    /// files are copied to Windows\UpdateStore.kodiak-old first. Returns null when it worked, else why not.
    /// </summary>
    public static string? ClearUpdateStore(string store, string windowsDir)
    {
        if (!Directory.Exists(store)) return null;
        try
        {
            var files = Directory.GetFiles(store);
            if (files.Length == 0) return null;
            var old = UpdateStoreCopy(windowsDir);
            if (Directory.Exists(old)) Directory.Delete(old, recursive: true);
            Directory.CreateDirectory(old);
            foreach (var f in files) File.Copy(f, Path.Combine(old, Path.GetFileName(f)));
            foreach (var f in files) File.Delete(f);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }

    private static string UpdateStoreCopy(string windowsDir) => Path.Combine(windowsDir, "UpdateStore" + OldSuffix);

    /// <summary>The ticked set's name on the Repair button (Ted, 2026-12-16).</summary>
    public static string SetName(IEnumerable<string> keys) =>
        Util.TickedSet.Name(Plan(keys).Select(s => s.Key).ToList(), Steps.Select(s => s.Key).ToList(), Recommended.Select(s => s.Key));

    /// <summary>The Repair button's tooltip.</summary>
    public static string SetTip(IEnumerable<string> keys)
    {
        var list = keys.ToList();
        return Util.TickedSet.Tip(SetName(list), "Makes a restore point", Plan(list).Select(s => s.Title).ToList());
    }

    /// <summary>The download cache folder (C:\Windows\SoftwareDistribution).</summary>
    public static string CacheFolder(string windowsDir) => Path.Combine(windowsDir, "SoftwareDistribution");

    /// <summary>The signature store folder (C:\Windows\System32\catroot2).</summary>
    public static string CatrootFolder(string windowsDir) => Path.Combine(windowsDir, "System32", "catroot2");

    /// <summary>The folder a step renames, or null for a step that moves nothing.</summary>
    public static string? FolderFor(string key, string windowsDir) => key switch
    {
        "cache" => CacheFolder(windowsDir),
        "catroot" => CatrootFolder(windowsDir),
        _ => null,
    };

    /// <summary>
    /// Renames <paramref name="folder"/> to "folder.kodiak-old" after deleting the copy an earlier repair left. A folder that
    /// isn't there is nothing to do. Returns null when it worked, else why not.
    /// </summary>
    public static string? MoveAside(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        var old = folder + OldSuffix;
        try
        {
            if (Directory.Exists(old)) Directory.Delete(old, recursive: true);
            Directory.Move(folder, old);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e is UnauthorizedAccessException
                ? "Windows didn't allow it (run Kodiak Cleaner as administrator)."
                : "A program is still using it: " + e.Message;
        }
    }

    /// <summary>The copies earlier repairs left, where they are.</summary>
    public static IEnumerable<string> OldCopies(string windowsDir) =>
        new[] { CacheFolder(windowsDir) + OldSuffix, CatrootFolder(windowsDir) + OldSuffix, UpdateStoreCopy(windowsDir) }.Where(Directory.Exists);

    /// <summary>Deletes the copies earlier repairs left. Returns the bytes freed and what couldn't be deleted.</summary>
    public static (long Freed, List<string> Problems) RemoveOldCopies(string windowsDir)
    {
        long freed = 0;
        var problems = new List<string>();
        foreach (var dir in OldCopies(windowsDir).ToList())
        {
            var size = FolderSize.Of(dir);
            try
            {
                Directory.Delete(dir, recursive: true);
                freed += size;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                problems.Add($"{Path.GetFileName(dir)}: {e.Message}");
            }
        }
        return (freed, problems);
    }

    /// <summary>"Running", "Stopped", "Starting"... from <c>sc query</c>'s state word; "Not Found" when the service isn't there.</summary>
    public static string StateText(string scState) => scState.ToUpperInvariant() switch
    {
        "RUNNING" => "Running",
        "STOPPED" => "Stopped",
        "START_PENDING" => "Starting",
        "STOP_PENDING" => "Stopping",
        "PAUSED" => "Paused",
        "" => "Not Found",
        _ => scState,
    };

    /// <summary>net.exe's arguments to stop or start a service (net waits until it has, unlike sc.exe).</summary>
    public static string[] NetArgs(string verb, string service) => verb == "stop" ? ["stop", service, "/y"] : ["start", service];

    /// <summary>
    /// Whether net.exe left the service where it was asked to be: exit code 0, or net's own "is not started" (3521) for stop and
    /// "has already been started" (2182) for start.
    /// </summary>
    public static bool NetDone(int exitCode, IEnumerable<string> lines, string verb)
    {
        if (exitCode == 0) return true;
        var text = string.Join(" ", lines);
        return verb == "stop"
            ? text.Contains("3521", StringComparison.Ordinal) || text.Contains("is not started", StringComparison.OrdinalIgnoreCase)
            : text.Contains("2182", StringComparison.Ordinal) || text.Contains("already been started", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Windows waits for a restart to finish installing updates (Windows Update's or the component store's own flag).</summary>
    public static bool RestartPending()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var wu = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            using var cbs = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            return wu is not null || cbs is not null;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    /// <summary>A one-line verdict on the status, said before anything changes.</summary>
    public static string Summary(WindowsUpdateStatus s)
    {
        var parts = new List<string>();
        var stopped = s.Services.Where(v => v.Name is "wuauserv" or "bits" && !v.IsRunning).ToList();
        parts.Add($"The download cache holds {ByteSize.Format(s.CacheBytes)}.");
        if (s.RestartPending) parts.Add("Windows is waiting for a restart to finish installing updates: restart first, then try Windows Update again.");
        if (s.OldCopyBytes > 0) parts.Add($"An earlier repair left {ByteSize.Format(s.OldCopyBytes)} of old copies (Advanced, Remove Old Copies).");
        parts.Add(s.RestartPending
            ? "If updates still fail after the restart, Repair Windows Update clears the cache and resets the services."
            : "If updates won't download or install, Repair Windows Update clears the cache and resets the services.");
        if (stopped.Count == 2) parts.Insert(1, "The update services aren't running right now, which is normal until Windows checks for updates.");
        return string.Join(" ", parts);
    }

    /// <summary>The report's lines for the status.</summary>
    public static IEnumerable<string> StatusLines(WindowsUpdateStatus s)
    {
        yield return "Services";
        foreach (var v in s.Services) yield return $"  {v.Title} ({v.Name}): {v.State}";
        yield return "";
        yield return "Download cache: " + ByteSize.Format(s.CacheBytes);
        yield return "Old copies from earlier repairs: " + ByteSize.Format(s.OldCopyBytes);
        yield return "Waiting for a restart: " + (s.RestartPending ? "Yes" : "No");
        yield return "";
    }
}
