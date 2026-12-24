using System.IO.Enumeration;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// Finds folders with no files anywhere inside them. Only the outermost empty folder is listed (its empty
/// subfolders go with it). Links, junctions and folders marked as system folders are never listed or entered,
/// and the chosen folder itself is never listed. Protected folders (AppData, Windows, program folders) found
/// inside the chosen folder are never entered, and a folder holding one is never called empty. Hidden folders are never
/// entered either: programs keep needed empty folders in them (a .git folder, for one). A whole drive can be searched
/// (Ted, 0.8.65); Windows' own folders at the top of a drive (Boot, Recovery, PerfLogs, $-folders, ...) are skipped.
/// </summary>
public static class EmptyFolderFinder
{
    /// <summary>Windows itself, drive roots and the app's own folders are refused as starting points.</summary>
    public static string? WhyNotAllowed(string root, IEnumerable<string> protectedFolders, bool allowDrive = false)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) return "Choose a full folder path.";
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (Util.PathSafety.Depth(full) == 0) return allowDrive ? null : "Choose a folder, not a whole drive.";
        if (full.Split(Path.DirectorySeparatorChar).Any(IsAppData))
            return "Programs keep their settings in AppData and can need empty folders there, so it isn't searched.";
        foreach (var p in protectedFolders.Where(p => !string.IsNullOrEmpty(p)))
        {
            var guarded = Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
            if (string.Equals(full, guarded, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(guarded + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return $"Windows and program folders can need empty folders, so {guarded} isn't searched.";
        }
        return null;
    }

    public static IReadOnlyList<string> Find(string root, CancellationToken ct = default) =>
        Find(root, Array.Empty<string>(), ct);

    public static IReadOnlyList<string> Find(string root, IEnumerable<string> protectedFolders, CancellationToken ct = default) =>
        Find(root, protectedFolders, Array.Empty<string>(), ct);

    /// <param name="keepFolders">Folders searched inside but never listed themselves, such as Desktop and Documents.</param>
    /// <param name="checkedFolders">Told how many folders have been looked in so far, now and then, for a running count.</param>
    /// <param name="step">(folders at the top looked through, folders at the top), for the filling progress (Ted, 2026-12-24); rough.</param>
    public static IReadOnlyList<string> Find(string root, IEnumerable<string> protectedFolders, IEnumerable<string> keepFolders, CancellationToken ct = default,
        IProgress<int>? checkedFolders = null, Action<int, int>? step = null)
    {
        var walk = new Walk(Guarded(protectedFolders), Guarded(keepFolders), checkedFolders, ct);
        var top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var isDrive = Path.GetDirectoryName(top) is null;
        var subs = SafeSubfolders(top).Where(s => !(isDrive && IsDriveSystemFolder(s.Name))).ToList();
        var found = new List<string>();
        // The top folders are looked through side by side (speed review, Ted 2026-12-11); each keeps its own list, joined at the end.
        var each = new List<string>[subs.Count];
        int finished = 0;
        step?.Invoke(0, subs.Count);
        Parallel.For(0, subs.Count, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Width }, i =>
        {
            var mine = new List<string>();
            if (walk.IsEmpty(subs[i], mine, depth: 1)) mine.Add(subs[i].Path);
            each[i] = mine;
            step?.Invoke(Interlocked.Increment(ref finished), subs.Count);
        });
        foreach (var list in each) found.AddRange(list);
        walk.Report();
        found.Sort(StringComparer.OrdinalIgnoreCase);
        return found;
    }

    /// <summary>How many folders are looked through at once.</summary>
    internal const int Width = 4;

    /// <summary>Checks again just before removing: still there, still holding no files, and not a link, system or protected folder.</summary>
    public static bool IsStillEmpty(string path) => IsStillEmpty(path, Array.Empty<string>());

    public static bool IsStillEmpty(string path, IEnumerable<string> protectedFolders, IEnumerable<string>? keepFolders = null)
    {
        if (WhyNotAllowed(path, protectedFolders) is not null) return false;
        var dir = new DirectoryInfo(path);
        if (dir.Parent?.Parent is null && IsDriveSystemFolder(dir.Name)) return false;
        if (!dir.Exists) return false;
        var walk = new Walk(Guarded(protectedFolders), Guarded(keepFolders ?? Array.Empty<string>()), null, CancellationToken.None);
        return walk.IsEmpty(new Folder(Path.TrimEndingDirectorySeparator(dir.FullName), dir.Name, dir.Attributes), new List<string>(), depth: Walk.SideBySideDepth);
    }

    private static HashSet<string> Guarded(IEnumerable<string> protectedFolders) =>
        protectedFolders.Where(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p))
            .Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>A folder as its parent's listing gave it, so it is never looked up again.</summary>
    private readonly record struct Folder(string Path, string Name, FileAttributes Attributes);

    private sealed class Walk(HashSet<string> guarded, HashSet<string> keep, IProgress<int>? progress, CancellationToken ct)
    {
        /// <summary>Folders this shallow have their subfolders looked through side by side too, so one big top folder isn't one long walk.</summary>
        internal const int SideBySideDepth = 2;
        private int _checked;

        public void Report() => progress?.Report(Volatile.Read(ref _checked));

        /// <summary>True when the folder holds no files at any depth. Adds the outermost empty folders to <paramref name="found"/>.</summary>
        public bool IsEmpty(Folder dir, List<string> found, int depth)
        {
            ct.ThrowIfCancellationRequested();
            if ((dir.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0) return false;
            if (guarded.Contains(dir.Path)) return false; // treat as holding files
            if (IsAppData(dir.Name)) return false; // every user's AppData, not only the one passed in (C:\Users holds them all)
            if (Interlocked.Increment(ref _checked) % 500 == 0) Report();

            // One listing of the folder: its subfolders, and whether any file is there. No file details are read.
            bool empty = true;
            var subs = new List<Folder>();
            try
            {
                var listing = new FileSystemEnumerable<Folder?>(dir.Path,
                    (ref FileSystemEntry e) => e.IsDirectory ? new Folder(e.ToFullPath(), e.FileName.ToString(), e.Attributes) : null,
                    Listing);
                foreach (var entry in listing)
                {
                    if (entry is { } sub) subs.Add(sub);
                    else empty = false;
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                return false; // can't see inside, so never call it empty
            }

            var emptyChildren = new List<string>();
            if (depth < SideBySideDepth && subs.Count > 1)
            {
                var results = new (bool Empty, List<string> Found)[subs.Count];
                Parallel.For(0, subs.Count, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Width }, i =>
                {
                    var childFound = new List<string>();
                    results[i] = (IsEmpty(subs[i], childFound, depth + 1), childFound);
                });
                for (int i = 0; i < subs.Count; i++)
                {
                    if (results[i].Empty) emptyChildren.Add(subs[i].Path);
                    else
                    {
                        empty = false;
                        found.AddRange(results[i].Found);
                    }
                }
            }
            else
            {
                foreach (var sub in subs)
                {
                    var childFound = new List<string>();
                    if (IsEmpty(sub, childFound, depth + 1)) emptyChildren.Add(sub.Path);
                    else
                    {
                        empty = false;
                        found.AddRange(childFound);
                    }
                }
            }

            // A kept folder (Desktop, Documents, ...) is never listed, but empty folders inside it still are.
            if (empty && !keep.Contains(dir.Path)) return true;
            found.AddRange(emptyChildren);
            return false;
        }
    }

    /// <summary>Every entry, hidden and system ones included (a hidden file still means the folder isn't empty); a folder that can't be read throws.</summary>
    private static readonly EnumerationOptions Listing = new() { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false };

    /// <summary>Folders at the top of a drive that Windows, its setup or drivers make and may need, even when empty.</summary>
    private static readonly HashSet<string> DriveSystemFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Boot", "EFI", "Recovery", "PerfLogs", "inetpub", "Windows.old", "MSOCache", "Config.Msi", "OneDriveTemp", "Intel", "AMD",
        "NVIDIA", "Drivers", "ESD", "System Volume Information", "Documents and Settings", "ProgramData", "Program Files",
        "Program Files (x86)", "Windows", "WinREAgent",
    };

    internal static bool IsDriveSystemFolder(string name) => name.StartsWith('$') || DriveSystemFolders.Contains(name);

    private static bool IsAppData(string name) => string.Equals(name, "AppData", StringComparison.OrdinalIgnoreCase);

    private static List<Folder> SafeSubfolders(string dir)
    {
        try
        {
            return new FileSystemEnumerable<Folder>(dir, (ref FileSystemEntry e) => new Folder(e.ToFullPath(), e.FileName.ToString(), e.Attributes), Listing)
            { ShouldIncludePredicate = (ref FileSystemEntry e) => e.IsDirectory }.ToList();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { return new List<Folder>(); }
    }
}
