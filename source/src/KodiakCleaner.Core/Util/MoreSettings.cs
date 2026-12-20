using System.Globalization;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// Keep Recent Files For (missing-settings audit, Ted 2026-12-19): how long Keep Temp Files and Keep Recycle Bin Files leave new files
/// alone. Was fixed at 24 hours.
/// </summary>
public static class RecentFiles
{
    public static readonly IReadOnlyList<int> Choices = new[] { 1, 7, 30 };
    public const int DefaultDays = 1;
    public static int Normalize(int days) => Choices.Contains(days) ? days : DefaultDays;
    public static string Label(int days) => days switch { 1 => "1 Day", 7 => "1 Week", 30 => "1 Month", _ => $"{days} Days" };
}

/// <summary>
/// Keep Backups For (Ted, 2026-12-19): the backups Kodiak Cleaner saves before a change (registry, startup, services, scheduled tasks,
/// drivers, settings...) were never deleted. Forever stays the default; otherwise older backups go when Kodiak Cleaner starts, but the
/// newest backup in each folder is always kept, so there is always one to go back to.
/// </summary>
public static class BackupRetention
{
    public static readonly IReadOnlyList<int> Choices = new[] { 0, 30, 90, 365 };
    public const int Forever = 0;
    public static int Normalize(int days) => Choices.Contains(days) ? days : Forever;
    public static string Label(int days) => days switch { 0 => "Forever", 365 => "1 Year", _ => $"{days} Days" };

    /// <summary>
    /// Deletes files under <paramref name="backupsFolder"/> last changed more than <paramref name="days"/> days before <paramref name="now"/>,
    /// except the newest file in each folder. Links and junctions are never followed. Returns how many were deleted.
    /// </summary>
    public static int Prune(string backupsFolder, DateTime now, int days)
    {
        if (Normalize(days) == Forever || !Directory.Exists(backupsFolder)) return 0;
        var cutoff = now.AddDays(-Normalize(days));
        var deleted = 0;
        var pending = new Stack<string>();
        pending.Push(backupsFolder);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            List<FileInfo> files;
            try
            {
                var info = new DirectoryInfo(dir);
                foreach (var sub in info.EnumerateDirectories())
                    if (!sub.Attributes.HasFlag(FileAttributes.ReparsePoint)) pending.Push(sub.FullName);
                files = info.EnumerateFiles().Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint)).ToList();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            var newest = files.OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            foreach (var f in files)
            {
                if (f == newest || f.LastWriteTime >= cutoff) continue;
                try { f.Delete(); deleted++; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        return deleted;
    }
}

/// <summary>
/// Remember How Lists Are Sorted (Ted, 2026-12-19): each table's last sort, by the table's key, saved as
/// "programs=Name:A;services=Status:D" (A = A to Z, D = Z to A).
/// </summary>
public static class ListSorts
{
    public readonly record struct Sort(string Column, bool Descending);

    public static Dictionary<string, string> Parse(string? text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0) continue;
            var value = part[(eq + 1)..];
            if (Read(value) is not null) map[part[..eq]] = value;
        }
        return map;
    }

    public static string Format(IReadOnlyDictionary<string, string> sorts) =>
        string.Join(";", sorts.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => $"{kv.Key}={kv.Value}"));

    public static string Write(string column, bool descending) => $"{column.Replace(";", "").Replace("=", "").Replace(":", "")}:{(descending ? "D" : "A")}";

    public static Sort? Read(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var colon = value.LastIndexOf(':');
        if (colon <= 0) return null;
        var dir = value[(colon + 1)..];
        if (dir is not ("A" or "D")) return null;
        return new Sort(value[..colon], dir == "D");
    }
}

/// <summary>
/// Task Manager's Update Speed (Ted, 2026-12-19; the same four choices on Windows, Linux and Mac, Ted 2026-12-20): how often its numbers
/// and lists change. While the page is open it asks the shared sampler for a snapshot every <see cref="BaseSeconds"/> and shows one in
/// <see cref="OneIn"/>. Every 2 Seconds is the usual choice; the own-use guard can still slow it down when Kodiak Cleaner gets busy.
/// </summary>
public enum UpdateSpeed { Fast, Normal, Slow, Paused }

public static class UpdateSpeeds
{
    public const UpdateSpeed Default = UpdateSpeed.Normal;
    /// <summary>Seconds between the snapshots the page asks for while it's open.</summary>
    public static int BaseSeconds(UpdateSpeed s) => s == UpdateSpeed.Fast ? 1 : 2;
    /// <summary>Samples used: 1 in this many (0 = none).</summary>
    public static int OneIn(UpdateSpeed s) => s switch { UpdateSpeed.Fast or UpdateSpeed.Normal => 1, UpdateSpeed.Slow => 3, _ => 0 };
    public static string Label(UpdateSpeed s) => s switch
    {
        UpdateSpeed.Fast => "Every Second",
        UpdateSpeed.Normal => "Every 2 Seconds",
        UpdateSpeed.Slow => "Every 6 Seconds",
        _ => "Paused",
    };
    public static UpdateSpeed Parse(string? text) => Enum.TryParse<UpdateSpeed>(text, true, out var s) && Enum.IsDefined(s) ? s : Default;
}

/// <summary>Large Files' Show Up To (Ted, 2026-12-19): how many files a search lists. Was fixed at 500.</summary>
public static class LargeFileLimits
{
    public static readonly IReadOnlyList<int> Choices = new[] { 500, 1000, 5000 };
    public const int Default = 500;
    public static int Normalize(int n) => Choices.Contains(n) ? n : Default;
    public static string Label(int n) => n.ToString("N0", CultureInfo.CurrentCulture) + " Files";
}
