using System.Collections.ObjectModel;
using System.Windows;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>One running task in the Running Tasks pop-up, with the page doing it.</summary>
public sealed class RunningTaskRow
{
    public RunningTaskRow(RunningTask task, NavPage? page)
    {
        Task = task;
        PageTitle = page?.Title ?? "";
        Glyph = page?.Glyph is { Length: > 0 } g ? g : "";
    }
    public RunningTask Task { get; }
    public string PageTitle { get; }
    public string Glyph { get; }
    public string OpenName => PageTitle.Length > 0 ? "Open " + PageTitle : "Open";
}

/// <summary>
/// Running Tasks (Ted, 2026-12-09): "a screen that pops up to show running tasks". Opening Kodiak Cleaner from the tray while
/// something runs brings this up over Open To's page: each task with its page, progress, percent and time, and Open to go to it.
/// Work that isn't finished (an archive not saved) is listed under it. Not modal; it follows the tasks as they start and end.
/// </summary>
public partial class RunningTasksWindow : Window
{
    private static RunningTasksWindow? _open;
    private readonly MainViewModel _vm;
    private readonly ObservableCollection<RunningTaskRow> _rows = new();

    private RunningTasksWindow(Window owner, MainViewModel vm)
    {
        InitializeComponent();
        Owner = owner;
        _vm = vm;
        List.ItemsSource = _rows;
        Refresh();
        BackgroundTasks.Changed += Refresh;
        Closed += (_, _) => BackgroundTasks.Changed -= Refresh;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Shows the pop-up over the main window; when it's already open it comes to the front.</summary>
    public static void ShowFor(Window owner, MainViewModel vm)
    {
        if (_open is null)
        {
            _open = new RunningTasksWindow(owner, vm);
            _open.Closed += (_, _) => _open = null;
            _open.Show();
        }
        _open.Activate();
    }

    private void Refresh()
    {
        var running = BackgroundTasks.Running.ToList();
        for (var i = _rows.Count - 1; i >= 0; i--)
            if (!running.Contains(_rows[i].Task)) _rows.RemoveAt(i);
        foreach (var t in running)
            if (_rows.All(r => r.Task != t)) _rows.Add(new RunningTaskRow(t, _vm.PageFor(t)));
        var pending = BackgroundTasks.Pending();
        PendingList.ItemsSource = pending;
        PendingCard.Visibility = pending.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Heading.Text = OpenToPage.Heading(_rows.Count, pending.Count);
        Intro.Text = OpenToPage.Intro(_rows.Count, pending.Count, _vm.OpenToTitle);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not RunningTaskRow row) return;
        _vm.OpenTaskPage(row.Task);
        Close();
        Owner?.Activate();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Close();
        (Application.Current as App)?.ShowPage("general");
    }
}
