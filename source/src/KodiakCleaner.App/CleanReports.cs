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
    /// Settings > General > Save a Detailed Report asks for one. Returns the file's path, or null.
    /// </summary>
    public static string? Finish(CleanReport report, RunLog? log, int exitCode = 0)
    {
        report.Finished = DateTime.Now;
        report.ExitCode = exitCode;
        report.RunLog = log?.Status.LogFile;
        if (log is not null)
            foreach (var line in report.Summary()) log.Write(line);
        if (Settings.Current.DetailedReport == DetailedReportFormat.Off) return null;
        try
        {
            var file = Save(report, Settings.Current.DetailedReport);
            log?.Write($"Detailed report: {file}");
            return file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            log?.Write("The detailed report couldn't be saved: " + e.Message);
            ActivityLog.Write("Cleaner", "The detailed report couldn't be saved: " + e.Message);
            return null;
        }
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
