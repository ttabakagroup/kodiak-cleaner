using System.Windows;
using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Updates;

namespace KodiakCleaner.App;

/// <summary>
/// What's New, two ways: after an update (every version since the one the person had before), and before one (Ted, 2026-12-03:
/// every version between the installed one and the one offered, so skipping 0.9.26 and 0.9.27 still shows their changes), with
/// Install Update and Not Now. The list scrolls with a scroll bar that always shows.
/// </summary>
public partial class WhatsNewWindow : Window
{
    private readonly bool _coming;

    private WhatsNewWindow(IReadOnlyList<ChangelogRelease> releases, Version? previous)
    {
        InitializeComponent();
        Title = $"What's New in {AppInfo.Name}";
        Heading.Text = $"What's New in {AppInfo.Name} {AppInfo.VersionName}";
        Subheading.Text = previous is null
            ? "Highlights of this version."
            : IsNewChannel(previous)
                ? $"{AppInfo.Name} is now in {AppInfo.ChannelLabel}, and its changelog starts fresh here. About > All Changes Since the Start lists every earlier change."
                : $"Everything that changed since version {previous.ToString(3)}, the version you had before" +
                  (releases.Count > 1 ? $": {UpdateChanges.Summary(releases)}, newest first." : ".");
        ReleaseList.ItemsSource = releases;
        ShowAgain.IsChecked = Settings.Current.ShowWhatsNewAfterUpdate;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    private WhatsNewWindow(IReadOnlyList<ChangelogRelease> releases, UpdateInfo offered, bool canInstall)
    {
        InitializeComponent();
        _coming = true;
        var newName = ReleaseChannels.VersionName(offered.Version, AppInfo.Channel, AppInfo.TargetStable);
        Title = $"What's New in {AppInfo.Name} {newName}";
        Heading.Text = $"What's New in {AppInfo.Name} {newName}";
        Subheading.Text = $"Everything that changed since version {AppInfo.VersionName}, the version you have: " +
                          $"{UpdateChanges.Summary(releases)}" + (releases.Count > 1 ? ", newest first." : ".");
        ReleaseList.ItemsSource = releases;
        ShowAgainRow.Visibility = Visibility.Collapsed;
        FullChangelogButton.Visibility = Visibility.Collapsed;
        CloseButton.Visibility = Visibility.Collapsed;
        CloseButton.IsDefault = CloseButton.IsCancel = false;
        NotNowButton.Visibility = Visibility.Visible;
        NotNowButton.IsCancel = true;
        InstallButton.Visibility = Visibility.Visible;
        InstallButton.IsDefault = true;
        if (!canInstall) InstallButton.Content = "Download from the Website";
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>
    /// True when the person had an earlier channel's build (0.8.x Dev before 0.9.0 Beta). The changelog was reset for the Beta
    /// (Ted), so What's New then shows only this channel's entries, which <see cref="Changelog.Since"/> already returns.
    /// </summary>
    private static bool IsNewChannel(Version previous) => Range(previous) < Range(AppInfo.Version);

    // Dev 0.8.x, Beta 0.9.x, Stable 1.x and up.
    private static int Range(Version v) => v.Major >= 1 ? 2 : v.Minor >= 9 ? 1 : 0;

    public static Window ShowFor(IReadOnlyList<ChangelogRelease> releases, Version? previous)
    {
        var w = new WhatsNewWindow(releases, previous) { Owner = Application.Current.MainWindow };
        w.Show();
        return w;
    }

    /// <summary>Before updating: the changes in every version up to <paramref name="offered"/>. True when the person chose to install.</summary>
    public static bool ShowComing(IReadOnlyList<ChangelogRelease> releases, UpdateInfo offered, bool canInstall)
    {
        var w = new WhatsNewWindow(releases, offered, canInstall) { Owner = Application.Current.MainWindow };
        return w.ShowDialog() == true;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (!_coming && ShowAgain.IsChecked != Settings.Current.ShowWhatsNewAfterUpdate)
        {
            Settings.Current.ShowWhatsNewAfterUpdate = ShowAgain.IsChecked == true;
            Settings.Current.Save();
        }
        base.OnClosed(e);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Every change listed, as plain text (Ted, 2026-12-03: the text can also be highlighted and copied piece by piece).</summary>
    private void CopyAll_Click(object sender, RoutedEventArgs e)
    {
        if (ReleaseList.ItemsSource is IEnumerable<ChangelogRelease> releases) ClipboardHelper.CopyOrExplain(Changelog.ToText(releases));
    }

    private void Install_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void FullChangelog_Click(object sender, RoutedEventArgs e)
    {
        (Owner as MainWindow)?.ShowFullChangelog();
        Close();
    }
}
