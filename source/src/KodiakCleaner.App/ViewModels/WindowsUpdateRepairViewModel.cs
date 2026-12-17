using System.Collections.ObjectModel;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A Windows Update Repair step with its tick box (Advanced) and how it went this time.</summary>
public sealed class UpdateRepairStepRow(UpdateRepairStep step) : ObservableObject
{
    public UpdateRepairStep Step { get; } = step;
    public string Title => Step.Title;
    public string Explain => Step.Explain;
    public string Caution => Step.Caution;
    public bool HasCaution => Step.Caution.Length > 0;

    private bool _isChecked = step.Recommended;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }

    private string _result = "";
    public string Result { get => _result; set => Set(ref _result, value); }
}

/// <summary>
/// Windows Update Repair (Ted's audit, 2026-12-16): one button makes a restore point, stops the update services, renames the
/// download cache and signature store so Windows makes fresh ones, and starts the services again. Advanced ticks each step, adds
/// DISM's image repair (the ticks are saved, and the one button runs them: Ted, 2026-12-16) and removes the old copies an earlier repair left. Needs administrator rights.
/// </summary>
public sealed class WindowsUpdateRepairViewModel : ObservableObject, ILoadOnFirstVisit
{
    private const string Tool = "Windows Update Repair";
    // Windows' own tools from System32 (named here, not inline, so they aren't taken for task titles).
    private const string ScExe = "sc.exe", NetExe = "net.exe", DismExe = "dism.exe", UsoClient = "UsoClient.exe";

    public WindowsUpdateRepairViewModel()
    {
        var saved = Settings.Current.UpdateRepairSteps;
        bool useSaved = WindowsUpdateRepair.Steps.Any(s => saved.Contains(s.Key));
        foreach (var s in WindowsUpdateRepair.Steps)
        {
            var row = new UpdateRepairStepRow(s);
            if (useSaved) row.IsChecked = saved.Contains(s.Key);
            row.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(UpdateRepairStepRow.IsChecked) && !_settingMany) SaveTicks(); };
            Steps.Add(row);
        }
        RepairCommand = new RelayCommand(() => _ = RunAsync(Ticked), () => !IsBusy);
        SelectAllCommand = new RelayCommand(() => TickWhere(_ => true));
        UseRecommendedCommand = new RelayCommand(() => TickWhere(s => s.Recommended));
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        RemoveOldCommand = new RelayCommand(() => _ = RemoveOldAsync(), () => !IsBusy && HasOldCopies);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open(Tool));
        OpenSettingsCommand = new RelayCommand(() => Shell.OpenUrl("ms-settings:windowsupdate"));
        RestartCommand = new RelayCommand(RestartNow);
    }

    public ObservableCollection<UpdateServiceInfo> Services { get; } = new();
    public ObservableCollection<UpdateRepairStepRow> Steps { get; } = new();
    public ICommand RepairCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand UseRecommendedCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand RemoveOldCommand { get; }
    public ICommand OpenReportsCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand RestartCommand { get; }

    private List<string> Ticked => Steps.Where(s => s.IsChecked).Select(s => s.Step.Key).ToList();

    private bool _settingMany;
    private void TickWhere(Func<UpdateRepairStep, bool> want)
    {
        _settingMany = true;
        try { foreach (var r in Steps) r.IsChecked = want(r.Step); }
        finally { _settingMany = false; }
        SaveTicks();
    }

    private void SaveTicks()
    {
        Settings.Current.UpdateRepairSteps = Ticked;
        Settings.Current.Save();
        OnPropertyChanged(nameof(RepairText));
        OnPropertyChanged(nameof(RepairTip));
    }

    /// <summary>"Repair Windows Update (Default)", (All) or (Custom): which steps the button runs.</summary>
    public string RepairText => $"Repair Windows Update ({WindowsUpdateRepair.SetName(Ticked)})";
    public string RepairTip => WindowsUpdateRepair.SetTip(Ticked);

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private string _result = "";
    public string Result { get => _result; private set => Set(ref _result, value); }

    private string _oldCopiesText = "No old copies.";
    public string OldCopiesText { get => _oldCopiesText; private set => Set(ref _oldCopiesText, value); }

    private bool _hasOldCopies;
    public bool HasOldCopies { get => _hasOldCopies; private set { Set(ref _hasOldCopies, value); CommandManager.InvalidateRequerySuggested(); } }

    private bool _restartNeeded;
    public bool RestartNeeded { get => _restartNeeded; private set => Set(ref _restartNeeded, value); }

    private WindowsUpdateStatus? _status;

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _ = LoadAsync();
    }

    private static string WindowsDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    /// <summary>Reads the services, the cache sizes and the restart flag. Changes nothing.</summary>
    internal static async Task<WindowsUpdateStatus> ReadStatusAsync()
    {
        var services = new List<UpdateServiceInfo>();
        foreach (var (name, title) in WindowsUpdateRepair.Services)
        {
            string state;
            try
            {
                var run = await IntegrityCheck.RunAsync(ScExe, ["query", name], new Progress<string>(), new Progress<int>(), CancellationToken.None);
                state = WindowsUpdateRepair.StateText(WindowsServices.StateFromQuery(string.Join("\n", run.Lines)));
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { state = "Couldn't Read"; }
            services.Add(new UpdateServiceInfo(name, title, state));
        }
        var dir = WindowsDir;
        return await Task.Run(() => new WindowsUpdateStatus(services,
            FolderSize.Of(WindowsUpdateRepair.CacheFolder(dir)),
            WindowsUpdateRepair.OldCopies(dir).Sum(FolderSize.Of),
            WindowsUpdateRepair.RestartPending()));
    }

    private async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading Windows Update");
        try { Show(await ReadStatusAsync()); }
        finally { IsBusy = false; }
    }

    private void Show(WindowsUpdateStatus status)
    {
        _status = status;
        RestartNeeded = status.RestartPending;
        Services.Clear();
        foreach (var s in status.Services) Services.Add(s);
        Summary = WindowsUpdateRepair.Summary(status);
        HasOldCopies = status.OldCopyBytes > 0;
        OldCopiesText = HasOldCopies
            ? $"Earlier repairs left {ByteSize.Format(status.OldCopyBytes)} in the Windows folder (names ending in {WindowsUpdateRepair.OldSuffix}). Remove them once updates work again."
            : "No old copies: nothing to remove.";
    }

    private async Task RunAsync(List<string> keys)
    {
        if (IsBusy) return;
        var plan = WindowsUpdateRepair.Plan(keys);
        if (plan.Count == 0) { Result = "Tick at least one step under Advanced, then click Repair Windows Update."; return; }
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Stopping Windows' update services and resetting their folders need administrator rights.");
            return;
        }
        var cautions = plan.Where(s => s.Caution.Length > 0).Select(s => $"{s.Title}: {s.Caution}").ToList();
        if (!Dialogs.Confirm("Repair Windows Update with these steps? A restore point is made first.\n\n" +
                             string.Join("\n", plan.Select(s => "•  " + s.Title)) +
                             (cautions.Count > 0 ? "\n\n" + string.Join("\n", cautions) : ""), "Repair Windows Update")) return;

        IsBusy = true;
        Result = "";
        RestartNeeded = false;
        foreach (var r in Steps) r.Result = "";
        var before = _status;
        var problems = new List<string>();
        var report = new List<string>();
        using var task = BackgroundTasks.Start(this, "Repairing Windows Update");
        try
        {
            task.SetStep(new TaskStep("windowsupdate.restorepoint", "Making a Restore Point", "Windows saves a restore point before anything changes.",
                StepTime.Range(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(2))));
            string point;
            try
            {
                var code = await Task.Run(() => RestorePoints.Create("Kodiak Cleaner: Windows Update Repair"));
                point = code == 0 ? "Restore point made." : $"Windows didn't make a restore point (code {code}); System Protection may be off.";
            }
            catch (Exception e) when (e is System.Management.ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                point = "Windows didn't make a restore point: " + e.Message;
            }
            ActivityLog.Write(Tool, point);
            report.Add(point);

            bool stopFailed = false;
            for (int i = 0; i < plan.Count; i++)
            {
                var step = plan[i];
                var row = Steps.First(r => r.Step.Key == step.Key);
                task.Step(i, plan.Count);
                task.SetStep(new TaskStep("windowsupdate." + step.Key, $"Step {i + 1} of {plan.Count}: {step.Title}", step.Explain,
                    step.Key == "dism" ? StepTime.Range(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30)) : StepTime.Range(TimeSpan.FromSeconds(2), TimeSpan.FromMinutes(1))));
                // A folder is only moved once its services have stopped; otherwise it's skipped and the services start again.
                if (stopFailed && WindowsUpdateRepair.NeedsServicesStopped(step.Key))
                {
                    row.Result = "Skipped: The Services Didn't Stop";
                    problems.Add($"{step.Title}: skipped because the services didn't stop");
                    ActivityLog.Write(Tool, $"{step.Title}: skipped because the services didn't stop");
                    continue;
                }
                row.Result = "Running…";
                var why = await RunStepAsync(step, WindowsDir);
                if (why is not null && step.Key == "stop") stopFailed = true;
                row.Result = why is null ? "Done" : "Didn't Work: " + why;
                if (why is not null) problems.Add($"{step.Title}: {why}");
                ActivityLog.Write(Tool, why is null ? $"{step.Title}: done" : $"{step.Title}: {why}");
            }
            task.Step(plan.Count, plan.Count);
            Result = problems.Count == 0
                ? $"Windows Update repaired ({plan.Count} step{(plan.Count == 1 ? "" : "s")}). Open Windows Update and click Check for Updates."
                : $"{plan.Count - problems.Count} of {plan.Count} steps worked. " + string.Join(" ", problems);
        }
        finally { IsBusy = false; }
        var after = await ReadStatusAsync();
        Show(after);
        var lines = new List<string> { "Result: " + Result, "" };
        lines.AddRange(report);
        lines.Add("");
        if (before is not null) { lines.Add("Before the Repair"); lines.AddRange(WindowsUpdateRepair.StatusLines(before)); }
        lines.Add("Steps");
        lines.AddRange(Steps.Where(r => r.Result.Length > 0).Select(r => $"  {r.Title}: {r.Result}"));
        lines.Add("");
        lines.Add("After the Repair");
        lines.AddRange(WindowsUpdateRepair.StatusLines(after));
        ToolReports.Save(Tool, "Repair Windows Update", lines);
    }

    /// <returns>null when it worked, else why not, in Windows' own words where it gave any.</returns>
    internal static async Task<string?> RunStepAsync(UpdateRepairStep step, string windowsDir)
    {
        switch (step.Key)
        {
            case "stop":
            case "start":
            {
                var order = step.Key == "stop" ? WindowsUpdateRepair.Services : WindowsUpdateRepair.Services.Reverse().ToList();
                var failed = new List<string>();
                foreach (var (name, title) in order)
                {
                    try
                    {
                        var run = await IntegrityCheck.RunAsync(NetExe, WindowsUpdateRepair.NetArgs(step.Key, name), new Progress<string>(), new Progress<int>(), CancellationToken.None);
                        // Update Orchestrator staying up doesn't stop the other folders from being moved; Reset the Update Schedule says so itself.
                        if (!WindowsUpdateRepair.NetDone(run.ExitCode, run.Lines, step.Key) && !(name == "usosvc" && step.Key == "stop"))
                            failed.Add($"{title} ({run.Lines.LastOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "code " + run.ExitCode})");
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { failed.Add($"{title} ({e.Message})"); }
                }
                if (step.Key == "start" && File.Exists(Path.Combine(Environment.SystemDirectory, UsoClient)))
                {
                    // Windows reads its update settings again; it gives no answer, so there's nothing to check.
                    try { await IntegrityCheck.RunAsync(UsoClient, ["RefreshSettings"], new Progress<string>(), new Progress<int>(), CancellationToken.None); }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { ActivityLog.Write(Tool, "UsoClient RefreshSettings: " + e.Message); }
                }
                return failed.Count == 0 ? null : (step.Key == "stop" ? "Didn't stop: " : "Didn't start: ") + string.Join(", ", failed);
            }
            case "cache":
            case "catroot":
            case "uso":
            {
                // Windows starts Cryptographic Services (and Windows Update) again by itself as soon as a program asks for them, often within
                // seconds of the stop step, and the folder is in use again (Ted's PC, 2026-12-16). So: stop that service and try again.
                var service = step.Key switch { "catroot" => "cryptsvc", "uso" => "usosvc", _ => "wuauserv" };
                string? Clear() => step.Key == "uso"
                    ? WindowsUpdateRepair.ClearUpdateStore(WindowsUpdateRepair.UpdateStore(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)), windowsDir)
                    : WindowsUpdateRepair.MoveAside(WindowsUpdateRepair.FolderFor(step.Key, windowsDir)!);
                var why = await Task.Run(Clear);
                for (int tries = 0; why is not null && tries < 5; tries++)
                {
                    try { await IntegrityCheck.RunAsync(NetExe, WindowsUpdateRepair.NetArgs("stop", service), new Progress<string>(), new Progress<int>(), CancellationToken.None); }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { return $"{why} ({e.Message})"; }
                    why = await Task.Run(Clear);
                    if (why is not null) await Task.Delay(500);
                }
                return why;
            }
            case "dism":
            {
                try
                {
                    var run = await IntegrityCheck.RunAsync(DismExe, IntegrityCheck.DismArgs(repair: true), new Progress<string>(), new Progress<int>(), CancellationToken.None);
                    return run.ExitCode == 0 ? null : run.Lines.LastOrDefault(l => l.Trim().Length > 0)?.Trim() ?? $"DISM stopped with code {run.ExitCode}";
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { return e.Message; }
            }
            default:
                return null;
        }
    }

    private async Task RemoveOldAsync()
    {
        if (IsBusy || !HasOldCopies) return;
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("The old copies are in the Windows folder, so removing them needs administrator rights.");
            return;
        }
        if (!Dialogs.Delete($"Remove the old copies earlier repairs left ({(_status is { } s ? ByteSize.Format(s.OldCopyBytes) : "old folders")})? Windows doesn't use them; only remove them once updates work again.",
                "Remove Old Copies")) return;
        IsBusy = true;
        (long Freed, List<string> Problems) done;
        using (BackgroundTasks.Start(this, "Removing Old Update Copies"))
        {
            try { done = await Task.Run(() => WindowsUpdateRepair.RemoveOldCopies(WindowsDir)); }
            finally { IsBusy = false; }
        }
        Result = done.Problems.Count == 0
            ? $"Removed the old copies ({ByteSize.Format(done.Freed)} freed)."
            : $"Removed {ByteSize.Format(done.Freed)}. Couldn't remove: " + string.Join("; ", done.Problems);
        ActivityLog.Write(Tool, Result);
        ToolReports.Save(Tool, "Remove Old Copies", [Result]);
        await LoadAsync();
    }

    private void RestartNow()
    {
        if (!Dialogs.Confirm("Restart the PC now to finish the repair? Save your work in other programs first.", "Restart Now")) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); }
        catch (System.ComponentModel.Win32Exception e) { Dialogs.Error("Windows couldn't restart: " + e.Message); }
    }
}
