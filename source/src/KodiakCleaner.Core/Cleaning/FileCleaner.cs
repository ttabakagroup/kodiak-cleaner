using System.IO.Enumeration;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Cleaning;

public sealed record FoundFile(string Path, long Size);

public sealed class AnalysisResult
{
    public List<FoundFile> Files { get; } = new();
    /// <summary>Directories that may be removed once empty, deepest first.</summary>
    public List<string> CandidateDirectories { get; } = new();
    public long TotalBytes => Files.Sum(f => f.Size);
}

public sealed record CleanResult(int FilesDeleted, long BytesFreed, int FilesFailed, int DirectoriesRemoved);

/// <summary>Finds and deletes files described by <see cref="CleanRule"/>s. Never follows symlinks or junctions.</summary>
public static class FileCleaner
{
    public static AnalysisResult Analyze(IEnumerable<CleanRule> rules, CancellationToken ct = default, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var result = new AnalysisResult();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Never Clean (Settings › Cleaning › Your Own Folders): nothing in those folders is ever listed, whatever the item.
        var neverClean = OwnFolders.NeverClean;

        foreach (var rule in rules)
        {
            ct.ThrowIfCancellationRequested();
            if (!PathSafety.IsSafeCleanRoot(rule.Directory, rule.Recursive, rule.Pattern, rule.Filter is not null)) continue;
            if (!Directory.Exists(rule.Directory)) continue;

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = rule.Recursive,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint, // include hidden/system files, skip links
                ReturnSpecialDirectories = false,
            };

            // Size and dates come with the folder listing itself (speed review, Ted 2026-12-11): asking Windows about each file again
            // was a second trip to the drive per file, which made Analyze slow on big caches.
            IEnumerable<ListedFile> files;
            try { files = ListFiles(rule.Directory, rule.Pattern, options); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }

            foreach (var file in SafeEnumerate(files))
            {
                ct.ThrowIfCancellationRequested();
                if (rule.Filter is { } filter && !Picked(filter, file.Path)) continue;
                if (rule.MinAge is { } minAge && now - file.Newest < minAge) continue;
                if (OwnFolders.IsProtected(file.Path, neverClean)) continue;
                if (seen.Add(file.Path)) result.Files.Add(new FoundFile(file.Path, file.Size));
            }

            if (rule.Recursive && rule.RemoveEmptySubdirectories)
            {
                try
                {
                    var dirs = Directory.EnumerateDirectories(rule.Directory, "*", options)
                        .OrderByDescending(d => d.Length);
                    foreach (var d in SafeEnumerate(dirs))
                    {
                        // A program may have just made this folder to use it; respect the same age limit as files.
                        if (rule.MinAge is { } minAge && now - SafeCreationTime(d) < minAge) continue;
                        if (OwnFolders.IsProtected(d, neverClean)) continue;
                        if (seen.Add(d)) result.CandidateDirectories.Add(d);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }

        result.CandidateDirectories.Sort((a, b) => b.Length.CompareTo(a.Length));
        return result;
    }

    public static CleanResult Clean(AnalysisResult analysis, CancellationToken ct = default)
    {
        int deleted = 0, failed = 0, dirsRemoved = 0;
        long freed = 0;

        foreach (var file in analysis.Files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(file.Path);
                if (!info.Exists) continue;
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                if (info.IsReadOnly) info.IsReadOnly = false;
                long size = info.Length;
                info.Delete();
                deleted++;
                freed += size;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                failed++; // typically locked by a running program
            }
        }

        foreach (var dir in analysis.CandidateDirectories)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var info = new DirectoryInfo(dir);
                if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                if (info.EnumerateFileSystemInfos().Any()) continue;
                info.Delete();
                dirsRemoved++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        return new CleanResult(deleted, freed, failed, dirsRemoved);
    }

    /// <summary>A file as the folder listing gave it: no second look at the drive is needed for its size or dates.</summary>
    private readonly record struct ListedFile(string Path, long Size, DateTime Newest);

    /// <summary>Names match the way Directory.EnumerateFiles matches them (simple * and ? patterns, the system's own letter case).</summary>
    private static readonly bool IgnoreCase = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    private static IEnumerable<ListedFile> ListFiles(string directory, string pattern, EnumerationOptions options)
    {
        var any = pattern is "*" or "";
        return new FileSystemEnumerable<ListedFile>(directory, (ref FileSystemEntry e) =>
            {
                var written = e.LastWriteTimeUtc.UtcDateTime;
                var created = e.CreationTimeUtc.UtcDateTime;
                return new ListedFile(e.ToFullPath(), e.Length, written > created ? written : created);
            }, options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
                !e.IsDirectory && (any || FileSystemName.MatchesSimpleExpression(pattern, e.FileName, IgnoreCase)),
        };
    }

    /// <summary>A filter that fails (an unreadable shortcut, say) leaves the file alone.</summary>
    private static bool Picked(Func<string, bool> filter, string path)
    {
        try { return filter(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                                      or System.Runtime.InteropServices.COMException or InvalidCastException) { return false; }
    }

    private static DateTime SafeCreationTime(string dir)
    {
        try { return Directory.GetCreationTimeUtc(dir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DateTime.MaxValue; } // unknown: keep it
    }

    // Directory enumeration can still throw mid-iteration (e.g. a folder vanishes); stop that rule quietly.
    private static IEnumerable<T> SafeEnumerate<T>(IEnumerable<T> source)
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
