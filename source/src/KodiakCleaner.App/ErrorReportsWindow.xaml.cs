using System.Windows;
using System.Windows.Controls;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Error Reports (Ted, 2026-12-20): every error in Logs\Errors, newest first, with the report text for the highlighted rows (or all of
/// them when none is highlighted). Save as ZIP is the one-touch button; Copy, Send (after the preview) and Delete sit beside it and on
/// the right-click menu. Opened from Settings > Contact &amp; Feedback.
/// </summary>
public partial class ErrorReportsWindow : Window
{
    private static ErrorReportsWindow? _open;
    private List<ErrorRecord> _all = [];

    private ErrorReportsWindow()
    {
        InitializeComponent();
        SendButton.Visibility = SendMenu.Visibility = AppInfo.Feedback.IsConfigured ? Visibility.Visible : Visibility.Collapsed;
        Load();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    public static void Open(Window? owner = null)
    {
        if (_open is { } w) { w.Load(); w.Activate(); return; }
        _open = new ErrorReportsWindow();
        owner ??= Application.Current?.MainWindow;
        if (owner is { IsVisible: true }) _open.Owner = owner;
        else _open.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
    }

    private void Load()
    {
        _all = ErrorLog.LoadAll();
        Grid.ItemsSource = _all;
        Intro.Text = _all.Count switch
        {
            0 => "No errors recorded. If something goes wrong, it shows up here.",
            1 => "One error recorded. Save as ZIP makes a report you can attach to an email or the Contact Us form.",
            _ => $"{_all.Count:N0} errors recorded, newest first. Highlight the ones you want (Ctrl-click or drag), or leave none highlighted for all of them.",
        };
        ErrorLog.MarkSeen(_all.Where(r => !r.Seen));
        Refresh();
    }

    /// <summary>The highlighted errors, or every error when none is highlighted.</summary>
    private List<ErrorRecord> Chosen()
    {
        var picked = Grid.SelectedItems.OfType<ErrorRecord>().ToList();
        return picked.Count > 0 ? picked.OrderByDescending(r => r.LastUtc).ToList() : _all;
    }

    private void Refresh()
    {
        var chosen = Chosen();
        Preview.Text = chosen.Count == 0 ? "" : ErrorReports.Text(chosen);
        Preview.ScrollToHome();
        bool any = chosen.Count > 0;
        SaveButton.IsEnabled = CopyButton.IsEnabled = SendButton.IsEnabled = DeleteButton.IsEnabled = any;
        Status.Text = !any ? "" : Grid.SelectedItems.Count == 0
            ? $"The report covers all {TargetRun.Plural(chosen.Count, "error")}."
            : $"The report covers the {TargetRun.Plural(chosen.Count, "highlighted error")}.";
    }

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) => Refresh();

    private void Grid_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => Views.GridRightClick.SelectRowUnderMouse(e);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var chosen = Chosen();
        if (chosen.Count == 0) return;
        if (ErrorReports.SaveZip(chosen) is { } path) Status.Text = $"Saved {System.IO.Path.GetFileName(path)} on your Desktop.";
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        var chosen = Chosen();
        if (chosen.Count == 0) return;
        if (ClipboardHelper.CopyOrExplain(ErrorReports.Text(chosen)))
        {
            ActivityLog.Write("Feedback", $"Error report copied ({chosen.Count} error(s)).");
            Status.Text = "Copied. Paste it (Ctrl+V) into the Contact Us form at www.kodiakcleaner.app/contact or an email.";
        }
    }

    private void Send_Click(object sender, RoutedEventArgs e)
    {
        var chosen = Chosen();
        if (chosen.Count > 0) ErrorReports.Send(chosen);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var chosen = Chosen();
        if (chosen.Count == 0) return;
        var what = chosen.Count == _all.Count && Grid.SelectedItems.Count == 0 ? $"all {chosen.Count:N0} recorded errors" : $"{TargetRun.Plural(chosen.Count, "recorded error")}";
        if (!Dialogs.Delete($"Delete {what} from this PC? Their reports can't be made again afterwards.", "Delete Errors?")) return;
        var n = ErrorLog.Delete(chosen);
        ActivityLog.Write("Feedback", $"Deleted {n} recorded error(s).");
        Load();
        Status.Text = $"Deleted {TargetRun.Plural(n, "error")}.";
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (ErrorLog.Folder is { } f) Elevation.OpenFolder(f);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
