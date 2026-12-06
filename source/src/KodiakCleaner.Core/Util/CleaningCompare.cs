using System.IO.Compression;
using KodiakCleaner.Core.Cleaning;

namespace KodiakCleaner.Core.Util;

/// <summary>How one cleaning compares with the usual amount (Ted, 2026-12-06).</summary>
public enum CleaningLevel { NoHistory, Less, Usual, More, MuchMore }

/// <summary>One item's change between two cleanings.</summary>
public sealed record CleaningItemChange(string Group, string Name, long Earlier, long Now)
{
    public long Change => Now - Earlier;
}

/// <summary>
/// Compare cleanings (Ted, 2026-12-06: "this report ran and cleaned X; a new one cleaned even more"): a cleaning against the usual
/// amount (the median of the cleanings before it), and two cleanings item by item. Scans that changed nothing don't count.
/// </summary>
public static class CleaningCompare
{
    /// <summary>The usual amount is the median of up to this many earlier cleanings.</summary>
    public const int Window = 10;
    /// <summary>Fewer earlier cleanings than this: there's no usual amount yet.</summary>
    public const int MinHistory = 3;
    /// <summary>"Much more than usual" from this many times the usual amount.</summary>
    public const double MuchMoreTimes = 3;
    /// <summary>A jump smaller than this is never called much more, whatever the ratio (100 MB after a usual 10 MB is no news).</summary>
    public const long MuchMoreAtLeast = 500L * 1024 * 1024;

    /// <summary>A cleaning that removed something (not a scan, not an empty run).</summary>
    public static bool Counts(CleaningRecord r) => !r.ScanOnly && r.Bytes > 0;

    /// <summary>The median freed by the last <see cref="Window"/> cleanings that started before <paramref name="before"/>; null with fewer than <see cref="MinHistory"/>.</summary>
    public static long? Usual(IEnumerable<CleaningRecord> records, DateTime before)
    {
        var last = records.Where(r => Counts(r) && r.Started < before).OrderByDescending(r => r.Started).Take(Window)
            .Select(r => r.Bytes).OrderBy(b => b).ToList();
        if (last.Count < MinHistory) return null;
        return last.Count % 2 == 1 ? last[last.Count / 2] : (last[last.Count / 2 - 1] + last[last.Count / 2]) / 2;
    }

    public static CleaningLevel Level(long bytes, long? usual)
    {
        if (usual is not { } u || u <= 0) return CleaningLevel.NoHistory;
        var times = (double)bytes / u;
        if (times >= MuchMoreTimes && bytes - u >= MuchMoreAtLeast) return CleaningLevel.MuchMore;
        if (times >= 1.5) return CleaningLevel.More;
        if (times <= 0.5) return CleaningLevel.Less;
        return CleaningLevel.Usual;
    }

    /// <summary>The short label for the Cleaning Reports table.</summary>
    public static string Label(long bytes, long? usual) => Level(bytes, usual) switch
    {
        CleaningLevel.NoHistory => "",
        CleaningLevel.MuchMore or CleaningLevel.More => $"{Times(bytes, usual!.Value)} Usual",
        CleaningLevel.Less => "Less Than Usual",
        _ => "About Usual",
    };

    /// <summary>"6.1x", "2x".</summary>
    public static string Times(long bytes, long usual) => usual <= 0 ? "" : $"{Math.Round((double)bytes / usual, 1):0.#}x";

    /// <summary>One sentence: how this cleaning compares with the usual amount.</summary>
    public static string Sentence(long bytes, long? usual, bool scanOnly = false)
    {
        var verb = scanOnly ? "would free" : "freed";
        if (usual is not { } u) return $"It {verb} {ByteSize.Format(bytes)}. After {MinHistory} cleanings, each one is compared with the usual amount.";
        return Level(bytes, usual) switch
        {
            CleaningLevel.MuchMore => $"It {verb} {ByteSize.Format(bytes)}, {Times(bytes, u)} the usual {ByteSize.Format(u)}: much more than usual. Check what it removed.",
            CleaningLevel.More => $"It {verb} {ByteSize.Format(bytes)}, {Times(bytes, u)} the usual {ByteSize.Format(u)}.",
            CleaningLevel.Less => $"It {verb} {ByteSize.Format(bytes)}, less than the usual {ByteSize.Format(u)}.",
            _ => $"It {verb} {ByteSize.Format(bytes)}, about the usual {ByteSize.Format(u)}.",
        };
    }

    /// <summary>The cleaning just before <paramref name="record"/> that removed something, or null.</summary>
    public static CleaningRecord? Previous(IEnumerable<CleaningRecord> records, CleaningRecord record) =>
        records.Where(r => Counts(r) && r.Started < record.Started).OrderByDescending(r => r.Started).FirstOrDefault();

    /// <summary>Every item in either cleaning, biggest change first (items with no change at all are left out).</summary>
    public static List<CleaningItemChange> ItemChanges(CleaningRecord earlier, CleaningRecord now)
    {
        static string Key(CleaningRecordItem i) => i.Group + "\u0001" + i.Name;
        var a = earlier.Items.GroupBy(Key).ToDictionary(g => g.Key, g => (g.First(), g.Sum(i => i.Bytes)));
        var b = now.Items.GroupBy(Key).ToDictionary(g => g.Key, g => (g.First(), g.Sum(i => i.Bytes)));
        return a.Keys.Union(b.Keys)
            .Select(k =>
            {
                var item = b.TryGetValue(k, out var x) ? x.Item1 : a[k].Item1;
                return new CleaningItemChange(item.Group, item.Name, a.TryGetValue(k, out var e) ? e.Item2 : 0, b.TryGetValue(k, out var n) ? n.Item2 : 0);
            })
            .Where(c => c.Change != 0)
            .OrderByDescending(c => Math.Abs(c.Change)).ThenBy(c => c.Group, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Two cleanings side by side, in one sentence (older first).</summary>
    public static string Contrast(CleaningRecord earlier, CleaningRecord now)
    {
        var diff = now.Bytes - earlier.Bytes;
        var when = $"{earlier.Started:MMM d} and {now.Started:MMM d}";
        if (diff == 0) return $"Both cleanings ({when}) freed {ByteSize.Format(now.Bytes)}.";
        var more = diff > 0;
        var times = earlier.Bytes > 0 && more ? $" ({Times(now.Bytes, earlier.Bytes)})" : "";
        return $"The cleaning on {now.Started:MMM d} freed {ByteSize.Format(Math.Abs(diff))} {(more ? "more" : "less")}{times} than the one on {earlier.Started:MMM d}: " +
               $"{ByteSize.Format(now.Bytes)} against {ByteSize.Format(earlier.Bytes)}.";
    }
}

/// <summary>What Big Cleaning Safeguard does when a cleaning is bigger than the limit (Ted, 2026-12-06).</summary>
public enum BigCleaningAction { Ask, BackUp, Stop }

/// <summary>
/// Big Cleaning Safeguard (Ted, 2026-12-06: "back up the data if it exceeds a certain threshold, or prevent cleaning when the amount is
/// too large, and alert the user before proceeding"). A cleaning is big when it would remove more than the size you set, or much more
/// than usual (<see cref="CleaningCompare"/>). Settings > Cleaning chooses what happens: ask first, back the files up first, or don't
/// clean and say why. Cleanings without a window can't ask, so Ask stops them there.
/// </summary>
public static class BigCleaning
{
    public static readonly IReadOnlyList<int> SizeChoices = new[] { 1, 2, 5, 10, 20, 50 };
    public const int DefaultSizeGb = 5;
    /// <summary>Backups are kept this many days, then deleted at the next cleaning.</summary>
    public const int BackupDays = 7;

    public static int NormalizeSize(int gb) => SizeChoices.Contains(gb) ? gb : DefaultSizeGb;

    public static readonly IReadOnlyList<(BigCleaningAction Action, string Label)> Actions = new[]
    {
        (BigCleaningAction.Ask, "Ask Me First"),
        (BigCleaningAction.BackUp, "Back Up the Files First"),
        (BigCleaningAction.Stop, "Don't Clean, Just Tell Me"),
    };

    /// <summary>Why this cleaning counts as big, or null when it doesn't.</summary>
    public static string? Why(long planned, long? usual, int limitGb)
    {
        var limit = (long)NormalizeSize(limitGb) * 1024 * 1024 * 1024;
        var reasons = new List<string>();
        if (planned > limit) reasons.Add($"more than the {NormalizeSize(limitGb)} GB limit");
        if (CleaningCompare.Level(planned, usual) == CleaningLevel.MuchMore) reasons.Add($"{CleaningCompare.Times(planned, usual!.Value)} the usual {ByteSize.Format(usual.Value)}");
        return reasons.Count == 0 ? null : $"{ByteSize.Format(planned)}, {string.Join(" and ", reasons)}";
    }

    /// <summary>
    /// Copies <paramref name="files"/> into one ZIP in <paramref name="folder"/> ("2026-12-06 071500 Cleaning.zip"), each under its
    /// full path (C\Users\...). Files that are in use or gone are left out and counted. Throws IOException when the drive hasn't room
    /// for all of them (checked first, at their full size).
    /// </summary>
    public static (string Zip, int Saved, int Missed) BackUp(IReadOnlyCollection<FoundFile> files, string folder, DateTime now, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder);
        var need = files.Sum(f => f.Size);
        var root = Path.GetPathRoot(Path.GetFullPath(folder));
        if (!string.IsNullOrEmpty(root))
        {
            var free = new DriveInfo(root).AvailableFreeSpace;
            if (free < need + 256L * 1024 * 1024)
                throw new IOException($"Drive {root.TrimEnd('\\')} has {ByteSize.Format(free)} free, not enough for a {ByteSize.Format(need)} backup.");
        }
        var path = Path.Combine(folder, $"{now:yyyy-MM-dd HHmmss} Cleaning.zip");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{now:yyyy-MM-dd HHmmss} Cleaning ({n}).zip");
        int saved = 0, missed = 0;
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var f in files)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using var src = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    var entry = zip.CreateEntry(EntryName(f.Path), CompressionLevel.Fastest);
                    using var dst = entry.Open();
                    src.CopyTo(dst);
                    saved++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { missed++; }
            }
        }
        return (path, saved, missed);
    }

    /// <summary>"C:\Users\Ted\AppData\x.tmp" -> "C/Users/Ted/AppData/x.tmp" (no drive colon, no leading slash).</summary>
    public static string EntryName(string path) =>
        path.Replace(":", "").Replace('\\', '/').TrimStart('/');

    /// <summary>Deletes backups older than <see cref="BackupDays"/>. Returns how many.</summary>
    public static int Prune(string folder, DateTime now) => ReportRetention.Prune(folder, "*.zip", now, BackupDays);
}
