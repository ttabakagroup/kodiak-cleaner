using System.Windows;
using System.Windows.Controls;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>One program in the Is This Normal? pop-up.</summary>
public sealed class UnusualChoice : IRowMenu
{
    public UnusualChoice(AppTrend trend) => Trend = trend;
    public AppTrend Trend { get; }
    public string Id => Trend.App.Id;
    public string Name => Trend.App.Name;
    public string Path => Trend.App.Path;
    public string Headline => Trend.Headline;
    public IReadOnlyList<string> Lines => Trend.Changes.Select(c => c.Describe() + ".").ToList();
    public string Tags => string.Join(" · ", new[] { Trend.IsNew ? "New" : null, Trend.IsUnsigned ? "Unsigned" : null }.OfType<string>());
    public bool HasTags => Tags.Length > 0;
    public string NormalName => $"{Name}: That's Normal";
    public string LookName => $"{Name}: Look Into It";

    /// <summary>Right-click: the two answers, plus Task Manager and Trust (never asked about or flagged again).</summary>
    public IReadOnlyList<(string Header, string Glyph, Action Run)> MenuActions =>
    [
        ("That's Normal", "", () => Normal?.Invoke(this)),
        ("Look Into It in Resource Watch", "", () => Look?.Invoke(this)),
        ("Show in Running Programs", "", () => TaskManager?.Invoke(this)),
        ("Trust This Program", "", () => Trust?.Invoke(this)),
    ];
    internal Action<UnusualChoice>? Normal, Look, TaskManager, Trust;
}

/// <summary>
/// Is This Normal? (Ted, 2026-12-07), in Ted's words: "Hey, it looks like this app consistently uses your CPU, memory, or disk. Is
/// this a normal trend?" Lists the programs whose use changed, with their usual and recent levels. Not modal.
/// </summary>
public partial class UnusualUseWindow : Window
{
    private static UnusualUseWindow? _open;
    private readonly List<UnusualChoice> _choices;

    private UnusualUseWindow(IReadOnlyList<AppTrend> found)
    {
        InitializeComponent();
        _choices = found.Select(t => new UnusualChoice(t)).ToList();
        foreach (var c in _choices)
        {
            c.Normal = MarkNormal;
            c.Look = Look;
            c.TaskManager = ShowInTaskManager;
            c.Trust = Trust;
        }
        Refresh();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    public static void Ask(IReadOnlyList<AppTrend> found)
    {
        if (found.Count == 0) return;
        _open?.Close();
        _open = new UnusualUseWindow(found);
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
    }

    private void Refresh()
    {
        List.ItemsSource = null;
        List.ItemsSource = _choices;
        Heading.Text = "Is This Normal?";
        Intro.Text = _choices.Count == 1
            ? $"{_choices[0].Name} is using more of your PC than it usually does."
            : $"{_choices.Count} programs are using more of your PC than they usually do.";
    }

    private void Done(UnusualChoice c)
    {
        _choices.Remove(c);
        if (_choices.Count == 0) Close();
        else Refresh();
    }

    private void MarkNormal(UnusualChoice c)
    {
        UnusualUseWatch.Accept([c.Trend]);
        Done(c);
    }

    private void Look(UnusualChoice c) => (Application.Current as App)?.ShowPage("resources", c.Id);

    private void ShowInTaskManager(UnusualChoice c)
    {
        (Application.Current as App)?.ShowPage("taskmanager");
        (Application.Current?.MainWindow as MainWindow)?.FindInTaskManager(System.IO.Path.GetFileName(c.Path) is { Length: > 0 } f ? f : c.Name);
    }

    private void Trust(UnusualChoice c)
    {
        var list = Settings.Current.ResourceTrusted;
        if (!list.Contains(c.Id)) list.Add(c.Id);
        Settings.Current.Save();
        ActivityLog.Write("Resource Watch", $"Trusted: {c.Name}");
        ResourceWatchService.RaiseFlagsChanged();
        Done(c);
    }

    private static UnusualChoice? Row(object sender) => (sender as FrameworkElement)?.DataContext as UnusualChoice;

    private void Normal_Click(object sender, RoutedEventArgs e) { if (Row(sender) is { } c) MarkNormal(c); }
    private void LookOne_Click(object sender, RoutedEventArgs e) { if (Row(sender) is { } c) Look(c); }

    /// <summary>The main button: Resource Watch on the first program (the rest stay listed here).</summary>
    private void Look_Click(object sender, RoutedEventArgs e) { if (_choices.Count > 0) Look(_choices[0]); }

    private void Row_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (Row(sender) is not { } c) return;
        var menu = new ContextMenu();
        foreach (var (header, glyph, run) in c.MenuActions)
        {
            var item = new MenuItem { Header = header, Icon = new TextBlock { Text = glyph, Style = (Style)FindResource("Icon") } };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
        }
        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
        e.Handled = true;
    }

    /// <summary>Closing for later: these programs aren't asked about again for a day (already noted when the pop-up opened).</summary>
    private void Later_Click(object sender, RoutedEventArgs e) => Close();

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Close();
        (Application.Current as App)?.ShowPage("resources");
        (Application.Current?.MainWindow as MainWindow)?.ShowResourceSettings();
    }
}
