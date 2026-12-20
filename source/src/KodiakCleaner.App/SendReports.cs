using System.IO;
using System.Net.Http;
using System.Windows;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Send Usage Report and Send Log Report (Ted, 2026-12-11: "enable users to send usage reports directly to me, if they wish ... opt-in,
/// with the user explicitly requesting it ... when generating a log file or debugging, that information could be sent as well").
/// Gathers the report text for <see cref="ReportWindow"/>, which shows every word and sends only when Send is pressed. Nothing here runs
/// on its own, on a timer or from the command line.
/// </summary>
public static class SendReports
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"KodiakCleaner/{AppInfo.Version.ToString(3)}");
        return c;
    }

    /// <summary>Opens the Usage Report window.</summary>
    public static void OpenUsage(Window? owner = null) => ReportWindow.Open(ReportPayload.Usage, owner);

    /// <summary>Opens the Log Report window (Contact &amp; Feedback, and the error pop-up).</summary>
    public static void OpenLog(Window? owner = null) => ReportWindow.Open(ReportPayload.Log, owner);

    private static string TitleOf(string key)
    {
        var vm = Application.Current?.MainWindow?.DataContext as ViewModels.MainViewModel;
        return vm?.TitleOf(key) ?? key;
    }

    /// <summary>The settings a Usage Report lists: choices only, never paths, names or codes.</summary>
    public static IReadOnlyList<(string Name, string Value)> SettingsList()
    {
        var s = Settings.Current;
        string OnOff(bool on) => on ? "On" : "Off";
        return
        [
            ("Animations", OnOff(s.Animations)),
            ("Ask Before Closing During a Task", OnOff(s.AskBeforeClosingTask)),
            ("Check for Updates Automatically", OnOff(s.AutoUpdate)),
            ("Close to System Tray", OnOff(s.CloseToTray)),
            ("Download and Install Updates Automatically", OnOff(s.AutoUpdate && s.AutoInstall)),
            ("Favorites", s.Favorites is null ? "Default" : string.Join(", ", s.Favorites.Select(TitleOf))),
            ("Group the Tools", OnOff(s.GroupTools)),
            ("Hidden Tools", s.HiddenTools.Count == 0 ? "None" : string.Join(", ", s.HiddenTools.Select(TitleOf))),
            ("Install Right Away When Running as Administrator", OnOff(s.AutoUpdate && s.AutoInstall && s.InstallWhenAdmin)),
            ("Keep an Activity Log", OnOff(s.KeepActivityLog)),
            ("Open To", s.OpenTo == OpenToPage.LastPage ? "Last Page Used" : TitleOf(s.OpenTo)),
            ("Open Tools In", s.OpenToolsIn.ToString()),
            ("Optimized Mode", OnOff(s.OptimizedMode)),
            ("Ready Tools", OnOff(s.ReadyAhead)),
            ("Show the Time Guide", OnOff(s.ShowTimeGuide)),
            ("Snap the Window to Screen Edges", OnOff(s.SnapToEdges)),
            ("Start When Windows Starts", OnOff(s.StartWithWindows)),
            ("Text Size", $"{s.TextSize}%"),
        ];
    }

    public static UsageInput UsageInput()
    {
        var s = Settings.Current;
        var bySource = new Dictionary<string, int>(StringComparer.Ordinal);
        try
        {
            foreach (var r in CleaningRecords.Load(CleanReports.RecordsFolder).Where(r => !r.ScanOnly))
            {
                var name = r.Source switch
                {
                    CleaningSource.CleanerPage => "Cleaner page",
                    CleaningSource.DeepCleaning => "Clean Everything",
                    CleaningSource.Schedule => "Schedule",
                    CleaningSource.WindowsStart => "When Windows starts",
                    CleaningSource.CommandLine => "Command line",
                    CleaningSource.TrayIcon => "Tray icon",
                    _ => r.Source.ToString(),
                };
                bySource[name] = bySource.GetValueOrDefault(name) + 1;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new UsageInput(AppInfo.Details, s.Usage.Copy(), s.LaunchCount, SettingsList(), TitleOf, bySource, s.KeepReportsDays, DateTime.UtcNow);
    }

    public static string UsageText() => Scrub(UsageReport.Build(UsageInput()));

    public static string UsageSummary() => Scrub(UsageReport.Summary(UsageInput()));

    /// <summary>The Log Report: details and recent errors, plus this month's activity log and the newest run log when ticked.</summary>
    public static string LogText(bool wholeMonth, bool newestRun)
    {
        var folder = ActivityLog.Folder;
        var errors = ProblemReport.RecentErrors(folder, DateTime.Now);
        string? month = null;
        (string, string)? run = null;
        if (wholeMonth && folder is not null)
            month = Read(Path.Combine(folder, ActivityLog.FileName(DateTime.Now))) ?? "(This month's activity log is empty or turned off.)\n";
        if (newestRun && NewestRunLog() is { } file)
            run = (Path.GetFileName(file), Read(file) ?? "");
        return Scrub(LogReport.Build(AppInfo.Details, errors, month, run));
    }

    public static bool HasRunLog => NewestRunLog() is not null;

    private static string? NewestRunLog()
    {
        try
        {
            var runs = Path.Combine(Settings.Data.Logs, RunLog.RunsName);
            return Directory.Exists(runs) ? Directory.EnumerateFiles(runs, "*.log").OrderByDescending(f => f, StringComparer.Ordinal).FirstOrDefault() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? Read(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string Scrub(string text) => ProblemReport.Scrub(text,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName, Environment.MachineName);

    private static string Name(string kind) => kind switch { ReportPayload.Usage => "Usage", ReportPayload.Error => "Error", _ => "Log" };

    /// <summary>Sends what the window shows. Logged either way (the log names the kind, never the text).</summary>
    public static async Task<ReportResult> SendAsync(string kind, string report, string note, string email, string summary)
    {
        var payload = new ReportPayload(kind, AppInfo.ShortName, "Windows", AppInfo.VersionName, AppInfo.Details.Windows, summary,
            note.Trim(), email.Trim(), report);
        var result = await ReportSender.SendAsync(Http, payload).ConfigureAwait(true);
        ActivityLog.Write("Feedback", result.Ok
            ? $"{Name(kind)} Report sent to www.kodiakcleaner.app ({report.Length:N0} characters), after the preview."
            : $"{Name(kind)} Report not sent: {result.Message}");
        return result;
    }
}
