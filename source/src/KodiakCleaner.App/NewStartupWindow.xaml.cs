using System.IO;
using System.Windows;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>One new startup entry and what to do with it.</summary>
public sealed class NewStartupChoice : ObservableObject
{
    public const string Keep = "Keep", Disable = "Disable", Delete = "Delete";
    public NewStartupChoice(StartupItem item)
    {
        Item = item;
        // One that came back after it was removed starts on Disable: removing it again rarely lasts (0.8.71).
        WhyBack = StartupHistoryRow.ReturnedText(StartupHistoryStore.Find(item));
        if (WhyBack is not null) _action = Disable;
    }
    public StartupItem Item { get; }
    public string Name => Item.Name;
    public string Detail => $"{Item.Location} · {Item.Command}";
    /// <summary>When and why it came back after Kodiak Cleaner removed it; null for a new entry.</summary>
    public string? WhyBack { get; }
    public bool CameBack => WhyBack is not null;
    public string[] Actions { get; } = { Keep, Disable, Delete };
    private string _action = Keep;
    public string Action { get => _action; set => Set(ref _action, value); }
}

public partial class NewStartupWindow : Window
{
    private static NewStartupWindow? _open;
    private readonly List<NewStartupChoice> _choices;

    private NewStartupWindow(IEnumerable<StartupItem> items)
    {
        InitializeComponent();
        _choices = items.Select(i => new NewStartupChoice(i)).ToList();
        Heading.Text = _choices.Count == 1 ? "A New Startup Program" : $"{_choices.Count} New Startup Programs";
        List.ItemsSource = _choices;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Shows the pop-up (not modal, so Kodiak Cleaner keeps working); a second batch joins an open one.</summary>
    public static void Ask(IReadOnlyList<StartupItem> items)
    {
        if (_open is { } w)
        {
            foreach (var i in items.Where(i => w._choices.All(c => StartupRecord.KeyOf(c.Item) != StartupRecord.KeyOf(i))))
                w._choices.Add(new NewStartupChoice(i));
            w.List.ItemsSource = null;
            w.List.ItemsSource = w._choices;
            w.Heading.Text = $"{w._choices.Count} New Startup Programs";
            w.Activate();
            return;
        }
        _open = new NewStartupWindow(items);
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
    }

    private void KeepAll_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenStartup_Click(object sender, RoutedEventArgs e)
    {
        Close();
        (Application.Current as App)?.ShowPage("startup");
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var failed = new List<string>();
        int disabled = 0, deleted = 0;
        foreach (var c in _choices.Where(c => c.Action != NewStartupChoice.Keep))
        {
            try
            {
                // Run Once and policy entries have no switch (Disable removes them, backed up); a Store app's task can't be removed (Delete turns it off).
                if ((c.Action == NewStartupChoice.Disable && c.Item.CanTurnOff) || !c.Item.CanRemove)
                {
                    StartupManager.SetEnabled(c.Item, false);
                    disabled++;
                }
                else
                {
                    StartupHistoryStore.Removed(c.Item, StartupManager.Delete(c.Item));
                    deleted++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or OperationCanceledException or InvalidOperationException)
            {
                failed.Add(c.Name);
            }
        }
        if (disabled + deleted > 0)
            ActivityLog.Write("Startup", $"From the new startup pop-up: {disabled} disabled, {deleted} deleted.");
        Close();
        (Application.Current as App)?.StartupChanged();
        if (failed.Count == 0) return;
        if (Elevation.IsAdministrator) Dialogs.Error("These couldn't be changed:\n\n" + string.Join("\n", failed));
        else Elevation.OfferRestart("These couldn't be changed. Entries for all users need administrator rights:\n\n" + string.Join("\n", failed));
    }
}
