using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App.ViewModels;

// ---------------------------------------------------------------- Large Files

public sealed class LargeFileItem : ObservableObject
{
    public LargeFileItem(LargeFile file) => File = file;
    public LargeFile File { get; }
    public string Path => File.Path;
    public string Name => System.IO.Path.GetFileName(File.Path);
    public string Folder => System.IO.Path.GetDirectoryName(File.Path) ?? "";
    public string Size => ByteSize.Format(File.Size);
    public long Bytes => File.Size;
    public string Modified => File.Modified.ToString("d");

    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }
}

/// <summary>Tools › Large Files: the biggest files in a folder. Removed files go to the Recycle Bin after a confirm.</summary>
public sealed class LargeFilesViewModel : ObservableObject, ITickRows, IPausableTask
{
    /// <summary>Ticks many rows as one change (right-click menu, Shift-click, Space): see <see cref="ITickRows"/>.</summary>
    public bool SetTicks(IReadOnlyList<object> rows, Func<object, bool> want) =>
        TickRows.Set<LargeFileItem>(rows, want, (r, on) => r.IsChecked = on, Tally.Bulk);

    private CancellationTokenSource? _cts;

    public LargeFilesViewModel()
    {
        // The folder, size and Show Up To are remembered (Ted, 2026-12-19); a folder that's gone falls back to the user folder.
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var saved = ToolMemory.Get("largefiles.folder", "");
        _root = saved.Length > 0 && System.IO.Directory.Exists(saved) ? saved : home;
        var minMb = ToolMemory.Get("largefiles.minmb", 100);
        if (minMb is not (50 or 100 or 500 or 1024)) minMb = 100;
        _minBytes = minMb * 1024L * 1024;
        foreach (var (label, mb) in new[] { ("50 MB", 50L), ("100 MB", 100L), ("500 MB", 500L), ("1 GB", 1024L) })
            MinSizes.Add(new Choice<long>(label, mb * 1024 * 1024, mb == minMb, v => { _minBytes = v; ToolMemory.Put("largefiles.minmb", (int)(v / 1024 / 1024)); }));
        _limit = LargeFileLimits.Normalize(ToolMemory.Get("largefiles.limit", LargeFileLimits.Default));
        foreach (var n in LargeFileLimits.Choices)
            Limits.Add(new Choice<int>(n.ToString("N0"), n, n == _limit, v => { _limit = v; ToolMemory.Put("largefiles.limit", v); }));
        BrowseCommand = new RelayCommand(Browse, () => !IsBusy);
        SearchCommand = new RelayCommand(SearchAsync, () => !IsBusy && !string.IsNullOrWhiteSpace(Root));
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
        RemoveCommand = new RelayCommand(() => RemoveAsync(Found.Where(f => f.IsChecked).ToList()), () => !IsBusy && Found.Any(f => f.IsChecked));
        RemoveRowCommand = new RelayCommand(() => RemoveAsync(Highlighted.ToList()), () => !IsBusy && Highlighted.Count > 0);
        ShowRowCommand = new RelayCommand(() => { if (Highlighted.FirstOrDefault() is { } s) Elevation.ShowInExplorer(s.Path); }, () => Highlighted.Count > 0);
    }

    public ObservableCollection<LargeFileItem> Found { get; } = new();
    public ObservableCollection<Choice<long>> MinSizes { get; } = new();
    private long _minBytes;
    /// <summary>Show Up To (Ted, 2026-12-19): how many of the biggest files a search lists; was fixed at 500.</summary>
    public ObservableCollection<Choice<int>> Limits { get; } = new();
    private int _limit;
    private int Limit => _limit;

    public ICommand BrowseCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand RemoveCommand { get; }
    public ICommand RemoveRowCommand { get; }
    public ICommand ShowRowCommand { get; }

    private LargeFileItem? _selected;
    public LargeFileItem? Selected { get => _selected; set => Set(ref _selected, value); }

    /// <summary>Rows highlighted with Ctrl-click, Shift-click or a drag (0.8.90); the right-click menu acts on all of them.</summary>
    public IReadOnlyList<LargeFileItem> Highlighted { get; set; } = Array.Empty<LargeFileItem>();

    private string _root;
    public string Root { get => _root; set { if (Set(ref _root, value) && System.IO.Directory.Exists(value)) ToolMemory.Put("largefiles.folder", value); } }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    private bool _hasSearched;
    /// <summary>A search has run, so the list and Remove Selected show (nothing below Scan Now until then, as the Troubleshooter;
    /// Ted, 2026-12-24).</summary>
    public bool HasSearched { get => _hasSearched; private set => Set(ref _hasSearched, value); }

    private bool _showAdvanced = ToolMemory.Get("largefiles.advanced", false);
    /// <summary>Advanced: At Least and Show Up To. Simple is the folder, Scan Now and the list.</summary>
    public bool ShowAdvanced { get => _showAdvanced; set { if (Set(ref _showAdvanced, value)) ToolMemory.Put("largefiles.advanced", value); } }

    private string _summary = "Press Scan Now to find the biggest files in this folder. Windows, program folders, and hidden or system files are skipped.";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private CheckTally<LargeFileItem>? _tally;
    /// <summary>Running count of ticked rows (Ted, 2026-10-24), so ticking doesn't re-read the whole list.</summary>
    private CheckTally<LargeFileItem> Tally => _tally ??= new(Found, r => r.IsChecked, nameof(LargeFileItem.IsChecked), () => OnPropertyChanged(nameof(AllChecked)));

    public bool? AllChecked
    {
        get => Tally.State;
        set
        {
            var on = value != false;
            Tally.Bulk(() => { foreach (var f in Found) f.IsChecked = on; });
        }
    }

    internal static IEnumerable<string> ProtectedFolders()
    {
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    }

    private void Browse()
    {
        var dialog = new OpenFolderDialog { Title = "Choose a Folder to Search" };
        if (dialog.ShowDialog() == true) Root = dialog.FolderName;
    }

    private void Show(IEnumerable<LargeFile> files)
    {
        Found.Clear();
        foreach (var f in files)
        {
            Found.Add(new LargeFileItem(f));
        }
        OnPropertyChanged(nameof(AllChecked));
    }

    // ---------- Pause and Resume Later (Ted, 2026-12-16): the search starts again on the same folder ----------

    public PausedTask? SaveForLater(RunningTask task) =>
        task.Title != "Searching for Large Files" ? null
            : new PausedTask { Page = "largefiles", Title = task.Title, PicksUp = false, SavedUtc = DateTime.UtcNow, Data = new() { ["root"] = Root } };

    public Task ResumeAsync(PausedTask saved)
    {
        if (IsBusy || saved.Get("root") is not { Length: > 0 } root) return Task.CompletedTask;
        Root = root;
        return SearchAsync();
    }

    /// <summary>Disk Analyzer's Find Large Files Here (Ted, 0.9.37): search this folder or drive now.</summary>
    public void SearchIn(string folder)
    {
        if (IsBusy) return;
        Root = folder;
        _ = SearchAsync();
    }

    private async Task SearchAsync()
    {
        if (!Directory.Exists(Root))
        {
            Summary = "That folder doesn't exist.";
            return;
        }
        if (LargeFileFinder.IsProtected(Root, ProtectedFolders()))
        {
            Summary = "Windows and program folders need their files, so they aren't searched. Choose another folder.";
            return;
        }
        IsBusy = true;
        HasSearched = true;
        using var task = BackgroundTasks.Start(this, "Searching for Large Files");
        Show(Array.Empty<LargeFile>());
        _cts = new CancellationTokenSource();
        task.Stopper = _cts;
        Summary = $"Searching {Root}…";
        try
        {
            var (root, min, token) = (Root, _minBytes, _cts.Token);
            task.Rough = true; // folders at the top searched, so the percentage is a guess (Ted, 2026-12-24: percentages)
            var list = await Task.Run(() => LargeFileFinder.Find(root, min, Limit, ProtectedFolders(), token, (done, all) => task.Step(done, all)));
            Show(list);
            Summary = list.Count == 0
                ? "No files that big were found."
                : $"Found {TargetRun.Plural(list.Count, "file")} taking {ByteSize.Format(list.Sum(f => f.Size))}" +
                  (list.Count == Limit ? $" (the {Limit} biggest are shown)." : ".") + " Tick any you no longer need.";
        }
        catch (OperationCanceledException) { task.Stopped(); Summary = "Search cancelled."; }
        finally { IsBusy = false; }
    }

    private async Task RemoveAsync(List<LargeFileItem> chosen)
    {
        if (chosen.Count == 0) return;
        var what = chosen.Count == 1 ? $"'{chosen[0].Name}'" : $"{chosen.Count} files";
        if (!Dialogs.Delete($"Move {what} ({ByteSize.Format(chosen.Sum(f => f.Bytes))}) to the Recycle Bin?",
                caution: KodiakCleaner.Core.Util.RecycleBinSupport.Caution(chosen.Select(f => f.Path)))) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Moving Files to the Recycle Bin");
        int moved = 0, skipped = 0;
        try
        {
            await Task.Run(() =>
            {
                foreach (var f in chosen)
                {
                    task.Step(moved + skipped, chosen.Count);
                    try
                    {
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f.Path,
                            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        moved++;
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { skipped++; }
                }
            });
            foreach (var f in chosen.Where(f => !System.IO.File.Exists(f.Path))) Found.Remove(f);
            OnPropertyChanged(nameof(AllChecked));
            Summary = $"Moved {TargetRun.Plural(moved, "file")} to the Recycle Bin." + (skipped > 0 ? $" {skipped} were skipped (in use or protected)." : "");
        }
        finally { IsBusy = false; }
    }
}

// ---------------------------------------------------------------- System Information

/// <summary>
/// System Information (next to Settings and About since 0.8.46, Ted): read-only facts about this PC. Summary is the quick
/// look; Advanced (Ted, 0.8.46) adds serial numbers, network addresses, memory, cache, BIOS, graphics, a few Windows
/// settings and temperatures, read in the background the first time it is opened. Copy to Clipboard copies the view
/// shown; Export Report saves both views to the Reports folder as Text, HTML or CSV. Nothing is sent anywhere.
/// </summary>
public sealed class SystemInfoViewModel : ObservableObject, ILoadOnFirstVisit
{
    public SystemInfoViewModel()
    {
        RefreshCommand = new RelayCommand(Refresh, () => !IsBusy);
        CancelCommand = new RelayCommand(Cancel, () => IsBusy);
        CopyCommand = new RelayCommand(() =>
        {
            if (ClipboardHelper.CopyOrExplain(SystemReport.ToText(CurrentFacts, $"{AppInfo.Name} {AppInfo.VersionName}: System Information")))
                Status = "Copied. Paste it wherever you need it; nothing was sent anywhere.";
        }, () => CurrentFacts.Count > 0);
        ExportCommand = new RelayCommand(Export, () => !_exporting);
        OpenReportCommand = new RelayCommand(() =>
        {
            if (LastReport is not null && File.Exists(LastReport)) Elevation.ShowInExplorer(LastReport);
        });
        OpenReportsFolderCommand = new RelayCommand(() => Elevation.OpenFolder(Settings.Data.Reports));
    }

    private bool _loaded;
    /// <summary>
    /// Starts reading the first time the page is shown, so starting Kodiak Cleaner stays quick. Everything is read in the
    /// background (0.8.51, Ted: the page used to read drives on the main thread, so a sleeping or disconnected drive froze
    /// Kodiak Cleaner); the page shows progress and can be left and come back to while it reads.
    /// </summary>
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _summaryTask = LoadSummaryAsync(NewToken());
    }

    private IReadOnlyList<SystemFact> _facts = Array.Empty<SystemFact>();
    public IReadOnlyList<SystemFact> Facts { get => _facts; private set { _facts = value; OnStateChanged(); } }
    private IReadOnlyList<SystemFact> _advancedFacts = Array.Empty<SystemFact>();
    public IReadOnlyList<SystemFact> AdvancedFacts { get => _advancedFacts; private set { _advancedFacts = value; OnStateChanged(); } }
    public IReadOnlyList<SystemFact> CurrentFacts => ShowAdvanced ? AdvancedFacts : Facts;

    public ICommand RefreshCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand OpenReportCommand { get; }
    public ICommand OpenReportsFolderCommand { get; }

    private bool _showAdvanced;
    public bool ShowAdvanced
    {
        get => _showAdvanced;
        set
        {
            if (!Set(ref _showAdvanced, value)) return;
            OnPropertyChanged(nameof(ShowSummary));
            Status = "";
            if (value && !_advancedLoaded && !_advancedBusy) { Stopped = false; _advancedTask = LoadAdvancedAsync(NewToken()); }
            if (!value && !_summaryLoaded && !_summaryBusy) { Stopped = false; _summaryTask = LoadSummaryAsync(NewToken()); }
            OnStateChanged();
        }
    }
    public bool ShowSummary { get => !ShowAdvanced; set => ShowAdvanced = !value; }

    // ---- What the list area shows: the facts, a progress panel while reading, or a plain panel after Cancel.

    private bool _summaryBusy, _advancedBusy, _summaryLoaded, _advancedLoaded, _stopped, _exporting;
    private Task? _summaryTask, _advancedTask;
    private CancellationTokenSource? _cts;

    public bool IsBusy => _summaryBusy || _advancedBusy;
    /// <summary>The view shown is still being read.</summary>
    public bool ShowLoading => ShowAdvanced ? _advancedBusy : _summaryBusy;
    /// <summary>Cancel was clicked before the view shown had anything to show.</summary>
    public bool ShowStopped => !ShowLoading && Stopped && CurrentFacts.Count == 0;
    public bool ShowList => !ShowLoading && !ShowStopped;

    private bool Stopped { get => _stopped; set { _stopped = value; OnStateChanged(); } }

    private string _progressText = "";
    public string ProgressText { get => _progressText; private set => Set(ref _progressText, value); }
    private double _progressValue;
    public double ProgressValue { get => _progressValue; private set => Set(ref _progressValue, value); }
    /// <summary>Summary has no steps worth counting, so its bar just moves; Advanced counts its parts.</summary>
    public bool ProgressIsIndeterminate => !ShowAdvanced;

    private void OnStateChanged()
    {
        OnPropertyChanged(nameof(Facts));
        OnPropertyChanged(nameof(AdvancedFacts));
        OnPropertyChanged(nameof(CurrentFacts));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(ShowLoading));
        OnPropertyChanged(nameof(ShowStopped));
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(ProgressIsIndeterminate));
        OnPropertyChanged(nameof(ProgressText));
        CommandManager.InvalidateRequerySuggested();
    }

    private CancellationToken NewToken()
    {
        if (_cts is null || _cts.IsCancellationRequested) _cts = new CancellationTokenSource();
        return _cts.Token;
    }

    private string _status = "";
    public string Status { get => _status; private set => Set(ref _status, value); }

    private string? _lastReport;
    /// <summary>The report Export Report saved last, for Show Report.</summary>
    public string? LastReport { get => _lastReport; private set { Set(ref _lastReport, value); OnPropertyChanged(nameof(HasReport)); } }
    public bool HasReport => LastReport is not null;

    public string ReportsFolder => Settings.Data.Reports;

    public IReadOnlyList<ReportFormatOption> ReportFormats { get; } =
        SystemReport.Formats.Select(f => new ReportFormatOption(f.Format, f.Label)).ToList();

    public ReportFormat ReportFormat
    {
        get => Settings.Current.ReportFormat;
        set
        {
            if (Settings.Current.ReportFormat == value) return;
            Settings.Current.ReportFormat = value;
            try { Settings.Current.Save(); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException or IOException) { }
            OnPropertyChanged();
        }
    }

    private void Refresh()
    {
        Status = "";
        Stopped = false;
        var ct = NewToken();
        _summaryTask = LoadSummaryAsync(ct);
        if (_advancedLoaded || ShowAdvanced) _advancedTask = LoadAdvancedAsync(ct);
    }

    /// <summary>Stops reading. A WMI query already under way finishes in the background and its answer is dropped.</summary>
    private void Cancel()
    {
        _cts?.Cancel();
        Stopped = true;
        ActivityLog.Write("System Information", "Reading was cancelled");
    }

    private async Task LoadSummaryAsync(CancellationToken ct)
    {
        _summaryBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading System Information");
        ProgressText = "Reading Windows, the processor, memory and each drive…";
        OnStateChanged();
        try
        {
            var facts = await CollectSummaryAsync(ct);
            ct.ThrowIfCancellationRequested();
            Facts = facts;
            _summaryLoaded = true;
        }
        catch (OperationCanceledException) { task.Stopped(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            ActivityLog.Error("System Information", e);
            Status = "Some details couldn't be read.";
        }
        finally
        {
            _summaryBusy = false;
            OnStateChanged();
        }
    }

    private async Task LoadAdvancedAsync(CancellationToken ct)
    {
        _advancedBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading System Details");
        ProgressValue = 0;
        ProgressText = "Reading details…";
        OnStateChanged();
        // Progress<T> reports back on the main thread, where the bar lives.
        var progress = new Progress<(string Group, int Done, int Total)>(p =>
        {
            if (ct.IsCancellationRequested) return; // a late report from a cancelled read
            ProgressValue = p.Total == 0 ? 0 : 100.0 * p.Done / p.Total;
            task.Step(p.Done, p.Total);
            ProgressText = p.Group.Length == 0 ? "Finishing…" : $"Reading {p.Group} ({p.Done + 1} of {p.Total})…";
        });
        IProgress<(string, int, int)> report = progress;
        try
        {
            // WaitAsync: Cancel returns at once, even while a slow WMI query is still under way in the background.
            var facts = await Task.Run(() => SystemDetails.Collect((g, done, total) => report.Report((g, done, total)), ct), ct).WaitAsync(ct);
            ct.ThrowIfCancellationRequested();
            AdvancedFacts = facts;
            _advancedLoaded = true;
        }
        catch (OperationCanceledException) { task.Stopped(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            ActivityLog.Error("System Information", e);
            Status = "Some details couldn't be read.";
        }
        finally
        {
            _advancedBusy = false;
            OnStateChanged();
        }
    }

    private async void Export()
    {
        _exporting = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            // The report holds both views, so read whatever hasn't been read yet (or wait for it) first.
            if (!_loaded) EnsureLoaded();
            if (!_summaryLoaded && !_summaryBusy) _summaryTask = LoadSummaryAsync(NewToken());
            if (!_advancedLoaded && !_advancedBusy) _advancedTask = LoadAdvancedAsync(NewToken());
            Stopped = false;
            if (IsBusy) Status = "Reading details first…";
            if (_summaryTask is not null) await _summaryTask;
            if (_advancedTask is not null) await _advancedTask;
            if (!_summaryLoaded || !_advancedLoaded)
            {
                Status = "Reading was stopped, so no report was saved. Click Refresh, then Export Report again.";
                return;
            }
            SaveReport();
        }
        finally
        {
            _exporting = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void SaveReport()
    {
        var format = ReportFormat;
        var now = DateTime.Now;
        var title = $"{AppInfo.Name} {AppInfo.VersionName}: System Report for {Environment.MachineName}";
        try
        {
            var content = SystemReport.Create(format, Facts.Concat(AdvancedFacts), title, now, CurrentStyle());
            Directory.CreateDirectory(Settings.Data.Reports);
            var path = Path.Combine(Settings.Data.Reports, SystemReport.FileName(now, format));
            // A byte order mark lets Excel and Notepad read °C and other symbols in CSV and text files.
            File.WriteAllText(path, content, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: format != ReportFormat.Html));
            LastReport = path;
            Status = $"Saved {Path.GetFileName(path)} in Reports.";
            ActivityLog.Write("System Information", $"Exported a {SystemReport.Extension(format).TrimStart('.').ToUpperInvariant()} report: {path}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Status = "";
            Dialogs.Error($"The report couldn't be saved in {Settings.Data.Reports}.\n\n{e.Message}");
        }
    }

    /// <summary>The colors and font in use right now, so an HTML report looks like Kodiak Cleaner.</summary>
    internal static ReportStyle CurrentStyle()
    {
        static string Hex(string key) =>
            System.Windows.Application.Current.TryFindResource(key) is System.Windows.Media.SolidColorBrush b
                ? $"#{b.Color.R:X2}{b.Color.G:X2}{b.Color.B:X2}"
                : "";
        var font = System.Windows.Application.Current.TryFindResource("FontBody") is System.Windows.Media.FontFamily f ? f.Source : "";
        return new ReportStyle(Hex("Bg"), Hex("Surface"), Hex("Text"), Hex("Muted"), Hex("Line"), Hex("Accent"), Hex("AccentText"), font);
    }

    /// <summary>How long one drive gets to answer before it's listed as not answering (a sleeping disk or a lost network drive).</summary>
    private static readonly TimeSpan DriveWait = TimeSpan.FromSeconds(5);

    /// <summary>Summary: the basics, then every drive at once, each given <see cref="DriveWait"/> to answer, then Kodiak Cleaner itself.</summary>
    internal static async Task<List<SystemFact>> CollectSummaryAsync(CancellationToken ct)
    {
        var facts = await Task.Run(() => Basics().ToList(), ct).WaitAsync(ct);
        // Battery Health (0.9.43): on a laptop the summary says how much charge the battery still holds; Advanced has the rest.
        try { facts.AddRange(await Task.Run(() => SystemDetails.Battery().Where(f => f.Name is "Health" or "Charge").ToList(), ct).WaitAsync(ct)); }
        catch (Exception e) when (e is not OperationCanceledException) { ActivityLog.Write("System Information", $"Battery couldn't be read: {e.Message}"); }
        var drives = await Task.Run(DriveInfo.GetDrives, ct).WaitAsync(ct);
        var lines = await Task.WhenAll(drives.Select(async d =>
        {
            var name = "Drive " + d.Name.TrimEnd('\\').TrimEnd(':');
            try { return (name, await Task.Run(() => DriveLine(d)).WaitAsync(DriveWait, ct)); }
            catch (TimeoutException)
            {
                ActivityLog.Write("System Information", $"{name} didn't answer within {DriveWait.TotalSeconds:0} seconds");
                return (name, (string?)"Didn't answer in time (asleep, busy or disconnected). Click Refresh to try again.");
            }
        }));
        facts.AddRange(lines.Where(l => l.Item2 is not null).Select(l => new SystemFact("Drives", l.name, l.Item2!)));
        facts.Add(new(AppInfo.Name, "Version", AppInfo.VersionName));
        facts.Add(new(AppInfo.Name, "Install Type", KodiakCleaner.Core.Util.InstallKinds.Describe(Integration.Kind)));
        facts.Add(new(AppInfo.Name, ".NET", RuntimeInformation.FrameworkDescription));
        facts.Add(new(AppInfo.Name, "Running As", Elevation.IsAdministrator ? "Administrator" : "Standard user"));
        return facts;
    }

    /// <returns>The drive's free and total space, or null when it isn't ready (an empty card reader, say).</returns>
    private static string? DriveLine(DriveInfo d)
    {
        try
        {
            return d.IsReady ? $"{ByteSize.Format(d.AvailableFreeSpace)} free of {ByteSize.Format(d.TotalSize)} ({d.DriveFormat}, {d.DriveType})" : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    private static IEnumerable<SystemFact> Basics()
    {
        string? Reg(string key, string value)
        {
            try { return Registry.LocalMachine.OpenSubKey(key)?.GetValue(value)?.ToString(); }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
        }
        const string nt = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

        var build = Reg(nt, "CurrentBuild") ?? Environment.OSVersion.Version.Build.ToString();
        var edition = Reg(nt, "ProductName") ?? "Windows";
        // Windows 11 still reports "Windows 10" in ProductName; build 22000 and later is Windows 11.
        if (int.TryParse(build, out var b) && b >= 22000) edition = edition.Replace("Windows 10", "Windows 11");
        yield return new("Windows", "Edition", edition);
        if (Reg(nt, "DisplayVersion") is { } display) yield return new("Windows", "Version", display);
        yield return new("Windows", "Build", Reg(nt, "UBR") is { } ubr ? $"{build}.{ubr}" : build);
        yield return new("Windows", "Architecture", RuntimeInformation.OSArchitecture.ToString());
        yield return new("Windows", "Up Time", SystemReport.Uptime(TimeSpan.FromMilliseconds(Environment.TickCount64)));

        yield return new("Computer", "Name", Environment.MachineName);
        yield return new("Computer", "Processor", (Reg(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") ?? "Unknown").Trim());
        yield return new("Computer", "Logical Processors", Environment.ProcessorCount.ToString());
        if (Memory() is var (total, free))
        {
            yield return new("Computer", "Memory", ByteSize.Format(total));
            yield return new("Computer", "Memory Available", ByteSize.Format(free));
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    private static (long Total, long Free)? Memory()
    {
        var s = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref s) ? ((long)s.TotalPhys, (long)s.AvailPhys) : null;
    }
}

/// <summary>One choice in System Information's report format dropdown.</summary>
public sealed record ReportFormatOption(ReportFormat Format, string Label)
{
    // The themed ComboBox shows the chosen item's text, not DisplayMemberPath.
    public override string ToString() => Label;
}

// ---------------------------------------------------------------- Scheduled Tasks

public sealed class ScheduledTaskItem : ObservableObject
{
    private dynamic _task;
    private int _taskThread = Environment.CurrentManagedThreadId;

    /// <summary>
    /// The task's COM object for this thread. Lists are read in the background now (Ted, 2026-12-18), so a switch flipped on the main
    /// window opens the task again there once, instead of calling across to the background thread's object.
    /// </summary>
    private dynamic Live
    {
        get
        {
            if (_taskThread != Environment.CurrentManagedThreadId &&
                System.Threading.Thread.CurrentThread.GetApartmentState() == System.Threading.ApartmentState.STA)
            {
                _taskThread = Environment.CurrentManagedThreadId;
                try { _task = ScheduledTaskTools.Connect().GetFolder(Folder).GetTask(Name); }
                catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { } // keep the one read; the call reports any problem
            }
            return _task;
        }
    }

    public ScheduledTaskItem(dynamic task, string folder)
    {
        _task = task;
        Name = (string)task.Name;
        Folder = folder;
        TaskPath = folder.TrimEnd('\\') + "\\" + Name;
        ReadAction(task);
        Refresh();
    }

    public string Name { get; }
    public string Folder { get; }
    /// <summary>The task's full path in Task Scheduler ("\Google\GoogleUpdater").</summary>
    public string TaskPath { get; }

    /// <summary>The task as Task Scheduler's Export would write it.</summary>
    public string ReadXml() => (string)Live.Xml;

    /// <summary>What the task runs, as written in the task ("%windir%\system32\x.exe"), and its arguments.</summary>
    public string Command { get; private set; } = "";
    public string Arguments { get; private set; } = "";
    /// <summary>The program file the task runs, found on disk, or "" (Ted, 0.8.65).</summary>
    public string ProgramPath { get; private set; } = "";
    /// <summary>The program's own name (from its file), else its file name; what the Program column shows.</summary>
    public string Program { get; private set; } = "";
    public string Publisher { get; private set; } = "";
    public string Author { get; private set; } = "";
    public string Description { get; private set; } = "";
    public bool HasProgram => ProgramPath.Length > 0;
    public bool NoProgram => !HasProgram;

    private System.Windows.Media.ImageSource? _icon;
    public System.Windows.Media.ImageSource? Icon { get => _icon; set { if (Set(ref _icon, value)) OnPropertyChanged(nameof(NoIcon)); } }
    public bool NoIcon => _icon is null;

    /// <summary>Hover details, one "Label: value" line each.</summary>
    public string Details => DetailText.Lines(("Name", Name), ("Folder", Folder), ("Program", Program), ("Runs", ProgramPath.Length > 0 ? ProgramPath : Command),
        ("Arguments", Arguments), ("Publisher", Publisher), ("Author", Author), ("Description", Description), ("Status", Status),
        ("Starts", StartsWith), ("Next run", NextRun), ("Last run", LastRun), ("Sign-in", UsesPassword ? "Saved password (backup and restore may not work)" : ""));

    /// <summary>"At sign-in" or "When Windows starts" when one of its triggers starts it with Windows; "" otherwise.</summary>
    public string StartsWith { get; private set; } = "";
    public bool RunsAtStartup => StartsWith.Length > 0;

    /// <summary>The task signs in with a saved password (TASK_LOGON_PASSWORD), which a backup can't hold (Ted, 2026-10-23).</summary>
    public bool UsesPassword { get; private set; }

    /// <summary>The task's first action: a program it starts, or a Windows component (COM handler) it calls.</summary>
    private void ReadAction(dynamic task)
    {
        try
        {
            dynamic definition = task.Definition;
            try { Author = (string?)definition.RegistrationInfo.Author ?? ""; } catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { }
            try { Description = (string?)definition.RegistrationInfo.Description ?? ""; } catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { }
            try { UsesPassword = (int)definition.Principal.LogonType == 1; } catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { }
            foreach (dynamic action in definition.Actions)
            {
                int type = action.Type;
                if (type == 0) // TASK_ACTION_EXEC
                {
                    Command = ((string?)action.Path ?? "").Trim();
                    Arguments = ((string?)action.Arguments ?? "").Trim();
                    ProgramPath = Command.Length == 0 ? "" : FileIcons.ProgramOf("\"" + Command.Trim('"') + "\"");
                }
                else if (type == 5) // TASK_ACTION_COM_HANDLER
                {
                    Command = $"Windows component {(string?)action.ClassId}";
                }
                break;
            }
            // Sign-in (9) and startup (8) triggers make a task start a program with Windows (Ted, 0.8.89).
            foreach (dynamic trigger in definition.Triggers)
            {
                int kind = trigger.Type;
                bool on = true;
                try { on = (bool)trigger.Enabled; } catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { }
                if (!on) continue;
                if (kind == 9) StartsWith = "At sign-in";
                else if (kind == 8 && StartsWith.Length == 0) StartsWith = "When Windows starts";
            }
        }
        catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e)) { }
        Program = ProgramPath.Length > 0 ? FileName(ProgramPath) : Command.Length > 0 ? System.IO.Path.GetFileName(Command.Trim('"')) : "";
        if (Command.StartsWith("Windows component", StringComparison.Ordinal)) Program = "Windows component";
    }

    /// <summary>The file's own description ("Google Update"), else its name; also reads its publisher.</summary>
    private string FileName(string path)
    {
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
            Publisher = info.CompanyName?.Trim() ?? "";
            var described = info.FileDescription?.Trim();
            if (!string.IsNullOrEmpty(described)) return described;
            if (!string.IsNullOrWhiteSpace(info.ProductName)) return info.ProductName.Trim();
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or ArgumentException) { }
        return System.IO.Path.GetFileName(path);
    }
    public bool IsWindowsTask => Folder.StartsWith(@"\Microsoft", StringComparison.OrdinalIgnoreCase);

    private bool _enabled;
    private string _status = "", _nextRun = "", _lastRun = "";
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string NextRun { get => _nextRun; private set => Set(ref _nextRun, value); }
    public string LastRun { get => _lastRun; private set => Set(ref _lastRun, value); }

    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (!TrySetEnabled(value))
                Elevation.OfferRestart("Changing this task needs administrator rights.");
        }
    }

    /// <returns>false when Windows refused the change (usually administrator rights).</returns>
    public bool TrySetEnabled(bool value)
    {
        if (value == _enabled) return true;
        try
        {
            Live.Enabled = value;
            return true;
        }
        catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e))
        {
            return false;
        }
        finally
        {
            Refresh();
            OnPropertyChanged(nameof(Enabled));
        }
    }

    private void Refresh()
    {
        string When(DateTime t, string none) => t.Year < 2000 ? none : t.ToString("g");
        try
        {
            var task = Live;
            _enabled = (bool)task.Enabled;
            Status = ((int)task.State) switch { 1 => "Disabled", 2 => "Queued", 3 => "Ready", 4 => "Running", _ => "Unknown" };
            NextRun = _enabled ? When((DateTime)task.NextRunTime, "Not scheduled") : "";
            LastRun = When((DateTime)task.LastRunTime, "Never");
        }
        catch (Exception e) when (ScheduledTasksViewModel.IsSchedulerError(e))
        {
            Status = "Unknown";
        }
    }
}

/// <summary>
/// Tools › Scheduled Tasks: programs Windows runs on a schedule. Turning a task off is reversible, like Task Scheduler's
/// Disable. Delete saves the task to Backups\Scheduled Tasks first, and Restore puts it back from there (Ted, 2026-10-23).
/// Windows' own tasks are hidden unless Show Windows Tasks is on.
/// </summary>
public sealed class ScheduledTasksViewModel : ObservableObject, ILoadOnFirstVisit, ITickRows
{
    /// <summary>Ticks many rows as one change (right-click menu, Shift-click, Space): see <see cref="ITickRows"/>.</summary>
    public bool SetTicks(IReadOnlyList<object> rows, Func<object, bool> want) =>
        TickRows.Set<ScheduledTaskItem>(rows, want, (r, on) => r.IsChecked = on, Tally.Bulk);

    private List<ScheduledTaskItem> _all = new();

    public ScheduledTasksViewModel()
    {
        RefreshCommand = new RelayCommand(Refresh);
        EnableSelectedCommand = new RelayCommand(() => SetPicked(true), () => Items.Any(i => i.IsChecked && !i.Enabled));
        DisableSelectedCommand = new RelayCommand(() => SetPicked(false), () => Items.Any(i => i.IsChecked && i.Enabled));
        EnableRowCommand = new RelayCommand(() => SetRows(Highlighted.Where(i => !i.Enabled).ToList(), true), () => Highlighted.Any(i => !i.Enabled));
        DisableRowCommand = new RelayCommand(() => SetRows(Highlighted.Where(i => i.Enabled).ToList(), false), () => Highlighted.Any(i => i.Enabled));
        OpenLocationCommand = new RelayCommand(() => Elevation.ShowInExplorer(Selected!.ProgramPath), () => Selected is { HasProgram: true });
        ShowProgramCommand = new RelayCommand<ScheduledTaskItem>(t => { if (t.HasProgram) Elevation.ShowInExplorer(t.ProgramPath); });
        BackUpSelectedCommand = new RelayCommand(() => BackUp(Items.Where(i => i.IsChecked).ToList()), () => Items.Any(i => i.IsChecked));
        DeleteSelectedCommand = new RelayCommand(() => Delete(Items.Where(i => i.IsChecked).ToList()), () => Items.Any(i => i.IsChecked));
        BackUpRowCommand = new RelayCommand(() => BackUp(Highlighted.ToList()), () => Highlighted.Count > 0);
        DeleteRowCommand = new RelayCommand(() => Delete(Highlighted.ToList()), () => Highlighted.Count > 0);
        RestoreCommand = new RelayCommand(OpenRestore);
        KeepListCommand = new RelayCommand(() => { KeepListWindow.Show(null); Refresh(); });
    }

    /// <summary>Opens the Keep List (Ted, 2026-12-06), which also covers tasks that run at sign-in or startup.</summary>
    public ICommand KeepListCommand { get; }

    public ICommand BackUpSelectedCommand { get; }
    public ICommand DeleteSelectedCommand { get; }
    public ICommand BackUpRowCommand { get; }
    public ICommand DeleteRowCommand { get; }
    /// <summary>Opens Restore Tasks: every backup in Backups\Scheduled Tasks.</summary>
    public ICommand RestoreCommand { get; }

    /// <summary>Shows the program a task runs in File Explorer (Ted, 0.8.65): right-click, or click the program's name.</summary>
    public ICommand OpenLocationCommand { get; }
    public ICommand ShowProgramCommand { get; }

    public ObservableCollection<ScheduledTaskItem> Items { get; } = new();
    public ICommand RefreshCommand { get; }
    public ICommand EnableSelectedCommand { get; }
    public ICommand DisableSelectedCommand { get; }
    public ICommand EnableRowCommand { get; }
    public ICommand DisableRowCommand { get; }

    private ScheduledTaskItem? _selected;
    public ScheduledTaskItem? Selected { get => _selected; set => Set(ref _selected, value); }

    /// <summary>Rows highlighted with Ctrl-click, Shift-click or a drag (0.8.90); the right-click menu acts on all of them.</summary>
    public IReadOnlyList<ScheduledTaskItem> Highlighted { get; set; } = Array.Empty<ScheduledTaskItem>();

    private bool _loaded;
    /// <summary>Loads the first time the page is shown (reading every task takes a moment).</summary>
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        Refresh();
    }

    private bool _showWindowsTasks;
    public bool ShowWindowsTasks
    {
        get => _showWindowsTasks;
        set { if (Set(ref _showWindowsTasks, value)) Filter(); }
    }

    private bool _onlyStartup;
    /// <summary>Only tasks that start a program when you sign in or Windows starts (Ted, 0.9.37: moved here from the Startup page's card).</summary>
    public bool OnlyStartupTasks
    {
        get => _onlyStartup;
        set { if (Set(ref _onlyStartup, value)) Filter(); }
    }

    /// <summary>Startup's Startup Tasks button: this page with only the tasks that run at startup.</summary>
    public void ShowStartupTasks()
    {
        OnlyStartupTasks = true;
        EnsureLoaded();
    }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private CheckTally<ScheduledTaskItem>? _tally;
    /// <summary>Running count of ticked rows (Ted, 2026-10-24), so ticking doesn't re-read the whole list.</summary>
    private CheckTally<ScheduledTaskItem> Tally => _tally ??= new(Items, r => r.IsChecked, nameof(ScheduledTaskItem.IsChecked), () => OnPropertyChanged(nameof(AllChecked)));

    public bool? AllChecked
    {
        get => Tally.State;
        set
        {
            var on = value != false;
            Tally.Bulk(() => { foreach (var i in Items) i.IsChecked = on; });
        }
    }

    private int _reads;

    /// <summary>
    /// Reads every task away from the main thread (each one's actions, triggers and program file took long enough to make the page
    /// and the Keep List stutter, Ted 2026-12-18). Only the newest read fills the list.
    /// </summary>
    private async void Refresh()
    {
        var read = ++_reads;
        if (_all.Count == 0) Summary = "Reading scheduled tasks…";
        List<ScheduledTaskItem> all;
        try
        {
            all = await Task.Run(ScheduledTaskTools.ReadAll);
        }
        catch (Exception e) when (IsSchedulerError(e))
        {
            if (read != _reads) return;
            _all = new List<ScheduledTaskItem>();
            Summary = "Scheduled tasks couldn't be read on this PC.";
            Filter(keepSummary: true);
            return;
        }
        if (read != _reads) return;
        _all = all;
        Filter();
    }

    /// <summary>What Task Scheduler's COM interface throws when it can't (access denied, not implemented, missing).</summary>
    internal static bool IsSchedulerError(Exception e) =>
        e is COMException or UnauthorizedAccessException or InvalidCastException or NotImplementedException
            or NotSupportedException or ArgumentException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException;

    private void Filter(bool keepSummary = false)
    {
        Items.Clear();
        foreach (var t in _all.Where(t => (ShowWindowsTasks || !t.IsWindowsTask) && (!OnlyStartupTasks || t.RunsAtStartup))) Items.Add(t);
        OnPropertyChanged(nameof(AllChecked));
        FileIcons.LoadInto(Items.Where(i => i.NoIcon && i.HasProgram).ToList(), i => i.ProgramPath, (i, icon) => i.Icon = icon);
        if (keepSummary) return;
        var hidden = _all.Count - Items.Count;
        Summary = Items.Count == 0 && hidden == 0 ? "No scheduled tasks found." :
            $"{TargetRun.Plural(Items.Count, "task")} shown" + (hidden > 0 ? $"; {hidden} hidden by the switches above." : ".") +
            (OnlyStartupTasks ? " These start a program when you sign in or when Windows starts; removing a program's startup entry doesn't stop them." : "") +
            " Turning a task off is reversible. Deleted tasks are backed up first and can be put back with Restore.";
    }

    private void SetPicked(bool enabled) => SetRows(Items.Where(i => i.IsChecked).ToList(), enabled);

    private static void SetRows(List<ScheduledTaskItem> items, bool enabled)
    {
        var failed = items.Count(i => !i.TrySetEnabled(enabled));
        if (failed > 0)
            Elevation.OfferRestart($"{TargetRun.Plural(failed, "task")} {(failed == 1 ? "needs" : "need")} administrator rights to change.");
    }

    /// <summary>Saves the tasks to Backups\Scheduled Tasks without changing them.</summary>
    private void BackUp(List<ScheduledTaskItem> items)
    {
        if (items.Count == 0) return;
        if (PasswordNote(items) is { } note && !Dialogs.Warn(note + " Back them up anyway?", "Password-Protected Tasks", ScheduledTaskTools.PasswordCaution))
            return;
        var problems = items.Select(i => (i, problem: ScheduledTaskTools.BackUp(i, ScheduledTaskBackups.Manual)))
            .Where(r => r.problem is not null).Select(r => $"{r.i.Name}: {r.problem}").ToList();
        if (problems.Count > 0)
            Dialogs.Error($"{problems.Count} of {TargetRun.Plural(items.Count, "task")} couldn't be backed up:\n\n" + string.Join("\n", problems));
        else
            Dialogs.Info((items.Count == 1 ? $"'{items[0].Name}' is" : $"All {items.Count} tasks are") +
                         " backed up in Backups\\Scheduled Tasks. Restore puts a task back from there.", "Back Up");
    }

    /// <summary>Asks once (Yes is the default), backs each task up, then deletes it. A task whose backup fails is kept.</summary>
    private void Delete(List<ScheduledTaskItem> items)
    {
        if (items.Count == 0) return;
        var windows = items.Count(i => i.IsWindowsTask);
        var what = items.Count == 1 ? $"the task '{items[0].Name}'" : $"{items.Count} tasks";
        if (!Dialogs.Delete($"Delete {what}? Each one is backed up to Backups\\Scheduled Tasks first, so Restore can put it back. " +
                          "If you only want it to stop running, turning it off is simpler.", "Delete Tasks",
                Join(windows == 0 ? null : (windows == 1 && items.Count == 1 ? "This is one of Windows' own tasks." : $"{windows} of these are Windows' own tasks.") +
                                           " Deleting them can stop Windows features like updates, backups or maintenance from working.",
                     PasswordNote(items) is { } note ? note + " " + ScheduledTaskTools.PasswordCaution : null)))
            return;
        var problems = new List<string>();
        foreach (var i in items)
            if (ScheduledTaskTools.Delete(i) is { } problem) problems.Add($"{i.Name}: {problem}");
        Refresh();
        if (problems.Count > 0)
            Dialogs.Error($"{problems.Count} of {TargetRun.Plural(items.Count, "task")} weren't deleted:\n\n" + string.Join("\n", problems));
    }

    /// <summary>"This task is password-protected." / "2 of these tasks are password-protected.", or null when none are.</summary>
    private static string? PasswordNote(List<ScheduledTaskItem> items)
    {
        var n = items.Count(i => i.UsesPassword);
        return n == 0 ? null : n == 1 && items.Count == 1 ? "This task is password-protected." : $"{n} of these tasks are password-protected.";
    }

    private static string? Join(string? a, string? b) => a is null ? b : b is null ? a : a + "\n\n" + b;

    private void OpenRestore()
    {
        if (ScheduledTaskRestoreWindow.Show(System.Windows.Application.Current.MainWindow, _all)) Refresh();
    }
}
