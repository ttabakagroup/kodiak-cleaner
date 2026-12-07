using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools.UpdateHistory;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One record in the Update History table.</summary>
public sealed class HistoryRow
{
    public HistoryRow(HistoryEntry entry) => Entry = entry;

    public HistoryEntry Entry { get; }
    public string Name => Entry.Name;
    public DateTime When => Entry.When;
    /// <summary>A version check only knows the change came after the check before: "Between Nov 30, 2:05 PM and Dec 1, 3:05 PM".</summary>
    public string WhenText => Between(Entry.Since, Entry.When) ?? (Entry.Source == HistorySource.InstallDate ? Day(Entry.When) : Short(Entry.When));

    /// <summary>"Dec 1, 2026, 3:05 PM to 4:05 PM" on one day, else "Nov 30 to Dec 1, 2026" (the hover shows both times).</summary>
    public static string? Between(DateTime? since, DateTime when)
    {
        if (since is not { } from) return null;
        var c = CultureInfo.CurrentCulture;
        if (from.Date == when.Date) return $"{Day(when)}, {from.ToString("t", c)} to {when.ToString("t", c)}";
        return from.Year == when.Year ? $"{from.ToString("MMM d", c)} to {Day(when)}" : $"{Day(from)} to {Day(when)}";
    }

    private static string Day(DateTime d) => d.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);
    public string WhenFull => Entry.Since is { } since ? $"Between {Short(since)} and {Short(Entry.When)}" : WhenText;
    public string Change => Entry.ChangeText;
    public bool Failed => Entry.Failed;
    public string Version => Entry.VersionText;
    public string Type => Entry.CategoryText;
    public string Detail => Entry.Detail;
    public string Source => Entry.SourceText;
    public string Details => DetailText.Lines(("Name", Name), ("Publisher", Entry.Publisher), ("Change", Change), ("When", WhenFull),
        ("From Version", Entry.FromVersion), ("To Version", Entry.ToVersion), ("Type", Type), ("Details", Detail), ("Found In", Source));

    private static string Short(DateTime d) => d.ToString("MMM d, yyyy, h:mm tt", CultureInfo.CurrentCulture);
}

/// <summary>One program in the Programs list beside the table: its newest name and how many records it has.</summary>
public sealed record HistoryProgram(string Key, string Name, string Type, int Count, string Last);

/// <summary>A choice in a filter drop-down.</summary>
public sealed record HistoryFilter(string Label, string Value)
{
    public override string ToString() => Label; // what the closed drop-down shows
}

/// <summary>
/// Update History (Ted, 2026-12-01): every install, update and removal of programs, Store apps and Windows updates, newest first,
/// with a Programs list (pick one or more to see only theirs), search, filters and a CSV report. Settings has the two checks.
/// </summary>
public sealed class UpdateHistoryViewModel : ObservableObject, ILoadOnFirstVisit
{
    private List<HistoryEntry> _all = new();

    public UpdateHistoryViewModel()
    {
        CheckNowCommand = new RelayCommand(CheckNowAsync, () => !Checking);
        SaveReportCommand = new RelayCommand(SaveReport, () => Rows.Count > 0);
        OpenReportsCommand = new RelayCommand(() => Elevation.OpenFolder(ReportsFolder));
        ClearHistoryCommand = new RelayCommand(ClearHistory, () => _all.Count > 0 && !Checking);
        ShowAllProgramsCommand = new RelayCommand(() => { PickedPrograms = new(); ProgramsCleared?.Invoke(); Apply(); }, () => PickedPrograms.Count > 0);
        UpdateHistoryService.Changed += () => { Checking = false; Reload(); };
    }

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        Reload();
        // The first visit before any check (or with the hourly check off) reads Windows straight away.
        if (UpdateHistoryService.Store.LastChecked is null) _ = CheckNowAsync();
    }

    public ObservableCollection<HistoryRow> Rows { get; } = new();
    public ObservableCollection<HistoryProgram> Programs { get; } = new();

    /// <summary>The programs highlighted in the Programs list; none shows every program.</summary>
    public List<HistoryProgram> PickedPrograms { get; private set; } = new();
    public void PickPrograms(IEnumerable<HistoryProgram> picked)
    {
        if (_reloading) return;
        PickedPrograms = picked.ToList();
        Apply();
    }

    /// <summary>Asks the view to clear the Programs list's highlight (Show All Programs).</summary>
    public event Action? ProgramsCleared;
    /// <summary>Asks the view to highlight these programs (Show Update History on the Programs page, or after the list is read again).</summary>
    public event Action<IReadOnlyCollection<string>>? ProgramsPicked;
    private bool _reloading;

    /// <summary>Opens the page on one program: by the name the Programs page shows.</summary>
    public void ShowProgram(string name)
    {
        EnsureLoaded();
        Search = "";
        TypeFilter = "";
        ChangeFilter = "";
        Period = "";
        ShowHistory = true;
        var key = UpdateHistoryText.ProgramKey(name);
        PickedPrograms = Programs.Where(p => p.Key == key).ToList();
        if (PickedPrograms.Count == 0) Search = name; // not in the records yet (no change seen): search for it instead
        Apply();
        if (PickedPrograms.Count > 0) ProgramsPicked?.Invoke(new[] { key });
    }

    private bool _showHistory = true;
    public bool ShowHistory { get => _showHistory; set { if (Set(ref _showHistory, value)) OnPropertyChanged(nameof(ShowSettings)); } }
    public bool ShowSettings { get => !_showHistory; set => ShowHistory = !value; }

    private string _search = "";
    public string Search { get => _search; set { if (Set(ref _search, value)) Apply(); } }

    public IReadOnlyList<HistoryFilter> TypeFilters { get; } =
    [
        new("All Types", ""), new("Programs", nameof(HistoryCategory.Program)), new("Store Apps", nameof(HistoryCategory.StoreApp)),
        new("Windows Updates", nameof(HistoryCategory.WindowsUpdate)),
    ];
    private string _typeFilter = "";
    public string TypeFilter { get => _typeFilter; set { if (Set(ref _typeFilter, value ?? "")) FillPrograms(); } }

    public IReadOnlyList<HistoryFilter> ChangeFilters { get; } =
    [
        new("All Changes", ""), new("Failed", "Failed"), new("Installed", nameof(HistoryChange.Installed)), new("Removed", nameof(HistoryChange.Removed)),
        new("Repaired or Changed", nameof(HistoryChange.Changed)), new("Updated", nameof(HistoryChange.Updated)),
    ];
    private string _changeFilter = "";
    public string ChangeFilter { get => _changeFilter; set { if (Set(ref _changeFilter, value ?? "")) Apply(); } }

    public IReadOnlyList<HistoryFilter> Periods { get; } =
    [
        new("Any Time", ""), new("Last 7 Days", "7"), new("Last 30 Days", "30"), new("Last 90 Days", "90"), new("Last Year", "365"),
    ];
    private string _period = "";
    public string Period { get => _period; set { if (Set(ref _period, value ?? "")) Apply(); } }

    private bool _checking;
    public bool Checking { get => _checking; private set { if (Set(ref _checking, value)) OnPropertyChanged(nameof(Status)); } }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    public string Status => Checking ? "Checking for changes…"
        : UpdateHistoryService.Store.LastChecked is { } last ? $"Last checked {last.ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture)}"
        : "Not checked yet";

    // ---- Settings -------------------------------------------------------------------------------------------

    public bool CheckWhileOpen
    {
        get => Settings.Current.UpdateHistoryWhileOpen;
        set
        {
            if (value == Settings.Current.UpdateHistoryWhileOpen) return;
            UpdateHistoryService.SetWhileOpen(value);
            OnPropertyChanged();
        }
    }

    public bool CheckDaily
    {
        get => Settings.Current.UpdateHistoryDaily;
        set
        {
            if (value == Settings.Current.UpdateHistoryDaily) return;
            try { UpdateHistoryService.SetDaily(value); }
            catch (InvalidOperationException e) { Dialogs.Error("Windows couldn't make the daily check:\n\n" + e.Message, "Check Once a Day"); }
            OnPropertyChanged();
        }
    }

    public bool ShowDefinitionUpdates
    {
        get => Settings.Current.UpdateHistoryDefinitions;
        set
        {
            if (value == Settings.Current.UpdateHistoryDefinitions) return;
            Settings.Current.UpdateHistoryDefinitions = value;
            Settings.Current.Save();
            OnPropertyChanged();
            Reload();
        }
    }

    // ---- Commands -------------------------------------------------------------------------------------------

    public ICommand CheckNowCommand { get; }
    public ICommand SaveReportCommand { get; }
    public ICommand OpenReportsCommand { get; }
    public ICommand ClearHistoryCommand { get; }
    public ICommand ShowAllProgramsCommand { get; }

    private string ReportsFolder => Path.Combine(Settings.Data.Reports, "Update History");

    private async Task CheckNowAsync()
    {
        Checking = true;
        var added = await UpdateHistoryService.CheckAsync();
        Checking = false;
        Reload();
        if (added < 0) Dialogs.Error("Update History couldn't save what it found. See the activity log for why.", "Update History");
    }

    private void SaveReport()
    {
        Directory.CreateDirectory(ReportsFolder);
        var file = Path.Combine(ReportsFolder, $"Update History {DateTime.Now:yyyy-MM-dd HHmm}.csv");
        File.WriteAllText(file, UpdateHistoryReader.ToCsv(Rows.Select(r => r.Entry)), new System.Text.UTF8Encoding(true));
        ActivityLog.Write("Update History", $"Saved a report of {TargetRun.Plural(Rows.Count, "record")}: {file}");
        Elevation.OpenFolder(ReportsFolder);
    }

    private void ClearHistory()
    {
        if (!Dialogs.Delete("Forget every record Update History has kept? The next check starts again from what Windows still has, " +
                          "which may be much less: Windows' own logs only go back so far.", "Clear Update History?")) return;
        UpdateHistoryService.Clear();
        Reload();
    }

    // ---- Filling the lists ------------------------------------------------------------------------------------

    private void Reload()
    {
        List<HistoryEntry> raw;
        lock (UpdateHistoryService.Store) raw = UpdateHistoryService.Store.Entries.ToList();
        _all = UpdateHistoryReader.ForDisplay(raw)
            .Where(e => Settings.Current.UpdateHistoryDefinitions || !UpdateHistoryText.IsDefinitionUpdate(e)).ToList();
        FillPrograms();
    }

    /// <summary>The Programs list: every program with records of the chosen type, A to Z. Keeps what was picked.</summary>
    private void FillPrograms()
    {
        var picked = PickedPrograms.Select(p => p.Key).ToHashSet();
        _reloading = true;
        try
        {
            Programs.Clear();
            foreach (var p in UpdateHistoryReader.Programs(_all.Where(e => TypeFilter.Length == 0 || e.Category.ToString() == TypeFilter)))
                Programs.Add(new HistoryProgram(p.Key, p.Name, TypeText(p.Category), p.Count, p.Last.ToString("d", CultureInfo.CurrentCulture)));
            PickedPrograms = Programs.Where(p => picked.Contains(p.Key)).ToList();
            if (PickedPrograms.Count > 0) ProgramsPicked?.Invoke(PickedPrograms.Select(p => p.Key).ToList());
        }
        finally { _reloading = false; }
        OnPropertyChanged(nameof(Status));
        Apply();
    }

    private static string TypeText(HistoryCategory c) => new HistoryEntry { Category = c }.CategoryText;

    private void Apply()
    {
        var keys = PickedPrograms.Select(p => p.Key).ToHashSet();
        DateTime? after = int.TryParse(Period, out var days) ? DateTime.Now.AddDays(-days) : null;
        var shown = _all.Where(e =>
            (keys.Count == 0 || keys.Contains(e.ProgramKey)) &&
            (TypeFilter.Length == 0 || e.Category.ToString() == TypeFilter) &&
            (ChangeFilter.Length == 0 || (ChangeFilter == "Failed" ? e.Failed : e.Change.ToString() == ChangeFilter)) &&
            (after is null || e.When >= after) &&
            (Search.Length == 0 || Matches(e, Search))).ToList();
        Rows.Clear();
        foreach (var e in shown) Rows.Add(new HistoryRow(e));
        Summary = _all.Count == 0 ? ""
            : shown.Count == _all.Count ? $"{TargetRun.Plural(_all.Count, "record")}, newest first"
            : $"Showing {shown.Count:N0} of {TargetRun.Plural(_all.Count, "record")}";
    }

    private static bool Matches(HistoryEntry e, string text) =>
        e.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
        e.Publisher.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
        e.FromVersion.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        e.ToVersion.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        e.Detail.Contains(text, StringComparison.CurrentCultureIgnoreCase);
}
