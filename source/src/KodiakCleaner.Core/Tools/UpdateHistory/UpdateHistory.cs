using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace KodiakCleaner.Core.Tools.UpdateHistory;

/// <summary>What happened to a program or to Windows.</summary>
public enum HistoryChange
{
    Installed,
    Updated,
    /// <summary>Windows Installer reconfigured it: a repair or a change of features.</summary>
    Changed,
    Removed,
}

/// <summary>What kind of thing changed. Programs are the ones in Windows' installed programs list.</summary>
public enum HistoryCategory { Program, StoreApp, WindowsUpdate }

/// <summary>Where a record came from.</summary>
public enum HistorySource
{
    /// <summary>The install date Windows lists for the program (one date, often the last update's).</summary>
    InstallDate,
    /// <summary>Windows Installer's entries in the Application event log (exact time and version).</summary>
    InstallerLog,
    /// <summary>Windows Update's own history.</summary>
    WindowsUpdate,
    /// <summary>Kodiak Cleaner's own check: the list of program versions compared with the one before.</summary>
    VersionCheck,
    /// <summary>Something Kodiak Cleaner did itself on the Programs page.</summary>
    KodiakCleaner,
    /// <summary>Kodiak Cleaner's own version, compared at each start (Ted, 2026-12-01): its own updates, from its activity log and settings.</summary>
    AppStart,
}

/// <summary>
/// One thing that happened to a program, Store app or Windows (Ted, 2026-12-01). <see cref="When"/> is local time. A record
/// from a version check only knows the change happened after the check before (<see cref="Since"/>) and by <see cref="When"/>.
/// </summary>
public sealed class HistoryEntry
{
    public string Id { get; set; } = "";
    public DateTime When { get; set; }
    /// <summary>For version checks: the check before, so the change happened between this and <see cref="When"/>.</summary>
    public DateTime? Since { get; set; }
    public HistoryChange Change { get; set; }
    public HistoryCategory Category { get; set; }
    public HistorySource Source { get; set; }
    public string Name { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string FromVersion { get; set; } = "";
    public string ToVersion { get; set; } = "";
    /// <summary>A KB number, Windows' error code or a note.</summary>
    public string Detail { get; set; } = "";
    /// <summary>The install or removal didn't finish (Windows Installer or Windows Update said so).</summary>
    public bool Failed { get; set; }

    /// <summary>The name with versions, editions and KB numbers taken out, so every record of one program groups together.</summary>
    [JsonIgnore] public string ProgramKey => UpdateHistoryText.ProgramKey(Name, Category);

    [JsonIgnore] public bool IsExact => Source is not (HistorySource.VersionCheck or HistorySource.AppStart);

    /// <summary>"Updated", "Installed"... as shown in the Change column.</summary>
    [JsonIgnore] public string ChangeText => (Failed ? "Failed: " : "") + Change switch
    {
        HistoryChange.Installed => "Installed",
        HistoryChange.Updated => "Updated",
        HistoryChange.Changed => "Repaired or Changed",
        HistoryChange.Removed => "Removed",
        _ => Change.ToString(),
    };

    /// <summary>"1.2 to 1.3", or the one version known.</summary>
    [JsonIgnore] public string VersionText =>
        FromVersion.Length > 0 && ToVersion.Length > 0 && FromVersion != ToVersion ? $"{FromVersion} to {ToVersion}"
        : ToVersion.Length > 0 ? ToVersion : FromVersion;

    [JsonIgnore] public string CategoryText => Category switch
    {
        HistoryCategory.Program => "Program",
        HistoryCategory.StoreApp => "Store App",
        HistoryCategory.WindowsUpdate => "Windows Update",
        _ => Category.ToString(),
    };

    [JsonIgnore] public string SourceText => Source switch
    {
        HistorySource.InstallDate => "Install Date in Windows",
        HistorySource.InstallerLog => "Windows Installer Log",
        HistorySource.WindowsUpdate => "Windows Update History",
        HistorySource.VersionCheck => "Kodiak Cleaner Version Check",
        HistorySource.KodiakCleaner => "Done in Kodiak Cleaner",
        HistorySource.AppStart => "Kodiak Cleaner's Own Start Record",
        _ => Source.ToString(),
    };

    public HistoryEntry Copy() => (HistoryEntry)MemberwiseClone();
}

/// <summary>A program or Store app as one version check saw it.</summary>
public sealed class SnapshotItem
{
    /// <summary>Stays the same while the program is installed: its uninstall entry (hive, view, key) or the Store package family and processor.</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string Version { get; set; } = "";
    public HistoryCategory Category { get; set; }
    /// <summary>The install date Windows lists (date only), used for the first history.</summary>
    public DateTime? InstallDate { get; set; }
}

/// <summary>Every program and Store app at one moment.</summary>
public sealed class ProgramSnapshot
{
    public DateTime Taken { get; set; }
    public List<SnapshotItem> Items { get; set; } = new();
}

/// <summary>Names, versions and Windows Update titles.</summary>
public static partial class UpdateHistoryText
{
    [GeneratedRegex(@"\((?=[^)]*\b(x64|x86|x32|amd64|arm64|64-bit|32-bit|64 bit|32 bit)\b)[^)]*\)", RegexOptions.IgnoreCase)]
    private static partial Regex Bitness();
    [GeneratedRegex(@"\bv?\d+(\.\d+)+[a-z0-9\-+]*\b", RegexOptions.IgnoreCase)]
    private static partial Regex VersionToken();
    [GeneratedRegex(@"\bKB\d{6,8}\b", RegexOptions.IgnoreCase)]
    private static partial Regex Kb();
    [GeneratedRegex(@"^\d{4}-\d{2}\s+")]
    private static partial Regex MonthPrefix();
    [GeneratedRegex(@"\(\s*Version\s+(?<v>[\d.]+)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionInParens();
    [GeneratedRegex(@"\((?<v>\d{4,6}\.\d+)\)")]
    private static partial Regex BuildInParens();
    [GeneratedRegex(@"^(?<n>.+?)\s+-\s+(?<v>\d+(\.\d+){1,4})$")]
    private static partial Regex DriverTitle();
    [GeneratedRegex(@"^(?<id>[0-9A-Z]{12})-(?<n>.+)$")]
    private static partial Regex StoreTitle();
    [GeneratedRegex(@"[\s\-–,:;]+$|^[\s\-–,:;]+")]
    private static partial Regex Ends();
    [GeneratedRegex(@"\(\s*\)")]
    private static partial Regex EmptyParens();
    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();
    [GeneratedRegex(@"\s+-(\s+-)+\s+")]
    private static partial Regex DoubleDash();

    /// <summary>
    /// The key that groups one program's records: lower case, without "(x64)"-style editions, version numbers and KB numbers.
    /// "7-Zip 24.08 (x64)" and "7-Zip 23.01 (x64 edition)" are both "7-zip".
    /// </summary>
    public static string ProgramKey(string name, HistoryCategory category = HistoryCategory.Program) =>
        (category == HistoryCategory.WindowsUpdate ? "wu:" : category == HistoryCategory.StoreApp ? "app:" : "") +
        Tidy(VersionToken().Replace(Kb().Replace(Bitness().Replace(name, " "), " "), " ")).ToLowerInvariant();

    /// <summary>
    /// A Windows Update title as a name, a version and a KB number: "2025-11 Cumulative Update for Windows 11 Version 24H2 for
    /// x64-based Systems (KB5068861) (26100.7171)" is "Cumulative Update for Windows 11 Version 24H2 for x64-based Systems",
    /// "26100.7171", "KB5068861". Drivers ("Intel - Display - 32.0.101.6078") keep their version too.
    /// </summary>
    public static (string Name, string Version, string Kb, HistoryCategory Category) ParseUpdateTitle(string title)
    {
        title = title.Trim();
        if (StoreTitle().Match(title) is { Success: true } store)
            return (store.Groups["n"].Value.Trim(), "", "", HistoryCategory.StoreApp);
        var kb = Kb().Match(title) is { Success: true } k ? k.Value.ToUpperInvariant() : "";
        string version = "";
        var name = title;
        if (VersionInParens().Match(name) is { Success: true } vp) { version = vp.Groups["v"].Value; name = name.Remove(vp.Index, vp.Length); }
        else if (BuildInParens().Match(name) is { Success: true } bp) { version = bp.Groups["v"].Value; name = name.Remove(bp.Index, bp.Length); }
        name = MonthPrefix().Replace(Kb().Replace(name, ""), "");
        name = Tidy(EmptyParens().Replace(name, ""));
        if (version.Length == 0 && DriverTitle().Match(name) is { Success: true } d)
        {
            version = d.Groups["v"].Value;
            name = Tidy(d.Groups["n"].Value);
        }
        return (name.Length > 0 ? name : title, version, kb, HistoryCategory.WindowsUpdate);
    }

    /// <summary>Microsoft Defender's definition updates arrive several times a day; the page hides them unless asked.</summary>
    public static bool IsDefinitionUpdate(HistoryEntry e) =>
        e.Category == HistoryCategory.WindowsUpdate &&
        (e.Name.Contains("Security Intelligence Update", StringComparison.OrdinalIgnoreCase) ||
         e.Name.Contains("Definition Update", StringComparison.OrdinalIgnoreCase) ||
         e.Name.Contains("Update for Microsoft Defender Antivirus antimalware platform", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A Store package's full name ("Microsoft.WindowsCalculator_11.2405.2.0_x64__8wekyb3d8bbwe") as its key (family and
    /// processor), name and version. Null for resource packages (language and scale pieces of an app), which aren't apps.
    /// </summary>
    public static (string Key, string Name, string Version)? ParsePackage(string fullName)
    {
        var parts = fullName.Split('_');
        if (parts.Length != 5 || parts[0].Length == 0) return null;
        if (parts[3].Length > 0) return null; // a resource package (split.scale-100, split.language-de)
        return ($"{parts[0]}_{parts[4]}|{parts[2]}".ToLowerInvariant(), parts[0], parts[1]);
    }

    /// <summary>A name to show for a Store package with no readable display name: "Microsoft.WindowsCalculator" is "Windows Calculator".</summary>
    public static string PackageName(string identity)
    {
        var last = identity.Contains('.') ? identity[(identity.LastIndexOf('.') + 1)..] : identity;
        if (last.Length == 0) return identity;
        var spaced = Regex.Replace(last, "(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
        return spaced.Trim();
    }

    private static string Tidy(string s) => DoubleDash().Replace(Spaces().Replace(Ends().Replace(Spaces().Replace(EmptyParens().Replace(s, " "), " ").Trim(), ""), " ").Trim(), " - ");
}

/// <summary>Reading the sources, comparing version lists and putting the records together for the page.</summary>
public static class UpdateHistoryReader
{
    /// <summary>Windows Installer's events in the Application log: 1033 installed, 1034 removed, 1035 reconfigured.</summary>
    public static readonly int[] InstallerEventIds = [1033, 1034, 1035];

    /// <summary>wevtutil arguments for every Windows Installer install, removal and reconfigure still in the Application log.</summary>
    public static string[] InstallerQueryArgs(int max = 5000) =>
        ["qe", "Application", "/q:*[System[Provider[@Name='MsiInstaller'] and (EventID=1033 or EventID=1034 or EventID=1035)]]",
         $"/c:{max}", "/rd:true", "/f:xml"];

    /// <summary>
    /// Windows Installer events (wevtutil's XML, events one after another) as records. Their data is the product name, version,
    /// language, status (0 when it worked) and maker.
    /// </summary>
    public static List<HistoryEntry> ParseInstallerEvents(string xml)
    {
        var list = new List<HistoryEntry>();
        XElement root;
        try { root = XElement.Parse("<Events>" + xml + "</Events>"); }
        catch (System.Xml.XmlException) { return list; }
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        foreach (var ev in root.Elements(ns + "Event"))
        {
            var system = ev.Element(ns + "System");
            if (!int.TryParse(system?.Element(ns + "EventID")?.Value, out var id) || !InstallerEventIds.Contains(id)) continue;
            var time = (string?)system?.Element(ns + "TimeCreated")?.Attribute("SystemTime");
            if (!DateTime.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc)) continue;
            var data = ev.Element(ns + "EventData")?.Elements(ns + "Data").Select(d => d.Value.Trim()).ToList() ?? new();
            if (data.Count < 2 || data[0].Length == 0) continue;
            var status = data.Count > 3 ? data[3] : "0";
            bool failed = status.Length > 0 && status != "0" && status != "3010" && status != "1641"; // 3010/1641: done, restart needed
            var when = DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
            list.Add(new HistoryEntry
            {
                Id = $"msi|{utc.Ticks}|{id}|{data[0]}|{data[1]}",
                When = when,
                Change = id switch { 1033 => HistoryChange.Installed, 1034 => HistoryChange.Removed, _ => HistoryChange.Changed },
                Category = HistoryCategory.Program,
                Source = HistorySource.InstallerLog,
                Name = data[0],
                Publisher = data.Count > 4 ? data[4] : "",
                ToVersion = id == 1034 ? "" : data[1],
                FromVersion = id == 1034 ? data[1] : "",
                Failed = failed,
                Detail = failed ? $"Windows Installer error {status}" : "",
            });
        }
        return list;
    }

    /// <summary>One Windows Update history entry, as Windows Update's own history lists it.</summary>
    public sealed record UpdateRecord(DateTime WhenUtc, string Title, int Operation, int ResultCode, int HResult);

    /// <summary>
    /// Windows Update history as records. Operation 1 installs, 2 uninstalls; result 2 succeeded, 3 succeeded with errors,
    /// 4 failed, 5 aborted (1 in progress is left out).
    /// </summary>
    public static List<HistoryEntry> FromWindowsUpdate(IEnumerable<UpdateRecord> records)
    {
        var list = new List<HistoryEntry>();
        foreach (var r in records)
        {
            if (string.IsNullOrWhiteSpace(r.Title) || r.ResultCode is 0 or 1) continue;
            var (name, version, kb, category) = UpdateHistoryText.ParseUpdateTitle(r.Title);
            bool failed = r.ResultCode is 4 or 5;
            var notes = new List<string>();
            if (kb.Length > 0) notes.Add(kb);
            if (failed) notes.Add(r.ResultCode == 5 ? "Stopped before it finished" : $"Error 0x{r.HResult:X8}");
            if (r.ResultCode == 3) notes.Add("Finished with errors");
            list.Add(new HistoryEntry
            {
                Id = $"wu|{r.WhenUtc.Ticks}|{r.Operation}|{r.Title}",
                When = DateTime.SpecifyKind(r.WhenUtc, DateTimeKind.Utc).ToLocalTime(),
                Change = r.Operation == 2 ? HistoryChange.Removed : category == HistoryCategory.StoreApp ? HistoryChange.Updated : HistoryChange.Installed,
                Category = category,
                Source = HistorySource.WindowsUpdate,
                Name = name,
                Publisher = category == HistoryCategory.WindowsUpdate ? "Microsoft" : "",
                ToVersion = r.Operation == 2 ? "" : version,
                FromVersion = r.Operation == 2 ? version : "",
                Detail = string.Join(", ", notes),
                Failed = failed,
            });
        }
        return list;
    }

    /// <summary>
    /// The first check has nothing to compare with, so it records each program's install date as Windows lists it (programs
    /// without one are only listed once they change).
    /// </summary>
    public static List<HistoryEntry> FirstHistory(ProgramSnapshot now) =>
        now.Items.Where(i => i.InstallDate is not null).Select(i => new HistoryEntry
        {
            Id = $"date|{i.Key}|{i.Version}",
            When = i.InstallDate!.Value.Date,
            Change = HistoryChange.Installed,
            Category = i.Category,
            Source = HistorySource.InstallDate,
            Name = i.Name,
            Publisher = i.Publisher,
            ToVersion = i.Version,
            Detail = "Date from Windows' programs list",
        }).ToList();

    /// <summary>
    /// What changed between two version checks: a key in both with another version was updated; a key only in the new list was
    /// installed, only in the old one removed. A removed and an installed program with the same name (a new installer that
    /// makes a new entry, as Windows Installer major updates do) count as one update.
    /// </summary>
    public static List<HistoryEntry> Compare(ProgramSnapshot before, ProgramSnapshot now)
    {
        var list = new List<HistoryEntry>();
        var old = before.Items.GroupBy(i => i.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var cur = now.Items.GroupBy(i => i.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        HistoryEntry Make(HistoryChange change, SnapshotItem item, string from, string to, string key) => new()
        {
            Id = $"check|{now.Taken.Ticks}|{change}|{key}",
            When = now.Taken,
            Since = before.Taken,
            Change = change,
            Category = item.Category,
            Source = HistorySource.VersionCheck,
            Name = item.Name,
            Publisher = item.Publisher,
            FromVersion = from,
            ToVersion = to,
        };

        foreach (var (key, item) in cur)
            if (old.TryGetValue(key, out var was) && !string.Equals(was.Version, item.Version, StringComparison.OrdinalIgnoreCase))
                list.Add(Make(HistoryChange.Updated, item, was.Version, item.Version, key));

        var gone = old.Where(kv => !cur.ContainsKey(kv.Key)).Select(kv => kv.Value).ToList();
        var added = cur.Where(kv => !old.ContainsKey(kv.Key)).Select(kv => kv.Value).ToList();
        foreach (var item in added.ToList())
        {
            var key = UpdateHistoryText.ProgramKey(item.Name, item.Category);
            var match = gone.FirstOrDefault(g => g.Category == item.Category && UpdateHistoryText.ProgramKey(g.Name, g.Category) == key);
            if (match is null) continue;
            gone.Remove(match);
            added.Remove(item);
            list.Add(string.Equals(match.Version, item.Version, StringComparison.OrdinalIgnoreCase)
                ? Make(HistoryChange.Changed, item, match.Version, item.Version, item.Key) // moved to a new entry, same version
                : Make(HistoryChange.Updated, item, match.Version, item.Version, item.Key));
        }
        list.AddRange(added.Select(i => Make(HistoryChange.Installed, i, "", i.Version, i.Key)));
        list.AddRange(gone.Select(i => Make(HistoryChange.Removed, i, i.Version, "", i.Key)));
        return list;
    }

    /// <summary>
    /// The records as the page shows them, newest first. A version check's record is left out when an exact record (Windows
    /// Installer, Windows Update, Kodiak Cleaner) shows the same change in its time span; the exact one gets the old version
    /// from it. An install date is left out when an exact record shows that version arriving. Kodiak Cleaner's own uninstall
    /// is folded into Windows Installer's removal of the same program within 30 minutes.
    /// </summary>
    public static List<HistoryEntry> ForDisplay(IEnumerable<HistoryEntry> all)
    {
        var entries = all.GroupBy(e => e.Id).Select(g => g.First().Copy()).ToList();
        var exact = entries.Where(e => e.IsExact && e.Source != HistorySource.InstallDate).ToList();
        var byKey = exact.ToLookup(e => e.ProgramKey);
        var drop = new HashSet<HistoryEntry>();

        static bool SameChange(HistoryEntry a, HistoryEntry b) =>
            a.Change == b.Change || (a.Change is HistoryChange.Installed or HistoryChange.Updated && b.Change is HistoryChange.Installed or HistoryChange.Updated);

        foreach (var check in entries.Where(e => !e.IsExact))
        {
            var from = (check.Since ?? check.When).AddMinutes(-5);
            var match = byKey[check.ProgramKey]
                .Where(x => !x.Failed && SameChange(x, check) && x.When >= from && x.When <= check.When.AddMinutes(5))
                .Where(x => check.Change == HistoryChange.Removed || x.ToVersion.Length == 0 || string.Equals(x.ToVersion, check.ToVersion, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.When).FirstOrDefault();
            if (match is null) continue;
            drop.Add(check);
            if (match.FromVersion.Length == 0 && check.FromVersion.Length > 0 && check.Change != HistoryChange.Removed)
            {
                match.FromVersion = check.FromVersion;
                if (match.Change == HistoryChange.Installed && check.Change == HistoryChange.Updated) match.Change = HistoryChange.Updated;
            }
        }

        // Kodiak Cleaner's own start record is closer than the version check that saw the same update: the check's goes.
        var starts = entries.Where(e => e.Source == HistorySource.AppStart && !drop.Contains(e)).ToLookup(e => e.ProgramKey);
        foreach (var check in entries.Where(e => e.Source == HistorySource.VersionCheck && !drop.Contains(e)))
            if (starts[check.ProgramKey].Any(x => x.Change == check.Change &&
                                                  string.Equals(x.ToVersion, check.ToVersion, StringComparison.OrdinalIgnoreCase) &&
                                                  x.When >= (check.Since ?? check.When).AddMinutes(-5) && (x.Since ?? x.When) <= check.When.AddMinutes(5)))
                drop.Add(check);

        foreach (var date in entries.Where(e => e.Source == HistorySource.InstallDate))
            if (byKey[date.ProgramKey].Concat(starts[date.ProgramKey]).Any(x => !x.Failed && x.Change is HistoryChange.Installed or HistoryChange.Updated &&
                                                string.Equals(x.ToVersion, date.ToVersion, StringComparison.OrdinalIgnoreCase)))
                drop.Add(date);

        foreach (var own in entries.Where(e => e.Source == HistorySource.KodiakCleaner && e.Change == HistoryChange.Removed))
        {
            var msi = byKey[own.ProgramKey].FirstOrDefault(x => x.Source == HistorySource.InstallerLog && x.Change == HistoryChange.Removed &&
                                                                 Math.Abs((x.When - own.When).TotalMinutes) <= 30);
            if (msi is null) continue;
            drop.Add(own);
            if (!msi.Detail.Contains(own.Detail, StringComparison.OrdinalIgnoreCase))
                msi.Detail = msi.Detail.Length > 0 ? $"{msi.Detail}; {own.Detail}" : own.Detail;
        }

        return entries.Where(e => !drop.Contains(e))
            .OrderByDescending(e => e.When).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The programs in the records, A to Z, each with its newest name and how many records it has.</summary>
    public static List<(string Key, string Name, HistoryCategory Category, int Count, DateTime Last)> Programs(IEnumerable<HistoryEntry> shown) =>
        shown.GroupBy(e => e.ProgramKey)
            .Select(g =>
            {
                var newest = g.OrderByDescending(e => e.When).First();
                return (g.Key, newest.Name, newest.Category, g.Count(), newest.When);
            })
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The records as CSV (Excel opens it), newest first.</summary>
    public static string ToCsv(IEnumerable<HistoryEntry> shown)
    {
        static string Q(string s) => s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("When,Between,Change,Type,Name,Publisher,From Version,To Version,Details,Source");
        foreach (var e in shown)
            sb.AppendLine(string.Join(",", new[]
            {
                e.When.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                e.Since?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "",
                e.ChangeText, e.CategoryText, e.Name, e.Publisher, e.FromVersion, e.ToVersion, e.Detail, e.SourceText,
            }.Select(Q)));
        return sb.ToString();
    }
}
