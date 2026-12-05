using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Util;

/// <summary>
/// How long cleaning reports, cleaning records and run logs are kept (Ted, 2026-12-05): 7, 14, 30, 60 or 90 days, 90 by default.
/// Nothing is kept longer than 90 days. The monthly activity log isn't part of it (it keeps <see cref="ActivityLog.MonthsKept"/> months).
/// </summary>
public static class ReportRetention
{
    public static readonly IReadOnlyList<int> Choices = new[] { 7, 14, 30, 60, 90 };
    public const int Default = 90;

    /// <summary>The saved value, or the default when it isn't one of the choices.</summary>
    public static int Normalize(int days) => Choices.Contains(days) ? days : Default;

    public static string Label(int days) => $"{days} Days";

    /// <summary>The days the running copy keeps (set from the settings file at start and when the setting changes).</summary>
    public static int Days { get; set; } = Default;

    /// <summary>A file dated before this is older than the period.</summary>
    public static DateTime Cutoff(DateTime now, int days) => now.Date.AddDays(-Normalize(days) + 1);

    private static readonly Regex Dated = new(@"^(\d{4}-\d{2}-\d{2})[ _]", RegexOptions.CultureInvariant);

    /// <summary>The date at the start of a report, record or run log name ("2026-12-05 163012 Clean.html"), or null.</summary>
    public static DateTime? DateInName(string fileName) =>
        Dated.Match(fileName) is { Success: true } m &&
        DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>Deletes the files in <paramref name="folder"/> matching <paramref name="pattern"/> whose name is dated before the period.
    /// Files without a date in their name are left alone. Returns how many were deleted.</summary>
    public static int Prune(string folder, string pattern, DateTime now, int days)
    {
        var cutoff = Cutoff(now, days);
        var deleted = 0;
        try
        {
            if (!Directory.Exists(folder)) return 0;
            foreach (var file in Directory.EnumerateFiles(folder, pattern))
            {
                if (DateInName(Path.GetFileName(file)) is not { } d || d >= cutoff) continue;
                try { File.Delete(file); deleted++; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return deleted;
    }
}

/// <summary>Where a cleaning was started from, for the Cleaning Reports page.</summary>
public enum CleaningSource { CleanerPage, DeepCleaning, Schedule, WindowsStart, CommandLine, TrayIcon }

/// <summary>One item of a <see cref="CleaningRecord"/>: names, counts and sizes only.</summary>
public sealed record CleaningRecordItem(string Group, string Name, string Result, long Bytes, long Files, bool Skipped, bool Failed);

/// <summary>
/// The short record every cleaning leaves in Reports\Cleaning Reports\History (Ted, 2026-12-05), for the Cleaning Reports page: when,
/// from where, what each item removed and any problems. Item names, counts and sizes only, never file names or contents (those are in
/// the detailed report, when one is saved).
/// </summary>
public sealed class CleaningRecord
{
    public string Title { get; init; } = "";
    public CleaningSource Source { get; init; }
    public bool ScanOnly { get; init; }
    public DateTime Started { get; init; }
    public DateTime Finished { get; init; }
    public bool Administrator { get; init; }
    public int ExitCode { get; init; }
    public long Bytes { get; init; }
    public long Files { get; init; }
    public List<CleaningRecordItem> Items { get; init; } = new();
    public int RegistryIssues { get; init; }
    public int RegistryFixed { get; init; }
    public List<string> RegistryChecks { get; init; } = new();
    public List<string> Problems { get; init; } = new();
    /// <summary>The detailed report saved with it, if any.</summary>
    public string? Report { get; set; }
    /// <summary>The run log, if any.</summary>
    public string? RunLog { get; init; }

    /// <summary>The file this record was read from (not saved in it).</summary>
    [JsonIgnore] public string? File { get; set; }

    public static CleaningRecord From(CleanReport r, CleaningSource source, string? detailedReport) => new()
    {
        Title = r.Title, Source = source, ScanOnly = r.ScanOnly, Started = r.Started, Finished = r.Finished,
        Administrator = r.Administrator, ExitCode = r.ExitCode, Bytes = r.TotalBytes, Files = r.TotalFiles,
        Items = r.Items.Select(i => new CleaningRecordItem(i.Group, i.Name, i.Result, i.Skipped ? 0 : i.Bytes, i.Skipped ? 0 : i.FileCount, i.Skipped, i.Failed)).ToList(),
        RegistryIssues = r.RegistryIssues.Count, RegistryFixed = r.RegistryFixed, RegistryChecks = r.RegistryChecks.ToList(),
        Problems = r.Problems.ToList(), Report = detailedReport, RunLog = r.RunLog,
    };
}

/// <summary>Reads, writes and prunes <see cref="CleaningRecord"/> files.</summary>
public static class CleaningRecords
{
    public const string FolderName = "History";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Writes the record as "2026-12-05 163012 Clean.json" (a number is added when two runs share a second). Returns its path.</summary>
    public static string Save(CleaningRecord record, string folder)
    {
        Directory.CreateDirectory(folder);
        var stem = Path.GetFileNameWithoutExtension(CleanReportWriter.FileName(record.Started, record.Title, DetailedReportFormat.Text));
        var path = Path.Combine(folder, stem + ".json");
        for (var n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{stem} ({n}).json");
        File.WriteAllText(path, JsonSerializer.Serialize(record, Json), new UTF8Encoding(false));
        record.File = path;
        return path;
    }

    public static CleaningRecord? Read(string file)
    {
        try
        {
            var r = JsonSerializer.Deserialize<CleaningRecord>(File.ReadAllText(file), Json);
            if (r is not null) r.File = file;
            return r;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { return null; }
    }

    /// <summary>Every readable record in the folder, newest first.</summary>
    public static List<CleaningRecord> Load(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return new();
            return Directory.EnumerateFiles(folder, "*.json").Select(Read).OfType<CleaningRecord>()
                .OrderByDescending(r => r.Started).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>
    /// Keeps <paramref name="days"/> days of everything a cleaning leaves: records, detailed reports and run logs. Returns how many files went.
    /// </summary>
    public static int PruneAll(string reportsFolder, string? runsFolder, DateTime now, int days)
    {
        var n = ReportRetention.Prune(Path.Combine(reportsFolder, FolderName), "*.json", now, days);
        foreach (var ext in new[] { "*.html", "*.txt", "*.log" }) n += ReportRetention.Prune(reportsFolder, ext, now, days);
        if (runsFolder is not null) n += ReportRetention.Prune(runsFolder, "*.log", now, days);
        return n;
    }
}
