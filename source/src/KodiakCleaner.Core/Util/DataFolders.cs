namespace KodiakCleaner.Core.Util;

/// <summary>
/// Where Kodiak Cleaner keeps the files it makes (Ted, 0.8.36). An installed copy uses Documents\Kodiak Cleaner, so nothing
/// it writes needs administrator rights or special permissions in Program Files; a portable copy keeps them beside
/// KodiakCleaner.exe. Each kind of backup has its own folder:
/// <code>
/// Kodiak Cleaner\
///   Backups\Big Cleanings\     a ZIP of the files a big cleaning removes, when Big Cleaning Safeguard backs up first (kept 7 days)
///   Backups\Drivers\           driver packages exported before Driver Cleaner removes them
///   Backups\Event Logs\        Windows event logs saved before they are cleared
///   Backups\Guards\            what Guard My Choices remembers: privacy switches you chose, the hosts file, browser pages
///   Backups\Hosts File\        a copy of the hosts file before the Hosts File tab saves a change
///   Backups\Mass Rename\       the last rename, so Undo Last Rename can put the old names back
///   Backups\Programs History\  what the Programs page removed, and how to put it back
///   Backups\Registry\          a .reg file before every registry change (double-click to undo)
///   Backups\Scheduled Tasks\   task XML saved before a scheduled task is deleted or replaced
///   Backups\Settings\          Back Up Settings copies of KodiakCleaner.ini and both histories
///   Backups\Startup History\   startup entries seen and removed, with copies of their shortcuts
///   Logs\                      one activity log per month
///   Reports\                   System Information reports you export (Ted, 0.8.46), Boot Timer and Integrity Check results
///   Resource Watch\            Resource Watch's history of what each program used (Ted, 2026-11-27)
///   Update History\            when programs, Store apps and Windows updates were installed, updated or removed (Ted, 2026-12-01)
/// </code>
/// </summary>
public sealed class DataFolders
{
    public const string FolderName = "Kodiak Cleaner";
    public const string BigCleaningsName = "Big Cleanings", DriversName = "Drivers", EventLogsName = "Event Logs", GuardsName = "Guards", HostsFileName = "Hosts File", MassRenameName = "Mass Rename",
        ProgramsHistoryName = "Programs History", RegistryName = "Registry", ScheduledTasksName = "Scheduled Tasks",
        SettingsName = "Settings", StartupHistoryName = "Startup History";

    /// <summary>
    /// Every folder inside Backups, A to Z. Settings &gt; Application and the privacy policy list these, and a test checks that
    /// nothing saves into a Backups folder missing from here, so the list can't fall behind a new tool.
    /// </summary>
    public static readonly string[] BackupKinds =
        [BigCleaningsName, DriversName, EventLogsName, GuardsName, HostsFileName, MassRenameName, ProgramsHistoryName, RegistryName, ScheduledTasksName, SettingsName, StartupHistoryName];

    public DataFolders(string root)
    {
        Root = Path.TrimEndingDirectorySeparator(root);
        Backups = Path.Combine(Root, "Backups");
        Logs = Path.Combine(Root, "Logs");
        Reports = Path.Combine(Root, "Reports");
    }

    /// <summary>
    /// Why Kodiak Cleaner's files can't be moved to <paramref name="target"/> (Change, Settings › Backups, Ted 2026-12-19), or null.
    /// The new place must be a full path outside the current folder, and not inside it either way round.
    /// </summary>
    public static string? MoveRefusal(string current, string? target)
    {
        if (string.IsNullOrWhiteSpace(target) || !Path.IsPathFullyQualified(target) || target.Contains('%')) return "That isn't a full folder path.";
        var from = Path.TrimEndingDirectorySeparator(Path.GetFullPath(current));
        var to = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return "They're already kept there.";
        if (PathSafety.IsInside(to, from)) return "Pick a folder outside the one they're in now.";
        if (PathSafety.IsInside(from, to)) return "Pick a folder that isn't around the one they're in now.";
        return null;
    }

    /// <summary>
    /// Moves every file from <paramref name="fromRoot"/> to <paramref name="toRoot"/>, keeping the folders inside. A file already at the
    /// new place is kept and the old one stays where it was (nothing is overwritten); a file that can't be deleted after copying stays
    /// too. Links and junctions are never followed. Empty folders left behind are removed. Returns how many moved and how many stayed.
    /// </summary>
    public static (int Moved, int Stayed) MoveAll(string fromRoot, string toRoot, CancellationToken ct = default)
    {
        int moved = 0, stayed = 0;
        if (!Directory.Exists(fromRoot)) return (0, 0);
        Directory.CreateDirectory(toRoot);
        var dirs = new List<string>();
        var pending = new Stack<string>();
        pending.Push(fromRoot);
        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = pending.Pop();
            dirs.Add(dir);
            DirectoryInfo info = new(dir);
            List<FileSystemInfo> entries;
            try { entries = info.EnumerateFileSystemInfos().ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stayed++; continue; }
            foreach (var entry in entries)
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) { stayed++; continue; }
                if (entry is DirectoryInfo) { pending.Push(entry.FullName); continue; }
                var target = Path.Combine(toRoot, Path.GetRelativePath(fromRoot, entry.FullName));
                try
                {
                    if (File.Exists(target)) { stayed++; continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(entry.FullName, target);
                    File.SetLastWriteTimeUtc(target, entry.LastWriteTimeUtc);
                    try { File.Delete(entry.FullName); moved++; }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stayed++; }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stayed++; }
            }
        }
        foreach (var dir in dirs.OrderByDescending(d => d.Length))
        {
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return (moved, stayed);
    }

    /// <summary>Documents\Kodiak Cleaner for an installed copy.</summary>
    public static DataFolders Installed(string documents) => new(Path.Combine(documents, FolderName));

    public string Root { get; }
    public string Backups { get; }
    public string Logs { get; }
    public string Reports { get; }
    /// <summary>Resource Watch's history (minute and hour files, programs seen, limits gone over).</summary>
    public string ResourceWatch => Path.Combine(Root, "Resource Watch");
    /// <summary>Update History's records and its last list of program versions.</summary>
    public string UpdateHistory => Path.Combine(Root, "Update History");
    public string BigCleanings => Path.Combine(Backups, BigCleaningsName);
    public string Drivers => Path.Combine(Backups, DriversName);
    public string EventLogs => Path.Combine(Backups, EventLogsName);
    public string HostsFile => Path.Combine(Backups, HostsFileName);
    public string MassRename => Path.Combine(Backups, MassRenameName);
    public string ProgramsHistory => Path.Combine(Backups, ProgramsHistoryName);
    public string Registry => Path.Combine(Backups, RegistryName);
    public string ScheduledTasks => Path.Combine(Backups, ScheduledTasksName);
    public string Settings => Path.Combine(Backups, SettingsName);
    public string StartupHistory => Path.Combine(Backups, StartupHistoryName);
    public string Guards => Path.Combine(Backups, GuardsName);

    /// <summary>The folders Kodiak Cleaner creates, A to Z.</summary>
    public IEnumerable<string> All => new[] { EventLogs, ProgramsHistory, Registry, Settings, StartupHistory, Logs, Reports };

    /// <summary>
    /// Moves backups from an older version's single Backups folder (beside KodiakCleaner.exe, everything in one place)
    /// into these folders: .reg files to Registry, settings and history copies to Settings, the history and event log
    /// folders as they are. Nothing that is already at the new place is overwritten; a file that can't be moved (no
    /// rights to delete it) is copied instead. Returns how many files moved.
    /// </summary>
    public int MoveFromOldLayout(string oldBackups)
    {
        if (!Directory.Exists(oldBackups)) return 0;
        int moved = 0;
        foreach (var file in Directory.EnumerateFiles(oldBackups))
        {
            var name = Path.GetFileName(file);
            var target = Path.GetExtension(name).ToLowerInvariant() switch
            {
                ".reg" => Registry,
                ".ini" or ".json" => Settings,
                _ => null,
            };
            if (target is not null && Move(file, Path.Combine(target, name))) moved++;
        }
        foreach (var dir in new[] { EventLogsName, ProgramsHistoryName, StartupHistoryName })
        {
            var from = Path.Combine(oldBackups, dir);
            if (!Directory.Exists(from) || SamePath(from, Path.Combine(Backups, dir))) continue;
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                if (Move(file, Path.Combine(Backups, dir, Path.GetRelativePath(from, file)))) moved++;
            TryDeleteEmpty(from);
        }
        if (!SamePath(oldBackups, Backups)) TryDeleteEmpty(oldBackups);
        return moved;
    }

    /// <summary>Finds a backup a history record names: as saved, or by its name in Registry or Backups (after a move).</summary>
    public string? Find(string? file)
    {
        if (string.IsNullOrWhiteSpace(file)) return null;
        if (Path.IsPathRooted(file) && File.Exists(file)) return file;
        var name = Path.GetFileName(file);
        return new[] { Path.Combine(Registry, name), Path.Combine(Backups, name) }.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Deletes the backups, logs and reports (Ted: uninstalling must be able to leave nothing behind). Only Kodiak Cleaner's own
    /// Backups, Logs and Reports folders are removed; the main folder goes too when nothing else is left in it.
    /// </summary>
    public void DeleteAll()
    {
        foreach (var dir in new[] { Backups, Logs, Reports, ResourceWatch, UpdateHistory })
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        TryDeleteEmpty(Root);
    }

    private static bool Move(string from, string to)
    {
        try
        {
            if (File.Exists(to)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            try { File.Move(from, to); }
            catch (UnauthorizedAccessException) { File.Copy(from, to); }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void TryDeleteEmpty(string dir)
    {
        try
        {
            foreach (var sub in Directory.EnumerateDirectories(dir)) TryDeleteEmpty(sub);
            if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            StringComparison.OrdinalIgnoreCase);
}
