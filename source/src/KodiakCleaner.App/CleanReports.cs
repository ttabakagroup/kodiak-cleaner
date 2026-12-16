using System.IO;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Cleaning reports outside the command line (Ted, 0.9.36): Clean When Windows Starts, the jump list's and tray's Run Cleaner,
/// scheduled cleanings, and the Cleaner page's Save Report button. They use the same <see cref="CleanReport"/> as /clean and /scan.
/// </summary>
public static class CleanReports
{
    /// <summary>Reports\Cleaning Reports.</summary>
    public static string Folder => Path.Combine(Settings.Data.Reports, CleanReport.FolderName);

    /// <summary>Reports\Cleaning Reports\History: one short record per cleaning, for Cleaning Reports (Ted, 2026-12-05).</summary>
    public static string RecordsFolder => Path.Combine(Folder, CleaningRecords.FolderName);

    /// <summary>Raised (on any thread) after a cleaning saved its record, so Cleaning Reports can show it.</summary>
    public static event Action? RecordSaved;

    /// <summary>
    /// Saves the short record of a cleaning (every cleaning, whatever the detailed-report setting says; item names, counts and sizes only)
    /// and prunes what's older than Keep Reports and Logs For. Never throws.
    /// </summary>
    public static void Record(CleanReport report, CleaningSource source, string? detailedReport)
    {
        try
        {
            CleaningRecords.Save(CleaningRecord.From(report, source, detailedReport), RecordsFolder);
            PruneNow();
            RecordSaved?.Invoke();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            ActivityLog.Write("Cleaner", "The cleaning record couldn't be saved: " + e.Message);
        }
    }

    /// <summary>Deletes records, detailed reports, run logs and each tool's reports older than Keep Reports and Logs For (at start, after
    /// each cleaning, on a change; tool reports also when the next one is saved).</summary>
    public static void PruneNow()
    {
        var gone = CleaningRecords.PruneAll(Folder, Path.Combine(Settings.Data.Logs, RunLog.RunsName), DateTime.Now, ReportRetention.Days)
                 + ToolReport.PruneAll(Settings.Data.Reports, DateTime.Now, ReportRetention.Days);
        if (gone > 0) ActivityLog.Write("Cleaner", $"Deleted {gone:N0} report and run log file(s) older than {ReportRetention.Days} days.");
    }

    public static CleanReport New(string title, bool scanOnly = false, string command = "") => new()
    {
        AppName = AppInfo.Name,
        Version = AppInfo.VersionName,
        Title = title,
        Command = command,
        ScanOnly = scanOnly,
        Administrator = Elevation.IsAdministrator,
        Started = DateTime.Now,
    };

    /// <summary>The format the Save Report button uses: the setting's, or HTML when the setting is Off.</summary>
    public static DetailedReportFormat ButtonFormat => Settings.Current.DetailedReport == DetailedReportFormat.Off
        ? DetailedReportFormat.Html : Settings.Current.DetailedReport;

    /// <summary>The report page's colors: the current color scheme, or the page's own defaults when the theme can't be read.</summary>
    public static ReportStyle Style()
    {
        try
        {
            if (System.Windows.Application.Current is { } app && !app.Dispatcher.CheckAccess())
                return app.Dispatcher.Invoke(Style);
            ThemeManager.Apply();
            return SystemInfoViewModel.CurrentStyle();
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or NullReferenceException or TaskCanceledException)
        {
            return new ReportStyle("", "", "", "", "", "", "", "");
        }
    }

    /// <summary>Saves the report in Reports\Cleaning Reports (or <paramref name="path"/>) and returns its path. Throws on a write error.</summary>
    public static string Save(CleanReport report, DetailedReportFormat format, string? path = null) =>
        CleanReportWriter.Save(report, format, Folder, path, Style());

    /// <summary>
    /// The end of a cleaning with no window: the short summary at the end of its run log, then the detailed report file when
    /// Settings > Cleaning > Save a Detailed Report asks for one. Returns the file's path, or null.
    /// </summary>
    public static string? Finish(CleanReport report, RunLog? log, CleaningSource source, int exitCode = 0)
    {
        report.Finished = DateTime.Now;
        report.ExitCode = exitCode;
        report.RunLog = log?.Status.LogFile;
        if (log is not null)
            foreach (var line in report.Summary()) log.Write(line);
        string? file = null;
        if (Settings.Current.DetailedReport != DetailedReportFormat.Off)
        {
            try
            {
                file = Save(report, Settings.Current.DetailedReport);
                log?.Write($"Detailed report: {file}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                log?.Write("The detailed report couldn't be saved: " + e.Message);
                ActivityLog.Write("Cleaner", "The detailed report couldn't be saved: " + e.Message);
            }
        }
        Record(report, source, file);
        return file;
    }

    /// <summary>A report line for one item after an analysis: what it would remove and its files. Nothing is changed.</summary>
    public static CleanReportItem Analyzed(TargetRun run, string status)
    {
        var item = new CleanReportItem { Group = run.Target.Group, Name = run.Target.Name, Id = run.Target.Id, Result = status };
        if (run.SkippedBecause is not null || !run.Analyzed) { item.Skipped = true; return item; }
        item.Bytes = run.Bytes;
        item.FileCount = run.Count;
        if (run.Files is { } files) item.SetFiles(files.Files);
        return item;
    }

    /// <summary>A report line for one item after a clean. <paramref name="found"/> is what its analysis found just before.</summary>
    public static CleanReportItem Cleaned(TargetRun run, IReadOnlyList<FoundFile>? found, long freed, int notRemoved, string status)
    {
        var item = new CleanReportItem
        {
            Group = run.Target.Group, Name = run.Target.Name, Id = run.Target.Id, Result = status,
            Skipped = !run.Ran, Bytes = freed, FileCount = found?.Count ?? 0, Failed = notRemoved > 0,
        };
        if (found is not null) item.SetFiles(found);
        return item;
    }
}
