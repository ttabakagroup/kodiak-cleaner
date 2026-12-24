using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Updates;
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
public sealed class DriveHealthViewModel : ObservableObject, ILoadOnFirstVisit, IPausableTask
{
    private CancellationTokenSource? _cts;
    private DispatcherTimer? _selfTestTimer;
    private int _selfTestDisk = -1;

    public DriveHealthViewModel()
    {
        CheckCommand = new RelayCommand(() => Run("Scanning Drives", CheckAllAsync), () => !IsBusy);
        DeepScanCommand = new RelayCommand(() => Run("Deep Scan", DeepScanAsync, canStop: true), () => !IsBusy);
        ShortTestCommand = new RelayCommand(() => StartSelfTest(extended: false), () => !IsBusy && Selected is { Attributes.Count: > 0 } && !SelfTestRunning);
        ExtendedTestCommand = new RelayCommand(() => StartSelfTest(extended: true), () => !IsBusy && Selected is { Attributes.Count: > 0 } && !SelfTestRunning);
        StopSelfTestCommand = new RelayCommand(StopSelfTest, () => SelfTestRunning);
        SurfaceTestCommand = new RelayCommand(() => Run("Surface Test", SurfaceTestAsync, canStop: true), () => !IsBusy && Selected is not null);
        SpeedTestCommand = new RelayCommand(() => Run("Testing Drive Speed", SpeedTestAsync, canStop: true), () => !IsBusy && Selected is { Letters.Length: > 0 });
        StopCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy && CanStop);
        SaveReportCommand = new RelayCommand(() => { foreach (var s in ReportTargets()) SaveReport(s, quiet: false); }, () => Selected is not null);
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

    public static string ReportsFolder => DriveHealthScanner.ReportsFolder;
    public static string HistoryFolder => DriveHealthScanner.HistoryFolder;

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

    /// <summary>The drives highlighted in the list (right-click menu); Save Report saves one for each.</summary>
    public System.Collections.IList Highlighted { get => _highlighted; set => Set(ref _highlighted, value); }
    private System.Collections.IList _highlighted = new List<object>();

    private List<DriveHealthSnapshot> ReportTargets()
    {
        var many = _highlighted.OfType<DriveHealthSnapshot>().ToList();
        return many.Count > 1 ? many : Selected is { } one ? [one] : [];
    }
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
    public double Percent { get => _percent; private set { if (Set(ref _percent, value)) ShareProgress(); } }

    private bool _hasPercent;
    public bool HasPercent { get => _hasPercent; private set { if (Set(ref _hasPercent, value)) ShareProgress(); } }

    /// <summary>Hands the percentage to the running task, so Scan Now's ring and its Time Guide line fill with it (Ted, 2026-12-24).</summary>
    private void ShareProgress()
    {
        if (BackgroundTasks.For(this) is { } task) task.Percent = HasPercent ? Percent : null;
    }

    private string _status = "";
    public string Status { get => _status; private set => Set(ref _status, value); }

    private string _summary = "Press Scan Now to read each drive's health.";
    /// <summary>The line under the drive list: how many drives and the worst recommendation.</summary>
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private bool _selfTestRunning;
    public bool SelfTestRunning { get => _selfTestRunning; private set { if (Set(ref _selfTestRunning, value)) CommandManager.InvalidateRequerySuggested(); } }

    private string _selfTestText = "";
    public string SelfTestText { get => _selfTestText; private set => Set(ref _selfTestText, value); }

    private string _surfaceText = "";
    public string SurfaceText { get => _surfaceText; private set => Set(ref _surfaceText, value); }

    public ICommand SpeedTestCommand { get; }

    private string _speedText = "";
    /// <summary>The newest Speed Test of the selected drive ("" before one runs).</summary>
    public string SpeedText { get => _speedText; private set => Set(ref _speedText, value); }

    private bool _loaded;
    /// <summary>Drawn first, then filled (audit 2026-12-22).</summary>
    public bool LoadAfterDrawn => true;

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        // Opening a tool doesn't scan; only its button does (Ted, 2026-12-23 22:43Z: "only scan when you click the button").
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
        task.Stopper = _cts;
        try { await work(); }
        catch (OperationCanceledException) { task.Stopped(); Status = "Stopped."; }
        finally
        {
            IsBusy = false;
            CanStop = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Scan for Drive Health for Tools That Are Due (Ted, 2026-12-06), counted as the page's first look too.</summary>
    public Task ScanNowAsync()
    {
        _loaded = true;
        return Run("Scanning Drives", CheckAllAsync);
    }

    private async Task CheckAllAsync()
    {
        Status = "Asking each drive for its health…";
        bool admin = Elevation.IsAdministrator;
        var keep = Selected?.Disk;
        var newErrors = new Dictionary<int, long>();
        var drives = await Task.Run(() => DriveHealthScanner.QuickScan(admin, newErrors, _cts?.Token ?? default));
        Show(drives, keep, newErrors);
        DueToolsWatch.Ran("drivehealth");
        Status = admin ? "" : "Run Kodiak Cleaner as administrator to read wear, temperature, error counts and the self-monitoring values.";
    }

    private void Show(List<DriveHealthSnapshot> drives, int? keep, IReadOnlyDictionary<int, long> newErrors)
    {
        Drives.Clear();
        foreach (var d in drives) Drives.Add(d);
        if (Drives.FirstOrDefault(d => d.Outlook >= DriveOutlook.Watch && newErrors.GetValueOrDefault(d.Disk) > 0) is { } worse) keep = worse.Disk;
        Selected = Drives.FirstOrDefault(d => d.Disk == keep) ?? Drives.FirstOrDefault(d => d.Outlook >= DriveOutlook.Watch) ?? Drives.FirstOrDefault();
        ShowDetails();
        UpdateSummary();
        ScanNotice = DriveHealthScan.Notice(drives, newErrors) ?? "";
    }

    /// <summary>
    /// Deep Scan (Ted, 2026-12-06): a quick scan, then every sector of each drive (or only those that aren't Good), one after
    /// another, smallest first. Read-only. Stop keeps what was read so far.
    /// </summary>
    private Task DeepScanAsync() => DeepScanAsync(new HashSet<int>(), ask: true);

    // ---------- Pause and Resume Later (Ted, 2026-12-16): drives already read are skipped; the drive it was on starts again ----------

    /// <summary>The drives this deep scan has finished reading.</summary>
    private readonly HashSet<int> _deepDone = new();
    private int _deepCount;

    public PausedTask? SaveForLater(RunningTask task)
    {
        if (task.Title != "Deep Scan" || _deepCount == 0) return null;
        return new PausedTask
        {
            Page = "drivehealth", Title = task.Title, PicksUp = true, SavedUtc = DateTime.UtcNow,
            Items = _deepDone.Select(d => d.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList(),
            Progress = $"{_deepDone.Count} of {_deepCount} drives read",
        };
    }

    public async Task ResumeAsync(PausedTask saved)
    {
        // Opening the page reads every drive's health first; the deep scan waits for that.
        for (int i = 0; i < 600 && IsBusy; i++) await Task.Delay(100);
        if (IsBusy) return;
        var done = saved.Items.Select(i => int.TryParse(i, out var n) ? n : -1).Where(n => n >= 0).ToHashSet();
        await Run("Deep Scan", () => DeepScanAsync(done, ask: false), canStop: true);
    }

    private async Task DeepScanAsync(HashSet<int> skip, bool ask)
    {
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("A deep scan reads every sector straight from the drive, which needs administrator rights.");
            return;
        }
        var which = Settings.Current.DriveScanDeepDrives;
        if (ask && !Dialogs.Confirm("A deep scan reads every drive's health, then every sector of " + (which == DeepScanDrives.All ? "every drive" : "each drive that isn't Good")
                             + ". Nothing is written. It can take hours on a large hard drive; you can keep working, and Stop keeps what was read so far.", "Deep Scan")) return;
        await CheckAllAsync();
        var ct = _cts?.Token ?? default;
        var all = DriveHealthScan.DeepTargets(Drives, which);
        var targets = all.Where(d => !skip.Contains(d.Disk)).ToList();
        _deepDone.Clear();
        _deepDone.UnionWith(all.Where(d => skip.Contains(d.Disk)).Select(d => d.Disk));
        _deepCount = all.Count;
        int n = _deepDone.Count;
        foreach (var d in targets)
        {
            n++;
            var label = $"Drive {n} of {all.Count}, {d.Name}";
            var progress = new Progress<SurfaceProgress>(p =>
            {
                HasPercent = p.Total > 0;
                Percent = p.Total > 0 ? 100.0 * p.Done / p.Total : 0;
                var found = p.UnreadableAreas + p.SlowAreas == 0 ? "" : $" · {p.UnreadableAreas} unreadable, {p.SlowAreas} slow so far";
                Status = $"Deep Scan, {label}: {ByteSize.Format(p.Done)} of {ByteSize.Format(p.Total)} read (nothing is written){found}";
            });
            try
            {
                var fresh = await Task.Run(() => DriveHealthScanner.SurfaceTest(d, progress, ct), CancellationToken.None);
                Replace(fresh);
                if (ct.IsCancellationRequested) break;
                _deepDone.Add(d.Disk);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ActivityLog.Write("Drive Health", $"Deep Scan couldn't read {d.Name}: {e.Message}");
            }
        }
        HasPercent = false;
        _deepCount = 0;
        UpdateSummary();
        Status = ct.IsCancellationRequested ? "Deep Scan stopped. What was read so far is in each drive's history." : "";
    }

    private static DriveHealthSnapshot Judge(DriveHealthSnapshot s, bool record) => DriveHealthScanner.Judge(s, record);

    private void UpdateSummary()
    {
        OnPropertyChanged(nameof(HasDrives));
        OnPropertyChanged(nameof(WorstName));
        OnPropertyChanged(nameof(WorstTone));
        OnPropertyChanged(nameof(Worst));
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
        SpeedText = "";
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
        OnPropertyChanged(nameof(ShowBadBlocks));
        OnPropertyChanged(nameof(ShowAdvancedDetails));
        OnPropertyChanged(nameof(ShowAttributes));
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
        DriveHealthSnapshot fresh;
        try { fresh = await Task.Run(() => DriveHealthScanner.SurfaceTest(s, progress, ct), CancellationToken.None); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "The Surface Test couldn't run: " + e.Message;
            return;
        }
        Replace(fresh);
        var surface = fresh.Surface;
        SurfaceText = $"Surface Test: {surface}.";
        Status = "";
    }

    // ---------- Speed test (audit, 2026-12-16) ----------

    /// <summary>
    /// Writes and reads one test file on the selected drive's first letter (the temp folder on the Windows drive, so no administrator
    /// rights are needed), then deletes it. Only free space is used.
    /// </summary>
    private async Task SpeedTestAsync()
    {
        if (Selected is not { } s) return;
        var letter = s.Letters.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (letter is null) { SpeedText = "This drive has no drive letter, so there's nowhere to write the test file."; return; }
        var root = letter.TrimEnd('\\') + "\\";
        var windowsRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        var folder = root.Equals(windowsRoot, StringComparison.OrdinalIgnoreCase) ? Path.GetTempPath() : root;
        long free;
        try { free = new DriveInfo(root).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { SpeedText = "The drive couldn't be read: " + e.Message; return; }
        var size = DriveSpeedTest.SizeFor(free);
        if (size == 0) { SpeedText = $"{letter} is too full to test: the test needs at least 256 MB free."; return; }
        Status = $"Testing the speed of {s.Name} with a {ByteSize.Format(size)} file in {folder}. It's deleted afterwards.";
        var progress = new Progress<SpeedProgress>(p =>
        {
            HasPercent = true;
            Percent = p.Percent;
            Status = $"Speed Test: {p.Phase} ({p.Percent:N0}%)";
        });
        var ct = _cts?.Token ?? default;
        DriveSpeed speed;
        try { speed = await Task.Run(() => DriveSpeedTest.Run(folder, size, progress, ct), CancellationToken.None); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "";
            SpeedText = "The Speed Test couldn't run: " + e.Message;
            ActivityLog.Write("Drive Health", $"Speed Test of {s.Name} in {folder}: {SpeedText}");
            return;
        }
        Status = "";
        SpeedText = DriveSpeedTest.Verdict(speed) + $" Small random reads: {speed.RandomText}.";
        ActivityLog.Write("Drive Health", $"Speed Test of {s.Name}: read {speed.ReadText}, write {speed.WriteText}, random {speed.RandomText}");
        ToolReports.Save("Drive Health", "Speed Test", DriveSpeedTest.ReportLines($"{s.Name} ({s.Letters})", folder, speed));
    }

    // ---------- Reports ----------

    private void SaveReport(DriveHealthSnapshot? s, bool quiet)
    {
        if (s is null) return;
        try
        {
            var html = DriveHealthScanner.SaveReport(s);
            if (!quiet && html is not null)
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

    // ---------- Simple and Advanced (Ted, 2026-12-06) ----------

    public ICommand DeepScanCommand { get; }

    /// <summary>Beside the Simple/Advanced switch: the recommended view and the one used last time (Ted, 2026-12-06).</summary>
    public string ViewHint { get; } = ToolView.Hint("drivehealth");
    private bool _simple = ToolView.StartsSimple("drivehealth");

    /// <summary>Simple shows the scan buttons, each drive's recommendation, the forecast and the schedule; Advanced adds every test, value and log.</summary>
    public bool IsSimple
    {
        get => _simple;
        set
        {
            if (!Set(ref _simple, value)) return;
            ToolView.Remember("drivehealth", value); // Settings > Tools > Open Tools In covers Drive Health too
            OnPropertyChanged(nameof(IsAdvanced));
            OnPropertyChanged(nameof(ShowBadBlocks));
            OnPropertyChanged(nameof(ShowAdvancedDetails));
            OnPropertyChanged(nameof(ShowAttributes));
        }
    }
    public bool IsAdvanced { get => !IsSimple; set => IsSimple = !value; }

    public bool HasDrives => Drives.Count > 0;
    /// <summary>Changes and History: Advanced, with a drive chosen.</summary>
    public bool ShowAdvancedDetails => IsAdvanced && HasSelected;
    /// <summary>Self-Monitoring Values: Advanced, when the drive shares them.</summary>
    public bool ShowAttributes => IsAdvanced && HasAttributes;

    /// <summary>Bad Blocks shows in Advanced, and in Simple whenever there are some (with Repair Bad Blocks).</summary>
    public bool ShowBadBlocks => HasSelected && (IsAdvanced || HasBadBlocks);

    private string _scanNotice = "";
    /// <summary>The last scan's result when something needs attention ("" when every drive is fine).</summary>
    public string ScanNotice { get => _scanNotice; private set { if (Set(ref _scanNotice, value)) OnPropertyChanged(nameof(HasScanNotice)); } }
    public bool HasScanNotice => ScanNotice.Length > 0;

    /// <summary>The worst recommendation across the drives, for the big chip by Scan for Drive Health.</summary>
    public string WorstName => Drives.Count == 0 ? "Not Scanned Yet" : DriveOutlookText.Name(Drives.Max(d => d.Outlook));
    public string WorstTone => Drives.Count == 0 ? "" : DriveOutlookText.Tone(Drives.Max(d => d.Outlook));
    public DriveHealthSnapshot? Worst => Drives.Count == 0 ? null : Drives.MaxBy(d => d.Outlook);

    // ---------- Scheduled scans ----------

    public IReadOnlyList<ScheduledEveryOption> QuickEveryChoices { get; } =
        UpdateTaskSchedule.Options.Select(o => new ScheduledEveryOption(o.Every, o.Label)).ToList();
    public IReadOnlyList<ScheduledEveryOption> DeepEveryChoices { get; } =
        UpdateTaskSchedule.Options.Where(o => o.Every >= UpdateTaskEvery.Week).Select(o => new ScheduledEveryOption(o.Every, o.Label)).ToList();
    public IReadOnlyList<ScheduledHourOption> Hours { get; } =
        UpdateTaskSchedule.Hours().Select(h => new ScheduledHourOption(h.Hour, h.Label)).ToList();
    public IReadOnlyList<DeepDrivesOption> DeepDriveChoices { get; } =
        DriveHealthScan.DeepChoices.Select(c => new DeepDrivesOption(c.Drives, c.Label)).ToList();

    /// <summary>A deep scan is scheduled only as administrator, but one that's on can always be turned off.</summary>
    public bool CanScheduleDeep => DriveHealthScanner.CanScheduleAsAdmin || Settings.Current.DriveScanDeep;
    public string QuickScheduleNote => DriveHealthScanner.CanScheduleAsAdmin
        ? "Reads every drive's health without a window, in a few seconds, and says from the system tray only when a drive needs attention."
        : "Reads what Windows shares without administrator rights. Turn this on while running as administrator to read wear, temperature and error counts too.";
    public string DeepScheduleNote => DriveHealthScanner.CanScheduleAsAdmin
        ? "A quick scan, then every sector. Runs only on mains power, and starts as soon as the PC is on if it was off at that time. Can take hours."
        : "Reads every sector straight from the drive, so it needs administrator rights. Restart Kodiak Cleaner as administrator to schedule it.";

    public bool QuickScheduled
    {
        get => Settings.Current.DriveScanQuick;
        set => SetSchedule(DriveScanKind.Quick, value);
    }

    public bool DeepScheduled
    {
        get => Settings.Current.DriveScanDeep;
        set => SetSchedule(DriveScanKind.Deep, value);
    }

    private void SetSchedule(DriveScanKind kind, bool on)
    {
        try { DriveHealthScanner.SetSchedule(kind, on); }
        catch (InvalidOperationException e) { Dialogs.Error(e.Message, "Scheduled " + DriveHealthScan.Name(kind)); }
        OnPropertyChanged(kind == DriveScanKind.Quick ? nameof(QuickScheduled) : nameof(DeepScheduled));
        OnPropertyChanged(nameof(CanScheduleDeep));
        OnPropertyChanged(nameof(ScheduleSummary));
    }

    public UpdateTaskEvery QuickEvery
    {
        get => Settings.Current.DriveScanQuickEvery;
        set { Settings.Current.DriveScanQuickEvery = value; Reschedule(DriveScanKind.Quick); }
    }
    public int QuickHour
    {
        get => Settings.Current.DriveScanQuickHour;
        set { Settings.Current.DriveScanQuickHour = value; Reschedule(DriveScanKind.Quick); }
    }
    public UpdateTaskEvery DeepEvery
    {
        get => Settings.Current.DriveScanDeepEvery;
        set { Settings.Current.DriveScanDeepEvery = value; Reschedule(DriveScanKind.Deep); }
    }
    public int DeepHour
    {
        get => Settings.Current.DriveScanDeepHour;
        set { Settings.Current.DriveScanDeepHour = value; Reschedule(DriveScanKind.Deep); }
    }
    public DeepScanDrives DeepDrives
    {
        get => Settings.Current.DriveScanDeepDrives;
        set { Settings.Current.DriveScanDeepDrives = value; Reschedule(DriveScanKind.Deep); }
    }

    private void Reschedule(DriveScanKind kind)
    {
        try { DriveHealthScanner.Reschedule(kind); }
        catch (InvalidOperationException e) { Dialogs.Error(e.Message, "Scheduled " + DriveHealthScan.Name(kind)); }
        OnPropertyChanged(nameof(ScheduleSummary));
    }

    /// <summary>"Quick scan every day at 12:00 PM. Deep scan off. Last: …".</summary>
    public string ScheduleSummary
    {
        get
        {
            var s = Settings.Current;
            var text = (s.DriveScanQuick ? "Quick scan " + DriveHealthScanner.Describe(DriveScanKind.Quick).ToLowerInvariant() + "." : "Quick scan isn't scheduled.")
                       + " " + (s.DriveScanDeep ? "Deep scan " + DriveHealthScanner.Describe(DriveScanKind.Deep).ToLowerInvariant() + "." : "Deep scan isn't scheduled.");
            return s.DriveScanLast.Length > 0 ? text + " Last: " + s.DriveScanLast : text;
        }
    }
}

public sealed record DeepDrivesOption(DeepScanDrives Drives, string Label)
{
    // The closed drop-down shows ToString when it's disabled, so a record would print its fields.
    public override string ToString() => Label;
}
