using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One cleaning in the Cleaning Reports table.</summary>
public sealed class CleaningRunRow
{
    public CleaningRunRow(CleaningRecord record) => Record = record;

    public CleaningRecord Record { get; }
    public DateTime Started => Record.Started;
    public string WhenText => Record.Started.ToString("MMM d, yyyy, h:mm tt", CultureInfo.CurrentCulture);
    public string What => Record.Title;
    public string From => SourceText(Record.Source);
    public long Bytes => Record.Bytes;
    public string Freed => Record.Bytes == 0 && Record.Files == 0 ? "Nothing" : ByteSize.Format(Record.Bytes);
    public int ItemCount => Record.Items.Count;
    public bool HasProblems => Record.Problems.Count > 0 || Record.ExitCode != 0 || Record.Items.Any(i => i.Failed);
    public string Result =>
        HasProblems ? (Record.ScanOnly ? "Scan Only, With Problems" : "Finished With Problems")
        : Record.ScanOnly ? "Scan Only, Nothing Removed"
        : Record.RegistryFixed > 0 ? $"Cleaned, {TargetRun.Plural(Record.RegistryFixed, "Registry Issue")} Fixed"
        : "Cleaned";
    public string Details => DetailText.Lines(("What", What), ("When", WhenText), ("Started From", From),
        (Record.ScanOnly ? "Would Free" : "Freed", $"{ByteSize.Format(Record.Bytes)} from {TargetRun.Plural(Record.Files, "file")}"),
        ("Result", Result), ("Run As Administrator", Record.Administrator ? "Yes" : "No"),
        ("Problems", string.Join("\n", Record.Problems)));

    public static string SourceText(CleaningSource s) => s switch
    {
        CleaningSource.CleanerPage => "Cleaner Page",
        CleaningSource.DeepCleaning => "Clean Everything",
        CleaningSource.Schedule => "Scheduled Cleaning",
        CleaningSource.TrayIcon => "System Tray Icon",
        CleaningSource.WindowsStart => "Windows Startup or Jump List",
        CleaningSource.CommandLine => "Command Line",
        _ => s.ToString(),
    };
}

/// <summary>One item of the chosen cleaning.</summary>
public sealed class CleaningItemRow
{
    public CleaningItemRow(CleaningRecordItem item) => Item = item;
    public CleaningRecordItem Item { get; }
    public string Name => Item.Name;
    public string Group => Item.Group;
    public string Result => Item.Result;
    public bool Failed => Item.Failed;
    public long Bytes => Item.Bytes;
    public string Size => Item.Skipped ? "" : ByteSize.Format(Item.Bytes);
    public string Files => Item.Skipped ? "" : Item.Files.ToString("N0", CultureInfo.CurrentCulture);
    public string Details => DetailText.Lines(("Item", Name), ("Group", Group), ("Result", Result), ("Size", Size), ("Files", Files));
}

/// <summary>
/// Cleaner > Cleaning Reports (Ted, 2026-12-05; a window of the Cleaner, not its own tool): every cleaning, from the Cleaner page, Clean Everything, scheduled cleanings, Clean When Windows
/// Starts and the command line, newest first: when it ran, what it removed and any problems. Kept for Settings › General ›
/// Keep Reports and Logs For (7 to 90 days).
/// </summary>
public sealed class CleaningReportsViewModel : ObservableObject, IDisposable
{
    private List<CleaningRecord> _all = new();

    public CleaningReportsViewModel()
    {
        OpenReportCommand = new RelayCommand(() => Open(Selected?.Record.Report), () => Exists(Selected?.Record.Report));
        OpenRunLogCommand = new RelayCommand(() => Open(Selected?.Record.RunLog), () => Exists(Selected?.Record.RunLog));
        OpenFolderCommand = new RelayCommand(() => { Directory.CreateDirectory(CleanReports.Folder); Elevation.OpenFolder(CleanReports.Folder); });
        RefreshCommand = new RelayCommand(Reload);
        CleanReports.RecordSaved += OnRecordSaved;
    }

    private void OnRecordSaved() => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => { if (_loaded) Reload(); });

    /// <summary>Stops following new records once the window closes.</summary>
    public void Dispose() => CleanReports.RecordSaved -= OnRecordSaved;

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        Reload();
    }

    public ObservableCollection<CleaningRunRow> Rows { get; } = new();
    public ObservableCollection<CleaningItemRow> Items { get; } = new();

    private CleaningRunRow? _selected;
    public CleaningRunRow? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            Items.Clear();
            if (value is not null)
                foreach (var i in value.Record.Items.OrderByDescending(i => i.Bytes).ThenBy(i => i.Group, StringComparer.CurrentCultureIgnoreCase)
                             .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase))
                    Items.Add(new CleaningItemRow(i));
            OnPropertyChanged(nameof(ItemsTitle));
            OnPropertyChanged(nameof(ItemsSummary));
            OnPropertyChanged(nameof(Problems));
            OnPropertyChanged(nameof(HasProblems));
        }
    }

    public string ItemsTitle => Selected is { } s ? $"{s.What}, {s.WhenText}" : "What Was Cleaned";
    public string ItemsSummary
    {
        get
        {
            if (Selected?.Record is not { } r) return "Choose a cleaning above to see each item it cleaned.";
            var text = $"{(r.ScanOnly ? "Would free" : "Freed")} {ByteSize.Format(r.Bytes)} from {TargetRun.Plural(r.Files, "file")} " +
                       $"in {TargetRun.Plural(r.Items.Count, "item")}, started from {Selected.From}.";
            if (r.RegistryChecks.Count > 0)
                text += r.ScanOnly ? $" Registry: {TargetRun.Plural(r.RegistryIssues, "issue")} found."
                    : $" Registry: {TargetRun.Plural(r.RegistryIssues, "issue")} found, {r.RegistryFixed:N0} fixed.";
            return text;
        }
    }
    public string Problems => Selected?.Record.Problems is { Count: > 0 } p ? string.Join("\n", p) : "";
    public bool HasProblems => Problems.Length > 0;

    private string _search = "";
    public string Search { get => _search; set { if (Set(ref _search, value)) Apply(); } }

    public IReadOnlyList<HistoryFilter> SourceFilters { get; } =
    [
        new("Started From Anywhere", ""),
        new(CleaningRunRow.SourceText(CleaningSource.CleanerPage), nameof(CleaningSource.CleanerPage)),
        new(CleaningRunRow.SourceText(CleaningSource.CommandLine), nameof(CleaningSource.CommandLine)),
        new(CleaningRunRow.SourceText(CleaningSource.DeepCleaning), nameof(CleaningSource.DeepCleaning)),
        new(CleaningRunRow.SourceText(CleaningSource.Schedule), nameof(CleaningSource.Schedule)),
        new(CleaningRunRow.SourceText(CleaningSource.TrayIcon), nameof(CleaningSource.TrayIcon)),
        new(CleaningRunRow.SourceText(CleaningSource.WindowsStart), nameof(CleaningSource.WindowsStart)),
    ];
    private string _sourceFilter = "";
    public string SourceFilter { get => _sourceFilter; set { if (Set(ref _sourceFilter, value ?? "")) Apply(); } }

    public IReadOnlyList<HistoryFilter> Periods { get; } =
    [
        new("All Kept", ""), new("Today", "1"), new("Last 7 Days", "7"), new("Last 30 Days", "30"),
    ];
    private string _period = "";
    public string Period { get => _period; set { if (Set(ref _period, value ?? "")) Apply(); } }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    /// <summary>How long they're kept, and where to change it.</summary>
    public string KeptText => $"Kept for {ReportRetention.Days} days, then deleted. Change it in Settings, General, Keep Reports and Logs For.";

    public ICommand OpenReportCommand { get; }
    public ICommand OpenRunLogCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand RefreshCommand { get; }

    private static bool Exists(string? file) => !string.IsNullOrEmpty(file) && File.Exists(file);
    private static void Open(string? file) { if (Exists(file)) Shell.OpenFile(file!); }

    private void Reload()
    {
        var keep = Selected?.Record.File;
        _all = CleaningRecords.Load(CleanReports.RecordsFolder);
        OnPropertyChanged(nameof(KeptText));
        Apply(keep);
    }

    private void Apply() => Apply(Selected?.Record.File);

    private void Apply(string? keep)
    {
        DateTime? after = int.TryParse(Period, out var days) ? DateTime.Today.AddDays(-days + 1) : null;
        var shown = _all.Where(r =>
            (SourceFilter.Length == 0 || r.Source.ToString() == SourceFilter) &&
            (after is null || r.Started >= after) &&
            (Search.Length == 0 || Matches(r, Search))).ToList();
        Rows.Clear();
        foreach (var r in shown) Rows.Add(new CleaningRunRow(r));
        Selected = Rows.FirstOrDefault(r => r.Record.File == keep) ?? Rows.FirstOrDefault();
        var freed = shown.Where(r => !r.ScanOnly).Sum(r => r.Bytes);
        Summary = _all.Count == 0 ? KeptText
            : (shown.Count == _all.Count ? $"{TargetRun.Plural(_all.Count, "cleaning")}, newest first"
                : $"Showing {shown.Count:N0} of {TargetRun.Plural(_all.Count, "cleaning")}") + $". {ByteSize.Format(freed)} freed. {KeptText}";
    }

    private static bool Matches(CleaningRecord r, string text) =>
        r.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
        CleaningRunRow.SourceText(r.Source).Contains(text, StringComparison.CurrentCultureIgnoreCase) ||
        r.Items.Any(i => i.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || i.Group.Contains(text, StringComparison.CurrentCultureIgnoreCase));
}
