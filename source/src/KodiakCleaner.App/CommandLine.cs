using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Programs;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Command-line switches for scripts and system administrators (Ted, 0.8.53): run the Cleaner, scan or fix the registry,
/// and uninstall a program, with no window. Output goes to the console it was started from, everything is written to the
/// activity log, and the exit code says how it went (see <see cref="Help"/>).
/// </summary>
public static partial class Cli
{
    public const int Ok = 0, Partly = 1, BadArgs = 2, NotFinished = 3, NothingRunning = 4, DriveNeedsReplacing = 5;

    private static readonly string[] Commands = { "help", "?", "clean", "deepcleaning", "list-items", "registry", "status", "uninstall", "list-programs", "scan", "drivehealth" };

    /// <summary>The commands that do work, so they get a run log, a status file and the moving tray icon (Ted, 2026-12-03).</summary>
    private static readonly string[] Jobs = { "deepcleaning", "clean", "registry", "uninstall" };

    /// <summary>The run going on now (null for /help, /status and the lists); every <see cref="Output.Line"/> goes into its log.</summary>
    private static RunLog? _run;

    /// <summary>What this run found or did, for the basic report at the end of the run log and the detailed report file (Ted, 2026-12-05).
    /// Null for /uninstall and the commands that aren't jobs.</summary>
    private static CleanReport? _report;

    /// <summary>True when the arguments ask for a command-line run.</summary>
    public static bool IsCommand(string[] args) => args.Any(a => Commands.Contains(Switch(a).Name)) || ToolKey(args) is not null;

    /// <summary>"/items:a,b" or "-items=a,b" gives ("items", "a,b").</summary>
    private static (string Name, string Value) Switch(string arg)
    {
        if (arg.Length < 2 || (arg[0] != '/' && arg[0] != '-')) return ("", "");
        var body = arg.TrimStart('/', '-');
        var cut = body.IndexOfAny(new[] { ':', '=' });
        return cut < 0 ? (body.ToLowerInvariant(), "") : (body[..cut].ToLowerInvariant(), body[(cut + 1)..].Trim('"'));
    }

    /// <summary>The /help text. It comes from <see cref="CommandLineHelp"/>, which Settings › Help › Command Line and the README
    /// follow too (a test keeps them in step).</summary>
    public static string Help => CommandLineHelp.Text(AppInfo.Name, AppInfo.VersionName, Settings.Data.Logs) +
                                 Environment.NewLine + Environment.NewLine + ItemList();

    public static int Run(string[] args)
    {
        var switches = args.Select(Switch).Where(s => s.Name.Length > 0).ToList();
        string? Value(string name) => switches.FirstOrDefault(s => s.Name == name) is { Name.Length: > 0 } s ? s.Value : null;
        bool Has(string name) => switches.Any(s => s.Name == name);
        var quiet = Has("quiet");
        // /silent: no output and no icon, for a fully silent run (the log is still written). The output otherwise goes to the
        // terminal Kodiak Cleaner was started from, when there is one; /console opens a window for it only when asked.
        var silent = Has("silent");
        var console = !silent && Output.Attach(openWindow: Has("console"));
        _toolIcon = null;
        int code = Partly;
        try
        {
            if (Has("help") || Has("?"))
            {
                if (console) Output.Line(Help);
                else if (!quiet && !silent) { ThemeManager.Apply(); Dialogs.Info(Help, $"{AppInfo.Name} Command Line"); }
                return code = Ok;
            }
            if (Has("status")) return code = Status(Has("follow"));
            if (Has("list-items")) return code = ListItems();
            if (Has("list-programs")) return code = ListPrograms();
            if (Has("drivehealth")) return code = DriveHealth(args, Value, Has);
            // A tool's own command (Ted, 2026-12-06): /KEY [what to do] [targets] [/options].
            if (ToolKey(args) is { } tool)
            {
                code = RunTool(tool, args, switches, silent);
                return code;
            }

            // A job: its own run log, status file and (unless /silent or /noicon) the moving icon by the clock.
            // /scan (Ted, 2026-12-05): look only, change nothing, and report what a cleaning would do. On its own it scans the
            // Cleaner page's ticks; with /deepcleaning or /registry it scans those. /scan-only (the old /registry switch) is the same.
            scan = Has("scan") || Has("scan-only");
            var job = Jobs.FirstOrDefault(Has) ?? (Has("scan") ? "clean" : null);
            if (job is not null)
            {
                // /nolog: no run log file this time (the setting Keep an Activity Log turns them off for good); /log: still writes its copy.
                BeginRun(JobTitle(job, Value(job) ?? "", scan), Has, Value, silent);
                if (job != "uninstall")
                {
                    _report = new CleanReport
                    {
                        AppName = AppInfo.Name,
                        Version = AppInfo.VersionName,
                        Title = _run!.Status.Title,
                        Command = string.Join(" ", args),
                        ScanOnly = scan,
                        Administrator = Elevation.IsAdministrator,
                        Started = DateTime.Now,
                    };
                    if (CleanReportWriter.Wanted(Settings.Current.DetailedReport, Has("report"), Has("noreport")))
                        _detailed = CleanReportWriter.Parse(Value("report"), Settings.Current.DetailedReport);
                }
            }
            code = job switch
            {
                "deepcleaning" => DeepClean(Has("all"), Value("add"), Value("remove"), Has("downloads")),
                "clean" => Clean(Value("items")),
                "registry" => Registry(scan, Value("categories")),
                "uninstall" => Uninstall(Value("uninstall") ?? "", quiet),
                _ => Fail(BadArgs, "Nothing to do. Run KodiakCleaner.exe /help for the switches."),
            };
            return code;
        }
        catch (Exception e)
        {
            ActivityLog.Error("Command Line", e);
            return code = Fail(Partly, "Error: " + e.Message);
        }
        finally
        {
            if (_run is { } run)
            {
                var reportFile = FinishReport(code, Has("open"));
                Output.EndProgress(Stopping || run.Token.IsCancellationRequested, code, reportFile);
                run.Finish((Stopping ? "Stopped from the tray icon before the end. " : "") + $"Exit code {code}: " +
                           (CommandLineHelp.ExitCodes.FirstOrDefault(c => c.Code == code)?.Meaning ?? ""));
                run.Dispose();
                _run = null;
                _report = null;
                _detailed = null;
            }
            _toolIcon?.Dispose();
            _toolIcon = null;
            Output.Done();
        }
    }

    /// <summary>
    /// Starts a run that changes things or takes a while: its own run log (unless /nolog), a status file for /status, the progress bar or
    /// @progress lines, and (unless /silent or /noicon) the moving icon by the clock. Ended in <see cref="Run"/>'s finally.
    /// </summary>
    private static void BeginRun(string title, Func<string, bool> Has, Func<string, string?> value, bool silent)
    {
        _run = RunLog.Start(Settings.Data.Logs, Settings.Current.KeepActivityLog && !Has("nolog"), "Command Line", title, value("log"), Elevation.IsAdministrator);
        _run.Echo = Output.Raw;
        _run.Changed += Output.Progress;
        // Progress is on unless the setting or /nobar (/noprogress) turns it off: the bar on a terminal, @progress lines when
        // another program captures the output (Ted, 0.9.32). /progress asks for the lines even on a terminal.
        var noBar = Has("nobar") || Has("noprogress");
        if (Has("progress") && !noBar) Output.StartProgress(_run.Status.StartedUtc);
        else if (ShowBar(Settings.Current.TerminalBar, Has("bar"), noBar)) Output.StartBar(_run.Status.StartedUtc);
        Output.Raw($"{AppInfo.Name} {AppInfo.VersionName}: {_run.Status.Title}." + (_run.Status.LogFile is { } f ? $" Log: {f}" : ""));
        if (!silent && !Has("noicon")) _toolIcon = WorkingIcon.Show(_run);
    }

    /// <summary>The run's name, for its log file, report and /status: "Clean Everything", "Clean Everything Scan", "Uninstall Program Name".</summary>
    private static string JobTitle(string job, string value, bool scan = false) => job switch
    {
        "clean" => scan ? "Cleaner Scan" : "Clean",
        "deepcleaning" => scan ? "Clean Everything Scan" : "Clean Everything",
        "registry" => scan ? "Registry Scan" : "Registry",
        "uninstall" => value.Length > 0 ? "Uninstall " + value : "Uninstall",
        _ => job,
    };

    /// <summary>True for /scan: every item is analyzed, nothing is removed, fixed or recorded.</summary>
    private static bool scan;

    /// <summary>The detailed report file this run saves (format, and a path from /report:"file"), or null for none.</summary>
    private static (DetailedReportFormat Format, string? Path)? _detailed;

    /// <summary>
    /// The end of a job (Ted, 2026-12-05): the basic report (a few lines: what was or would be freed, the biggest items, the registry)
    /// into the terminal and the run log, then the detailed report file when the setting or /report asks for one. Returns its path.
    /// </summary>
    private static string? FinishReport(int code, bool open)
    {
        if (_report is not { } report || _run is not { } run) return null;
        report.Finished = DateTime.Now;
        report.ExitCode = code;
        report.RunLog = run.Status.LogFile;
        report.Problems.AddRange(ProblemList);
        Output.Line("");
        foreach (var line in report.Summary()) Output.Line(line);
        if (_detailed is not { } detailed)
        {
            CleanReports.Record(report, CleaningSource.CommandLine, null);
            return null;
        }
        try
        {
            var file = CleanReports.Save(report, detailed.Format, detailed.Path);
            Output.Line($"Detailed report: {file}");
            CleanReports.Record(report, CleaningSource.CommandLine, file);
            if (open) Shell.OpenFile(file);
            return file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Output.Line("The detailed report couldn't be saved: " + e.Message);
            CleanReports.Record(report, CleaningSource.CommandLine, null);
            return null;
        }
    }

    /// <summary>A report line for one item, or null when there's no report.</summary>
    private static CleanReportItem? ReportItem(CleanTarget t)
    {
        if (_report is null) return null;
        var item = new CleanReportItem { Group = t.Group, Name = t.Name, Id = t.Id };
        _report.Items.Add(item);
        return item;
    }

    /// <summary>
    /// /scan for one item: analyze it (as the Cleaner page's Analyze does) and say what cleaning would remove. Nothing changes.
    /// Returns the status line.
    /// </summary>
    private static string ScanItem(CleanTarget t, CleanReportItem? item)
    {
        var run = new TargetRun(t);
        run.Analyze(_run?.Token ?? CancellationToken.None);
        string status;
        if (run.SkippedBecause is { } why)
        {
            status = why;
            if (item is not null) item.Skipped = true;
        }
        else if (run.Plan is { } plan)
            status = plan.Bytes > 0 ? $"Would free about {ByteSize.Format(plan.Bytes)} ({plan.Note})" : plan.Note;
        else
            status = run.Count == 0 ? "Nothing to remove"
                : $"Would remove {TargetRun.Plural(run.Count, t.Kind == CleanTargetKind.RecycleBin ? "item" : "file")}, {ByteSize.Format(run.Bytes)}";
        if (item is not null)
        {
            item.Result = status;
            if (!item.Skipped)
            {
                item.Bytes = run.Bytes;
                item.FileCount = run.Count;
                if (run.Files is { } files) item.SetFiles(files.Files);
            }
        }
        return status;
    }

    /// <summary>A real clean of one item, with what it found going into the report first. Returns the same as <see cref="TargetRun.Clean"/>.</summary>
    private static (TargetRun Run, long Freed, int NotRemoved, string Status) CleanItem(CleanTarget t, CleanReportItem? item, TargetRun? analyzed = null)
    {
        var run = analyzed ?? new TargetRun(t);
        List<FoundFile>? found = null;
        if (item is not null)
        {
            if (!run.Analyzed) run.Analyze(CancellationToken.None);
            found = run.Files?.Files.ToList();
        }
        var (f, notRemoved, status) = run.Clean(CancellationToken.None, _run?.ItemProgress);
        if (item is not null)
        {
            item.Result = status;
            item.Skipped = !run.Ran;
            item.Bytes = f;
            item.FileCount = found?.Count ?? 0;
            item.Failed = notRemoved > 0;
            if (found is not null) item.SetFiles(found);
        }
        return (run, f, notRemoved, status);
    }

    /// <summary>
    /// Big Cleaning Safeguard (Ted, 2026-12-06) before a real clean: every item is analyzed first, then a big cleaning is backed up or
    /// stopped as Settings > Cleaning says (the command line can't ask). Returns the analyses to clean with, or null to stop.
    /// </summary>
    private static Dictionary<CleanTarget, TargetRun>? Guard(IReadOnlyList<CleanTarget> targets)
    {
        var runs = new Dictionary<CleanTarget, TargetRun>();
        if (Settings.Current.BigCleaningGb <= 0) return runs;
        Output.Line("Looking at every item first (Big Cleaning Safeguard).");
        foreach (var t in targets)
        {
            var run = new TargetRun(t);
            try { run.Analyze(_run?.Token ?? CancellationToken.None); }
            catch (Exception e) when (ItemFailed(e)) { continue; }
            runs[t] = run;
        }
        if (BigCleaningGuard.AllowUnattended(runs.Values.ToList(), Output.Line, _report)) return runs;
        Problem("Big Cleaning Safeguard stopped the cleaning");
        return null;
    }

    /// <summary>
    /// An error that ends one item but not the whole run (Ted, 2026-12-03): files in use or protected, and a Windows component
    /// that fails or isn't there (a COM handler such as Storage Sense). The item is logged as failed and the run goes on.
    /// </summary>
    public static bool ItemFailed(Exception e) =>
        e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or NotImplementedException
            or NotSupportedException or InvalidOperationException or System.ComponentModel.Win32Exception;

    /// <summary>Stop After This Item from the moving icon.</summary>
    private static bool Stopping => _run?.Token.IsCancellationRequested == true;

    private static void Step(int done, int total, string now) => _run?.Step(done, total, now);

    /// <summary>
    /// What went wrong in this run, one line each ("Windows: Temporary Files: Removed 120 files, 3 in use"), so the end of the run
    /// names them instead of "see above" (Ted, 0.9.33) and the last @progress line carries them as "problems".
    /// </summary>
    private static readonly List<string> Problems = new();

    private static void Problem(string text) { lock (Problems) Problems.Add(text); }

    /// <summary>The closing lines: "finished" or "finished, with N problems:" and each one.</summary>
    private static void Finished(string what)
    {
        List<string> list;
        lock (Problems) list = Problems.ToList();
        if (list.Count == 0) { Output.Line($"{what} finished."); return; }
        Output.Line($"{what} finished, with {TargetRun.Plural(list.Count, "problem")}:");
        foreach (var p in list) Output.Line("  - " + p);
    }

    internal static IReadOnlyList<string> ProblemList { get { lock (Problems) return Problems.ToList(); } }

    private static long Length(string file)
    {
        try { return new FileInfo(file).Length; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>
    /// /status (Ted, 2026-12-03): what every running Kodiak Cleaner is doing, from their status files. /follow then prints each new
    /// line of the running jobs' logs until they end.
    /// </summary>
    private static int Status(bool follow)
    {
        var logs = Settings.Data.Logs;
        var running = RunStatus.Running(logs).Where(s => s.Pid != Environment.ProcessId).ToList();
        Output.Line(RunStatus.Describe(running, RunStatus.Last(logs), DateTime.UtcNow));
        if (!running.Any(s => s.Busy)) return NothingRunning;
        if (!follow) return Ok;

        // Each running job's log, by file, from the end of what's there so only new lines print.
        var watched = running.Where(s => s.Busy && s.LogFile is not null).ToDictionary(s => s.LogFile!, s => Length(s.LogFile!), StringComparer.OrdinalIgnoreCase);
        if (watched.Count == 0)
        {
            Output.Line("");
            Output.Line("There's no log to follow (Settings > Application > Keep an Activity Log is off).");
            return Ok;
        }
        Output.Line("");
        Output.Line("Following the log (Ctrl+C stops following; the job keeps running):");
        var many = watched.Count > 1;
        while (watched.Count > 0)
        {
            Thread.Sleep(500);
            var still = RunStatus.Running(logs).Where(s => s.LogFile is not null).Select(s => s.LogFile!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in watched.Keys.ToList())
            {
                var position = watched[file];
                foreach (var line in RunStatus.ReadNew(file, ref position)) Output.Line(many ? $"[{Path.GetFileNameWithoutExtension(file)}] {line}" : line);
                watched[file] = position;
                if (!still.Contains(file)) watched.Remove(file);
            }
        }
        Output.Line("The job has finished.");
        return Ok;
    }

    private static int Fail(int code, string message)
    {
        Output.Line(message);
        ActivityLog.Write("Command Line", message);
        return code;
    }

    private static int ListItems()
    {
        Output.Line(ItemList());
        return Ok;
    }

    /// <summary>
    /// Every Cleaner item on this PC with its ID (Ted, 0.9.23: /help lists them too): the first box is the Cleaner page's tick
    /// (/clean), the second the Clean Everything tick (/deepcleaning). Caution items run only from /deepcleaning.
    /// </summary>
    public static string ItemList()
    {
        var ticked = Settings.Current.CheckedTargets?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var deep = DeepCleaning.Chosen(Settings.Current.DeepCleaningItems);
        var lines = new List<string>
        {
            "Cleaner items on this PC, for /items:, /add: and /remove:",
            "First box: ticked on the Cleaner page (/clean). Second box: ticked for Clean Everything (/deepcleaning).",
            "",
            $"[ ] [ ] {DeepCleaning.RegistryId,-34} Registry: every registry check below at once (for /add: and /remove:)",
        };
        foreach (var c in RegistryScanner.Categories)
            lines.Add($"[ ] {(deep.Contains(DeepCleaning.RegistryIdFor(c)) ? "[x]" : "[ ]")} {DeepCleaning.RegistryIdFor(c),-34} Registry: {c} (fixes backed up first; Clean Everything only)");
        foreach (var t in TargetRun.Catalog().OrderBy(t => t.Group).ThenBy(t => t.Name))
        {
            var on = ticked?.Contains(t.Id) ?? t.EnabledByDefault;
            lines.Add($"{(on ? "[x]" : "[ ]")} {(deep.Contains(t.Id) ? "[x]" : "[ ]")} {t.Id,-34} {t.Group}: {t.Name}" +
                      (t.Warning.Length > 0 ? " (caution: only with /deepcleaning)" : ""));
        }
        return string.Join(Environment.NewLine, lines);
    }

    private static int ListPrograms()
    {
        foreach (var p in ProgramInventory.List())
            Output.Line($"{p.Name}\t{p.Version}\t{(p.IsProductCode ? p.KeyName.ToUpperInvariant() : "")}");
        return Ok;
    }

    private static int Clean(string? items)
    {
        var catalog = TargetRun.Catalog();
        IEnumerable<CleanTarget> chosen;
        if (items is not null)
        {
            var wanted = items.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (wanted.Count == 0) return Fail(BadArgs, "Name at least one item: /items:ID,ID. Run /list-items for the IDs.");
            var unknown = wanted.Where(w => !catalog.Any(t => t.Id.Equals(w, StringComparison.OrdinalIgnoreCase))).ToList();
            if (unknown.Count > 0) return Fail(BadArgs, $"Unknown item(s): {string.Join(", ", unknown)}. Run /list-items for the IDs.");
            chosen = catalog.Where(t => wanted.Contains(t.Id));
        }
        else
        {
            var ticked = Settings.Current.CheckedTargets?.ToHashSet(StringComparer.OrdinalIgnoreCase);
            chosen = catalog.Where(t => ticked?.Contains(t.Id) ?? t.EnabledByDefault);
        }

        long freed = 0;
        int cleaned = 0, failed = 0, n = 0;
        var list = chosen.ToList();
        var analyzed = scan ? new Dictionary<CleanTarget, TargetRun>() : Guard(list.Where(t => t.Warning.Length == 0).ToList());
        if (analyzed is null) { Finished("Cleaning"); return Partly; }
        Output.Line(scan ? $"Scanning {TargetRun.Plural(list.Count, "item")}. Nothing will be removed (/scan)." : $"Cleaning {TargetRun.Plural(list.Count, "item")}.");
        foreach (var t in list)
        {
            if (Stopping) { Output.Line($"Stopped before {t.Group}: {t.Name}."); Problem($"Stopped before {t.Group}: {t.Name}"); failed++; break; }
            Step(n++, list.Count, $"{t.Group}: {t.Name}");
            if (t.Warning.Length > 0) { Output.Line($"Skipped {t.Group}: {t.Name} (has a caution; clean it from the Cleaner page)"); continue; }
            var item = ReportItem(t);
            try
            {
                if (scan) { Output.Line($"{t.Group}: {t.Name}: {ScanItem(t, item)}"); continue; }
                var (run, f, notRemoved, status) = CleanItem(t, item, analyzed.GetValueOrDefault(t));
                Output.Line($"{t.Group}: {t.Name}: {status}{(f > 0 ? $", {ByteSize.Format(f)} freed" : "")}");
                if (!run.Ran) continue;
                Settings.Current.History.Record(t.Id, DateTime.UtcNow, f);
                freed += f;
                cleaned++;
                if (notRemoved > 0) { failed++; Problem($"{t.Group}: {t.Name}: {status}"); }
            }
            catch (Exception e) when (ItemFailed(e))
            {
                failed++;
                Output.Line($"{t.Group}: {t.Name}: {e.Message}");
                Problem($"{t.Group}: {t.Name}: {e.Message}");
                if (item is not null) { item.Failed = true; item.Result = e.Message; }
            }
        }
        if (scan)
        {
            var found = $"Scanned {TargetRun.Plural(list.Count, "item")} from the command line: {ByteSize.Format(_report?.TotalBytes ?? 0)} could be freed. Nothing was changed.";
            Output.Line(found);
            ActivityLog.Write("Cleaner", found);
            return failed > 0 ? Partly : Ok;
        }
        Settings.Current.Save();
        var line = $"Cleaned {TargetRun.Plural(cleaned, "item")} from the command line, {ByteSize.Format(freed)} freed.";
        Output.Line(line);
        ActivityLog.Write("Cleaner", line);
        if (failed > 0) Finished("Cleaning");
        return failed > 0 ? Partly : Ok;
    }

    /// <summary>
    /// /deepcleaning (Ted, 0.9.14 Beta; 0.9.23): the Clean Everything ticks (the Cleaner's Clean Everything window; the recommended list
    /// until saved), or every Cleaner item with /all, plus /add: and minus /remove: items, cautions included (asking for it is the
    /// go-ahead), then every registry check, fixed with a backup first. /downloads adds the Downloads folder items. Nothing asks
    /// or opens a window: every Windows tool starts hidden.
    /// </summary>
    private static int DeepClean(bool all, string? add, string? remove, bool withDownloads)
    {
        var (chosen, registryChecks, unknown) = DeepCleaning.Resolve(TargetRun.Catalog(), Settings.Current.DeepCleaningItems, all,
            DeepCleaning.SplitIds(add), DeepCleaning.SplitIds(remove), withDownloads);
        if (unknown.Count > 0) return Fail(BadArgs, $"Unknown item(s): {string.Join(", ", unknown)}. Run /list-items (or /help) for the IDs.");
        var registry = registryChecks.Count > 0;
        if (chosen.Count == 0 && !registry)
            return Fail(BadArgs, "Nothing to do: no Clean Everything items are ticked. Tick some in the Cleaner's Clean Everything window, or use /all or /add:.");
        var steps = (chosen.Count > 0 ? 1 : 0) + (registry ? 1 : 0);
        var step = 0;
        if (scan) Output.Line("Scan only (/scan): every item is looked at and nothing is removed or fixed.");
        Output.Line($"Clean Everything ({(all ? "everything, /all" : "your Clean Everything ticks")}): " +
                    $"{TargetRun.Plural(chosen.Count, "item")}{(chosen.Any(t => DeepCleaning.IsDownloads(t.Id)) ? ", including the Downloads folder" : "")}" +
                    $"{(registry ? $", then {TargetRun.Plural(registryChecks.Count, "registry check")}" : "; the registry is left alone")}.");
        if (!Elevation.IsAdministrator)
            Output.Line("Not running as administrator: items that need it are skipped. Run from an administrator command prompt to clean everything.");
        Output.Line("Nothing will ask a question or open a window. Please wait until it says it's finished.");

        int failed = 0;
        var grand = chosen.Count + (registry ? registryChecks.Count : 0);
        var analyzed = scan || chosen.Count == 0 ? new Dictionary<CleanTarget, TargetRun>() : Guard(chosen);
        if (analyzed is null) { Finished("Clean Everything"); return Partly; }
        if (chosen.Count > 0)
        {
            Output.Line("");
            Output.Line(scan
                ? $"Step {++step} of {steps}: scanning {TargetRun.Plural(chosen.Count, "item")}."
                : $"Step {++step} of {steps}: cleaning {TargetRun.Plural(chosen.Count, "item")}. Windows' own tasks (Storage Sense, Disk Cleanup items, DISM) can take several minutes each.");
            long freed = 0;
            int cleaned = 0, n = 0;
            foreach (var t in chosen)
            {
                if (Stopping) { Output.Line($"Stopped before {t.Group}: {t.Name}."); Problem($"Stopped before {t.Group}: {t.Name}"); failed++; break; }
                // One count for the whole run: the items, then each registry check (Ted, 0.9.33: a real percent all the way).
                Step(n, grand, $"{t.Group}: {t.Name}");
                Output.Line($"[{++n}/{chosen.Count}] {t.Group}: {t.Name}...");
                var item = ReportItem(t);
                try
                {
                    if (scan) { Output.Line("        " + ScanItem(t, item)); continue; }
                    var (run, f, notRemoved, status) = CleanItem(t, item, analyzed.GetValueOrDefault(t));
                    Output.Line($"        {status}{(f > 0 ? $", {ByteSize.Format(f)} freed" : "")}");
                    if (!run.Ran) continue;
                    Settings.Current.History.Record(t.Id, DateTime.UtcNow, f);
                    freed += f;
                    cleaned++;
                    if (notRemoved > 0) { failed++; Problem($"{t.Group}: {t.Name}: {status}"); }
                }
                catch (Exception e) when (ItemFailed(e))
                {
                    failed++;
                    Output.Line($"        {e.Message}");
                    Problem($"{t.Group}: {t.Name}: {e.Message}");
                    if (item is not null) { item.Failed = true; item.Result = e.Message; }
                }
            }
            if (scan)
            {
                var found = $"Clean Everything scan from the command line: {ByteSize.Format(_report?.TotalBytes ?? 0)} could be freed from {TargetRun.Plural(chosen.Count, "item")}. Nothing was changed.";
                Output.Line(found);
                ActivityLog.Write("Cleaner", found);
            }
            else
            {
            Settings.Current.Save();
            var line = $"Clean Everything from the command line cleaned {TargetRun.Plural(cleaned, "item")}, {ByteSize.Format(freed)} freed.";
            Output.Line(line);
            ActivityLog.Write("Cleaner", line);
            }
        }

        var registryResult = Ok;
        if (registry && !Stopping)
        {
            Output.Line("");
            Output.Line($"Step {++step} of {steps}: checking the registry ({string.Join(", ", registryChecks)}). " +
                        (scan ? "Nothing is fixed (/scan)." : "Each fix is backed up to a .reg file first."));
            registryResult = Registry(scanOnly: scan, categories: registryChecks.Count == DeepCleaning.RegistryChecks.Count ? null : string.Join(",", registryChecks),
                before: chosen.Count, grand: grand);
        }
        Output.Line("");
        Finished(scan ? "Clean Everything scan" : "Clean Everything");
        return failed > 0 || registryResult != Ok ? Partly : Ok;
    }

    /// <param name="before">Steps already done in this run (Clean Everything's items), so the count runs on; <paramref name="grand"/> the run's total.</param>
    private static int Registry(bool scanOnly, string? categories, int before = 0, int grand = 0)
    {
        var all = RegistryScanner.Categories;
        HashSet<string> cats;
        if (categories is null) cats = all.ToHashSet();
        else
        {
            var asked = categories.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var unknown = asked.Where(a => !all.Contains(a, StringComparer.OrdinalIgnoreCase)).ToList();
            if (unknown.Count > 0) return Fail(BadArgs, $"Unknown check(s): {string.Join(", ", unknown)}. The checks are: {string.Join(", ", all)}.");
            cats = all.Where(c => asked.Contains(c, StringComparer.OrdinalIgnoreCase)).ToHashSet();
        }

        // One step per check, so the bar and @progress have a real count (Ted, 0.9.33; it used to say 0 of 0 for the whole scan).
        var total = grand > 0 ? grand : cats.Count;
        var found = RegistryScanner.Scan(cats, progress: (i, _, category) => Step(before + i, total, $"Checking the registry: {category}"));
        foreach (var i in found) Output.Line($"{i.Category}: {i.Description}  [{i.Location.DisplayKeyPath}]");
        if (_report is { } report)
        {
            report.RegistryChecks.AddRange(all.Where(cats.Contains));
            report.RegistryIssues.AddRange(found.Select(i => new CleanReportRegistryIssue(i.Category, i.Description, i.Location.DisplayKeyPath)));
        }
        if (found.Count == 0 || scanOnly)
        {
            var summary = $"Registry scan from the command line found {TargetRun.Plural(found.Count, "issue")}{(scanOnly && found.Count > 0 ? "; nothing was changed (/scan)" : "")}.";
            Output.Line(summary);
            ActivityLog.Write("Registry", summary);
            return Ok;
        }

        Step(Math.Max(0, total - 1), total, $"Fixing {TargetRun.Plural(found.Count, "registry issue")} (backed up first)");
        var (backup, fixedCount, errors) = RegistryScanner.Fix(found, backup: true);
        foreach (var e in errors) { Output.Line("Couldn't fix: " + e); Problem("Registry: couldn't fix " + e); }
        if (_report is { } done) { done.RegistryFixed = fixedCount; done.RegistryBackup = backup; }
        var line = $"Fixed {TargetRun.Plural(fixedCount, "registry issue")} from the command line." + (backup is null ? "" : $" Backup: {backup}");
        Output.Line(line);
        ActivityLog.Write("Registry", line);
        return errors.Count > 0 ? Partly : Ok;
    }

    private static int Uninstall(string which, bool quiet)
    {
        if (which.Length == 0) return Fail(BadArgs, "Name the program: /uninstall:\"Program Name\" or /uninstall:{PRODUCT-CODE}.");
        var installed = ProgramInventory.List();
        var matches = installed.Where(p => p.KeyName.Equals(which, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 0) matches = installed.Where(p => p.Name.Equals(which, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 0) return Fail(BadArgs, $"No installed program is called '{which}'. Run /list-programs for the names and product codes.");
        if (matches.Count > 1)
            return Fail(BadArgs, $"{matches.Count} programs are called '{which}'. Use the product code instead:\n" +
                                 string.Join("\n", matches.Select(m => $"  {m.Name} {m.Version}  {m.KeyName}")));
        var program = matches[0];
        if (SelfGuard.IsKodiakCleaner(program)) return Fail(BadArgs, SelfGuard.Explanation);
        if (!program.CanUninstall) return Fail(BadArgs, $"'{program.Name}' has no uninstaller.");
        if (quiet && !ProgramInventory.CanUninstallQuietly(program))
            return Fail(BadArgs, $"'{program.Name}' doesn't offer a quiet uninstall. Run it without /quiet.");

        Step(0, 0, $"Backing up the registry entries of '{program.Name}'");
        Output.Line($"Backing up the registry entries of '{program.Name}'...");
        var keys = UninstallFlow.Scan(program, UninstallFlow.Places(program, installed)).Where(l => l.Key is not null).Select(l => l.Key!);
        var backup = ProgramInventory.BackupBeforeUninstall(program, keys);

        var started = DateTime.Now;
        using var proc = quiet ? ProgramInventory.StartQuietUninstall(program) : ProgramInventory.StartUninstall(program);
        if (proc is null) return Fail(BadArgs, $"'{program.Name}' has no uninstaller.");
        Step(0, 0, $"Waiting for the '{program.Name}' uninstaller");
        Output.Line($"Waiting for the '{program.Name}' uninstaller...");
        proc.WaitForExit();
        var exit = TryExitCode(proc);

        // Some uninstallers hand over to a helper and exit at once; wait while one is still running (at most 30 minutes).
        var deadline = DateTime.Now.AddMinutes(30);
        int idle = 0;
        while (ProgramInventory.IsStillInstalled(program) && DateTime.Now < deadline && idle < 5)
        {
            idle = UninstallFlow.UninstallHelperRunning(started) ? 0 : idle + 1;
            Thread.Sleep(1000);
        }
        if (ProgramInventory.IsStillInstalled(program))
            return Fail(NotFinished, $"'{program.Name}' is still installed (the uninstaller exited with code {exit?.ToString() ?? "unknown"}). Backup: {backup}");

        ProgramHistoryStore.Add(ProgramChange.Uninstalled, program, "Removed by its own uninstaller (command line)", backup);
        var line = $"Uninstalled '{program.Name}' from the command line. Backup: {backup}";
        Output.Line(line);
        ActivityLog.Write("Programs", line);
        return Ok;
    }

    private static int? TryExitCode(Process p)
    {
        try { return p.ExitCode; }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>
    /// Writes to the console Kodiak Cleaner was started from (it is a window program, so it has to attach to it). Started from a
    /// terminal, the output shows there by itself; started any other way (a shortcut, Task Scheduler) there's no console and nothing
    /// opens, unless /console asks for a window of its own (Ted, 2026-12-03: echo on by default, never at the cost of silence).
    /// While a job runs, each line also goes into its run log.
    /// </summary>
    /// <summary>The live bar (Ted, 2026-12-03): the Settings switch, unless /bar or /nobar decides for this run (/nobar wins).</summary>
    public static bool ShowBar(bool setting, bool bar, bool noBar) => !noBar && (bar || setting);

    private static class Output
    {
        [DllImport("kernel32.dll")] private static extern bool AttachConsole(int processId);
        [DllImport("kernel32.dll")] private static extern bool AllocConsole();
        [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int handle);
        [DllImport("kernel32.dll")] private static extern uint GetConsoleOutputCP();
        [DllImport("kernel32.dll")] private static extern bool SetConsoleOutputCP(uint codePage);
        private static bool _on, _ownWindow;

        // The progress bar at the bottom (Ted, 2026-12-03): only on a real console, redrawn under each new line and every 100 ms.
        private static readonly object Gate = new();
        private static System.Threading.Timer? _barTimer;
        private static string _barText = "";
        private static int _frame, _done, _total;
        private static double? _itemPercent;
        private static DateTime? _itemStarted;
        private static string _now = "Starting";
        private static DateTime _barStarted;
        private static bool _bar, _fancy, _windowsTerminal;
        private static uint _oldCodePage;

        /// <summary>Starts the bar when the output is a console someone is watching (not a file or a pipe).</summary>
        public static void StartBar(DateTime startedUtc)
        {
            if (!_on) return;
            try
            {
                if (Console.IsOutputRedirected)
                {
                    // Captured output (a launcher such as Ted's Fresh Start, a pipe, a log file) can't show a redrawing bar, so it
                    // gets the /progress lines instead, automatically (Ted, 0.9.32: progress on by default, off only when asked).
                    StartProgress(startedUtc);
                    return;
                }
                // Block characters need UTF-8 output; the console's own code page is put back at the end.
                _oldCodePage = GetConsoleOutputCP();
                if (_oldCodePage != 65001 && SetConsoleOutputCP(65001))
                    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true });
                else _oldCodePage = 0;
                _windowsTerminal = Environment.GetEnvironmentVariable("WT_SESSION") is { Length: > 0 };
                _fancy = _windowsTerminal; // Windows Terminal's font has the dotted spinner; older consoles get | / - \
                _barStarted = startedUtc;
                _bar = true;
                Console.CursorVisible = false;
                _barTimer = new System.Threading.Timer(_ => Redraw(), null, 0, 100);
                Console.CancelKeyPress += (_, _) => StopBar(); // Ctrl+C: put the cursor and code page back before closing
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or PlatformNotSupportedException) { _bar = false; }
        }

        public static void Progress(RunStatusEntry s)
        {
            lock (Gate)
            {
                if (s.ItemStartedUtc != _itemStarted) _stepName = s.Now;
                _done = s.Done; _total = s.Total; _now = s.Now; _itemPercent = s.ItemPercent; _itemStarted = s.ItemStartedUtc;
            }
        }

        private static System.Threading.Timer? _plainTimer;
        private static bool _progress;

        /// <summary>
        /// @progress lines (captured output, or /progress): a <see cref="TerminalBar.ProgressLine"/> whenever the step, counts, percent or
        /// detail change (checked every second) and at least every <see cref="TerminalBar.ProgressEvery"/>, plus a last one at the end.
        /// </summary>
        public static void StartProgress(DateTime startedUtc)
        {
            if (!_on) return;
            _barStarted = startedUtc;
            _progress = true;
            _plainTimer = new System.Threading.Timer(_ => ProgressTick("running"), null, 0, 1000);
        }

        /// <summary>The last /progress line, before the run's closing lines: state done (or stopped), every step counted, the exit code.</summary>
        public static void EndProgress(bool stopped, int exitCode, string? report = null)
        {
            if (!_progress) return;
            _plainTimer?.Dispose();
            _plainTimer = null;
            lock (Gate) if (!stopped && _total > 0) _done = _total;
            ProgressTick(stopped ? "stopped" : "done", exitCode, report);
            _progress = false;
        }

        private static string _progressKey = "";
        private static DateTime _progressAt;

        private static void ProgressTick(string state, int? exitCode = null, string? report = null)
        {
            string line;
            lock (Gate)
            {
                if (!_progress) return;
                var now = DateTime.UtcNow;
                var key = $"{state}|{_done}|{_total}|{_now}|{_itemPercent:0.0}";
                if (state == "running" && key == _progressKey && now - _progressAt < TerminalBar.ProgressEvery) return;
                _progressKey = key;
                _progressAt = now;
                var step = _stepName.Length > 0 ? _stepName : _now;
                var detail = _stepName.Length > 0 && _now.StartsWith(_stepName + ": ", StringComparison.Ordinal) ? _now[(_stepName.Length + 2)..] : null;
                line = TerminalBar.ProgressLine(state, _done, _total, step, detail, _itemPercent,
                    _itemStarted is { } item ? now - item : null, now - _barStarted, exitCode,
                    state == "running" ? null : ProblemList, report);
            }
            Raw(line); // the terminal only, not the run log
        }
        private static string _stepName = "";

        private static void Redraw()
        {
            lock (Gate)
            {
                if (!_bar) return;
                try
                {
                    int width;
                    try { width = Console.WindowWidth; } catch (IOException) { width = 80; }
                    var text = TerminalBar.Render(_done, _total, _now, DateTime.UtcNow - _barStarted, _frame++, width, _fancy, itemPercent: _itemPercent,
                        stepElapsed: _itemStarted is { } item ? DateTime.UtcNow - item : null);
                    var pad = _barText.Length > text.Length ? new string(' ', _barText.Length - text.Length) : "";
                    // Windows Terminal also shows the progress on its tab and the taskbar button.
                    var taskbar = _windowsTerminal ? TerminalBar.TaskbarProgress(_total > 0 ? (int)(100 * (_done + (_itemPercent ?? 0) / 100) / _total) : null, indeterminate: _total == 0) : "";
                    Console.Write("\r" + text + pad + taskbar);
                    _barText = text;
                }
                catch (IOException) { _bar = false; }
            }
        }

        /// <summary>Takes the bar off the bottom line (before a new line prints, and at the end).</summary>
        private static void ClearBar()
        {
            if (!_bar || _barText.Length == 0) return;
            Console.Write("\r" + new string(' ', _barText.Length) + "\r");
            _barText = "";
        }

        private static void StopBar()
        {
            _barTimer?.Dispose();
            _barTimer = null;
            _plainTimer?.Dispose();
            _plainTimer = null;
            _progress = false;
            lock (Gate)
            {
                if (!_bar) return;
                try
                {
                    ClearBar();
                    if (_windowsTerminal) Console.Write(TerminalBar.TaskbarProgress(null));
                    Console.CursorVisible = true;
                }
                catch (IOException) { }
                _bar = false;
            }
            if (_oldCodePage != 0) SetConsoleOutputCP(_oldCodePage);
        }

        public static bool Attach(bool openWindow)
        {
            try
            {
                AttachConsole(-1); // the parent's console; fails harmlessly when output is redirected or there is none
                _on = HasOutput();
                if (!_on && openWindow && AllocConsole())
                {
                    // Our own console window (/console only): point .NET's Console at it.
                    var stdout = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
                    Console.SetOut(stdout);
                    _on = _ownWindow = true;
                    Console.Title = AppInfo.Name;
                }
                if (_on && !_ownWindow) Console.WriteLine();
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or IOException) { _on = false; }
            return _on;
        }

        private static bool HasOutput()
        {
            var h = GetStdHandle(-11);
            return h != IntPtr.Zero && h != new IntPtr(-1);
        }

        /// <summary>A line of output (and of the run log while a job runs).</summary>
        public static void Line(string text)
        {
            if (_run is { } run) run.Write(text); // echoes back through Raw
            else Raw(text);
        }

        /// <summary>Straight to the terminal.</summary>
        public static void Raw(string text)
        {
            if (!_on) return;
            lock (Gate)
            {
                try
                {
                    ClearBar();
                    Console.WriteLine(text);
                }
                catch (IOException) { _on = false; }
            }
            if (_bar) Redraw();
        }

        public static void Done()
        {
            StopBar();
            if (!_on) return;
            try
            {
                Console.Out.Flush();
                if (!_ownWindow) return;
                // A window /console opened would vanish with the last line; leave it up a little (Enter closes it sooner).
                Console.WriteLine();
                Console.WriteLine("This window closes in 30 seconds. Press Enter to close it now.");
                var until = DateTime.UtcNow.AddSeconds(30);
                while (DateTime.UtcNow < until)
                {
                    if (Console.KeyAvailable && Console.ReadKey(intercept: true).Key == ConsoleKey.Enter) break;
                    Thread.Sleep(100);
                }
            }
            catch (Exception e) when (e is IOException or InvalidOperationException) { }
        }
    }
}
