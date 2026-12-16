using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

public sealed class CleanTargetItem : ObservableObject
{
    public CleanTargetItem(CleanTarget target, bool isChecked)
    {
        Run = new TargetRun(target);
        _isChecked = isChecked;
    }

    public TargetRun Run { get; }
    public CleanTarget Target => Run.Target;
    public string Group => Target.Group;
    public string Name => Target.Name;
    public string Description => Target.Description + (Target.RequiresAdmin ? " (Needs administrator.)" : "");
    /// <summary>The item's caution, shown under its description; empty for most items.</summary>
    public string Warning => Target.Warning.Length > 0 ? "Caution: " + Target.Warning : "";
    public bool HasWarning => Target.Warning.Length > 0;

    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }

    private string _status = "";
    public string Status { get => _status; set => Set(ref _status, value); }

    private string _size = "";
    public string Size { get => _size; set => Set(ref _size, value); }

    /// <summary>The Last Cleaned column: "Today", "3 days ago", "Never".</summary>
    public string LastCleaned => CleanerHistory.Describe(Settings.Current.History[Target.Id], DateTime.Now);
    public void RefreshLastCleaned() => OnPropertyChanged(nameof(LastCleaned));

    /// <summary>What the latest analysis found, for the Largest Found order (0 until analyzed).</summary>
    public long Found { get; set; }

    private ImageSource? _groupIcon;
    /// <summary>The icon of the program this item's group belongs to (Chrome, Edge, ...), read from the installed program.</summary>
    public ImageSource? GroupIcon { get => _groupIcon; set { if (Set(ref _groupIcon, value)) OnPropertyChanged(nameof(NoGroupIcon)); } }
    public bool NoGroupIcon => _groupIcon is null;

    /// <summary>Placeholder for groups whose program wasn't found: a globe for browsers, a broom for Advanced Cleaning.</summary>
    public string GroupGlyph => Target.Advanced ? "\uE8B7" : "\uE774";

    public bool Matches(string search) =>
        string.IsNullOrWhiteSpace(search) ||
        Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
        Group.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
        Target.Description.Contains(search, StringComparison.CurrentCultureIgnoreCase);
}

public sealed class CleanerViewModel : ObservableObject, ITickRows, IPausableTask
{
    /// <summary>
    /// Ticks many items as one change (right-click menu, Shift-click, Space). Like Select All, an item with a caution is never
    /// ticked in bulk, only on its own after its warning; it can still be unticked.
    /// </summary>
    public bool SetTicks(IReadOnlyList<object> rows, Func<object, bool> want)
    {
        if (rows.Count == 0 || rows.Any(r => r is not CleanTargetItem)) return false;
        _bulk = true;
        try
        {
            foreach (CleanTargetItem t in rows)
            {
                var on = want(t);
                if (!on || !t.HasWarning || t.IsChecked) t.IsChecked = on;
            }
        }
        finally { _bulk = false; }
        SaveChoices();
        return true;
    }

    private CancellationTokenSource? _cts;

    public CleanerViewModel()
    {
        View = new ListCollectionView(Targets);
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CleanTargetItem.Group)));
        View.Filter = o => o is CleanTargetItem t && (ShowAdvanced || !t.Target.Advanced) && t.Matches(Filter);
        ReloadTargets();
        ToggleAdvancedCommand = new RelayCommand(() => { if (ShowAdvanced || ConfirmAdvanced()) ShowAdvanced = !ShowAdvanced; });
        AnalyzeCommand = new RelayCommand(() => AnalyzeAsync(), () => !IsBusy);
        CleanCommand = new RelayCommand(() => CleanAsync(), () => !IsBusy);
        DeepCleanCommand = new RelayCommand(DeepCleanAsync, () => !IsBusy);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
        ResetCommand = new RelayCommand(ResetToDefault, () => !IsBusy);
        SaveReportCommand = new RelayCommand(SaveReport, () => !IsBusy && _report is not null);
        OpenReportsCommand = new RelayCommand(() => { Directory.CreateDirectory(CleanReports.Folder); Elevation.OpenFolder(CleanReports.Folder); });
        ReportsCommand = new RelayCommand(CleaningReportsWindow.ShowOrActivate);
        ScheduleCommand = new RelayCommand(() =>
        {
            new ScheduleWindow(Targets.Select(t => t.Target).ToList()).ShowDialog();
            // Run Now may have cleaned some items.
            foreach (var t in Targets) t.RefreshLastCleaned();
            ApplyOrder();
        }, () => !IsBusy);
        Sorts = new[]
        {
            new SortOption(this, CleanSort.Default, "Default"), new SortOption(this, CleanSort.AToZ, "A to Z"), new SortOption(this, CleanSort.LastCleaned, "Last Cleaned"),
            new SortOption(this, CleanSort.MostSpaceFreed, "Most Space Freed"), new SortOption(this, CleanSort.LargestFound, "Largest Found"),
        };
    }

    /// <summary>Opens Cleaning Reports: every cleaning, when it ran and what it removed (Ted, 2026-12-05).</summary>
    public ICommand ReportsCommand { get; }
    public ICommand ScheduleCommand { get; }

    /// <summary>The Sort By choices above the table (Ted, 0.8.21).</summary>
    public IReadOnlyList<SortOption> Sorts { get; }

    public CleanSort Sort
    {
        get => Settings.Current.CleanerSort;
        set
        {
            if (Settings.Current.CleanerSort == value) return;
            Settings.Current.CleanerSort = value;
            Settings.Current.Save();
            OnPropertyChanged();
            foreach (var o in Sorts) o.Changed();
            ApplyOrder();
        }
    }

    /// <summary>Clicking the selected Sort By option again re-sorts (Default then brings newly ticked items up).</summary>
    public void Resort(CleanSort sort)
    {
        if (Sort == sort) ApplyOrder();
        else Sort = sort;
    }

    /// <summary>Puts the list in the chosen order: groups and their items by the chosen value, A to Z for ties.</summary>
    private void ApplyOrder()
    {
        var history = Settings.Current.History;
        var byTarget = Targets.ToDictionary(t => t.Target);
        Func<CleanTarget, long> value = Sort switch
        {
            CleanSort.LastCleaned => t => history[t.Id]?.LastCleanedUtc.Ticks ?? 0,
            CleanSort.MostSpaceFreed => t => history[t.Id]?.TotalFreed ?? 0,
            CleanSort.LargestFound => t => byTarget[t].Found,
            _ => _ => 0,
        };
        // Default puts ticked items first in each group. It is applied when the list loads and when Default is clicked,
        // not on every tick, so rows don't jump while you're ticking them.
        var ordered = CleanCatalog.Order(Targets.Select(t => t.Target), value, windowsFirst: Sort != CleanSort.AToZ,
            ticked: Sort == CleanSort.Default ? t => byTarget[t].IsChecked : null);
        for (int i = 0; i < ordered.Count; i++)
        {
            var at = Targets.IndexOf(byTarget[ordered[i]]);
            if (at != i) Targets.Move(at, i);
        }
        View.Refresh();
    }

    public ObservableCollection<CleanTargetItem> Targets { get; } = new();
    /// <summary>What the table shows: grouped, searched, and without Advanced Cleaning's items until it's turned on.</summary>
    public ListCollectionView View { get; }
    public ICommand ToggleAdvancedCommand { get; }

    private string _filter = "";
    public string Filter
    {
        get => _filter;
        set { if (Set(ref _filter, value)) { View.Refresh(); OnPropertyChanged(nameof(AllChecked)); } }
    }

    private bool _showAdvanced;
    /// <summary>
    /// Advanced Cleaning: shows the deeper temporary-file items. Turning it off unticks them, so nothing hidden is ever cleaned.
    /// </summary>
    public bool ShowAdvanced
    {
        get => _showAdvanced;
        set
        {
            if (!Set(ref _showAdvanced, value)) return;
            if (!value)
            {
                _bulk = true;
                try { foreach (var t in Targets.Where(t => t.Target.Advanced)) t.IsChecked = false; }
                finally { _bulk = false; }
                SaveChoices();
            }
            AdvancedHint = "";
            View.Refresh();
            OnPropertyChanged(nameof(AllChecked));
            OnPropertyChanged(nameof(AdvancedButtonText));
        }
    }

    /// <summary>The warning shown each time Advanced Cleaning is opened (Ted, 0.8.17).</summary>
    private static bool ConfirmAdvanced() => Dialogs.Delete(
        "Advanced Cleaning lists deeper items: temp folders Windows' own services use, old Windows logs, diagnostic reports, driver caches " +
        "and Windows tasks. Nothing is ticked until you choose it.\n\nOpen Advanced Cleaning?",
        "Advanced Cleaning",
        "Cleaning these can harm your computer or make a problem harder to troubleshoot, for example if a program or update is using them, " +
        "or if you need a log later. Be mindful: read each description, tick only what you understand, and close other programs first.");

    public string AdvancedButtonText => ShowAdvanced ? "Hide Advanced Cleaning" : "Advanced Cleaning";

    private string _advancedHint = "";
    /// <summary>Set after an analysis only when Advanced Cleaning would make a real difference; empty otherwise.</summary>
    public string AdvancedHint { get => _advancedHint; private set { if (Set(ref _advancedHint, value)) OnPropertyChanged(nameof(HasAdvancedHint)); } }
    public bool HasAdvancedHint => AdvancedHint.Length > 0;

    private IEnumerable<CleanTargetItem> Visible => View.Cast<CleanTargetItem>();
    public ICommand AnalyzeCommand { get; }
    public ICommand CleanCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand DeepCleanCommand { get; }
    public ICommand SaveReportCommand { get; }
    /// <summary>Open Reports beside Save Report (Ted, 2026-12-16): Reports\Cleaning Reports, where Save Report and every detailed report go.</summary>
    public ICommand OpenReportsCommand { get; }

    private CleanReport? _report;
    /// <summary>
    /// What the last Analyze, Run Cleaner or Clean Everything found or did (Ted, 0.9.36), for Save Report. The same report a
    /// command-line run saves; null until one of them has run.
    /// </summary>
    private CleanReport? Report
    {
        get => _report;
        set { _report = value; OnPropertyChanged(nameof(HasReport)); OnPropertyChanged(nameof(SaveReportTip)); }
    }
    public bool HasReport => _report is not null;
    public string SaveReportTip => _report is { ScanOnly: true }
        ? "Saves what the last analysis found, item by item with its files, and opens it. Nothing is changed."
        : "Saves what the last cleaning removed, item by item with its files, and opens it.";

    /// <summary>Save Report: writes the report in Reports\Cleaning Reports, in the setting's format (HTML when it's Off), and opens it.</summary>
    private void SaveReport()
    {
        if (_report is not { } report) return;
        try
        {
            var file = CleanReports.Save(report, CleanReports.ButtonFormat);
            ActivityLog.Write("Cleaner", $"Saved a report: {file}");
            Shell.OpenFile(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Dialogs.Error("The report couldn't be saved: " + e.Message, "Save Report");
        }
    }

    /// <summary>
    /// Clean Everything (Ted, 0.9.14 Beta): after one warning that names every item with a caution, ticks the Clean Everything items
    /// (<see cref="DeepCleaning"/>), cleans them, then runs every registry check and fixes what it finds, backed up first. The
    /// ticks you had come back afterwards, so Clean When Windows Starts and the jump list keep cleaning what you chose.
    /// </summary>
    private async Task DeepCleanAsync()
    {
        // Ted, 0.9.23: Clean Everything has its own ticks, chosen in its window and saved (the command line uses them too).
        if (DeepCleaningWindow.Ask(Targets.Select(t => t.Target)) is not { } choice || !choice.Start) return;
        var picks = choice.Ids;
        var registryChecks = DeepCleaning.RegistryCategoriesIn(picks);
        var fixRegistry = registryChecks.Count > 0;
        var items = Targets.Where(t => picks.Contains(t.Target.Id)).ToList();
        if (items.Count == 0 && !fixRegistry) return;
        var cautions = items.Where(t => t.HasWarning).Select(t => "•  " + t.Name).ToList();
        var skipped = Elevation.IsAdministrator ? 0 : items.Count(t => t.Target.RequiresAdmin);
        var message =
            $"Clean Everything cleans the {TargetRun.Plural(items.Count, "item")} you ticked" +
            (fixRegistry ? $", then runs {TargetRun.Plural(registryChecks.Count, "registry check")} and fixes what they find (each fix is backed up to a .reg file first).\n\n" : ". The registry is left alone.\n\n") +
            (cautions.Count > 0 ? "These items have a caution and are included:\n" + string.Join("\n", cautions) + "\n\n" : "") +
            (skipped > 0 ? $"Kodiak Cleaner doesn't have administrator rights, so {TargetRun.Plural(skipped, "item")} that need them will be skipped. " +
                           "The bar at the top of the page restarts it with them.\n\n" : "") +
            "Your own ticks come back when it's done. Start now?";
        var signsOut = items.Any(t => t.Target.Id.EndsWith(".cookies", StringComparison.Ordinal));
        if (!Dialogs.Delete(message, "Clean Everything",
                (signsOut ? "Cookies sign you out of websites in those browsers. " : "") +
                (items.Any(t => t.Target.Id == "win.recyclebin") ? "The Recycle Bin is emptied. " : "") +
                "Close your browsers and other programs first, and don't run it while Windows is installing updates."))
            return;

        var before = Targets.Where(t => t.IsChecked).Select(t => t.Target.Id).ToHashSet();
        var advancedWasShown = ShowAdvanced;
        CleanReport? recordThis = null;
        _bulk = true;
        try { foreach (var t in Targets) t.IsChecked = picks.Contains(t.Target.Id); }
        finally { _bulk = false; }
        ShowAdvanced = true;
        try
        {
            if (items.Count > 0 && !await CleanAsync(askFirst: false, saveTicks: false, title: "Clean Everything", record: false))
            {
                if (Report is { Title: "Clean Everything" } stopped) recordThis = stopped; // cancelled part way: still record what it did
                return;
            }
            var report = items.Count > 0 && Report is { } cleaned ? cleaned : CleanReports.New("Clean Everything");
            recordThis = report;
            if (!fixRegistry) return;
            report.RegistryChecks.AddRange(RegistryScanner.Categories.Where(registryChecks.Contains));
            var cleanSummary = items.Count > 0 ? Summary : "";
            IsBusy = true;
            using var task = BackgroundTasks.Start(this, "Fixing the Registry");
            Summary = (cleanSummary + " Checking the registry…").Trim();
            var (found, backup, fixedCount, errors) = await Task.Run(() =>
            {
                var issues = RegistryScanner.Scan(registryChecks.ToHashSet()); // DeepCleaning.RegistryChecks when every one is ticked
                report.RegistryIssues.AddRange(issues.Select(i => new CleanReportRegistryIssue(i.Category, i.Description, i.Location.DisplayKeyPath)));
                if (issues.Count == 0) return (0, (string?)null, 0, new List<string>());
                var (b, f, e) = RegistryScanner.Fix(issues, backup: true);
                return (issues.Count, b, f, e);
            });
            var registryLine = found == 0 ? "The registry had nothing to fix."
                : $"Fixed {TargetRun.Plural(fixedCount, "registry issue")}" + (errors.Count > 0 ? $" ({errors.Count:N0} couldn't be fixed)" : "") + "; backup saved.";
            Summary = (cleanSummary + " " + registryLine).Trim();
            ActivityLog.Write("Registry", "Clean Everything: " + registryLine + (backup is null ? "" : $" Backup: {backup}"));
            report.RegistryFixed = fixedCount;
            report.RegistryBackup = backup;
            report.Problems.AddRange(errors);
            report.Finished = DateTime.Now;
            Report = report;
        }
        finally
        {
            if (recordThis is { } done && (done.Items.Count > 0 || done.RegistryChecks.Count > 0))
                _ = Task.Run(() => CleanReports.Record(done, CleaningSource.DeepCleaning, null));
            IsBusy = false;
            _bulk = true;
            try { foreach (var t in Targets) t.IsChecked = before.Contains(t.Target.Id); }
            finally { _bulk = false; }
            if (!advancedWasShown && !Targets.Any(t => t.Target.Advanced && t.IsChecked))
            {
                // Hide Advanced Cleaning again without unticking anything (nothing in it is ticked).
                _showAdvanced = false;
                OnPropertyChanged(nameof(ShowAdvanced));
                OnPropertyChanged(nameof(AdvancedButtonText));
                View.Refresh();
            }
            OnPropertyChanged(nameof(AllChecked));
            SaveChoices();
        }
    }

    /// <summary>
    /// Reset to Default (Ted, 0.8.20): ticks only the basic items Kodiak Cleaner starts with. Nothing from Advanced Cleaning
    /// and nothing with a caution is ever ticked by it.
    /// </summary>
    private void ResetToDefault()
    {
        if (!Dialogs.Confirm("Tick only the basic items Kodiak Cleaner starts with, and untick everything else, including Advanced Cleaning?",
                "Reset to Default")) return;
        _bulk = true;
        try { foreach (var t in Targets) t.IsChecked = t.Target.EnabledByDefault && !t.Target.Advanced && !t.HasWarning; }
        finally { _bulk = false; }
        SaveChoices();
        foreach (var t in Targets) t.Status = t.Size = "";
        AdvancedHint = "";
        OnPropertyChanged(nameof(AllChecked));
        TotalText = "Ready";
        TotalLabel = "to analyze";
        Summary = "Back to the basic items. Click Analyze to see how much space you would get back.";
        if (Sort == CleanSort.Default) ApplyOrder();
    }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    private string _summary = "Choose what to clean, then click Analyze to see how much space you would get back.";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private string _totalText = "Ready";
    /// <summary>The big number at the top of the page.</summary>
    public string TotalText { get => _totalText; private set => Set(ref _totalText, value); }

    private string _totalLabel = "to analyze";
    public string TotalLabel { get => _totalLabel; private set => Set(ref _totalLabel, value); }

    /// <summary>The header checkbox: true when every item shown is ticked, null when some are. It ticks only what is shown.</summary>
    public bool? AllChecked
    {
        get
        {
            var shown = Visible.ToList();
            return shown.Count > 0 && shown.All(t => t.IsChecked) ? true : shown.Any(t => t.IsChecked) ? null : false;
        }
        set
        {
            var on = value != false;
            _bulk = true;
            // Items with a caution are never ticked in bulk: each one is ticked on its own, after its warning.
            try { foreach (var t in Visible.ToList()) t.IsChecked = on && !t.HasWarning; }
            finally { _bulk = false; }
            SaveChoices();
        }
    }

    private bool _bulk; // Select All saves once at the end, not once per item

    /// <summary>Rebuilds the list (e.g. after an age setting changes), keeping the ticked boxes.</summary>
    public void ReloadTargets()
    {
        var checkedIds = Targets.Count > 0
            ? Targets.Where(t => t.IsChecked).Select(t => t.Target.Id).ToHashSet()
            : Settings.Current.CheckedTargets?.ToHashSet();
        Targets.Clear();
        foreach (var t in TargetRun.Catalog())
        {
            var item = new CleanTargetItem(t, checkedIds?.Contains(t.Id) ?? t.EnabledByDefault);
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(CleanTargetItem.IsChecked)) return;
                if (!_bulk && item.IsChecked && item.HasWarning &&
                    !Dialogs.Warn($"{item.Target.Description}\n\nTick it anyway?", item.Name, item.Target.Warning))
                {
                    item.IsChecked = false;
                    return;
                }
                OnPropertyChanged(nameof(AllChecked));
                // Saved right away so Clean When Windows Starts, the jump list and the tray use what's ticked now.
                if (!_bulk) SaveChoices();
            };
            Targets.Add(item);
        }
        // Advanced Cleaning opens by itself when something in it was left ticked last time, so nothing ticked is hidden.
        if (Targets.Any(t => t.Target.Advanced && t.IsChecked)) ShowAdvanced = true;
        LoadGroupIcons();
        ApplyOrder();
        OnPropertyChanged(nameof(AllChecked));
        TotalText = "Ready";
        TotalLabel = "to analyze";
    }

    /// <summary>Each group's program icon (Chrome's own icon beside Google Chrome, and so on), read in the background.</summary>
    private void LoadGroupIcons()
    {
        var groups = Targets.Where(t => !t.Target.Advanced).GroupBy(t => t.Group).Select(g => g.ToList()).ToList();
        FileIcons.LoadInto(groups, g => FileIcons.ProgramOf(g[0].Target), (g, icon) => { foreach (var t in g) t.GroupIcon = icon; });
    }

    private void SaveChoices()
    {
        Settings.Current.CheckedTargets = Targets.Where(t => t.IsChecked).Select(t => t.Target.Id).ToList();
        Settings.Current.Save();
    }

    private Task AnalyzeAsync() => AnalyzeAsync(saveTicks: true);

    // ---------- Pause and Resume Later (Ted, 2026-12-16): Analyze only reads, so it starts again with the same items ticked.
    // Cleaning is removing files, so it's never paused: Cancel Task and Close stops it between items. ----------

    public PausedTask? SaveForLater(RunningTask task) =>
        task.Title != "Analyzing Files" ? null
            : new PausedTask { Page = "cleaner", Title = task.Title, PicksUp = false, SavedUtc = DateTime.UtcNow, Progress = task.PercentText.Length > 0 ? task.PercentText + " analyzed" : "" };

    public Task ResumeAsync(PausedTask saved) => IsBusy ? Task.CompletedTask : AnalyzeAsync(saveTicks: false);

    private async Task AnalyzeAsync(bool saveTicks)
    {
        if (saveTicks) SaveChoices();
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Analyzing Files");
        _cts = new CancellationTokenSource();
        task.Stopper = _cts;
        var ct = _cts.Token;
        long total = 0;
        try
        {
            var targets = Targets.ToList(); // a settings change can rebuild the list mid-analysis
            foreach (var item in targets) { item.Status = item.Size = ""; item.Found = 0; }
            var chosen = targets.Where(t => t.IsChecked).ToList();
            var report = CleanReports.New("Cleaner Analysis", scanOnly: true);
            int done = 0;
            // Plain file items are read up to four at a time, ahead of the one shown (speed review, Ted 2026-12-11).
            using var ahead = new ReadAhead<CleanTargetItem>(chosen, i => TargetRun.CanReadAhead(i.Target), i => i.Run.Analyze(ct), ct);
            foreach (var item in chosen)
            {
                var early = ahead.Take(done);
                task.Step(done++, chosen.Count);
                // Each item is a step of its own, timed on this PC (Ted, 2026-12-09).
                task.SetStep(new TaskStep("cleaner.analyze." + item.Target.Id, $"Item {done} of {chosen.Count}: {item.Group}: {item.Name}",
                    item.Target.Description.Length > 0 ? item.Target.Description : TaskGuide.For("Analyzing Files").Explain));
                item.Status = "Analyzing…";
                Summary = $"Analyzing {item.Group}: {item.Name}…";
                await (early ?? Task.Run(() => item.Run.Analyze(ct), ct));
                if (item.Run.SkippedBecause is { } why)
                {
                    item.Status = why;
                    report.Items.Add(CleanReports.Analyzed(item.Run, why));
                    continue;
                }
                report.Items.Add(CleanReports.Analyzed(item.Run, item.Run.Plan is { } plan ? plan.Note
                    : item.Run.Count == 0 ? "Nothing to remove" : $"Would remove {item.Run.AnalyzedStatus}, {ByteSize.Format(item.Run.Bytes)}"));
                item.Size = item.Run.Plan is { Bytes: 0 } ? "" : ByteSize.Format(item.Run.Bytes); // a task whose size Windows doesn't say
                item.Found = item.Run.Bytes;
                item.Status = item.Run.AnalyzedStatus;
                total += item.Run.Bytes;
            }
            report.Finished = DateTime.Now;
            Report = report;
            Summary = $"Analysis complete. Click Run Cleaner to remove {ByteSize.Format(total)}.";
            TotalText = ByteSize.Format(total);
            TotalLabel = "can be freed";
            if (Sort == CleanSort.LargestFound) ApplyOrder();
            if (!ShowAdvanced) await CheckAdvancedAsync(targets, ct);
        }
        catch (OperationCanceledException)
        {
            task.Stopped();
            Summary = "Analysis cancelled.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Quietly measures Advanced Cleaning's items (nothing is deleted) and suggests it only when it would free a lot,
    /// or a fair amount while the Windows drive is nearly full. Otherwise nothing is said.
    /// </summary>
    private async Task CheckAdvancedAsync(List<CleanTargetItem> targets, CancellationToken ct)
    {
        AdvancedHint = "";
        // Only file items count: Windows tasks and items with a caution are never suggested this way.
        var advanced = targets.Where(t => t.Target.Advanced && t.Target.Kind == CleanTargetKind.Files && !t.HasWarning &&
                                          (!t.Target.RequiresAdmin || Elevation.IsAdministrator)).ToList();
        if (advanced.Count == 0) return;
        Summary += " Checking whether Advanced Cleaning would help…";
        long found = 0;
        foreach (var item in advanced)
        {
            await Task.Run(() => item.Run.Analyze(ct), ct);
            if (item.Run.SkippedBecause is not null) continue;
            found += item.Run.Bytes;
            item.Size = ByteSize.Format(item.Run.Bytes); // shown if Advanced Cleaning is opened
            item.Status = item.Run.AnalyzedStatus;
        }
        Summary = Summary.Replace(" Checking whether Advanced Cleaning would help…", "");
        if (AdvancedAdvice.ShouldRecommend(found, SystemDriveFree()))
            AdvancedHint = $"Advanced Cleaning found {ByteSize.Format(found)} more in other temporary files, old logs and caches. " +
                           "Open it to review those items; none are ticked until you choose them.";
    }

    private static (long Free, long Total)? SystemDriveFree()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            return (drive.AvailableFreeSpace, drive.TotalSize);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private RunningTask? _cleanTask;
    /// <summary>The clean in progress, so the bar shows how far along it is (Ted, 2026-12-03); null while analyzing (the bar just moves).</summary>
    public RunningTask? CleanTask { get => _cleanTask; private set => Set(ref _cleanTask, value); }

    /// <param name="askFirst">False for Clean Everything, which asked already.</param>
    /// <param name="saveTicks">False for Clean Everything, which puts your own ticks back afterwards.</param>
    /// <returns>True when the cleaning ran to the end (not stopped, nothing to do or declined).</returns>
    /// <param name="title">The report's title: "Cleaning", or "Clean Everything".</param>
    /// <param name="record">False for Clean Everything, which saves its record itself once the registry is done too.</param>
    /// <summary>Full Tune-Up's cleaning (Ted, 2026-12-06): your own ticks and safeguards; the tune-up already asked.</summary>
    public Task<bool> CleanForTuneUpAsync() => IsBusy ? Task.FromResult(false) : CleanAsync(askFirst: false, title: "Full Tune-Up");

    private async Task<bool> CleanAsync(bool askFirst = true, bool saveTicks = true, string title = "Cleaning", bool record = true)
    {
        var selected = Targets.Where(t => t.IsChecked).ToList();
        if (selected.Count == 0) return false;
        if (selected.Any(t => !t.Run.Analyzed && t.Run.SkippedBecause is null)) await AnalyzeAsync(saveTicks);

        var toClean = selected.Where(t => t.Run.Analyzed).ToList();
        long planned = toClean.Sum(t => t.Run.Bytes);
        // Big Cleaning Safeguard (Ted, 2026-12-06): a cleaning far bigger than the limit or than usual asks (or backs up, or stops)
        // first, for Clean Everything too. Its question replaces Ask Before Cleaning's.
        var backUp = false;
        if (await Task.Run(() => BigCleaningGuard.Why(planned)) is { } why)
        {
            var biggest = BigCleaningGuard.Biggest(toClean.Select(t => t.Run));
            switch (Settings.Current.BigCleaningAction)
            {
                case BigCleaningAction.Stop:
                    Dialogs.Info($"This cleaning would remove {why}, so nothing was cleaned.\n\nThe biggest items:\n{biggest}\n\n" +
                                 "Untick what you don't want removed, or change Settings > Cleaning > Big Cleaning Safeguard.", "Big Cleaning Stopped");
                    Summary = $"Big Cleaning Safeguard stopped the cleaning: {why}.";
                    return false;
                case BigCleaningAction.BackUp:
                    backUp = true;
                    if (askFirst && Settings.Current.ConfirmBeforeCleaning &&
                        !Dialogs.Delete($"This is a big cleaning: {why}. Its files are backed up to Backups\\Big Cleanings first, then removed. Continue?", "Big Cleaning"))
                        return false;
                    break;
                default:
                    var pick = Dialogs.Choose(MessageKind.Danger, "This Is a Big Cleaning",
                        $"This cleaning would remove {why}.\n\nThe biggest items:\n{biggest}\n\n" +
                        "Back Up First saves the files in a ZIP in Backups\\Big Cleanings, kept 7 days, then cleans.",
                        "Only files can be backed up. Windows tasks, the Recycle Bin and browser data are cleaned as usual.",
                        new[] { "Don't Clean", "Clean Without a Backup", "Back Up First" }, 2, 0);
                    if (pick == 0) { Summary = $"Cleaning not started: {why}."; return false; }
                    backUp = pick == 2;
                    break;
            }
        }
        else if (askFirst && Settings.Current.ConfirmBeforeCleaning &&
            !Dialogs.Delete($"This permanently deletes {ByteSize.Format(planned)} of files from {toClean.Count} selected item(s). Continue?"))
            return false;

        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Cleaning Files");
        CleanTask = task;
        _cts = new CancellationTokenSource();
        task.Stopper = _cts;
        var ct = _cts.Token;
        long freed = 0;
        int failed = 0;
        var report = CleanReports.New(title);
        try
        {
            if (backUp)
            {
                Summary = $"Backing up {ByteSize.Format(planned)} before cleaning…";
                try { Summary = await Task.Run(() => BigCleaningGuard.BackUp(toClean.Select(t => t.Run), ct), ct); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    if (!Dialogs.Delete($"The backup couldn't be made: {e.Message}\n\nClean without a backup?", "Backup Failed"))
                    {
                        Summary = "Cleaning not started: the backup couldn't be made.";
                        return false;
                    }
                }
            }
            int done = 0;
            foreach (var item in toClean)
            {
                var index = done++;
                task.Step(index, toClean.Count);
                task.SetStep(new TaskStep("cleaner.clean." + item.Target.Id, $"Item {done} of {toClean.Count}: {item.Group}: {item.Name}",
                    item.Target.Description.Length > 0 ? item.Target.Description : TaskGuide.For("Cleaning Files").Explain));
                item.Status = "Cleaning…";
                Summary = $"Cleaning {item.Group}: {item.Name}…";
                // A long Windows task (Wipe Free Space) says what it's doing in the row, the summary and the bar (Ted, 2026-12-03).
                var progress = new Progress<TaskProgress>(p =>
                {
                    if (ct.IsCancellationRequested) return;
                    item.Status = p.Brief ?? p.Text;
                    Summary = $"{item.Name}: {p.Text}";
                    if (p.Percent is { } percent) task.Percent = (index + percent / 100) * 100 / toClean.Count;
                });
                var found = item.Run.Files?.Files.ToList(); // what the analysis found, for the report (Clean clears it)
                var (f, fail, status) = await Task.Run(() => item.Run.Clean(ct, progress), ct);
                report.Items.Add(CleanReports.Cleaned(item.Run, found, f, fail, status));
                freed += f;
                failed += fail;
                if (item.Run.Ran)
                {
                    Settings.Current.History.Record(item.Target.Id, DateTime.UtcNow, f);
                    item.RefreshLastCleaned();
                }
                item.Size = item.Target.Kind is CleanTargetKind.Task or CleanTargetKind.BrowserEdit && f == 0 ? "" : ByteSize.Format(f);
                item.Status = status;
                ct.ThrowIfCancellationRequested(); // Stop during a task that ends itself cleanly (Wipe Free Space) still stops the run
            }
            TotalText = ByteSize.Format(freed);
            TotalLabel = "freed";
            Summary = $"Cleaning complete. {ByteSize.Format(freed)} freed." +
                      (failed > 0 ? $" {failed:N0} items were in use or need administrator rights and were left alone." : "");
            ActivityLog.Write("Cleaner", $"{(saveTicks ? "Cleaned" : "Clean Everything cleaned")} {toClean.Count} item(s), {ByteSize.Format(freed)} freed" +
                (failed > 0 ? $"; {failed:N0} in use or needing administrator rights were left alone." : "."));
            return true;
        }
        catch (OperationCanceledException)
        {
            task.Stopped();
            Summary = $"Cleaning cancelled after freeing {ByteSize.Format(freed)}.";
            report.Problems.Add($"Cancelled after {TargetRun.Plural(report.Items.Count, "item")} of {toClean.Count:N0}.");
            ActivityLog.Write("Cleaner", Summary);
            return false;
        }
        finally
        {
            report.Finished = DateTime.Now;
            if (report.Items.Count > 0)
            {
                Report = report;
                // Every cleaning leaves a short record for Cleaning Reports (Ted, 2026-12-05).
                if (record) _ = Task.Run(() => CleanReports.Record(report, CleaningSource.CleanerPage, null));
            }
            CleanTask = null;
            IsBusy = false;
            Settings.Current.Save();
            if (Sort is CleanSort.LastCleaned or CleanSort.MostSpaceFreed) ApplyOrder();
        }
    }
}

/// <summary>One Sort By segment.</summary>
public sealed class SortOption : ObservableObject
{
    private readonly CleanerViewModel _owner;
    public SortOption(CleanerViewModel owner, CleanSort sort, string label)
    {
        _owner = owner;
        Sort = sort;
        Label = label;
        PickCommand = new RelayCommand(() => _owner.Resort(Sort));
    }
    /// <summary>Runs on every click, also on the option already selected.</summary>
    public System.Windows.Input.ICommand PickCommand { get; }
    public CleanSort Sort { get; }
    public string Label { get; }
    public bool IsSelected { get => _owner.Sort == Sort; set { if (value) _owner.Sort = Sort; } }
    public void Changed() => OnPropertyChanged(nameof(IsSelected));
}
