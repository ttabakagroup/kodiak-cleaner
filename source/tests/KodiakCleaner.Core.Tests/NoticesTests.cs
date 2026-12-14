using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Notifications (Ted, 2026-12-10): green checkmark for good news, notices hide by themselves, a pop-up to choose.</summary>
public class NoticesTests
{
    [Fact]
    public void Defaults_are_two_minutes_and_every_kind()
    {
        var d = NoticeChoices.Default;
        Assert.Equal(120, d.HideAfterSeconds);
        Assert.True(d.On);
        Assert.Empty(d.TurnedOff);
        Assert.All(Notices.Topics, t => Assert.True(d.Shows(t.Topic)));
        Assert.Contains(Notices.HideChoices, c => c.Seconds == Notices.DefaultSeconds && c.Label == "2 Minutes");
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(-1, -1)] [InlineData(-5, 120)] [InlineData(1, 10)] [InlineData(12, 10)] [InlineData(45, 30)] [InlineData(100, 120)]
    [InlineData(299, 300)] [InlineData(1000, 900)] [InlineData(5000, 3600)] [InlineData(90_000, 3600)]
    public void Saved_times_become_one_of_the_choices(int saved, int expected) => Assert.Equal(expected, Notices.Normalize(saved));

    [Fact]
    public void Times_run_from_ten_seconds_to_an_hour()
    {
        // Ted, 2026-12-11: "it can range from 10 seconds to an hour", default 2 minutes.
        var timed = Notices.HideChoices.Where(c => c.Seconds > 0).Select(c => c.Seconds).ToList();
        Assert.Equal(Notices.ShortestSeconds, timed.Min());
        Assert.Equal(Notices.LongestSeconds, timed.Max());
        Assert.Equal(timed.OrderBy(x => x), timed);
        Assert.Equal("1 hour", Notices.HideText(3600));
        Assert.Equal("10 seconds", Notices.HideText(10));
        Assert.Equal("15 minutes", Notices.HideText(900));
        Assert.True(NoticeChoices.Default.ClearWhenAway); // Ted, 2026-12-11: "disappears when minimized to the tray"
        Assert.False(NoticeChoices.Default.KeepWarnings);
    }

    [Fact]
    public void Kept_warnings_and_never_hide_stay()
    {
        var keep = NoticeChoices.Default with { KeepWarnings = true };
        Assert.Equal(0, keep.SecondsFor(NoticeKind.Warning));
        Assert.Equal(120, keep.SecondsFor(NoticeKind.Good));
        Assert.Equal(120, NoticeChoices.Default.SecondsFor(NoticeKind.Warning));
        Assert.Equal(0, (NoticeChoices.Default with { HideAfterSeconds = Notices.UntilRestart }).SecondsFor(NoticeKind.Info));
        Assert.True((NoticeChoices.Default with { HideAfterSeconds = Notices.NeverHide }).KeepsAcrossRestarts);
        Assert.False((NoticeChoices.Default with { HideAfterSeconds = Notices.UntilRestart }).KeepsAcrossRestarts);
    }

    [Fact]
    public void Every_notice_follows_the_time()
    {
        // Ted, 2026-12-11: "any Check for updates notification dismisses after two minutes ... The same should apply to all
        // notifications in general."
        var tray = Repo.Read("src", "KodiakCleaner.App", "TrayIcon.cs");
        Assert.Contains("SecondsFor(kind)", tray);
        Assert.Contains("TakeDownLater(NoticeKind.Info)", tray); // the "still running here" balloon too
        var settings = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "SettingsViewModel.cs");
        Assert.Contains("_statusCountdown", settings); // the line under Check for Updates
        var main = Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml.cs");
        Assert.Contains("AutoHideNotice.WindowWentAway()", main);
        Assert.Contains("RestoreKeptNotice()", main);
        Assert.Contains("kind: () => _vm.NoticeKind", main);
        var auto = Repo.Read("src", "KodiakCleaner.App", "Views", "AutoHideNotice.cs");
        Assert.Contains("Notices.SecondsFor(_kind())", auto);
        // Ted, 2026-12-11: it must go after 2 minutes even in the tray, so the time never waits for the window or keyboard focus.
        Assert.DoesNotContain("WindowState", auto);
        Assert.DoesNotContain("IsKeyboardFocusWithin", auto);
    }

    [Fact]
    public void Turned_off_kinds_hide_unless_the_person_asked()
    {
        // Ted, 2026-12-14: "show specific custom notifications ... such as showing Updates notifications or not".
        var c = NoticeChoices.Default with { Off = new HashSet<NoticeTopic> { NoticeTopic.Updates } };
        Assert.False(c.Shows(NoticeTopic.Updates));
        Assert.True(c.Shows(NoticeTopic.Updates, asked: true));
        Assert.True(c.Shows(NoticeTopic.DriveSpace));
    }

    [Fact]
    public void One_switch_turns_every_notification_off()
    {
        // Ted, 2026-12-14: "Can we have an option to disable notifications?"
        var off = NoticeChoices.Default with { On = false };
        Assert.All(Notices.Topics, t => Assert.False(off.Shows(t.Topic)));
        Assert.True(off.Shows(NoticeTopic.Updates, asked: true)); // a click still gets its answer
        Assert.False(off.ShowsAny);
        Assert.True(NoticeChoices.Default.ShowsAny);
    }

    [Fact]
    public void Kinds_are_listed_a_to_z_and_each_has_its_own_key()
    {
        var labels = Notices.Topics.Select(t => t.Label).ToList();
        Assert.Equal(labels.OrderBy(l => l, StringComparer.OrdinalIgnoreCase), labels);
        Assert.Equal(Enum.GetValues<NoticeTopic>().Length, Notices.Topics.Count);
        Assert.Equal(Notices.Topics.Count, Notices.Topics.Select(t => t.Key).Distinct().Count());
        Assert.Contains(Notices.Topics, t => t.Topic == NoticeTopic.Updates && t.Label == "Updates");
        Assert.All(Notices.Topics, t => Assert.EndsWith(".", t.Caption));
    }

    [Fact]
    public void Turned_off_kinds_are_saved_and_read_back()
    {
        var off = new HashSet<NoticeTopic> { NoticeTopic.Updates, NoticeTopic.DueTools };
        string saved = Notices.SaveOff(off);
        Assert.Equal("due-tools,updates", saved);
        Assert.Equal(off, Notices.ReadOff(saved));
        Assert.Equal(new HashSet<NoticeTopic> { NoticeTopic.Updates }, Notices.ReadOff(" UPDATES , gone-kind,,"));
        Assert.Empty(Notices.ReadOff(""));
        Assert.Empty(Notices.ReadOff(null));
    }

    [Fact]
    public void Kinds_turned_off_with_the_old_switches_stay_off()
    {
        Assert.Empty(Notices.FromOldSwitches(true, true, true));
        var noInfo = Notices.FromOldSwitches(true, false, true);
        Assert.Contains(NoticeTopic.Updates, noInfo);
        Assert.DoesNotContain(NoticeTopic.DriveSpace, noInfo);
        Assert.Equal(new HashSet<NoticeTopic> { NoticeTopic.DueTools }, Notices.FromOldSwitches(false, true, true));
        Assert.Contains(NoticeTopic.DriveHealth, Notices.FromOldSwitches(true, true, false));
    }

    [Fact]
    public void Every_background_notice_names_its_kind()
    {
        // Each notify call says which switch it follows, so a new notice can't slip past Settings › General › Notifications.
        var app = Repo.Read("src", "KodiakCleaner.App", "App.xaml.cs");
        Assert.Contains("public void Notify(string text, string page, NoticeTopic topic", app);
        Assert.Contains("public void NotifyFromTray(string text, Action onClick, NoticeTopic topic", app);
        var tray = Repo.Read("src", "KodiakCleaner.App", "TrayIcon.cs");
        Assert.Contains("Action? onClick, NoticeTopic topic", tray);
        Assert.Contains("Shows(NoticeTopic.StillRunning)", tray);
        foreach (var (file, topic) in new[]
                 {
                     ("LowSpaceWatch.cs", "DriveSpace"), ("BigCleaningGuard.cs", "CleaningSafety"), ("DueToolsWatch.cs", "DueTools"),
                     ("UnusualUseWatch.cs", "ResourceWatch"), ("ResourceWatchService.cs", "ResourceWatch"), ("HiddenActivityService.cs", "ResourceWatch"),
                     ("KeepListWatch.cs", "StartupReview"), ("MainWindow.xaml.cs", "Updates"), ("MainWindow.xaml.cs", "DriveHealth"),
                 })
            Assert.Contains("NoticeTopic." + topic, Repo.Read("src", "KodiakCleaner.App", file));
    }

    [Fact]
    public void Automatic_update_checks_follow_the_updates_switch()
    {
        // The banner stays hidden for an update the automatic or scheduled check found while Updates is off; a click shows it again.
        var flow = Repo.Read("src", "KodiakCleaner.App", "UpdateFlow.cs");
        Assert.Contains("&& !_quiet", flow);
        Assert.Contains("Shows(NoticeTopic.Updates)", flow);
        Assert.Contains("asked: false", Repo.Read("src", "KodiakCleaner.App", "UpdateService.cs"));
        Assert.Contains("Found(info, result.Message, asked: false)", Repo.Read("src", "KodiakCleaner.App", "ScheduledUpdateCheck.cs"));
        Assert.Contains("DownloadAsync(info, asked: false)", Repo.Read("src", "KodiakCleaner.App", "ScheduledUpdateCheck.cs"));
    }

    [Fact]
    public void Countdown_waits_only_while_paused()
    {
        var c = new NoticeCountdown();
        Assert.False(c.Tick(60, paused: false, 120));
        Assert.False(c.Tick(500, paused: true, 120));
        Assert.True(c.Tick(60, paused: false, 120));
        c.Restart();
        Assert.False(c.Tick(1, paused: false, 120));
        Assert.False(c.Tick(10_000, paused: false, 0)); // Until I Close Them
    }

    [Fact]
    public void Summary_reads_as_a_sentence()
    {
        Assert.Equal("Every notification is on; they hide by themselves after 2 minutes. They're cleared when the window closes or minimizes.",
            Notices.Summary(NoticeChoices.Default));
        Assert.Equal("Off: Kodiak Cleaner doesn't show notifications by itself. Answers to something you click still show.",
            Notices.Summary(NoticeChoices.Default with { On = false }));
        Assert.Equal("On, except Updates; they stay until you close them, even after a restart.",
            Notices.Summary(new(0, Off: new HashSet<NoticeTopic> { NoticeTopic.Updates }, ClearWhenAway: false)));
        Assert.Equal("On, except Drive Almost Full and Updates; they stay until you close them or Kodiak Cleaner restarts.",
            Notices.Summary(new(-1, Off: new HashSet<NoticeTopic> { NoticeTopic.Updates, NoticeTopic.DriveSpace }, ClearWhenAway: false)));
        Assert.Equal("Every notification is on; they hide by themselves after 2 minutes. Warnings stay until you close them.",
            Notices.Summary(NoticeChoices.Default with { KeepWarnings = true, ClearWhenAway = false }));
        var allButTwo = Notices.Topics.Select(t => t.Topic).Where(t => t is not (NoticeTopic.Updates or NoticeTopic.DriveHealth)).ToHashSet();
        Assert.Equal("Only Drive Health Problems and Updates are on; they hide by themselves after 30 seconds.",
            Notices.Summary(new(30, Off: allButTwo, ClearWhenAway: false)));
        Assert.Equal("Only answers to something you click are shown; they hide by themselves after 1 minute.",
            Notices.Summary(new(60, Off: Notices.Topics.Select(t => t.Topic).ToHashSet(), ClearWhenAway: false)));
    }

    [Fact]
    public void Every_theme_has_the_green_badge()
    {
        foreach (var f in new[] { "HoneyLight", "HoneyDark", "ClassicLight", "ClassicDark", "GlacierLight", "GlacierDark", "LagoonLight", "LagoonDark" })
        {
            var xaml = Repo.Read("src", "KodiakCleaner.App", "Themes", f + ".xaml");
            Assert.Contains("x:Key=\"GoodBadge\"", xaml);
            Assert.Contains("<SolidColorBrush x:Key=\"OnGoodBadge\" Color=\"#FFFFFF\" />", xaml);
        }
    }

    [Fact]
    public void Tray_notifications_never_show_the_warning_sign_for_every_notice()
    {
        // 0.9.63 and earlier passed warning: true for every notice, so "You have the latest version" had the warning sign.
        var tray = Repo.Read("src", "KodiakCleaner.App", "TrayIcon.cs");
        Assert.DoesNotContain("warning: true", tray);
        var update = Repo.Read("src", "KodiakCleaner.App", "UpdateService.cs");
        Assert.Contains("NoticeKind.Good", update);
    }

    [Fact]
    public void Tray_check_for_updates_answers_in_a_pop_up_with_the_green_check()
    {
        // Ted, 2026-12-10: "when you check for updates from the tray, a pop-up appears with the green check mark".
        Assert.Equal("You're Up to Date", KodiakCleaner.Core.Updates.TrayUpdate.ResultTitle(NoticeKind.Good));
        Assert.Equal("Couldn't Update", KodiakCleaner.Core.Updates.TrayUpdate.ResultTitle(NoticeKind.Warning));
        var tray = Repo.Read("src", "KodiakCleaner.App", "TrayIcon.cs");
        var check = tray[tray.IndexOf("private static async Task CheckForUpdatesAsync", StringComparison.Ordinal)..];
        check = check[..check.IndexOf("public void StartHidden", StringComparison.Ordinal)];
        Assert.Contains("TrayNoticeWindow.Show(result.Kind, result.Message)", check);
        Assert.DoesNotContain("app.Notify(", check);
        var popup = Repo.Read("src", "KodiakCleaner.App", "TrayNoticeWindow.xaml");
        Assert.Contains("Style=\"{StaticResource NoticeBadge}\"", popup);
        Assert.Contains("ShowActivated=\"False\"", popup);
    }

    [Fact]
    public void A_check_that_finds_nothing_keeps_its_answer_in_the_banner()
    {
        // Ted, 2026-12-11: the banner "briefly appears and then disappears". It now keeps "You have the latest version" with the
        // green check until Dismiss or the Notifications time, and has no progress bar then.
        Assert.True(KodiakCleaner.Core.Updates.UpdateBanner.Shows(KodiakCleaner.Core.Updates.UpdateStage.Checked, false, false));
        Assert.False(KodiakCleaner.Core.Updates.UpdateBanner.ShowsBar(KodiakCleaner.Core.Updates.UpdateStage.Checked));
        var flow = Repo.Read("src", "KodiakCleaner.App", "UpdateFlow.cs");
        Assert.Contains("Stage = UpdateStage.Checked;", flow);
        Assert.Contains("CheckDone(result)", Repo.Read("src", "KodiakCleaner.App", "TrayIcon.cs"));
        Assert.Contains("CheckDone(result)", Repo.Read("src", "KodiakCleaner.App", "ViewModels", "SettingsViewModel.cs"));
        Assert.Contains("Tag=\"{Binding ResultBadge}\"", Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml"));
    }
}
