using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A choice in a Tools That Are Due period list: 0 is Don't Watch.</summary>
public sealed record DueDaysOption(int Days, string Label)
{
    /// <summary>The label, also where the picker shows the item itself (a ComboBox inside an item template).</summary>
    public override string ToString() => Label;
}

/// <summary>One watched tool in Settings > Tools > Reminders for Tools That Are Due (Ted, 2026-12-06).</summary>
public sealed class DueToolRow : ObservableObject, IRowMenu
{
    public DueToolRow(DueTool tool) => Tool = tool;

    public DueTool Tool { get; }
    public string Name => Tool.Name;
    public string Detail => $"{Tool.Action}. {Tool.Why}";
    public string PickerName => $"How often {Tool.Name} should run";

    /// <summary>"Last run 3 days ago" or "Not run yet".</summary>
    public string LastRun => DueTools.Describe(Settings.Current.DueTools.LastRuns.TryGetValue(Tool.Key, out var t) ? t : null, DateTime.UtcNow);

    /// <summary>True when the tool runs on its own schedule (Drive Health's Quick or Deep Scan): this row steps aside and says so
    /// (one job, one owner: Ted, 2026-12-26). The period picker is grayed out; the tool's own schedule is the one that counts.</summary>
    public bool OwnSchedule => DueToolsWatch.OwnSchedules().Contains(Tool.Key);
    public bool CanPick => !OwnSchedule;
    public string OwnScheduleNote => OwnSchedule
        ? $"{Name} runs on its own schedule ({DriveHealthScanner.ScheduleText()}), so it isn't watched here. Change it in {Name}."
        : "";
    public string OpenLabel => $"Open {Name}";
    public System.Windows.Input.ICommand OpenCommand => _open ??= new RelayCommand(() => (System.Windows.Application.Current as App)?.ShowPage(Tool.Key));
    private System.Windows.Input.ICommand? _open;

    public int Days
    {
        get => Settings.Current.DueTools.DaysFor(Tool);
        set
        {
            if (Days == value) return;
            Settings.Current.DueTools.Days[Tool.Key] = DueTools.NormalizeDays(value, Tool.DefaultDays);
            Settings.Current.Save();
            OnPropertyChanged();
        }
    }

    /// <summary>Right-click on the row (Ted, 2026-12-06): run it now, open it, or stop watching it.</summary>
    public IReadOnlyList<(string Header, string Glyph, Action Run)> MenuActions =>
    [
        ($"Run {Name} Now", "\uE768", () => _ = DueToolsWatch.RunAsync([Tool.Key], automatic: false)),
        ($"Open {Name}", "\uE8A7", () => (System.Windows.Application.Current as App)?.ShowPage(Tool.Key)),
        (Days == 0 ? $"Watch Every {Tool.DefaultDays} Days" : "Don't Watch", Days == 0 ? "\uE890" : "\uED1A",
            () => Days = Days == 0 ? Tool.DefaultDays : 0),
    ];

    public void Refresh()
    {
        OnPropertyChanged(nameof(LastRun));
        OnPropertyChanged(nameof(Days));
        OnPropertyChanged(nameof(OwnSchedule));
        OnPropertyChanged(nameof(CanPick));
        OnPropertyChanged(nameof(OwnScheduleNote));
    }
}
