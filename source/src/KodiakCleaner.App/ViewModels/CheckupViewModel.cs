using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One line on Check My PC, with its button.</summary>
/// <summary>One line of Your Results So Far.</summary>
public sealed record ResultLine(string Title, string Detail);

public sealed class CheckRow
{
    public CheckRow(CheckResult r, Action<string> navigate)
    {
        Result = r;
        OpenCommand = new RelayCommand(() => navigate(r.ActionPage));
    }
    public CheckResult Result { get; }
    public string Title => Result.Title;
    public string Detail => Result.Detail;
    public bool IsGood => Result.Level == CheckLevel.Good;
    public bool IsNotice => Result.Level == CheckLevel.Notice;
    public bool IsWarning => Result.Level == CheckLevel.Warning;
    /// <summary>Segoe Fluent Icons: a tick, an info mark or a warning triangle.</summary>
    public string Glyph => Result.Level switch { CheckLevel.Good => "\uE73E", CheckLevel.Notice => "\uE946", _ => "\uE7BA" };
    public bool HasAction => Result.ActionPage.Length > 0;
    public string ActionLabel => Result.ActionLabel;
    public ICommand OpenCommand { get; }
}

/// <summary>
/// Check My PC (clarity review feature, 0.9.43): a quick read-only look at free space, the last cleaning, startup programs, restore
/// points, the Recycle Bin, restarts and the battery, each with a button to the tool that deals with it. The rules are in
/// <see cref="PcCheckup"/>; this reads the numbers in the background. Nothing is changed and nothing leaves the PC.
/// </summary>
public sealed class CheckupViewModel : ObservableObject, ILoadOnFirstVisit
{
    private readonly Action<string> _navigate;
    private readonly Action _runCleaner;

    public CheckupViewModel(Action<string> navigate, Action runCleaner)
    {
        _navigate = navigate;
        _runCleaner = runCleaner;
        CheckCommand = new RelayCommand(() => _ = CheckAsync(report: "Check My PC"), () => !IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open(Tool));
        FixCommand = new RelayCommand(() => _ = FixAsync(), () => !IsBusy && _fixes.Count > 0);
        TuneUpCommand = new RelayCommand(() => _ = TuneUpAsync(), () => !IsBusy);
    }

    private List<CheckFix> _fixes = new();
    /// <summary>Fix What It Can (one-click audit, Ted 2026-12-06): the safe fixes, after one confirmation. See <see cref="PcCheckup.Fixes"/>.</summary>
    public ICommand FixCommand { get; }
    public bool CanFix => _fixes.Count > 0;

    private async Task FixAsync()
    {
        var fixes = _fixes.ToList();
        if (fixes.Count == 0 || !Dialogs.Confirm("Fix what Check My PC can fix on its own?\n\n" + PcCheckup.FixesText(fixes))) return;
        IsBusy = true;
        var done = new List<string>();
        try
        {
            using (var task = BackgroundTasks.Start(this, "Fixing What It Can"))
            {
                if (fixes.Contains(CheckFix.RestorePoint))
                {
                    Summary = "Creating a restore point…";
                    done.Add(await RestorePointAsync());
                }
                if (fixes.Contains(CheckFix.EmptyRecycleBin))
                {
                    Summary = "Emptying the Recycle Bin…";
                    done.Add(await Task.Run(RecycleBin.Empty) ? "emptied the Recycle Bin" : "couldn't empty the Recycle Bin");
                }
            }
            ActivityLog.Write("Check My PC", "Fix What It Can: " + (done.Count == 0 ? "cleaning only" : string.Join("; ", done)));
        }
        finally { IsBusy = false; }
        if (fixes.Contains(CheckFix.Clean))
        {
            _loaded = false; // checks again next time the page is opened, after the cleaning
            _runCleaner();
            return;
        }
        await CheckAsync(report: "Fix What It Can", done: done);
        if (done.Count > 0) CheckedAt = "Fixed: " + string.Join(", ", done) + ". " + CheckedAt;
    }

    private static async Task<string> RestorePointAsync()
    {
        try
        {
            var code = await Task.Run(() => RestorePoints.Create("Kodiak Cleaner: Check My PC"));
            return code == 0 ? "created a restore point" : $"couldn't create a restore point (Windows answered {code}; System Protection may be off)";
        }
        catch (Exception e) when (e is System.Management.ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return "couldn't create a restore point (" + e.Message.Trim() + ")";
        }
    }

    /// <summary>
    /// Full Tune-Up's other steps, run by MainViewModel on the other pages (Cleaner, Registry, Keep List, Defrag and TRIM). Each
    /// reports progress through the action and returns a few words on what it did.
    /// </summary>
    public Func<Action<string>, Task<List<string>>>? TuneUpSteps { get; set; }

    /// <summary>Full Tune-Up (Ted, 2026-12-06): every recommended fix in one click, after one confirmation. See <see cref="PcCheckup.TuneUpText"/>.</summary>
    public ICommand TuneUpCommand { get; }

    private async Task TuneUpAsync()
    {
        var admin = Elevation.IsAdministrator;
        if (!Dialogs.Confirm("Run the full tune-up?\n\n" + PcCheckup.TuneUpText(admin, KeepListTools.Current.IsSetUp), "Full Tune-Up")) return;
        IsBusy = true;
        var done = new List<string>();
        try
        {
            using (var task = BackgroundTasks.Start(this, "Running the Full Tune-Up"))
            {
                if (admin)
                {
                    Summary = "Creating a restore point…";
                    done.Add(await RestorePointAsync());
                }
                if (_fixes.Contains(CheckFix.EmptyRecycleBin))
                {
                    Summary = "Emptying the Recycle Bin…";
                    done.Add(await Task.Run(RecycleBin.Empty) ? "emptied the Recycle Bin" : "couldn't empty the Recycle Bin");
                }
                if (TuneUpSteps is { } steps) done.AddRange(await steps(text => Summary = text));
            }
            ActivityLog.Write("Check My PC", "Full Tune-Up: " + string.Join("; ", done));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            ActivityLog.Error("Check My PC", e);
            done.Add("stopped early: " + e.Message);
        }
        finally { IsBusy = false; }
        await CheckAsync(report: "Full Tune-Up", done: done);
        CheckedAt = "Tune-up: " + string.Join(", ", done) + ". " + CheckedAt;
    }

    public ObservableCollection<CheckRow> Results { get; } = new();

    /// <summary>Your Results So Far (audit 2026-12-24): space freed, startup programs and start time against the first check.</summary>
    public ObservableCollection<ResultLine> Gains { get; } = new();
    public bool HasGains => Gains.Count > 0;

    internal static string BaselineFile => Path.Combine(Settings.Data.Reports, "Check My PC", "results-baseline.json");

    private static int? _startupOn;

    private static List<(string Title, string Detail)> ResultsSoFar()
    {
        try
        {
            var boot = BootTimer.Load(BootProbe.StateFile);
            var baseline = YourResults.Load(BaselineFile);
            if (YourResults.Remember(baseline, DateTime.Now, _startupOn, boot)) YourResults.Save(BaselineFile, baseline);
            return YourResults.Lines(CleaningRecords.Load(CleanReports.RecordsFolder), baseline, _startupOn, boot);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ActivityLog.Write("Check My PC", $"Your Results So Far couldn't be read: {e.Message}");
            return new();
        }
    }
    public ICommand CheckCommand { get; }
    public ICommand OpenReportsCommand { get; }
    private const string Tool = "Check My PC";

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private bool _showAdvanced = ToolMemory.Get("checkup.advanced", false);
    /// <summary>Advanced (Ted, 2026-12-24, the Troubleshooter look): Fix What It Can and Open Reports; Simple keeps Check Now and
    /// Full Tune-Up.</summary>
    public bool ShowAdvanced { get => _showAdvanced; set { if (Set(ref _showAdvanced, value)) { ToolMemory.Put("checkup.advanced", value); OnPropertyChanged(nameof(ShowFix)); } } }
    public bool ShowFix => ShowAdvanced && CanFix;

    private string _checkedAt = "";
    public string CheckedAt { get => _checkedAt; private set => Set(ref _checkedAt, value); }

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        // Opening a tool doesn't scan; only its button does (Ted, 2026-12-23 22:43Z: "only scan when you click the button").
        if (!HasChecked) Summary = "Press Check Now to look over your PC. Nothing is changed until you pick a fix.";
    }

    private bool _hasChecked;
    /// <summary>A check has run, so the button reads Check Again instead of Check Now.</summary>
    public bool HasChecked { get => _hasChecked; private set { if (Set(ref _hasChecked, value)) OnPropertyChanged(nameof(CheckLabel)); } }
    public string CheckLabel => HasChecked ? "Check Again" : "Check Now";

    /// <summary>A check for Tools That Are Due (Ted, 2026-12-06), counted as the page's first look too.</summary>
    public Task CheckNowAsync()
    {
        _loaded = true;
        return CheckAsync();
    }

    /// <param name="report">The report's title when the person asked for this (Check, Fix What It Can, Full Tune-Up); null for the
    /// check when the page opens or Tools That Are Due runs it.</param>
    /// <param name="done">What a fix or tune-up did, for its report.</param>
    private async Task CheckAsync(string? report = null, List<string>? done = null)
    {
        if (IsBusy) return;
        IsBusy = true;
        Summary = "Checking…";
        HasChecked = true;
        using var task = BackgroundTasks.Start(this, "Checking Your PC");
        try
        {
            var (results, gains) = await Task.Run(() => { var r = Collect((d, all) => task.Step(d, all)); return (r, ResultsSoFar()); });
            Gains.Clear();
            foreach (var (title, detail) in gains) Gains.Add(new ResultLine(title, detail));
            OnPropertyChanged(nameof(HasGains));
            Results.Clear();
            foreach (var r in PcCheckup.Order(results)) Results.Add(new CheckRow(r, _navigate));
            Summary = PcCheckup.Summary(results);
            _fixes = Elevation.IsAdministrator ? PcCheckup.Fixes(results) : PcCheckup.Fixes(results).Where(f => f != CheckFix.RestorePoint).ToList();
            OnPropertyChanged(nameof(CanFix)); OnPropertyChanged(nameof(ShowFix));
            CheckedAt = $"Checked at {DateTime.Now:t}. Nothing was changed.";
            DueToolsWatch.Ran("checkup");
            ActivityLog.Write("Check My PC", Summary + " " + string.Join("; ", results.Where(r => r.Level != CheckLevel.Good).Select(r => r.Title)));
            if (report is not null) ToolReports.Save(Tool, report, PcCheckup.ReportLines(Summary, PcCheckup.Order(results), done));
        }
        catch (Exception e)
        {
            Summary = "The check couldn't finish: " + e.Message;
            ActivityLog.Error("Check My PC", e);
        }
        finally { IsBusy = false; }
    }

    /// <summary>Each check on its own, so one that fails (or needs administrator rights) is just left out.</summary>
    /// <param name="step">Called after each check with (checks done, checks in all), for the filling progress (Ted, 2026-12-24).</param>
    internal static List<CheckResult> Collect(Action<int, int>? step = null)
    {
        const int checks = 7;
        var done = 0;
        var list = new List<CheckResult>();
        void Try(string what, Func<CheckResult?> read)
        {
            try { if (read() is { } r) list.Add(r); }
            catch (Exception e) { ActivityLog.Write("Check My PC", $"{what} couldn't be checked: {e.GetType().Name}: {e.Message}"); }
            finally { step?.Invoke(++done, checks); }
        }

        Try("Free space", () =>
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            return PcCheckup.FreeSpace(d.Name, d.AvailableFreeSpace, d.TotalSize);
        });
        Try("Last cleaning", () =>
        {
            var last = CleaningRecords.Load(CleanReports.RecordsFolder).Where(r => !r.ScanOnly).Select(r => (DateTime?)r.Started).Max();
            return PcCheckup.LastCleaning(last, DateTime.Now);
        });
        _startupOn = null;
        Try("Startup", () => PcCheckup.Startup((_startupOn = StartupManager.List().Count(i => i.Enabled)).Value));
        // Reading restore points needs administrator rights; without them this line is left out.
        Try("Restore points", () => PcCheckup.RestorePoint(RestorePoints.List().Select(p => (DateTime?)p.Created).Max(), DateTime.Now));
        Try("Recycle Bin", () => { var (bytes, items) = RecycleBin.Query(); return PcCheckup.RecycleBin(bytes, items); });
        Try("Restart", () =>
        {
            using var pending = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            return PcCheckup.Uptime(TimeSpan.FromMilliseconds(Environment.TickCount64), pending is not null);
        });
        Try("Battery", () => SystemDetails.BatteryPercent() is { } p ? PcCheckup.Battery(p) : null);
        return list;
    }
}
