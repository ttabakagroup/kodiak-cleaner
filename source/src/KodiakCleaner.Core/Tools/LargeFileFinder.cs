namespace KodiakCleaner.Core.Tools;

public sealed record LargeFile(string Path, long Size, DateTime Modified);

/// <summary>
/// Lists the biggest files under a folder, largest first. Hidden and system files, links and junctions are
/// skipped (Windows needs files like pagefile.sys), and so are the folders passed as protected (Windows, Program Files).
/// </summary>
public static class LargeFileFinder
{
    /// <summary>True when <paramref name="root"/> is one of the protected folders or inside one, so it is never searched.</summary>
    public static bool IsProtected(string root, IEnumerable<string> protectedFolders)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return protectedFolders.Where(p => !string.IsNullOrEmpty(p))
            .Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)))
            .Any(g => string.Equals(full, g, StringComparison.OrdinalIgnoreCase) ||
                      full.StartsWith(g + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    /// <param name="step">(folders at the top searched, folders at the top), for the filling progress (Ted, 2026-12-24); a rough
    /// measure, since one top folder can hold far more than another.</param>
    public static IReadOnlyList<LargeFile> Find(string root, long minBytes, int limit, IEnumerable<string> protectedFolders, CancellationToken ct = default,
        Action<int, int>? step = null) =>
        Find(root, minBytes, limit, protectedFolders, NtfsFileTable.TryListDrive, ct, step);

    /// <summary>Files Large Files never lists or opens folders with: hidden, system, links and junctions.</summary>
    private const FileAttributes Skip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System;

    /// <param name="fileTable">A whole NTFS drive's file list (speed review, Ted 2026-12-11: the Disk Analyzer's and Duplicate Finder's
    /// fast scan as administrator), or null when it can't be read; tests pass their own.</param>
    internal static IReadOnlyList<LargeFile> Find(string root, long minBytes, int limit, IEnumerable<string> protectedFolders,
        Func<string, Func<string, FileAttributes, bool>, CancellationToken, List<NtfsFileTable.TableFile>?> fileTable, CancellationToken ct,
        Action<int, int>? step = null)
    {
        var guarded = protectedFolders.Where(p => !string.IsNullOrEmpty(p))
            .Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))).ToList();
        bool IsGuarded(string path) => guarded.Any(g =>
            string.Equals(path, g, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(g + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

        // Starting inside Windows or Program Files would list (and offer to remove) exactly what is skipped below it.
        var full = Path.GetFullPath(root);
        if (IsGuarded(Path.TrimEndingDirectorySeparator(full))) return Array.Empty<LargeFile>();

        // A whole drive comes from its file table when it can: one long read instead of opening every folder. The same folders are
        // left out as in the walk below, and the same files.
        if (fileTable(full, (path, attributes) => (attributes & Skip) == 0 && !IsGuarded(path), ct) is { } listed)
        {
            return Largest(listed.Where(f => (f.Attributes & Skip) == 0 && f.Size >= minBytes)
                .Select(f => new LargeFile(f.Path, f.Size, f.LastWriteUtc == DateTime.MinValue ? DateTime.MinValue : f.LastWriteUtc.ToLocalTime())), limit);
        }

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = Skip,
        };
        var found = new System.Collections.Concurrent.ConcurrentBag<LargeFile>();
        var top = new List<DirectoryInfo>();
        try
        {
            foreach (var entry in new DirectoryInfo(full).EnumerateFileSystemInfos("*", options))
            {
                if (entry is DirectoryInfo sub) { if (!IsGuarded(sub.FullName)) top.Add(sub); }
                else if (entry is FileInfo file && file.Length >= minBytes) found.Add(new LargeFile(file.FullName, file.Length, file.LastWriteTime));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }

        // The folders at the top are read side by side (four at a time, as the Disk Analyzer does), each walked on its own.
        int finished = 0;
        step?.Invoke(0, top.Count);
        Parallel.ForEach(top, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = 4 }, start =>
        {
            var pending = new Stack<DirectoryInfo>();
            pending.Push(start);
            while (pending.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var dir = pending.Pop();
                try
                {
                    foreach (var entry in dir.EnumerateFileSystemInfos("*", options))
                    {
                        if (entry is DirectoryInfo sub)
                        {
                            if (!IsGuarded(sub.FullName)) pending.Push(sub);
                        }
                        else if (entry is FileInfo file && file.Length >= minBytes)
                        {
                            found.Add(new LargeFile(file.FullName, file.Length, file.LastWriteTime));
                        }
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
            step?.Invoke(Interlocked.Increment(ref finished), top.Count);
        });
        return Largest(found, limit);
    }

    private static List<LargeFile> Largest(IEnumerable<LargeFile> files, int limit) =>
        files.OrderByDescending(f => f.Size).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).Take(limit).ToList();
}
