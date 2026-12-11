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
        Assert.True(d.Good && d.Info && d.Warnings);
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
        var c = new NoticeChoices(60, Good: false, Info: true, Warnings: false);
        Assert.False(c.Shows(NoticeKind.Good));
        Assert.True(c.Shows(NoticeKind.Good, asked: true));
        Assert.True(c.Shows(NoticeKind.Info));
        Assert.False(c.Shows(NoticeKind.Warning));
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
        Assert.Equal("Good news, updates and progress, and warnings are shown; they hide by themselves after 2 minutes. They're cleared when the window closes or minimizes.",
            Notices.Summary(NoticeChoices.Default));
        Assert.Equal("Only warnings are shown; they stay until you close them, even after a restart.", Notices.Summary(new(0, false, false, true, ClearWhenAway: false)));
        Assert.Equal("Only warnings are shown; they stay until you close them or Kodiak Cleaner restarts.", Notices.Summary(new(-1, false, false, true, ClearWhenAway: false)));
        Assert.Equal("Good news, updates and progress, and warnings are shown; they hide by themselves after 2 minutes. Warnings stay until you close them.",
            Notices.Summary(NoticeChoices.Default with { KeepWarnings = true, ClearWhenAway = false }));
        Assert.Equal("Good news and warnings are shown; they hide by themselves after 30 seconds.", Notices.Summary(new(30, true, false, true, ClearWhenAway: false)));
        Assert.Equal("Only answers to something you asked for are shown; they hide by themselves after 1 minute.", Notices.Summary(new(60, false, false, false, ClearWhenAway: false)));
        Assert.Equal("Only warnings are shown; they hide by themselves after 1 hour. They're cleared when the window closes or minimizes.",
            Notices.Summary(new(3600, false, false, true, ClearWhenAway: true)));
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
