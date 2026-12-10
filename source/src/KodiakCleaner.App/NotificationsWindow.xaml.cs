using System.Windows;
using System.Windows.Controls;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Settings › General › Notifications (Ted, 2026-12-10): a pop-up rather than a switch, for both what notices say and how long they stay.
/// Nothing changes until Save.
/// </summary>
public partial class NotificationsWindow : Window
{
    private readonly Dictionary<int, RadioButton> _times = new();

    private NotificationsWindow()
    {
        InitializeComponent();
        foreach (var (seconds, label) in Notices.HideChoices)
        {
            var choice = new RadioButton { GroupName = "NoticeTime", Style = (Style)FindResource("Segment"), Content = label };
            _times[seconds] = choice;
            Times.Children.Add(choice);
        }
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
        (_times.TryGetValue(Notices.Normalize(c.HideAfterSeconds), out var t) ? t : _times[Notices.DefaultSeconds]).IsChecked = true;
        GoodSwitch.IsChecked = c.Good;
        InfoSwitch.IsChecked = c.Info;
        WarningSwitch.IsChecked = c.Warnings;
    }

    private void Recommended_Click(object sender, RoutedEventArgs e) => Show(NoticeChoices.Default);

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = Settings.Current;
        s.NoticeSeconds = _times.First(t => t.Value.IsChecked == true).Key;
        s.NoticeGood = GoodSwitch.IsChecked == true;
        s.NoticeInfo = InfoSwitch.IsChecked == true;
        s.NoticeWarnings = WarningSwitch.IsChecked == true;
        s.Save();
        ActivityLog.Write("Settings", "Notifications: " + Notices.Summary(s.Notices));
        DialogResult = true;
    }
}
