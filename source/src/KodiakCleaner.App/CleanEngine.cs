using KodiakCleaner.Core.RegistryTools;
using System.Diagnostics;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>Analyze/clean for one cleaner item. Shared by the Cleaner page and the /autoclean startup run.</summary>
public sealed class TargetRun
{
    public TargetRun(CleanTarget target) => Target = target;
    public CleanTarget Target { get; }
    public AnalysisResult? Files { get; private set; }
    public RecycleBinAnalysis? Bin { get; private set; }
    public string? SkippedBecause { get; private set; }
    /// <summary>For a Windows task: what it would do.</summary>
    public SystemTasks.Plan? Plan { get; private set; }

    public long Bytes => Files?.TotalBytes ?? Bin?.Bytes ?? Plan?.Bytes ?? 0;
    public long Count => Files?.Files.Count ?? Bin?.Items ?? 0;
    public bool Analyzed => Files is not null || Bin is not null || Plan is not null;
    /// <summary>True when the last <see cref="Clean"/> really ran (it wasn't skipped), so it counts as cleaned.</summary>
    public bool Ran { get; private set; }

    /// <summary>The Result column after an analysis.</summary>
    public string AnalyzedStatus => Plan is { } plan ? plan.Note
        : Plural(Count, Target.Kind == CleanTargetKind.RecycleBin ? "item" : "file");

    public static string? RunningBlocker(CleanTarget t)
    {
        // Skip Programs That Are Open off (Ted, 2026-12-19): plain files are cleaned while the program runs; whatever it holds open
        // just fails and is counted. Browser edits change the browser's databases, so they always wait for it to close.
        if (!Settings.Current.SkipOpenPrograms && t.Kind == CleanTargetKind.Files && t.Edit is null) return null;
        foreach (var name in t.BlockingProcesses)
        {
            var procs = Process.GetProcessesByName(name);
            try { if (procs.Length > 0) return name; }
            finally { foreach (var p in procs) p.Dispose(); }
        }
        return null;
    }

    /// <summary>
    /// Plain file items only read folders, so several can be read at once (speed review, Ted 2026-12-11). Windows tasks, the Recycle
    /// Bin and browser edits (and Cookies while Cookies to Keep has sites) still run one at a time, in their turn.
    /// </summary>
    public static bool CanReadAhead(CleanTarget t) => t.Kind == CleanTargetKind.Files && t.Edit is null;

    public void Analyze(CancellationToken ct)
    {
        Files = null;
        Bin = null;
        Plan = null;
        if (Target.RequiresAdmin && Target.Kind == CleanTargetKind.Task && !Elevation.IsAdministrator)
        {
            SkippedBecause = "Skipped: needs administrator";
            return;
        }
        SkippedBecause = RunningBlocker(Target) is { } proc ? $"Skipped: close {Target.Group} first ({proc}.exe is running)" : null;
        if (SkippedBecause is not null) return;
        if (Target.Kind == CleanTargetKind.RecycleBin) Bin = RecycleBinCleaner.Analyze(Settings.Current.RecycleBinMinAge);
        else if (Target.Kind == CleanTargetKind.Task) Plan = SystemTasks.Analyze(Target.TaskId);
        // A browser's Cookies item is a Files item that becomes an edit while Cookies to Keep has sites (0.9.43).
        else if (Target.Edit is { } edit && (Target.Kind == CleanTargetKind.BrowserEdit || CookieKeep.Active))
        {
            var (bytes, note) = BrowserData.Analyze(edit);
            Plan = new SystemTasks.Plan(bytes, note);
        }
        else Files = FileCleaner.Analyze(Target.Rules, ct);
    }

    /// <param name="progress">How far a long Windows task has got (only Wipe Free Space reports it so far).</param>
    /// <returns>Bytes freed, items that could not be removed, and a status line.</returns>
    public (long Freed, int Failed, string Status) Clean(CancellationToken ct, IProgress<TaskProgress>? progress = null)
    {
        Ran = false;
        if (!Analyzed) Analyze(ct);
        if (SkippedBecause is not null) return (0, 0, SkippedBecause);
        if (RunningBlocker(Target) is { } proc) return (0, 0, $"Skipped: close {Target.Group} first ({proc}.exe is running)");
        Ran = true;

        if (Plan is not null)
        {
            Plan = null;
            var (bytes, status) = Target.Edit is { } edit ? BrowserData.Run(edit, ct) : SystemTasks.Run(Target.TaskId, ct, progress);
            return (bytes, 0, status);
        }
        if (Bin is { } bin)
        {
            var (freed, failed) = RecycleBinCleaner.Clean(bin);
            Bin = null;
            return (freed, failed, failed > 0 ? $"Emptied; {TargetRun.Plural(failed, "item")} could not be removed" : "Emptied");
        }
        var r = FileCleaner.Clean(Files!, ct);
        Files = null;
        return (r.BytesFreed, r.FilesFailed, r.FilesFailed > 0
            ? $"Removed {Plural(r.FilesDeleted, "file")}; {r.FilesFailed:N0} in use or protected"
            : $"Removed {Plural(r.FilesDeleted, "file")}");
    }

    /// <summary>"1 file", "2 files".</summary>
    public static string Plural(long n, string noun) => $"{n:N0} {noun}{(n == 1 ? "" : "s")}";

    /// <summary>Every Cleaner item, Your Own Folders' items included (Ted, 2026-12-19).</summary>
    public static IReadOnlyList<CleanTarget> Catalog() =>
        CleanCatalog.Order(CleanCatalog.Build(Settings.Current.TempMinAge, Settings.Current.RecycleBinMinAge).Concat(OwnFolders.Targets()));
}

public static class AutoClean
{
    /// <summary>
    /// Runs the cleaner with the saved selections and no window (Clean When Windows Starts, the jump list's Run Cleaner, the tray's
    /// Run Cleaner Now). Each item goes in a run log, and the moving icon shows while it works (Ted, 2026-12-03).
    /// </summary>
    public static void Run() => Run(CleaningSource.WindowsStart);

    /// <summary>The tray icon's Run Cleaner Now: the same run, recorded as started from the tray icon on Cleaning Reports.</summary>
    public static void RunFromTray() => Run(CleaningSource.TrayIcon);

    private static void Run(CleaningSource source)
    {
        var selected = Settings.Current.CheckedTargets?.ToHashSet();
        using var run = StartRun("Without a Window", "Run Cleaner");
        using var icon = WorkingIcon.Show(run);
        // The same report as a command-line clean (Ted, 0.9.36): a summary at the end of the run log, and the detailed file when
        // Settings > Cleaning > Save a Detailed Report asks for one.
        var report = CleanReports.New("Run Cleaner", command: Integration.AutoCleanArg);
        var (freed, cleaned) = RunItems(TargetRun.Catalog().Where(t => selected?.Contains(t.Id) ?? t.EnabledByDefault), run, report);
        var line = $"Cleaned {TargetRun.Plural(cleaned, "item")} without a window (Windows startup or jump list), {ByteSize.Format(freed)} freed.";
        ActivityLog.Write("Cleaner", line);
        CleanReports.Finish(report, run, source, report.Items.Any(i => i.Failed) ? Cli.Partly : Cli.Ok);
        run.Finish(line);
    }

    /// <summary>
    /// The tray icon's Fix Registry Issues Now (Ted, 2026-12-05): every registry check, then the issues found fixed with a backup
    /// first, the same as /registry on the command line. No window; the moving icon shows while it works and the run log says what
    /// was fixed and where the backup is.
    /// </summary>
    public static void RunRegistry()
    {
        using var run = StartRun("Without a Window", "Fix Registry Issues");
        using var icon = WorkingIcon.Show(run);
        var cats = RegistryScanner.Categories.ToHashSet();
        var found = RegistryScanner.Scan(cats, run.Token, progress: (i, _, category) => run.Step(i, cats.Count, $"Checking the registry: {category}"));
        foreach (var i in found) run.Write($"{i.Category}: {i.Description}  [{i.Location.DisplayKeyPath}]");
        // Recorded for Cleaning Reports like any other cleaning (Ted, 2026-12-05).
        var report = CleanReports.New("Fix Registry Issues");
        report.RegistryChecks.AddRange(RegistryScanner.Categories);
        report.RegistryIssues.AddRange(found.Select(i => new CleanReportRegistryIssue(i.Category, i.Description, i.Location.DisplayKeyPath)));
        var exit = Cli.Ok;
        string line;
        if (found.Count == 0 || run.Token.IsCancellationRequested)
            line = run.Token.IsCancellationRequested ? "Registry check stopped; nothing was changed." : "Registry check from the tray icon found no issues.";
        else
        {
            run.Step(cats.Count, cats.Count, $"Fixing {TargetRun.Plural(found.Count, "registry issue")} (backed up first)");
            var (backup, fixedCount, errors) = RegistryScanner.Fix(found, backup: true);
            foreach (var e in errors) { run.Write("Couldn't fix: " + e); report.Problems.Add("Couldn't fix: " + e); }
            report.RegistryFixed = fixedCount;
            report.RegistryBackup = backup;
            if (errors.Count > 0) exit = Cli.Partly;
            line = $"Fixed {TargetRun.Plural(fixedCount, "registry issue")} from the tray icon" +
                   (errors.Count > 0 ? $", {errors.Count} couldn't be fixed" : "") + "." + (backup is null ? "" : $" Backup: {backup}");
        }
        if (run.Token.IsCancellationRequested) report.Problems.Add("Stopped before anything was fixed.");
        ActivityLog.Write("Registry", line);
        CleanReports.Finish(report, run, CleaningSource.TrayIcon, exit);
        run.Finish(line);
    }

    /// <summary>A run log (and status file, for /status) for a cleaning with no window.</summary>
    public static RunLog StartRun(string kind, string title) =>
        RunLog.Start(Settings.Data.Logs, Settings.Current.KeepActivityLog, kind, title, admin: Elevation.IsAdministrator);

    /// <summary>
    /// Cleans <paramref name="targets"/> unattended and records each one in the Cleaner history. Items with a warning only run
    /// when you click Run Cleaner yourself, never unattended. Each item and its result go in <paramref name="log"/> when given,
    /// and Stop After This Item (the moving icon) ends it between items. Each item also goes in <paramref name="report"/> when given,
    /// with the files its analysis found just before cleaning. Returns the bytes freed and how many items ran.
    /// </summary>
    public static (long Freed, int Cleaned) RunItems(IEnumerable<CleanTarget> targets, RunLog? log = null, CleanReport? report = null)
    {
        long freed = 0;
        int cleaned = 0, n = 0;
        var list = targets.Where(t => t.Warning.Length == 0).ToList();
        var runs = list.Select(t => new TargetRun(t)).ToList();
        // Big Cleaning Safeguard (Ted, 2026-12-06): everything is analyzed first, so a big cleaning is caught before anything goes.
        // Clean then uses these analyses rather than reading again.
        var analyzed = report is not null || Settings.Current.BigCleaningGb > 0;
        if (analyzed)
        {
            log?.Write($"Looking at {TargetRun.Plural(list.Count, "item")} first.");
            // Plain file items are read up to four at a time (speed review, Ted 2026-12-11); results are taken in the list's order.
            using var ahead = new ReadAhead<TargetRun>(runs, r => TargetRun.CanReadAhead(r.Target), r => r.Analyze(CancellationToken.None));
            for (int i = 0; i < runs.Count; i++)
            {
                var r = runs[i];
                if (log?.Token.IsCancellationRequested == true) break;
                try
                {
                    if (ahead.Take(i) is { } early) early.GetAwaiter().GetResult();
                    else r.Analyze(CancellationToken.None);
                }
                catch (Exception e) when (Cli.ItemFailed(e)) { log?.Write($"{r.Target.Group}: {r.Target.Name}: {e.Message}"); }
            }
            if (!BigCleaningGuard.AllowUnattended(runs, line => log?.Write(line), report)) return (0, 0);
        }
        log?.Write($"Cleaning {TargetRun.Plural(list.Count, "item")}.");
        foreach (var run in runs)
        {
            var t = run.Target;
            if (log?.Token.IsCancellationRequested == true) { log.Write($"Stopped before {t.Group}: {t.Name}."); break; }
            log?.Step(n, list.Count, $"{t.Group}: {t.Name}");
            n++;
            try
            {
                var found = analyzed ? run.Files?.Files.ToList() : null;
                var (f, notRemoved, status) = run.Clean(CancellationToken.None, log?.ItemProgress);
                report?.Items.Add(CleanReports.Cleaned(run, found, f, notRemoved, status));
                log?.Write($"[{n}/{list.Count}] {t.Group}: {t.Name}: {status}{(f > 0 ? $", {ByteSize.Format(f)} freed" : "")}");
                if (!run.Ran) continue;
                Settings.Current.History.Record(t.Id, DateTime.UtcNow, f);
                freed += f;
                cleaned++;
            }
            catch (Exception e) when (Cli.ItemFailed(e))
            {
                log?.Write($"[{n}/{list.Count}] {t.Group}: {t.Name}: {e.Message}");
                report?.Items.Add(new CleanReportItem { Group = t.Group, Name = t.Name, Id = t.Id, Result = e.Message, Failed = true });
                report?.Problems.Add($"{t.Group}: {t.Name}: {e.Message}");
            }
        }
        Settings.Current.Save();
        return (freed, cleaned);
    }
}
