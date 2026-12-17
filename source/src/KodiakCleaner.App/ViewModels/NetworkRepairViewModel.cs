using System.Collections.ObjectModel;
using System.Windows.Input;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A Network Repair step with its tick box (Advanced) and how it went this time.</summary>
public sealed class NetworkStepRow(NetworkStep step) : ObservableObject
{
    public NetworkStep Step { get; } = step;
    public string Title => Step.Title;
    public string Explain => Step.Explain;
    public string Caution => Step.Caution;
    public bool HasCaution => Step.Caution.Length > 0;
    public string Needs => string.Join(" · ", new[] { Step.NeedsAdmin ? "Administrator" : "", Step.Restart ? "Restart" : "" }.Where(s => s.Length > 0));

    private bool _isChecked = step.Recommended;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }

    private string _result = "";
    /// <summary>"Done", "Done: finishes after a restart", "Didn't Work: ...", or "" before a run.</summary>
    public string Result { get => _result; set => Set(ref _result, value); }
}

/// <summary>
/// Network Repair (Ted, 2026-12-15): one button runs Windows' own fixes for a connection that stopped working (clear the DNS cache, get a
/// new address, reset Winsock and TCP/IP); Advanced ticks each step, including the proxy, adapter restart and Windows' full Network Reset.
/// The keys the resets change are backed up to a .reg file first.
/// Network Test (Ted, 2026-12-15: "do a full network test before running the network repair"): Repair the Network tests the connection
/// first (adapter, address, router, DNS server, website names, the internet, proxy; Core NetworkTest), says what's wrong in the confirm
/// pop-up, then tests again afterwards and says what was fixed. Test the Network runs the test alone. The test pings the router, the DNS
/// server and two public addresses and looks up one name (PRIVACY.md); reading the adapters uses no network.
/// </summary>
public sealed class NetworkRepairViewModel : ObservableObject, ILoadOnFirstVisit
{
    public NetworkRepairViewModel()
    {
        // The main button runs what's ticked, and the ticks are saved (Ted, 2026-12-16), as in Windows Update Repair.
        var saved = Settings.Current.NetworkRepairSteps;
        bool useSaved = NetworkRepair.Steps.Any(s => saved.Contains(s.Key));
        foreach (var s in NetworkRepair.Steps)
        {
            var row = new NetworkStepRow(s);
            if (useSaved) row.IsChecked = saved.Contains(s.Key);
            row.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(NetworkStepRow.IsChecked) && !_settingMany) SaveTicks(); };
            Steps.Add(row);
        }
        RepairCommand = new RelayCommand(() => RunAsync(Ticked), () => !IsBusy);
        SelectAllCommand = new RelayCommand(() => TickWhere(_ => true));
        UseRecommendedCommand = new RelayCommand(() => TickWhere(s => s.Recommended));
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        TestCommand = new RelayCommand(() => _ = TestAsync(), () => !IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open(Tool));
        RestartCommand = new RelayCommand(RestartNow);
    }

    public ObservableCollection<NetworkAdapterInfo> Adapters { get; } = new();
    public ObservableCollection<NetworkStepRow> Steps { get; } = new();
    public ICommand RepairCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand UseRecommendedCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand TestCommand { get; }
    public ICommand OpenReportsCommand { get; }
    private const string Tool = "Network Repair";

    /// <summary>The newest Network Test, one row per check.</summary>
    public ObservableCollection<NetworkCheck> Checks { get; } = new();

    private string _testVerdict = "";
    /// <summary>One sentence from the newest test ("" before one runs).</summary>
    public string TestVerdict { get => _testVerdict; private set { Set(ref _testVerdict, value); OnPropertyChanged(nameof(HasTest)); } }
    public bool HasTest => TestVerdict.Length > 0;
    public ICommand RestartCommand { get; }

    private List<string> Ticked => Steps.Where(s => s.IsChecked).Select(s => s.Step.Key).ToList();

    private bool _settingMany;
    private void TickWhere(Func<NetworkStep, bool> want)
    {
        _settingMany = true;
        try { foreach (var r in Steps) r.IsChecked = want(r.Step); }
        finally { _settingMany = false; }
        SaveTicks();
    }

    private void SaveTicks()
    {
        Settings.Current.NetworkRepairSteps = NetworkRepair.ToSave(Ticked);
        Settings.Current.Save();
        OnPropertyChanged(nameof(RepairText));
        OnPropertyChanged(nameof(RepairTip));
    }

    /// <summary>"Repair the Network (Default)", (All) or (Custom): which steps the button runs.</summary>
    public string RepairText => $"Repair the Network ({NetworkRepair.SetName(Ticked)})";
    public string RepairTip => NetworkRepair.SetTip(Ticked);

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private string _result = "";
    public string Result { get => _result; private set => Set(ref _result, value); }

    private bool _restartNeeded;
    /// <summary>A step only finishes after a restart: shows Restart Now.</summary>
    public bool RestartNeeded { get => _restartNeeded; private set => Set(ref _restartNeeded, value); }

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading Network Adapters");
        try
        {
            var list = await Task.Run(NetworkRepair.Adapters);
            Adapters.Clear();
            foreach (var a in list) Adapters.Add(a);
            Summary = NetworkRepair.Summary(list);
        }
        finally { IsBusy = false; }
    }

    /// <summary>Runs the Network Test on its own (Test the Network) and shows each check.</summary>
    private async Task TestAsync()
    {
        if (IsBusy) return;
        var checks = await RunTestAsync();
        ToolReports.Save(Tool, "Network Test", NetworkTest.ReportLines("Network Test", checks).Concat(NetworkTest.AdapterLines(Adapters)));
    }

    private async Task<List<NetworkCheck>> RunTestAsync()
    {
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Testing the Network");
        try
        {
            var checks = await Task.Run(NetworkTest.RunHere);
            Checks.Clear();
            foreach (var c in checks) Checks.Add(c);
            TestVerdict = NetworkTest.Verdict(checks);
            ActivityLog.Write("Network Repair", "Network Test: " + string.Join(", ", checks.Select(c => $"{c.Title} {c.StateText}")));
            return checks;
        }
        finally { IsBusy = false; }
    }

    private async Task RunAsync(List<string> keys)
    {
        if (IsBusy) return;
        var plan = NetworkRepair.Plan(keys);
        if (plan.Count == 0) { Result = "Tick at least one step under Advanced, then click Repair the Network."; return; }
        Result = "";
        var before = await RunTestAsync();
        if (before.FirstOrDefault()?.State == NetworkCheckState.Failed)
        {
            Result = "Not connected to any network, so there's nothing to repair yet. Plug in the cable or join a Wi-Fi network, then try again.";
            return;
        }
        if (plan.Any(s => s.NeedsAdmin) && !Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Getting a new address and resetting Windows' network settings need administrator rights.");
            return;
        }
        var cautions = plan.Where(s => s.Caution.Length > 0).Select(s => $"{s.Title}: {s.Caution}").ToList();
        var found = NetworkTest.AllPassed(before)
            ? "The test found nothing wrong: every check passed. Repair anyway with these steps?"
            : "The test found: " + TestVerdict + "\n\nRepair the network with these steps?";
        if (!Dialogs.Confirm(found + "\n\n" + string.Join("\n", plan.Select(s => "•  " + s.Title)) +
                             (cautions.Count > 0 ? "\n\n" + string.Join("\n", cautions) : ""), "Repair the Network")) return;

        IsBusy = true;
        RestartNeeded = false;
        foreach (var r in Steps) r.Result = "";
        using var task = BackgroundTasks.Start(this, "Repairing the Network");
        var problems = new List<string>();
        try
        {
            if (plan.Any(s => s.Key is "winsock" or "tcpip" or "proxy" or "full"))
            {
                try
                {
                    var backup = await Task.Run(() => RegistryBackup.Save(NetworkRepair.BackupKeys.Select(k =>
                        new RegistryLocation(k.Machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64, k.SubKey)), "network_repair"));
                    ActivityLog.Write("Network Repair", "Backed up the network settings to " + backup);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    ActivityLog.Write("Network Repair", "Couldn't back up the network settings, so nothing was changed: " + e.Message);
                    Result = "Nothing was changed: the network settings couldn't be backed up first (" + e.Message + ").";
                    return;
                }
            }
            for (int i = 0; i < plan.Count; i++)
            {
                var step = plan[i];
                var row = Steps.First(r => r.Step.Key == step.Key);
                task.Step(i, plan.Count);
                task.SetStep(new TaskStep("network." + step.Key, $"Step {i + 1} of {plan.Count}: {step.Title}", step.Explain, StepTime.Range(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30))));
                row.Result = "Running…";
                var why = await RunStepAsync(step);
                row.Result = why is null ? (step.Restart ? "Done: Finishes After a Restart" : "Done") : "Didn't Work: " + why;
                if (why is not null) problems.Add($"{step.Title}: {why}");
                ActivityLog.Write("Network Repair", why is null ? $"{step.Title}: done" : $"{step.Title}: {why}");
            }
            task.Step(plan.Count, plan.Count);
            RestartNeeded = NetworkRepair.NeedsRestart(plan);
            Result = problems.Count == 0
                ? $"Network repaired ({plan.Count} step{(plan.Count == 1 ? "" : "s")})." + (RestartNeeded ? " Restart the PC to finish." : "")
                : $"{plan.Count - problems.Count} of {plan.Count} steps worked. " + string.Join(" ", problems);
        }
        finally { IsBusy = false; }
        await LoadAsync();
        var after = await RunTestAsync();
        Result += " " + NetworkTest.AfterRepair(before, after, RestartNeeded);
        var report = new List<string> { "Result: " + Result, "" };
        report.AddRange(NetworkTest.ReportLines("Test Before the Repair", before));
        report.Add("Steps");
        report.AddRange(Steps.Where(r => r.Result.Length > 0).Select(r => $"  {r.Title}: {r.Result}"));
        report.Add("");
        report.AddRange(NetworkTest.ReportLines("Test After the Repair", after));
        report.AddRange(NetworkTest.AdapterLines(Adapters));
        ToolReports.Save(Tool, "Repair the Network", report);
    }

    /// <returns>null when it worked, else why not, in Windows' own words where it gave any.</returns>
    internal static async Task<string?> RunStepAsync(NetworkStep step)
    {
        foreach (var (exe, args) in step.Commands)
        {
            ToolRun run;
            try { run = await IntegrityCheck.RunAsync(exe, args, new Progress<string>(), new Progress<int>(), CancellationToken.None); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) { return e.Message; }
            // ipconfig /release on an adapter with nothing to release, or /renew on one that's off, isn't a failure of the repair.
            if (run.ExitCode != 0 && !(exe == "ipconfig.exe" && run.Lines.Any(l => l.Contains("IPv4", StringComparison.OrdinalIgnoreCase) || l.Contains("adapter", StringComparison.OrdinalIgnoreCase))))
                return run.Lines.LastOrDefault(l => l.Trim().Length > 0)?.Trim() ?? $"{exe} stopped with code {run.ExitCode}";
        }
        if (step.Key == "proxy") TurnOffUserProxy();
        return null;
    }

    /// <summary>This account's own proxy (Internet Options), after the .reg backup above.</summary>
    private static void TurnOffUserProxy()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", writable: true);
        if (key is null) return;
        key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
        if (key.GetValue("AutoConfigURL") is not null) key.DeleteValue("AutoConfigURL", throwOnMissingValue: false);
    }

    private void RestartNow()
    {
        if (!Dialogs.Confirm("Restart the PC now to finish the network repair? Save your work in other programs first.", "Restart Now")) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); }
        catch (System.ComponentModel.Win32Exception e) { Dialogs.Error("Windows couldn't restart: " + e.Message); }
    }
}
