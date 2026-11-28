using System.Globalization;
using System.Text;
using System.Text.Json;
using KodiakCleaner.Core.Tools.Archives;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>One step of a USB Writer job and how long it took.</summary>
public sealed class JobStep
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public double Seconds { get; set; }
    /// <summary>Bytes the step wrote or read, when it's a copy or a check (0 otherwise), for its speed.</summary>
    public double Bytes { get; set; }
    /// <summary>The step's planned weight (bytes, roughly), so the time it took teaches the next estimate.</summary>
    public double Weight { get; set; }
}

/// <summary>One USB Writer job: what it was, on which drive, how it went and how long each step took.</summary>
public sealed class JobRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime When { get; set; }
    public string Job { get; set; } = "";
    public string Image { get; set; } = "";
    public long ImageBytes { get; set; }
    public string Drive { get; set; } = "";
    public long DriveBytes { get; set; }
    /// <summary>The choices that change how long it takes, in words: "NTFS, GPT, convert fast, 3 of 7 editions, check on".</summary>
    public string Choices { get; set; } = "";
    /// <summary>Done, Stopped or Failed.</summary>
    public string Outcome { get; set; } = "";
    public string? Problem { get; set; }
    public double Seconds { get; set; }
    public List<JobStep> Steps { get; set; } = [];
    /// <summary>install.esd (or install.swm) bytes converted, 0 when nothing was.</summary>
    public long ConvertBytes { get; set; }
    public bool FastConvert { get; set; }
    public string? LogPath { get; set; }
}

/// <summary>
/// USB Writer History (Ted, 2026-11-28: see how long things take and what would make them faster). Kept only on this PC, in
/// Reports\Archives and Discs\USB Writer History.json, newest first, at most <see cref="Kept"/> jobs; nothing is ever sent anywhere.
/// Any job can be removed, or all of them cleared. Past conversions also make the time estimate before converting better.
/// </summary>
public static class JobHistory
{
    public const int Kept = 200;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly object Gate = new();

    public static string? FilePath => ArchiveLog.Folder is { } f ? Path.Combine(f, "USB Writer History.json") : null;

    /// <summary>The step names people see.</summary>
    public static string StepName(string key) => key switch
    {
        "wipe" => "Remove Partitions",
        JobProgress.Placeholder => "Read the Image",
        "badblocks" => "Bad-Block Check",
        "partition" => "Partition and Format",
        "copy" => "Copy Files",
        "start" => "Copy Start-Up Files",
        "split" => "Split Install.wim",
        "convert" => "Convert to Install.wim",
        "bootfiles" => "2023-Signed Start-Up Files",
        "persistence" => "Persistence",
        "verify" => "Check the Drive",
        "finish" => "Finish",
        "write" => "Write the Image",
        _ => key,
    };

    public static List<JobRecord> Load()
    {
        lock (Gate)
        {
            try
            {
                return FilePath is { } p && File.Exists(p) ? JsonSerializer.Deserialize<List<JobRecord>>(File.ReadAllText(p), Json) ?? [] : [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return []; }
        }
    }

    private static void Save(List<JobRecord> records)
    {
        if (FilePath is not { } p) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            var temp = p + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(records, Json));
            File.Move(temp, p, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static void Add(JobRecord record)
    {
        lock (Gate)
        {
            var all = Load();
            all.Insert(0, record);
            if (all.Count > Kept) all.RemoveRange(Kept, all.Count - Kept);
            Save(all);
        }
    }

    public static void Remove(IEnumerable<string> ids)
    {
        lock (Gate)
        {
            var gone = ids.ToHashSet();
            var all = Load();
            all.RemoveAll(r => gone.Contains(r.Id));
            Save(all);
        }
    }

    public static void Clear()
    {
        lock (Gate)
        {
            try { if (FilePath is { } p && File.Exists(p)) File.Delete(p); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Save([]); }
        }
    }

    /// <summary>
    /// Seconds per GB of install.esd that converting took on this PC, from the latest finished jobs with the same compression
    /// (null when there are none yet).
    /// </summary>
    public static double? ConvertSecondsPerGb(IEnumerable<JobRecord> records, bool fast)
    {
        var rates = records
            .Where(r => r.Outcome == "Done" && r.ConvertBytes > 0 && r.FastConvert == fast)
            .Select(r => r.Steps.Where(s => s.Key == "convert").Sum(s => s.Seconds) / (r.ConvertBytes / 1e9))
            .Where(x => x > 0)
            .Take(5)
            .ToList();
        return rates.Count > 0 ? rates.Average() : null;
    }

    /// <summary>
    /// Seconds per unit of weight for each kind of step on this PC: the middle value of the last 10 finished jobs that had it. Fed to
    /// <see cref="JobProgress.Rates"/> so the time left matches how fast this PC and its drives really are.
    /// </summary>
    public static Dictionary<string, double> Rates(IEnumerable<JobRecord> records)
    {
        var rates = new Dictionary<string, double>();
        var done = records.Where(r => r.Outcome == "Done").ToList();
        foreach (var key in done.SelectMany(r => r.Steps).Select(s => s.Key).Where(k => k != JobProgress.Placeholder).Distinct())
        {
            var seen = done.SelectMany(r => r.Steps.Where(s => s.Key == key && s.Weight > 0 && s.Seconds >= 1)).Take(10).Select(s => s.Seconds / s.Weight).OrderBy(x => x).ToList();
            if (seen.Count > 0) rates[key] = seen[seen.Count / 2];
        }
        return rates;
    }

    /// <summary>"12:05" or "1:02:03".</summary>
    public static string Duration(double seconds) => Util.ProgressClock.FormatElapsed(TimeSpan.FromSeconds(seconds));

    /// <summary>A step's speed in MB/s, when it moved bytes.</summary>
    public static string Speed(JobStep s) => s.Bytes > 0 && s.Seconds > 0.5 ? $"{s.Bytes / s.Seconds / 1e6:0.0} MB/s" : "";

    /// <summary>Every job and step as CSV (one line per step), for a spreadsheet.</summary>
    public static string ToCsv(IEnumerable<JobRecord> records)
    {
        static string Q(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("When,Job,Image,Image Bytes,Drive,Drive Bytes,Choices,Outcome,Total Seconds,Step,Step Seconds,Step Bytes,MB per Second\r\n");
        foreach (var r in records)
            foreach (var s in r.Steps.DefaultIfEmpty(new JobStep()))
                sb.Append(string.Join(",", Q(r.When.ToString("yyyy-MM-dd HH:mm:ss", inv)), Q(r.Job), Q(r.Image), r.ImageBytes.ToString(inv), Q(r.Drive),
                    r.DriveBytes.ToString(inv), Q(r.Choices), Q(r.Outcome), r.Seconds.ToString("0.0", inv), Q(s.Name), s.Seconds.ToString("0.0", inv),
                    s.Bytes.ToString("0", inv), s.Bytes > 0 && s.Seconds > 0 ? (s.Bytes / s.Seconds / 1e6).ToString("0.00", inv) : "")).Append("\r\n");
        return sb.ToString();
    }
}
