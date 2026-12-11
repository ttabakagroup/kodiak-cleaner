using System.IO.Enumeration;
using System.Security.Cryptography;

namespace KodiakCleaner.Core.Tools;

public sealed record DuplicateFile(string Path, long Size, DateTime LastWriteUtc);

public sealed record DuplicateGroup(string Hash, long Size, IReadOnlyList<DuplicateFile> Files)
{
    /// <summary>Space recovered by keeping one copy.</summary>
    public long WastedBytes => Size * (Files.Count - 1);
}

public sealed class DuplicateSearchOptions
{
    public required IReadOnlyList<string> Folders { get; init; }
    public long MinSize { get; init; } = 1;
    public long MaxSize { get; init; } = long.MaxValue;
    public bool IncludeHidden { get; init; }
    public bool IncludeSystem { get; init; }
    /// <summary>When true, files must also have the same name to count as duplicates.</summary>
    public bool MatchName { get; init; }
    /// <summary>
    /// Folders never searched, as a starting point or inside one (Windows, program folders). Every user's AppData,
    /// the Recycle Bin and System Volume Information are always skipped too, so a whole drive can be searched safely.
    /// </summary>
    public IReadOnlyList<string> Protected { get; init; } = Array.Empty<string>();
    /// <summary>In-depth search: also look for files that are alike without being identical (<see cref="SimilarFinder"/>).</summary>
    public bool FindSimilar { get; init; }
    /// <summary>Lowest likeness (0 to 1) a pair of files needs to be listed as similar.</summary>
    public double MinSimilarity { get; init; } = 0.6;
    /// <summary>In-depth: files whose names are alike count as similar on their names alone (contents may differ).</summary>
    public bool MatchNames { get; init; }
    /// <summary>Lowest name likeness (0 to 1) for <see cref="MatchNames"/>.</summary>
    public double MinNameSimilarity { get; init; } = 0.8;
    /// <summary>What to leave out when comparing names, and name patterns that gather files into sets.</summary>
    public NameRules Names { get; init; } = NameRules.Default;
    /// <summary>
    /// Lists a chosen root straight from its drive's file table, or returns null to have the folders walked. The default reads
    /// whole NTFS drives as an administrator (<see cref="NtfsFileTable.TryListDrive"/>); tests point it at a drive image.
    /// </summary>
    internal Func<string, Func<string, FileAttributes, bool>, CancellationToken, List<NtfsFileTable.TableFile>?> FileTable { get; init; } = NtfsFileTable.TryListDrive;
    /// <summary>
    /// Reads a picture's 64-bit difference hash (9x8 grayscale, each bit = left pixel brighter than its neighbour), or null
    /// when it can't be read. Supplied by the app, which has the Windows picture decoders; without it pictures are compared by bytes only.
    /// </summary>
    public Func<string, ulong?>? PictureHash { get; init; }
    /// <summary>How many files are read at once while comparing; null asks <see cref="Tools.ReadWidth"/> (1 on a hard drive, 4 on flash).</summary>
    public int? ReadWidth { get; init; }
}

public sealed record DuplicateProgress(string Stage, int FilesScanned, int Done, int Total)
{
    /// <summary>The drive or folder being read, for the FileTable stage.</summary>
    public string Folder { get; init; } = "";
}

/// <summary>What one search found: identical sets, and (in-depth) sets of files that are alike.</summary>
/// <param name="FastDrives">Whole drives read straight from their file table.</param>
/// <param name="SlowDrives">Whole drives whose file table couldn't be read (no administrator rights, not NTFS), so their folders were walked.</param>
public sealed record DuplicateResults(IReadOnlyList<DuplicateGroup> Identical, IReadOnlyList<SimilarGroup> Similar, int FilesScanned, int SkippedRoots,
    int FastDrives = 0, int SlowDrives = 0);

/// <summary>
/// Finds identical files: group by size, then by a hash of the first 64 KB, then by a full SHA-256.
/// Never follows symlinks/junctions and never reports the same physical path twice.
/// </summary>
public static class DuplicateFinder
{
    private const int PartialBytes = 64 * 1024;

    public static List<DuplicateGroup> Find(DuplicateSearchOptions options, IProgress<DuplicateProgress>? progress = null, CancellationToken ct = default)
    {
        var files = Scan(options, progress, ct, out _, out _, out _);
        return FindIdentical(files, options, progress, ct);
    }

    /// <summary>Identical files, then (when <see cref="DuplicateSearchOptions.FindSimilar"/> is on) files that are alike.</summary>
    public static DuplicateResults Search(DuplicateSearchOptions options, IProgress<DuplicateProgress>? progress = null, CancellationToken ct = default)
    {
        var files = Scan(options, progress, ct, out var skipped, out var fast, out var slow);
        var identical = FindIdentical(files, options, progress, ct);
        var similar = options.FindSimilar
            ? ConfirmByHash(SimilarFinder.Find(files, identical, options, progress, ct), identical, files.Count, progress, ct)
            : new List<SimilarGroup>();
        return new DuplicateResults(identical, similar, files.Count, skipped, fast, slow);
    }

    /// <summary>Every file in the chosen folders and drives, each physical path once, protected folders left out.</summary>
    internal static List<DuplicateFile> Scan(DuplicateSearchOptions options, IProgress<DuplicateProgress>? progress, CancellationToken ct,
        out int skippedRoots, out int fastDrives, out int slowDrives)
    {
        fastDrives = slowDrives = 0;
        var skip = FileAttributes.ReparsePoint;
        if (!options.IncludeHidden) skip |= FileAttributes.Hidden;
        if (!options.IncludeSystem) skip |= FileAttributes.System;
        var enumeration = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = skip };
        var guarded = options.Protected.Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))).ToList();

        // Roots are followed to where they really are, so a folder reached through a link and directly is one folder:
        // otherwise each file there would be listed as its own duplicate and removing "the copy" would remove the only one.
        // A root inside another chosen root (a folder on a chosen drive) is already covered, so it isn't walked twice.
        var roots = options.Folders.Where(Directory.Exists).Select(RealFolder).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        roots = roots.Where(r => !roots.Any(o => !string.Equals(o, r, StringComparison.OrdinalIgnoreCase) && IsInside(r, o))).ToList();
        skippedRoots = roots.Count(r => IsGuarded(r, guarded));
        roots = roots.Where(r => !IsGuarded(r, guarded)).ToList();

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new List<DuplicateFile>();
        foreach (var root in roots)
        {
            // A whole drive is listed from its file table when it can be (Ted, 2026-10-23): one long read instead of opening every folder.
            // The same folders are left out as in the walk below: links, hidden and system folders as asked, protected and Windows' own.
            progress?.Report(new DuplicateProgress("FileTable", found.Count, 0, 0) { Folder = root });
            var listed = options.FileTable(root, (path, attributes) =>
                (attributes & skip) == 0 && !IsGuarded(path, guarded) && !AlwaysSkipped(path), ct);
            if (listed is not null)
            {
                fastDrives++;
                foreach (var f in listed)
                {
                    if ((f.Attributes & skip) != 0 || f.Size < options.MinSize || f.Size > options.MaxSize) continue;
                    if (!seen.Add(f.Path)) continue;
                    found.Add(new DuplicateFile(f.Path, f.Size, f.LastWriteUtc));
                }
                progress?.Report(new DuplicateProgress("Scanning", found.Count, 0, 0));
                continue;
            }
            if (IsDriveRoot(root)) slowDrives++;

            foreach (var f in Walk(root, enumeration, guarded, options, found.Count, progress, ct))
                if (seen.Add(f.Path)) found.Add(f);
        }
        progress?.Report(new DuplicateProgress("Scanning", found.Count, 0, 0));
        // The walk below reads folders side by side, so the order is made the same every time here.
        found.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));
        return found;
    }

    /// <summary>
    /// Every file under one folder, read from each folder's own listing (no per-file look-ups) by up to four folders at once
    /// (speed review, Ted 2026-12-11). Protected folders and Windows' own are never entered.
    /// </summary>
    private static List<DuplicateFile> Walk(string root, EnumerationOptions enumeration, List<string> guarded, DuplicateSearchOptions options,
        int foundBefore, IProgress<DuplicateProgress>? progress, CancellationToken ct)
    {
        var files = new System.Collections.Concurrent.ConcurrentBag<List<DuplicateFile>>();
        var pending = new System.Collections.Concurrent.ConcurrentStack<string>();
        pending.Push(root);
        int busy = 0, count = 0;
        void Work()
        {
            var mine = new List<DuplicateFile>();
            files.Add(mine);
            var wait = new SpinWait();
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                // Counted as busy before taking a folder, so a worker that finds nothing waiting knows whether more can still come.
                Interlocked.Increment(ref busy);
                if (!pending.TryPop(out var dir))
                {
                    if (Interlocked.Decrement(ref busy) == 0 && pending.IsEmpty) return;
                    wait.SpinOnce();
                    continue;
                }
                wait.Reset();
                try
                {
                    var listing = new FileSystemEnumerable<(string Path, bool IsDir, long Size, DateTime Write)>(dir,
                        (ref FileSystemEntry e) => (e.ToFullPath(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, e.IsDirectory ? default : e.LastWriteTimeUtc.UtcDateTime),
                        enumeration);
                    foreach (var entry in Safe(listing))
                    {
                        if (entry.IsDir)
                        {
                            if (!IsGuarded(entry.Path, guarded) && !AlwaysSkipped(entry.Path)) pending.Push(entry.Path);
                            continue;
                        }
                        if (entry.Size < options.MinSize || entry.Size > options.MaxSize) continue;
                        mine.Add(new DuplicateFile(entry.Path, entry.Size, entry.Write));
                        if (Interlocked.Increment(ref count) % 500 == 0) progress?.Report(new DuplicateProgress("Scanning", foundBefore + count, 0, 0));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
                finally { Interlocked.Decrement(ref busy); }
            }
        }
        Parallel.Invoke(new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = WalkWidth }, Enumerable.Repeat((Action)Work, WalkWidth).ToArray());
        return files.SelectMany(f => f).ToList();
    }

    /// <summary>Folders listed at once by the walk.</summary>
    private const int WalkWidth = 4;

    /// <summary>Folders Windows keeps for itself or for programs, skipped wherever they turn up (any drive, any user).</summary>
    internal static bool AlwaysSkipped(DirectoryInfo dir) => AlwaysSkipped(dir.FullName);

    internal static bool AlwaysSkipped(string folder)
    {
        var full = Path.TrimEndingDirectorySeparator(folder);
        var name = Path.GetFileName(full);
        var parent = Path.GetDirectoryName(full);
        if (parent is not null && Path.GetDirectoryName(parent) is null &&
            (name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) ||
             name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) ||
             name.Equals("Recovery", StringComparison.OrdinalIgnoreCase) ||
             name.Equals("Config.Msi", StringComparison.OrdinalIgnoreCase) ||
             name.StartsWith("$WINDOWS.~", StringComparison.OrdinalIgnoreCase) ||
             name.Equals("$WinREAgent", StringComparison.OrdinalIgnoreCase)))
            return true;
        // Programs keep their own copies of files in AppData; removing one can break the program.
        return name.Equals("AppData", StringComparison.OrdinalIgnoreCase) && parent is not null &&
               Path.GetFileName(Path.GetDirectoryName(parent))?.Equals("Users", StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>
    /// Which copy of an identical set Keep Original keeps (Ted, 2026-10-23): one without a copy mark in its name (Copy of …, … (1)),
    /// then one outside Downloads and temporary folders, then the oldest (most likely the original), then the shortest path.
    /// </summary>
    public static DuplicateFile SuggestKeep(IReadOnlyList<DuplicateFile> files) => files
        .OrderBy(f => SimilarFinder.HasCopyMark(f.Path[(f.Path.LastIndexOfAny(new[] { '\\', '/' }) + 1)..]))
        .ThenBy(f => InPassingFolder(f.Path))
        .ThenBy(f => f.LastWriteUtc)
        .ThenBy(f => f.Path.Length)
        .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
        .First();

    /// <summary>Folders files usually only pass through: Downloads and temporary folders.</summary>
    private static bool InPassingFolder(string path) =>
        path.Split('\\', '/').SkipLast(1).Any(part =>
            part.Equals("Downloads", StringComparison.OrdinalIgnoreCase) ||
            part.Equals("Temp", StringComparison.OrdinalIgnoreCase) ||
            part.Equals("Tmp", StringComparison.OrdinalIgnoreCase));

    private static bool IsDriveRoot(string path) => path.Length == 3 && path[1] == ':' && path[2] == '\\' && char.IsAsciiLetter(path[0]);

    private static bool IsInside(string path, string folder) =>
        string.Equals(path, folder, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool IsGuarded(string path, List<string> guarded)
    {
        var full = Path.TrimEndingDirectorySeparator(path);
        return guarded.Any(g => IsInside(full, g));
    }

    private static List<DuplicateGroup> FindIdentical(List<DuplicateFile> files, DuplicateSearchOptions options, IProgress<DuplicateProgress>? progress, CancellationToken ct)
    {
        // 1. Group candidates by size (and name when requested).
        var candidates = files
            .GroupBy(f => (f.Size, options.MatchName ? Path.GetFileName(f.Path).ToLowerInvariant() : ""))
            .Select(g => g.ToList()).Where(l => l.Count > 1).ToList();
        int total = candidates.Sum(l => l.Count), done = 0;
        var width = options.ReadWidth ?? ReadWidth.For(options.Folders);

        // 2. The first 64 KB of every candidate, read up to <width> files at once (speed review, Ted 2026-12-11).
        var partials = HashAll(candidates.SelectMany(l => l).ToList(), PartialBytes, width, n =>
        {
            // Each file counts half when read in part and half when read whole (or found to need no second read).
            done = n / 2;
            progress?.Report(new DuplicateProgress("Comparing", files.Count, done, total));
        }, ct);

        // 3. Files that still match are read whole, again side by side. Up to 64 KB the first part was already the whole file.
        var sets = new List<List<DuplicateFile>>();
        foreach (var sameSize in candidates)
            foreach (var byPart in sameSize.Where(f => partials[f.Path] is not null).GroupBy(f => partials[f.Path]!))
                if (byPart.Count() > 1) sets.Add(byPart.ToList());
        var needFull = sets.Where(g => g[0].Size > PartialBytes).SelectMany(g => g).ToList();
        int halfDone = total / 2 + (total - needFull.Count) / 2;
        var fulls = HashAll(needFull, long.MaxValue, width, n =>
        {
            done = halfDone + n / 2;
            progress?.Report(new DuplicateProgress("Comparing", files.Count, done, total));
        }, ct);

        var groups = new List<DuplicateGroup>();
        foreach (var set in sets)
        {
            if (set[0].Size <= PartialBytes)
            {
                groups.Add(new DuplicateGroup(partials[set[0].Path]!, set[0].Size, Ordered(set)));
                continue;
            }
            foreach (var g in set.Where(f => fulls[f.Path] is not null).GroupBy(f => fulls[f.Path]!))
                if (g.Count() > 1) groups.Add(new DuplicateGroup(g.Key, set[0].Size, Ordered(g)));
        }
        progress?.Report(new DuplicateProgress("Comparing", files.Count, total, total));
        return groups.OrderByDescending(g => g.WastedBytes).ThenBy(g => g.Files[0].Path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<DuplicateFile> Ordered(IEnumerable<DuplicateFile> files) =>
        files.OrderBy(f => f.LastWriteUtc).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// The hash of each file (null when it can't be read), read <paramref name="width"/> files at once. Files are taken in path
    /// order, so a hard drive read one at a time moves along the disk instead of jumping about.
    /// </summary>
    private static Dictionary<string, string?> HashAll(List<DuplicateFile> files, long bytes, int width, Action<int> doneSoFar, CancellationToken ct)
    {
        var order = files.Select(f => f.Path).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var hashes = new string?[order.Length];
        int done = 0;
        Parallel.For(0, order.Length, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Max(1, width) }, i =>
        {
            hashes[i] = HashOf(order[i], bytes);
            var n = Interlocked.Increment(ref done);
            if (n % 64 == 0) doneSoFar(n);
        });
        var map = new Dictionary<string, string?>(order.Length, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < order.Length; i++) map[order[i]] = hashes[i];
        return map;
    }

    /// <summary>
    /// The hash check for similar sets (Ted, 2026-10-26: "find similar files with the same hash"). In each set, files that share
    /// a size with another file there are compared like identical files (first 64 KB, then the whole file's SHA-256), so a
    /// "similar" file that is in fact an exact copy is marked <see cref="HashMatch.Identical"/> and can be ticked. A file whose
    /// size no other file in its set has can't be a copy and isn't read again. Hashes already worked out for identical sets
    /// are reused, and each file is read at most once even when it is in more than one set.
    /// </summary>
    public static List<SimilarGroup> ConfirmByHash(IReadOnlyList<SimilarGroup> similar, IReadOnlyList<DuplicateGroup> identical, int filesScanned,
        IProgress<DuplicateProgress>? progress = null, CancellationToken ct = default)
    {
        var sets = new Dictionary<string, DuplicateGroup>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in identical)
            foreach (var f in g.Files) sets[f.Path] = g;
        var partials = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var fulls = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string? Partial(DuplicateFile f)
        {
            if (!partials.TryGetValue(f.Path, out var h)) partials[f.Path] = h = HashOf(f.Path, PartialBytes);
            return h;
        }
        string? Full(DuplicateFile f)
        {
            if (fulls.TryGetValue(f.Path, out var h)) return h;
            // Up to 64 KB the first part is the whole file; files in an identical set were hashed by the search already.
            h = sets.TryGetValue(f.Path, out var g) ? g.Hash : f.Size <= PartialBytes ? Partial(f) : HashOf(f.Path, long.MaxValue);
            return fulls[f.Path] = h;
        }

        int total = similar.Sum(g => g.Files.Count), done = 0;
        var checkedSets = new List<SimilarGroup>(similar.Count);
        foreach (var group in similar)
        {
            ct.ThrowIfCancellationRequested();
            var inSet = new HashSet<string>(group.Files.Select(f => f.File.Path), StringComparer.OrdinalIgnoreCase);
            var found = new Dictionary<SimilarFile, (HashMatch Match, string? Hash)>();
            foreach (var sameSize in group.Files.GroupBy(f => f.File.Size))
            {
                ct.ThrowIfCancellationRequested();
                var list = sameSize.ToList();
                if (list.Count == 1) { found[list[0]] = (HashMatch.DifferentSize, null); continue; }
                foreach (var byPart in list.GroupBy(f => Partial(f.File)))
                {
                    var part = byPart.ToList();
                    if (byPart.Key is null) { foreach (var f in part) found[f] = (HashMatch.Unreadable, null); continue; }
                    if (part.Count == 1) { found[part[0]] = (HashMatch.DifferentContents, null); continue; }
                    foreach (var byFull in part.GroupBy(f => Full(f.File)))
                        foreach (var f in byFull)
                            found[f] = byFull.Key is null ? (HashMatch.Unreadable, null)
                                : (byFull.Count() > 1 ? HashMatch.Identical : HashMatch.DifferentContents, byFull.Key);
                }
            }
            checkedSets.Add(group with
            {
                Files = group.Files.Select(f => f with
                {
                    Match = found[f].Match,
                    Hash = found[f].Hash,
                    CopiesElsewhere = sets.TryGetValue(f.File.Path, out var g) ? g.Files.Count(c => !inSet.Contains(c.Path)) : 0,
                }).ToList(),
            });
            done += group.Files.Count;
            progress?.Report(new DuplicateProgress("Hashing", filesScanned, done, total));
        }
        return checkedSets;
    }

    /// <summary>The folder with every link or junction on its path followed, so the same folder always has the same path.</summary>
    internal static string RealFolder(string folder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var root = Path.GetPathRoot(full) ?? "";
        var real = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            real = Path.Combine(real, part);
            try
            {
                if (!new DirectoryInfo(real).Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                // A volume mount point or cloud placeholder has no plain path to follow, so it stays as it is.
                if (Directory.ResolveLinkTarget(real, returnFinalTarget: true) is { } target &&
                    Path.IsPathFullyQualified(target.FullName) && !target.FullName.StartsWith(@"\\?\", StringComparison.Ordinal))
                    real = Path.TrimEndingDirectorySeparator(target.FullName);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return real;
    }

    /// <summary>The SHA-256 of the whole file (hex), or null when it can't be read. Used to check results again on request.</summary>
    public static string? FullHash(string path) => HashOf(path, long.MaxValue);

    internal static string? HashOf(string path, long maxBytes)
    {
        // One pooled 1 MB buffer per read and no extra FileStream buffer: big files go straight from the disk into the hash.
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(1 << 20);
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long left = maxBytes;
            while (left > 0)
            {
                var n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                if (n <= 0) break;
                sha.AppendData(buffer, 0, n);
                left -= n;
            }
            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static IEnumerable<T> Safe<T>(IEnumerable<T> source)
    {
        using var e = source.GetEnumerator();
        while (true)
        {
            T current;
            try
            {
                if (!e.MoveNext()) yield break;
                current = e.Current;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { yield break; }
            yield return current;
        }
    }
}
