using System.Windows;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.App;

/// <summary>One tool that is due, ticked unless you untick it.</summary>
public sealed class DueChoice : ObservableObject, IRowMenu
{
    public DueChoice(DueNow due, DateTime nowUtc)
    {
        Due = due;
        When = $"{due.LastRunText(nowUtc)} · should run every {due.Days} days";
        AdminNote = Elevation.IsAdministrator ? null : due.Tool.AdminNote;
    }
    public DueNow Due { get; }
    public string Key => Due.Tool.Key;
    public string Name => Due.Tool.Name;
    public string OpenName => "Open " + Name;
    public string When { get; }
    public string Why => Due.Tool.Action + ". " + Due.Tool.Why;
    public string? AdminNote { get; }
    public bool HasAdminNote => AdminNote is not null;
    /// <summary>Right-click (Ted, 2026-12-06): run this one now, open it, or tick only this one; Select All and the rest follow.</summary>
    public IReadOnlyList<(string Header, string Glyph, Action Run)> MenuActions =>
    [
        ($"Run {Name} Now", "\uE768", () => RunOne?.Invoke(this)),
        ($"Open {Name}", "\uE8A7", () => (Application.Current as App)?.ShowPage(Key)),
        ("Select Only This One", "\uE73A", () => SelectOnly?.Invoke(this)),
    ];
    internal Action<DueChoice>? RunOne, SelectOnly;

    private bool _isChecked = true;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }
}

/// <summary>
/// The Tools That Are Due pop-up (Ted, 2026-12-06), in Ted's words: "Hey, these tools haven't run. To generate a report or complete
/// successfully, they need to be run now." Not modal, so Kodiak Cleaner keeps working; Run Now runs the ticked ones in the background.
/// </summary>
public partial class DueToolsWindow : Window
{
    private static DueToolsWindow? _open;
    private readonly List<DueChoice> _choices;

    private DueToolsWindow(IReadOnlyList<DueNow> due)
    {
        InitializeComponent();
        var now = DateTime.UtcNow;
        _choices = due.Select(d => new DueChoice(d, now)).ToList();
        Heading.Text = _choices.Count == 1 ? "A Tool Is Due" : $"{_choices.Count} Tools Are Due";
        Intro.Text = DueTools.Message;
        List.ItemsSource = _choices;
        AutoRun.IsChecked = Settings.Current.DueTools.AutoRun;
        foreach (var c in _choices)
        {
            c.PropertyChanged += (_, _) => RunButton.IsEnabled = _choices.Any(x => x.IsChecked);
            c.RunOne = RunOne;
            c.SelectOnly = only => { foreach (var x in _choices) x.IsChecked = x == only; };
        }
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Shows the pop-up; when it's already open, it comes to the front with the new list.</summary>
    public static void Ask(IReadOnlyList<DueNow> due)
    {
        if (due.Count == 0) return;
        _open?.Close();
        _open = new DueToolsWindow(due);
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
    }

    /// <summary>Closing for later: no other pop-up for a day (the hourly look already waits once it has asked).</summary>
    private void Later_Click(object sender, RoutedEventArgs e)
    {
        var s = Settings.Current;
        s.DueTools.QuietUntilUtc = DateTime.UtcNow + DueTools.QuietAfterAsking;
        SaveAutoRun();
        s.Save();
        Close();
    }

    private void Run_Click(object sender, RoutedEventArgs e)
    {
        SaveAutoRun();
        Settings.Current.Save();
        var keys = _choices.Where(c => c.IsChecked).Select(c => c.Key).ToList();
        Close();
        _ = DueToolsWatch.RunAsync(keys, automatic: false);
    }

    /// <summary>Right-click > Run This Now: runs that tool, and the pop-up stays for the rest (or closes when it was the last).</summary>
    private void RunOne(DueChoice c)
    {
        _ = DueToolsWatch.RunAsync([c.Key], automatic: false);
        _choices.Remove(c);
        if (_choices.Count == 0) { Close(); return; }
        List.ItemsSource = null;
        List.ItemsSource = _choices;
        Heading.Text = _choices.Count == 1 ? "A Tool Is Due" : $"{_choices.Count} Tools Are Due";
        RunButton.IsEnabled = _choices.Any(x => x.IsChecked);
    }

    private void SaveAutoRun()
    {
        if (AutoRun.IsChecked == true && !Settings.Current.DueTools.AutoRun)
        {
            Settings.Current.DueTools.AutoRun = true;
            KodiakCleaner.Core.Util.ActivityLog.Write("Tools That Are Due", "Run Them Automatically turned on from the pop-up.");
        }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not DueChoice c) return;
        (Application.Current as App)?.ShowPage(c.Key);
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Close();
        (Application.Current as App)?.ShowPage("general");
    }
}
