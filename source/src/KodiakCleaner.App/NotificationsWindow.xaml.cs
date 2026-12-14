using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Settings › General › Notifications (Ted, 2026-12-10): a pop-up rather than a switch, for both what notices say and how long they stay.
/// 2026-12-14 (Ted): Show Notifications turns them all off in one touch, Which Notifications has a switch per kind (Updates, Drive
/// Almost Full...), and How Long Notices Stay sits under Advanced. Nothing changes until Save.
/// </summary>
public partial class NotificationsWindow : Window
{
    /// <summary>One choice; ToString is what the drop-down shows (WPF ignores DisplayMemberPath for records).</summary>
    private sealed record TimeItem(int Seconds, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly Dictionary<NoticeTopic, CheckBox> _topicSwitches = new();

    private NotificationsWindow()
    {
        InitializeComponent();
        // A drop-down: 10 seconds to 1 hour plus the two that never hide by themselves are too many for segments (Ted, 2026-12-11).
        TimeChoice.ItemsSource = Notices.HideChoices.Select(c => new TimeItem(c.Seconds, c.Label)).ToList();
        BuildTopicRows();
        Show(Settings.Current.Notices);
        AdvancedToggle.IsChecked = Settings.Current.NoticesAdvanced;
        MaxHeight = SystemParameters.WorkArea.Height * 0.92; // the list scrolls rather than running off a small screen
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Opens the pop-up over the main window; true when the person saved.</summary>
    public static bool Ask()
    {
        var w = new NotificationsWindow { Owner = Application.Current.MainWindow };
        return w.ShowDialog() == true;
    }

    /// <summary>A row per kind of notification, like the Settings page's rows: badge, name, what it covers, switch.</summary>
    private void BuildTopicRows()
    {
        bool first = true;
        foreach (var t in Notices.Topics)
        {
            if (!first) TopicRows.Children.Add(new Border { Style = (Style)FindResource("RowDivider") });
            first = false;
            var row = new DockPanel { Style = (Style)FindResource("SettingRow") };
            var toggle = new CheckBox { Style = (Style)FindResource("ToggleSwitch"), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(toggle, t.Label);
            DockPanel.SetDock(toggle, Dock.Right);
            row.Children.Add(toggle);
            var badge = new ContentControl { Style = (Style)FindResource("NoticeBadge"), Tag = t.Badge.ToString(), Margin = new Thickness(0, 2, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(badge, Dock.Left);
            row.Children.Add(badge);
            var text = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
            text.Children.Add(new TextBlock { Text = t.Label, Style = (Style)FindResource("SettingTitle") });
            text.Children.Add(new TextBlock { Text = t.Caption, Style = (Style)FindResource("Caption"), TextWrapping = TextWrapping.Wrap });
            row.Children.Add(text);
            TopicRows.Children.Add(row);
            _topicSwitches[t.Topic] = toggle;
        }
    }

    private void Show(NoticeChoices c)
    {
        OnSwitch.IsChecked = c.On;
        foreach (var (topic, toggle) in _topicSwitches) toggle.IsChecked = !c.TurnedOff.Contains(topic);
        TimeChoice.SelectedValue = Notices.Normalize(c.HideAfterSeconds);
        KeepWarningsSwitch.IsChecked = c.KeepWarnings;
        ClearAwaySwitch.IsChecked = c.ClearWhenAway;
        ShowOnState();
    }

    /// <summary>Show Notifications off: the kinds below dim, and keep their switches for when it's turned on again.</summary>
    private void ShowOnState()
    {
        bool on = OnSwitch.IsChecked == true;
        TopicsCard.IsEnabled = on;
        TopicsCard.Opacity = on ? 1 : 0.55;
        OnCaption.Text = on
            ? "Kodiak Cleaner tells you about the kinds switched on below. Turn this off to stop every notification in one go."
            : "Off: Kodiak Cleaner shows no notifications by itself. Answers to something you click, like Check for Updates, still show.";
    }

    private void OnSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && TopicsCard is not null) ShowOnState();
    }

    private void Advanced_Changed(object sender, RoutedEventArgs e) =>
        AdvancedCard.Visibility = AdvancedToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void Recommended_Click(object sender, RoutedEventArgs e) => Show(NoticeChoices.Default);

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var s = Settings.Current;
        s.NoticesOn = OnSwitch.IsChecked == true;
        s.NoticesOff = _topicSwitches.Where(p => p.Value.IsChecked != true).Select(p => p.Key).ToHashSet();
        s.NoticeSeconds = TimeChoice.SelectedValue is int seconds ? seconds : Notices.DefaultSeconds;
        s.NoticeKeepWarnings = KeepWarningsSwitch.IsChecked == true;
        s.NoticeClearWhenAway = ClearAwaySwitch.IsChecked == true;
        s.NoticesAdvanced = AdvancedToggle.IsChecked == true;
        s.Save();
        ActivityLog.Write("Settings", "Notifications: " + Notices.Summary(s.Notices));
        DialogResult = true;
    }
}
