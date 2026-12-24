using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Cleaning;

/// <summary>A folder the person added under Settings › Cleaning › Your Own Folders › Also Clean, with an optional file pattern.</summary>
public sealed record OwnFolder(string Path, string Pattern = "*")
{
    public string ShownPattern => OwnFolders.IsAll(Pattern) ? "Every file" : Pattern;
}

/// <summary>
/// Your Own Folders (missing-settings audit, Ted 2026-12-19): folders the person adds to the Cleaner (Also Clean, each its own item in
/// the Your Own Folders group, ticked when added) and folders the Cleaner never deletes anything in (Never Clean, checked by
/// <see cref="FileCleaner.Analyze"/> for every item). Saved in <c>[Cleaning] AlsoClean</c> and <c>NeverClean</c>; the app sets the lists
/// at load and save, as with <see cref="CookieKeep"/>.
/// </summary>
public static class OwnFolders
{
    public const string Group = "Your Own Folders";
    public const string IdPrefix = "own.";

    public static IReadOnlyList<OwnFolder> AlsoClean { get; set; } = Array.Empty<OwnFolder>();
    public static IReadOnlyList<string> NeverClean { get; set; } = Array.Empty<string>();

    public static bool IsAll(string? pattern) => string.IsNullOrWhiteSpace(pattern) || pattern.Trim() is "*" or "*.*";

    /// <summary>The item id for a folder: stable for the same folder and pattern, so its tick is remembered.</summary>
    public static string Id(OwnFolder f)
    {
        var key = (Normalize(f.Path) + "|" + (IsAll(f.Pattern) ? "*" : f.Pattern.Trim())).ToLowerInvariant();
        uint h = 2166136261;
        foreach (var c in key) { h ^= c; h *= 16777619; }
        return IdPrefix + h.ToString("x8");
    }

    public static bool IsOwnId(string id) => id.StartsWith(IdPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>One Cleaner item per Also Clean folder, in the Your Own Folders group, A to Z by folder name.</summary>
    public static IEnumerable<CleanTarget> Targets() => AlsoClean
        .Where(f => Refusal(f.Path) is null && (!RunningAsAdmin || AdminRefusal(f.Path) is null))
        .OrderBy(f => Name(f), StringComparer.CurrentCultureIgnoreCase)
        .Select(f => new CleanTarget
        {
            Id = Id(f),
            Group = Group,
            Name = Name(f),
            Description = $"Every file in {Normalize(f.Path)} and its subfolders" + (IsAll(f.Pattern) ? "." : $" matching {f.Pattern.Trim()}.") +
                          " You added this folder under Settings > Cleaning > Your Own Folders.",
            EnabledByDefault = true,
            Rules = new[] { new CleanRule(Normalize(f.Path), IsAll(f.Pattern) ? "*" : f.Pattern.Trim()) },
        });

    public static string Name(OwnFolder f)
    {
        var name = System.IO.Path.GetFileName(Normalize(f.Path));
        if (name.Length == 0) name = Normalize(f.Path);
        return IsAll(f.Pattern) ? name : $"{name} ({f.Pattern.Trim()})";
    }

    /// <summary>True when <paramref name="path"/> is a Never Clean folder or inside one.</summary>
    public static bool IsProtected(string path) => IsProtected(path, NeverClean);

    public static bool IsProtected(string path, IReadOnlyList<string> neverClean)
    {
        if (neverClean.Count == 0) return false;
        foreach (var keep in neverClean)
        {
            if (string.IsNullOrWhiteSpace(keep)) continue;
            try
            {
                if (string.Equals(Normalize(path), Normalize(keep), StringComparison.OrdinalIgnoreCase) || PathSafety.IsInside(path, keep)) return true;
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
        return false;
    }

    /// <summary>
    /// Why a folder can't be added to Also Clean, or null when it can. A folder must be a full path at least two levels down
    /// (the Cleaner's own safety rule for deleting a whole tree), and never Windows, the program folders, the profile and its
    /// well-known folders themselves, or Kodiak Cleaner's own files and backups.
    /// </summary>
    public static string? Refusal(string? path, string? appFolder = null, string? dataFolder = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path) || path.Contains('%'))
            return "That isn't a full folder path.";
        string full;
        try { full = Normalize(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return "That isn't a full folder path."; }
        if (PathSafety.Depth(full) < 2)
            return "Pick a folder at least two levels down, such as C:\\Temp\\Old. A folder right below a drive is too close to everything else on it.";
        if (dataFolder is not null && (Same(full, dataFolder) || PathSafety.IsInside(full, dataFolder) || PathSafety.IsInside(dataFolder, full)))
            return "That folder holds Kodiak Cleaner's backups, logs and reports.";
        var why = Tools.FileShredder.Refusal(full, appFolder: appFolder);
        return why?.Replace("shredded", "cleaned", StringComparison.Ordinal).Replace("Use Drive Wiper.", "", StringComparison.Ordinal).Trim();
    }

    /// <summary>
    /// Set by the app: this copy runs as administrator. The settings file can be shared by everyone on the PC (an installed copy
    /// keeps it beside KodiakCleaner.exe, and every user may change it), so an Also Clean folder that someone without administrator
    /// rights added must not let an administrator's Cleaner delete files that person couldn't (audit 2026-12-24).
    /// </summary>
    public static bool RunningAsAdmin { get; set; }

    /// <summary>
    /// Why the Cleaner skips an Also Clean folder while it runs as administrator, or null: ProgramData (shared app data) and other
    /// people's profiles are left alone. The person's own profile and other folders still work.
    /// </summary>
    public static string? AdminRefusal(string? path, string? programData = null, string? usersFolder = null, string? ownProfile = null)
    {
        if (string.IsNullOrWhiteSpace(path)) return "That isn't a full folder path.";
        string full;
        try { full = Normalize(path); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return "That isn't a full folder path."; }
        programData ??= Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        ownProfile ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        usersFolder ??= string.IsNullOrEmpty(ownProfile) ? null : System.IO.Path.GetDirectoryName(Normalize(ownProfile));
        if (!string.IsNullOrEmpty(programData) && (Same(full, programData) || PathSafety.IsInside(full, programData)))
            return "Kodiak Cleaner is running as administrator, so it leaves ProgramData alone. Run it without administrator rights to clean this folder.";
        if (!string.IsNullOrEmpty(usersFolder) && PathSafety.IsInside(full, usersFolder) &&
            !(string.IsNullOrEmpty(ownProfile) || Same(full, ownProfile) || PathSafety.IsInside(full, ownProfile)))
            return "Kodiak Cleaner is running as administrator, so it leaves other people's folders alone. They can add this folder themselves.";
        return null;
    }

    /// <summary>Why a folder can't be added to Never Clean, or null. Any real full path works.</summary>
    public static string? NeverRefusal(string? path) =>
        string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path) || path.Contains('%') ? "That isn't a full folder path." : null;

    public static string Normalize(string path) => System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path.Trim().Trim('"')));

    private static bool Same(string a, string b) => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    // Saved as "path>pattern|path>pattern" ('|' and '>' can't be in a Windows path).
    public static string Format(IEnumerable<OwnFolder> folders) =>
        string.Join("|", folders.Select(f => IsAll(f.Pattern) ? f.Path : $"{f.Path}>{f.Pattern.Trim()}"));

    public static List<OwnFolder> Parse(string? text)
    {
        var list = new List<OwnFolder>();
        foreach (var part in (text ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var bits = part.Split('>', 2, StringSplitOptions.TrimEntries);
            if (bits[0].Length == 0) continue;
            var f = new OwnFolder(bits[0], bits.Length > 1 && bits[1].Length > 0 ? bits[1] : "*");
            if (!list.Any(o => Id(o) == Id(f))) list.Add(f);
        }
        return list;
    }

    public static string FormatPaths(IEnumerable<string> paths) => string.Join("|", paths);

    public static List<string> ParsePaths(string? text) =>
        (text ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
