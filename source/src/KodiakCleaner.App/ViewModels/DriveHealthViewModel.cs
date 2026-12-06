using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One name and value in the details list.</summary>
public sealed record DriveFact(string Name, string Value);

/// <summary>
/// Drive Health (Ted, 2026-12-06): every drive's details, its self-monitoring values and a plain recommendation (Good, Keep
/// an Eye on It, Replace Soon, Replace Now) with the reasons and a life estimate; the drive's own short and extended
/// self-tests (ATA drives); a read-only surface test; and a history per drive. Each check is added to the drive's history,
/// and a text and HTML report is saved by itself whenever a drive should be replaced (Save Report saves one any time).
/// Integrity Check's Drive Health card stays a quick look and points here. Nothing is ever written to a drive.
/// </summary>
public sealed class DriveHealthViewModel : ObservableObject, ILoadOnFirstVisit
{
    /// <summary>A check of the same drive within this long, with the same recommendation, isn't added to its history again.</summary>
    private static readonly TimeSpan HistoryGap = TimeSpan.FromHours(6);

    private CancellationTokenSource? _cts;
    private DispatcherTimer? _selfTestTimer;
    private int _selfTestDisk = -1;

    public DriveHealthViewModel()
    {
        CheckCommand = new RelayCommand(() => Run("Checking Drives", CheckAllAsync), () => !IsBusy);
        ShortTestCommand = new RelayCommand(() => StartSelfTest(extended: false), () => !IsBusy && Selected is { Attributes.Count: > 0 } && !SelfTestRunning);
        ExtendedTestCommand = new RelayCommand(() => StartSelfTest(extended: true), () => !IsBusy && Selected is { Attributes.Count: > 0 } && !SelfTestRunning);
        StopSelfTestCommand = new RelayCommand(StopSelfTest, () => SelfTestRunning);
        SurfaceTestCommand = new RelayCommand(() => Run("Surface Test", SurfaceTestAsync, canStop: true), () => !IsBusy && Selected is not null);
        StopCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy && CanStop);
        SaveReportCommand = new RelayCommand(() => SaveReport(Selected, quiet: false), () => Selected is not null);
        OpenReportsCommand = new RelayCommand(() => { Directory.CreateDirectory(ReportsFolder); Elevation.OpenFolder(ReportsFolder); });
        OpenLogCommand = new RelayCommand(OpenLog);
        RepairCommand = new RelayCommand(RepairAsync, () => !IsBusy && Selected is { BadBlocks.Count: > 0 } or { Pending: > 0 } or { Uncorrectable: > 0 } or { UnreadableAreas: > 0 });
    }

    public ICommand OpenLogCommand { get; }
    public ICommand RepairCommand { get; }

    public ObservableCollection<DriveChange> Changes { get; } = new();
    public ObservableCollection<BadBlock> BadBlocks { get; } = new();
    /// <summary>Earlier checks to compare with, newest first (the last check is chosen by default).</summary>
    public ObservableCollection<DriveHealthSnapshot> CompareChoices { get; } = new();

    private DriveHealthSnapshot? _compareTo;
    public DriveHealthSnapshot? CompareTo
    {
        get => _compareTo;
        set { if (Set(ref _compareTo, value)) ShowChanges(); }
    }

    private string _changesSummary = "";
    public string ChangesSummary { get => _changesSummary; private set => Set(ref _changesSummary, value); }

    private bool _hasNewErrors;
    /// <summary>The banner: more errors than at the last check, with Check Again and Run Surface Test.</summary>
    public bool HasNewErrors { get => _hasNewErrors; private set => Set(ref _hasNewErrors, value); }

    public bool HasCompare => CompareChoices.Count > 0;
    public bool HasChanges => Changes.Count > 0;
    public bool HasBadBlocks => BadBlocks.Count > 0;

    private DriveForecast? _forecast;
    public DriveForecast? Forecast { get => _forecast; private set => Set(ref _forecast, value); }

    private string _logText = "";
    /// <summary>Where the selected drive's log is and whether its chain checks out.</summary>
    public string LogText { get => _logText; private set => Set(ref _logText, value); }

    private void OpenLog()
    {
        var folder = Selected is { } s ? DriveHealthHistory.FolderOf(HistoryFolder, s.Model, s.Serial) : HistoryFolder;
        if (!Directory.Exists(folder)) folder = HistoryFolder;
        if (Directory.Exists(folder)) Elevation.OpenFolder(folder);
    }

    private async Task RepairAsync()
    {
        if (Selected is not { } s || RepairBadBlocks is null) return;
        var letters = s.Letters.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (letters.Length == 0)
        {
            Dialogs.Error("This drive has no drive letter, so Windows can't repair it. Copy what you need off it and replace it.", "Repair Bad Blocks");
            return;
        }
        var ssd = s.Kind != MediaKindText.Name(MediaKind.HardDrive);
        if (!Dialogs.Confirm(
                $"Integrity Check will open with {string.Join(", ", letters)} ticked and Look for Bad Sectors on. When you click Repair, Windows reads every part of the drive, "
                + "moves what it can off the damaged spots and marks them so they're never used again. The drive itself swaps a pending sector for a spare the next time it's written."
                + (ssd ? " On an SSD this mostly confirms the damage; it can't make worn flash healthy again." : "")
                + "\n\nRepair can't undo damage that's already there, and a drive with bad blocks usually gets more. Copy anything you need off it first.",
                "Repair Bad Blocks")) return;
        ActivityLog.Write("Drive Health", $"Opened Integrity Check to repair bad blocks on {s.Name} ({string.Join(", ", letters)}).");
        await RepairBadBlocks(letters);
    }

    public static string ReportsFolder => Path.Combine(Settings.Data.Reports, "Drive Health");

    /// <summary>
    /// The permanent, protected log folder (Ted, 2026-12-06): C:\ProgramData\Kodiak Cleaner\Drive Health for an installed or Store
    /// copy, "Drive Health Logs" beside the exe for a portable copy. One folder per drive, add-only (see DriveHealthLog).
    /// </summary>
    public static string HistoryFolder => Integration.Kind == InstallKind.Portable
        ? Path.Combine(Settings.Data.Root, "Drive Health Logs")
        : DriveHealthLog.DefaultRoot;

    /// <summary>The 0.9.42.4 review build kept history in Reports\Drive Health\History; it's copied into the log once.</summary>
    private static string OldHistoryFolder => Path.Combine(ReportsFolder, "History");

    /// <summary>Set by MainViewModel: opens Integrity Check ready to repair these drive letters with Look for Bad Sectors.</summary>
    public Func<IReadOnlyCollection<string>, Task>? RepairBadBlocks { get; set; }

    public ObservableCollection<DriveHealthSnapshot> Drives { get; } = new();
    public ObservableCollection<DriveFact> Facts { get; } = new();
    public ObservableCollection<SmartAttribute> Attributes { get; } = new();
    public ObservableCollection<DriveHealthSnapshot> History { get; } = new();

    public ICommand CheckCommand { get; }
    public ICommand ShortTestCommand { get; }
    public ICommand ExtendedTestCommand { get; }
    public ICommand StopSelfTestCommand { get; }
    public ICommand SurfaceTestCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand SaveReportCommand { get; }
    public ICommand OpenReportsCommand { get; }

    public bool IsAdministrator => Elevation.IsAdministrator;

    private DriveHealthSnapshot? _selected;
    public DriveHealthSnapshot? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            ShowDetails();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool HasSelected => Selected is not null;
    public bool HasAttributes => Attributes.Count > 0;
    public bool HasHistory => History.Count > 1;

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    private bool _canStop;
    public bool CanStop { get => _canStop; private set => Set(ref _canStop, value); }

    private double _percent;
    public double Percent { get => _percent; private set => Set(ref _percent, value); }

    private bool _hasPercent;
    public bool HasPercent { get => _hasPercent; private set => Set(ref _hasPercent, value); }

    private string _status = "";
    public string Status { get => _status; private set => Set(ref _status, value); }

    private string _summary = "Click Check Drives to read each drive's health.";
    /// <summary>The line under the drive list: how many drives and the worst recommendation.</summary>
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private bool _selfTestRunning;
    public bool SelfTestRunning { get => _selfTestRunning; private set { if (Set(ref _selfTestRunning, value)) CommandManager.InvalidateRequerySuggested(); } }

    private string _selfTestText = "";
    public string SelfTestText { get => _selfTestText; private set => Set(ref _selfTestText, value); }

    private string _surfaceText = "";
    public string SurfaceText { get => _surfaceText; private set => Set(ref _surfaceText, value); }

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        CheckCommand.Execute(null);
    }

    // ---------- Running ----------

    private async Task Run(string title, Func<Task> work, bool canStop = false)
    {
        if (IsBusy) return;
        IsBusy = true;
        CanStop = canStop;
        HasPercent = false;
        using var task = BackgroundTasks.Start(this, title);
        _cts = new CancellationTokenSource();
        try { await work(); }
        catch (OperationCanceledException) { Status = "Stopped."; }
        finally
        {
            IsBusy = false;
            CanStop = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private static bool _imported;

    private async Task CheckAllAsync()
    {
        if (!_imported)
        {
            _imported = true;
            try { DriveHealthHistory.Import(OldHistoryFolder, HistoryFolder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        Status = "Asking each drive for its health…";
        var when = DateTime.Now;
        bool admin = Elevation.IsAdministrator;
        var keep = Selected?.Disk;
        var drives = await Task.Run(() => DriveHealthReader.ReadAll(admin, when, _cts?.Token ?? default));
        Drives.Clear();
        foreach (var d in drives) Drives.Add(Judge(d, record: true));
        if (Drives.FirstOrDefault(d => d.Outlook >= DriveOutlook.Watch && NewErrors(d) > 0) is { } worse) keep = worse.Disk;
        Selected = Drives.FirstOrDefault(d => d.Disk == keep) ?? Drives.FirstOrDefault(d => d.Outlook >= DriveOutlook.Watch) ?? Drives.FirstOrDefault();
        ShowDetails();
        UpdateSummary();
        Status = admin ? "" : "Run Kodiak Cleaner as administrator to read wear, temperature, error counts and the self-monitoring values.";
    }

    /// <summary>Adds the recommendation and estimate, records it in the drive's history and saves a report when it should be replaced.</summary>
    private DriveHealthSnapshot Judge(DriveHealthSnapshot s, bool record)
    {
        List<DriveHealthSnapshot> history;
        try { history = DriveHealthHistory.Load(HistoryFolder, s.Model, s.Serial); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { history = []; }
        var (outlook, reasons) = DriveHealthAdvisor.Judge(s, history);
        s = s with { Outlook = outlook, Reasons = reasons };
        s = s with { Estimate = DriveHealthAdvisor.Estimate(s, history) };
        if (!record || outlook == DriveOutlook.Unknown) return s;
        var last = history.LastOrDefault();
        bool worse = last is null || outlook > last.Outlook;
        if (last is null || s.When - last.When >= HistoryGap || outlook != last.Outlook || s.Surface.Length > 0 || s.SelfTest != last.SelfTest)
        {
            try { DriveHealthHistory.Append(HistoryFolder, s); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (DriveOutlookText.RecommendsReplacing(outlook) && (worse || s.When.Date != last!.When.Date || s.Surface.Length > 0))
        {
            SaveReport(s, quiet: true);
            ActivityLog.Write("Drive Health", $"{s.Name} ({s.Serial}): {s.OutlookName}. " + string.Join(" ", reasons));
        }
        return s;
    }

    /// <summary>Errors added since this drive's previous check (0 when there isn't one).</summary>
    private static long NewErrors(DriveHealthSnapshot s)
    {
        try
        {
            var before = DriveHealthHistory.Load(HistoryFolder, s.Model, s.Serial).LastOrDefault(h => h.When < s.When);
            return before is null ? 0 : DriveHealthChanges.Errors(s) - DriveHealthChanges.Errors(before);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    private void UpdateSummary()
    {
        if (Drives.Count == 0) { Summary = "Windows didn't list any drives."; return; }
        var worst = Drives.Max(d => d.Outlook);
        string count = $"{Drives.Count} {(Drives.Count == 1 ? "drive" : "drives")} checked {DateTime.Now:t}. ";
        Summary = count + worst switch
        {
            DriveOutlook.ReplaceNow => "A drive should be replaced now. Copy what you need off it first. A report was saved in Reports\\Drive Health.",
            DriveOutlook.ReplaceSoon => "A drive should be replaced soon. A report was saved in Reports\\Drive Health.",
            DriveOutlook.Watch => "A drive is worth keeping an eye on. See its reasons below.",
            DriveOutlook.Good => "Every drive that shared its health looks good.",
            _ => "The drives didn't share their health.",
        };
    }

    private void ShowDetails()
    {
        Facts.Clear();
        Attributes.Clear();
        History.Clear();
        BadBlocks.Clear();
        CompareChoices.Clear();
        _compareTo = null;
        Forecast = null;
        LogText = "";
        SurfaceText = "";
        if (Selected is { } s)
        {
            foreach (var (n, v) in DriveHealthReportFile.Facts(s)) Facts.Add(new DriveFact(n, v));
            if (s.Nvme is { } nv)
                foreach (var (n, v) in DriveHealthReportFile.NvmeLines(nv).Where(l => l.Name is "Critical Warnings" or "Error Log Entries" or "Busy Time" or "Minutes Above Warning Temperature" or "Minutes Above Critical Temperature"))
                    Facts.Add(new DriveFact(n, v));
            foreach (var a in s.Attributes) Attributes.Add(a);
            List<DriveHealthSnapshot> all = [];
            try { all = DriveHealthHistory.Load(HistoryFolder, s.Model, s.Serial); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            foreach (var h in all.AsEnumerable().Reverse()) History.Add(h);
            foreach (var h in all.Where(h => h.When < s.When).Reverse()) CompareChoices.Add(h);
            _compareTo = CompareChoices.FirstOrDefault();
            OnPropertyChanged(nameof(CompareTo));
            foreach (var b in s.BadBlocks ?? []) BadBlocks.Add(b);
            Forecast = DriveHealthForecast.Forecast(s, all);
            LogText = LogStatus(s);
            if (!SelfTestRunning)
                SelfTestText = s.Attributes.Count == 0
                    ? (s.Kind == MediaKindText.Name(MediaKind.NvmeSsd)
                        ? "Windows doesn't pass self-test commands to NVMe drives. Use the Surface Test instead."
                        : "This drive doesn't share self-monitoring values through Windows, so it can't be asked to test itself. The Surface Test still works.")
                    : "The drive tests itself while you keep working. Short takes about 2 minutes; Extended reads the whole surface and can take hours on a large hard drive.";
        }
        ShowChanges();
        OnPropertyChanged(nameof(HasSelected));
        OnPropertyChanged(nameof(HasAttributes));
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(HasCompare));
        OnPropertyChanged(nameof(HasBadBlocks));
        CommandManager.InvalidateRequerySuggested();
    }

    private void ShowChanges()
    {
        Changes.Clear();
        if (Selected is { } s && CompareTo is { } before)
        {
            foreach (var c in DriveHealthChanges.Compare(before, s)) Changes.Add(c);
            ChangesSummary = DriveHealthChanges.Summary(before, s);
            HasNewErrors = ReferenceEquals(before, CompareChoices.FirstOrDefault()) && DriveHealthChanges.Errors(s) > DriveHealthChanges.Errors(before);
        }
        else
        {
            ChangesSummary = Selected is null ? "" : "This is the first check of this drive. The next check shows what changed.";
            HasNewErrors = false;
        }
        OnPropertyChanged(nameof(HasChanges));
    }

    /// <summary>"Kept in C:\ProgramData\…\&lt;drive&gt; · 12 checks, unchanged since written" or what was changed.</summary>
    private static string LogStatus(DriveHealthSnapshot s)
    {
        var file = DriveHealthHistory.FileOf(HistoryFolder, s);
        if (!File.Exists(file)) return $"This drive's log will be kept in {Path.GetDirectoryName(file)}.";
        try
        {
            var (lines, problem) = DriveHealthHistory.Verify(File.ReadLines(file));
            return $"Kept in {Path.GetDirectoryName(file)}. {lines} {(lines == 1 ? "check" : "checks")}, "
                   + (problem is null ? "each unchanged since it was written. The folder can only be added to; removing it takes an administrator changing its permissions."
                                      : "but the log was changed: " + problem);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Kept in {Path.GetDirectoryName(file)}."; }
    }

    private void Replace(DriveHealthSnapshot s)
    {
        int i = Drives.ToList().FindIndex(d => d.Disk == s.Disk);
        if (i >= 0) Drives[i] = s; else Drives.Add(s);
        Selected = s;
        UpdateSummary();
    }

    // ---------- Self-test (ATA drives) ----------

    private void StartSelfTest(bool extended)
    {
        if (Selected is not { } s) return;
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Asking a drive to test itself needs administrator rights.");
            return;
        }
        if (s.Attributes.Count == 0)
        {
            SelfTestText = "This drive can't be asked to test itself through Windows. Use the Surface Test instead.";
            return;
        }
        var (_, shortMin, extMin) = DriveSelfTest.Read(s.Disk);
        if (!DriveSelfTest.Start(s.Disk, extended))
        {
            SelfTestText = "The drive didn't accept the self-test. Some drives and USB enclosures don't take it through Windows; use the Surface Test instead.";
            return;
        }
        ActivityLog.Write("Drive Health", $"Started the {(extended ? "extended" : "short")} self-test on {s.Name}.");
        _selfTestDisk = s.Disk;
        SelfTestRunning = true;
        var minutes = extended ? extMin : shortMin;
        SelfTestText = $"{(extended ? "Extended" : "Short")} self-test started on {s.Name}." + (minutes is { } m ? $" The drive expects it to take about {m} minutes." : "")
                       + " You can keep working or leave this page.";
        _selfTestTimer?.Stop();
        _selfTestTimer = new DispatcherTimer(TimeSpan.FromSeconds(10), DispatcherPriority.Background, async (_, _) => await PollSelfTestAsync(), Dispatcher.CurrentDispatcher);
        _selfTestTimer.Start();
    }

    private async Task PollSelfTestAsync()
    {
        int disk = _selfTestDisk;
        var (state, _, _) = await Task.Run(() => DriveSelfTest.Read(disk));
        if (state.Result == SelfTestResult.Running)
        {
            SelfTestText = $"Self-test on Disk {disk}: {state.Text}.";
            return;
        }
        _selfTestTimer?.Stop();
        SelfTestRunning = false;
        SelfTestText = $"Self-test on Disk {disk}: {state.Text}.";
        ActivityLog.Write("Drive Health", $"Self-test on Disk {disk}: {state.Text}.");
        if (await Task.Run(() => DriveHealthReader.ReadOne(disk, Elevation.IsAdministrator, DateTime.Now)) is { } fresh)
            Replace(Judge(fresh, record: true));
    }

    private void StopSelfTest()
    {
        if (_selfTestDisk < 0) return;
        DriveSelfTest.Stop(_selfTestDisk);
        _selfTestTimer?.Stop();
        SelfTestRunning = false;
        SelfTestText = $"Self-test on Disk {_selfTestDisk} stopped.";
        ActivityLog.Write("Drive Health", SelfTestText);
    }

    // ---------- Surface test ----------

    /// <summary>Reads every sector of the chosen drive (read-only, the same scan as Drive Wiper's check) and judges it again.</summary>
    private async Task SurfaceTestAsync()
    {
        if (Selected is not { } s) return;
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("The Surface Test reads the drive straight from the disk, which needs administrator rights.");
            return;
        }
        Status = $"Reading every sector of {s.Name}. Nothing is written.";
        var progress = new Progress<SurfaceProgress>(p =>
        {
            HasPercent = p.Total > 0;
            Percent = p.Total > 0 ? 100.0 * p.Done / p.Total : 0;
            var found = p.UnreadableAreas + p.SlowAreas == 0 ? "" : $" · {p.UnreadableAreas} unreadable, {p.SlowAreas} slow so far";
            Status = $"Reading every sector (nothing is written): {ByteSize.Format(p.Done)} of {ByteSize.Format(p.Total)}{found}";
        });
        var ct = _cts?.Token ?? default;
        SurfaceScanResult scan;
        try { scan = await Task.Run(() => DriveHealthCheck.ScanDisk(s.Disk, progress, ct), CancellationToken.None); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "The Surface Test couldn't run: " + e.Message;
            return;
        }
        var surface = (scan.Finished ? "Every Sector Read" : $"Stopped after {ByteSize.Format(scan.Read)} of {ByteSize.Format(scan.Total)}")
                      + $": {scan.Unreadable.Count} unreadable, {scan.Slow.Count} slow" + (scan.TypicalMegabytesPerSecond is { } mbs ? $", about {mbs:0} MB/s" : "");
        var fresh = await Task.Run(() => DriveHealthReader.ReadOne(s.Disk, true, DateTime.Now)) ?? s with { When = DateTime.Now };
        fresh = fresh with
        {
            Surface = surface, UnreadableAreas = scan.Unreadable.Count, SlowAreas = scan.Slow.Count,
            BadBlocks = (fresh.BadBlocks ?? []).Concat(DriveLogs.FromScan(scan.Unreadable)).ToList() is { Count: > 0 } all ? all : null,
        };
        ActivityLog.Write("Drive Health", $"Surface Test of {s.Name}: {surface}.");
        Replace(Judge(fresh, record: true));
        SurfaceText = $"Surface Test: {surface}.";
        Status = "";
    }

    // ---------- Reports ----------

    private void SaveReport(DriveHealthSnapshot? s, bool quiet)
    {
        if (s is null) return;
        try
        {
            Directory.CreateDirectory(ReportsFolder);
            var history = DriveHealthHistory.Load(HistoryFolder, s.Model, s.Serial).Where(h => h.When < s.When).ToList();
            var html = Path.Combine(ReportsFolder, DriveHealthReportFile.FileName(s, ".html"));
            File.WriteAllText(html, DriveHealthReportFile.Html(s, history, AppInfo.Name, SystemInfoViewModel.CurrentStyle()));
            var text = DriveHealthReportFile.Text(s, history, AppInfo.Name);
            File.WriteAllText(Path.ChangeExtension(html, ".txt"), text);
            // A copy in the drive's protected log, so the record survives a cleared Reports folder.
            try
            {
                var logReports = Path.Combine(DriveHealthHistory.FolderOf(HistoryFolder, s.Model, s.Serial), "Reports");
                DriveHealthLog.EnsureFolder(logReports);
                DriveHealthLog.WriteNew(Path.Combine(logReports, Path.GetFileName(html)), File.ReadAllText(html));
                DriveHealthLog.WriteNew(Path.Combine(logReports, Path.ChangeExtension(Path.GetFileName(html), ".txt")), text);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (!quiet)
            {
                ActivityLog.Write("Drive Health", $"Saved a report for {s.Name}.");
                Shell.OpenFile(html);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!quiet) Dialogs.Error($"The report couldn't be saved in {ReportsFolder}.\n\n{e.Message}");
        }
    }
}
