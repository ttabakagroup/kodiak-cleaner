using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A choice in a Tools That Are Due period list: 0 is Don't Watch.</summary>
public sealed record DueDaysOption(int Days, string Label)
{
    /// <summary>The label, also where the picker shows the item itself (a ComboBox inside an item template).</summary>
    public override string ToString() => Label;
}

/// <summary>One watched tool in Settings > General > Tools That Are Due (Ted, 2026-12-06).</summary>
public sealed class DueToolRow : ObservableObject
{
    public DueToolRow(DueTool tool) => Tool = tool;

    public DueTool Tool { get; }
    public string Name => Tool.Name;
    public string Detail => $"{Tool.Action}. {Tool.Why}";
    public string PickerName => $"How often {Tool.Name} should run";

    /// <summary>"Last run 3 days ago" or "Not run yet".</summary>
    public string LastRun => DueTools.Describe(Settings.Current.DueTools.LastRuns.TryGetValue(Tool.Key, out var t) ? t : null, DateTime.UtcNow);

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

    public void Refresh()
    {
        OnPropertyChanged(nameof(LastRun));
        OnPropertyChanged(nameof(Days));
    }
}
