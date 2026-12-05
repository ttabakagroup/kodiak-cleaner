using System.Windows;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App;

/// <summary>
/// Cleaner > Cleaning Reports (Ted, 2026-12-05): every cleaning, when it ran and what it removed. It belongs to the Cleaner, so it's a
/// window opened from the Cleaner page's Cleaning Reports button, not a page under Tools. One window at a time; a second click brings it forward.
/// </summary>
public partial class CleaningReportsWindow : Window
{
    private static CleaningReportsWindow? _open;

    private CleaningReportsWindow()
    {
        InitializeComponent();
        Owner = Application.Current.MainWindow;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        var vm = new CleaningReportsViewModel();
        DataContext = vm;
        vm.EnsureLoaded();
        Closed += (_, _) => { vm.Dispose(); _open = null; };
    }

    public static void ShowOrActivate()
    {
        if (_open is { } w)
        {
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
            return;
        }
        _open = new CleaningReportsWindow();
        _open.Show();
    }
}
