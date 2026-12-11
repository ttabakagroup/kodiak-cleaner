using System.Windows;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Settings › General › Notifications (Ted, 2026-12-10): a pop-up rather than a switch, for both what notices say and how long they stay.
/// Nothing changes until Save.
/// </summary>
public partial class NotificationsWindow : Window
{
    /// <summary>One choice; ToString is what the drop-down shows (WPF ignores DisplayMemberPath for records).</summary>
    private sealed record TimeItem(int Seconds, string Label)
    {
        public override string ToString() => Label;
    }

    private NotificationsWindow()
    {
        InitializeComponent();
        // A drop-down: 10 seconds to 1 hour plus the two that never hide by themselves are too many for segments (Ted, 2026-12-11).
        TimeChoice.ItemsSource = Notices.HideChoices.Select(c => new TimeItem(c.Seconds, c.Label)).ToList();
        Show(Settings.Current.Notices);
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Opens the pop-up over the main window; true when the person saved.</summary>
    public static bool Ask()
    {
        var w = new NotificationsWindow { Owner = Application.Current.MainWindow };
        return w.ShowDialog() == true;
    }

    private void Show(NoticeChoices c)
    {
        TimeChoice.SelectedValue = Notices.Normalize(c.HideAfterSeconds);
        KeepWarningsSwitch.IsChecked = c.KeepWarnings;
        ClearAwaySwitch.IsChecked = c.ClearWhenAway;
        GoodSwitch.IsChecked = c.Good;
        InfoSwitch.IsChecked = c.Info;
        WarningSwitch.IsChecked = c.Warnings;
    }

    private void Recommended_Click(object sender, RoutedEventArgs e) => Show(NoticeChoices.Default);

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = Settings.Current;
        s.NoticeSeconds = TimeChoice.SelectedValue is int seconds ? seconds : Notices.DefaultSeconds;
        s.NoticeKeepWarnings = KeepWarningsSwitch.IsChecked == true;
        s.NoticeClearWhenAway = ClearAwaySwitch.IsChecked == true;
        s.NoticeGood = GoodSwitch.IsChecked == true;
        s.NoticeInfo = InfoSwitch.IsChecked == true;
        s.NoticeWarnings = WarningSwitch.IsChecked == true;
        s.Save();
        ActivityLog.Write("Settings", "Notifications: " + Notices.Summary(s.Notices));
        DialogResult = true;
    }
}
