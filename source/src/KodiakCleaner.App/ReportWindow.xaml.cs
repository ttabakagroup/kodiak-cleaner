using System.Windows;
using KodiakCleaner.Core.About;

namespace KodiakCleaner.App;

/// <summary>
/// Send Usage Report / Send Log Report (Ted, 2026-12-11). Shows the whole report in a read-only box, takes an optional note and reply
/// address, and sends only when Send is pressed (<see cref="SendReports.SendAsync"/>). One window at a time.
/// </summary>
public partial class ReportWindow : Window
{
    private static ReportWindow? _open;
    private readonly string _kind;
    private bool _sending, _sent;

    private ReportWindow(string kind)
    {
        InitializeComponent();
        _kind = kind;
        bool usage = kind == ReportPayload.Usage;
        Title = usage ? "Send a Usage Report" : "Send a Log Report";
        Heading.Text = Title;
        HeadingIcon.Text = usage ? "" : "";
        Intro.Text = usage
            ? $"Help Ted see which tools people use and how often, so {AppInfo.Name} gets better where it matters. It holds your version, Windows, a few settings and how many times you've opened each page and run each tool. Never your files, folders, name or anything you cleaned."
            : $"Send Ted the details needed to fix a problem: your version and Windows, and the errors {AppInfo.Name} logged in the last 14 days. Under Advanced you can add this month's whole activity log or the newest run log.";
        LogOptions.Visibility = usage ? Visibility.Collapsed : Visibility.Visible;
        UsageOptions.Visibility = usage ? Visibility.Visible : Visibility.Collapsed;
        NewestRun.IsEnabled = !usage && SendReports.HasRunLog;
        Refresh();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += (_, _) => Note.Focus();
    }

    /// <summary>Opens the window for this kind of report; an open one comes to the front (switching kind if asked).</summary>
    public static void Open(string kind, Window? owner)
    {
        if (_open is { } w && w._kind == kind && !w._sent) { w.Activate(); return; }
        _open?.Close();
        _open = new ReportWindow(kind);
        owner ??= Application.Current?.MainWindow;
        if (owner is { IsVisible: true } && owner != _open) _open.Owner = owner;
        else _open.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _open.Closed += (_, _) => _open = null;
        _open.Show();
        _open.Activate();
    }

    private void Refresh()
    {
        Preview.Text = _kind == ReportPayload.Usage
            ? SendReports.UsageText()
            : SendReports.LogText(WholeMonth.IsChecked == true, NewestRun.IsChecked == true);
        Preview.ScrollToHome();
    }

    private void Options_Changed(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) Refresh();
    }

    private void Advanced_Changed(object sender, RoutedEventArgs e) =>
        AdvancedPanel.Visibility = ShowAdvanced.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (!Dialogs.Delete("Every count of pages opened, tools run and days used goes back to zero and starts again from now. Nothing else changes.", "Clear Usage Counts?")) return;
        Settings.Current.Usage.Clear(DateTime.UtcNow);
        Settings.Current.Save();
        KodiakCleaner.Core.Util.ActivityLog.Write("Feedback", "Usage counts cleared.");
        Refresh();
        Status.Text = "Usage counts cleared.";
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (ClipboardHelper.CopyOrExplain(Preview.Text)) Status.Text = "Report copied.";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        if (_sent) { Close(); return; }
        if (_sending) return;
        if (!ReportSender.EmailLooksRight(Email.Text))
        {
            Status.Text = "That email address doesn't look right. Fix it or leave it empty.";
            Email.Focus();
            return;
        }
        _sending = true;
        SendButton.IsEnabled = false;
        Status.Text = "Sending…";
        try
        {
            var summary = _kind == ReportPayload.Usage ? SendReports.UsageSummary() : "";
            var result = await SendReports.SendAsync(_kind, Preview.Text, Note.Text, Email.Text, summary);
            Status.Text = result.Message;
            if (result.Ok)
            {
                _sent = true;
                CancelButton.Content = "Close";
                Note.IsReadOnly = Email.IsReadOnly = true;
            }
        }
        catch (Exception ex)
        {
            KodiakCleaner.Core.Util.ActivityLog.Error("Feedback", ex);
            Status.Text = "The report couldn't be sent. Please try again later.";
        }
        finally
        {
            _sending = false;
            if (!_sent) SendButton.IsEnabled = true;
        }
    }
}
