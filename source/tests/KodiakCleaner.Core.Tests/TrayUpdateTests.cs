using KodiakCleaner.Core.Updates;

namespace KodiakCleaner.Core.Tests;

/// <summary>Check for Updates in the tray icon's menu (Ted, 2026-12-10) and the arrow that ties a sub-setting to its setting.</summary>
public class TrayUpdateTests
{
    [Theory]
    [InlineData(UpdateStage.None, TrayUpdateStep.CheckAndInstall)]
    [InlineData(UpdateStage.Available, TrayUpdateStep.CheckAndInstall)]
    [InlineData(UpdateStage.Failed, TrayUpdateStep.CheckAndInstall)]
    [InlineData(UpdateStage.Checking, TrayUpdateStep.Wait)]
    [InlineData(UpdateStage.Downloading, TrayUpdateStep.Wait)]
    [InlineData(UpdateStage.Verifying, TrayUpdateStep.Wait)]
    [InlineData(UpdateStage.Ready, TrayUpdateStep.InstallNow)]
    public void Step_follows_the_update(UpdateStage stage, TrayUpdateStep step) => Assert.Equal(step, TrayUpdate.Step(stage, store: false));

    [Fact]
    public void Store_copy_always_opens_the_Store()
    {
        foreach (var stage in Enum.GetValues<UpdateStage>()) Assert.Equal(TrayUpdateStep.OpenStore, TrayUpdate.Step(stage, store: true));
        Assert.Equal("Check for Updates", TrayUpdate.Label(UpdateStage.Downloading, 0.5, store: true));
    }

    [Fact]
    public void Label_shows_how_far_it_has_got()
    {
        Assert.Equal("Check for Updates", TrayUpdate.Label(UpdateStage.None, 0, false));
        Assert.Equal("Checking for Updates…", TrayUpdate.Label(UpdateStage.Checking, 0, false));
        Assert.Equal("Downloading Update…", TrayUpdate.Label(UpdateStage.Downloading, 0, false));
        Assert.Equal("Downloading Update (42%)…", TrayUpdate.Label(UpdateStage.Downloading, 0.429, false));
        Assert.Equal("Downloading Update (99%)…", TrayUpdate.Label(UpdateStage.Downloading, 0.999, false));
        Assert.Equal("Checking the Download…", TrayUpdate.Label(UpdateStage.Verifying, 1, false));
        Assert.Equal("Restart to Update", TrayUpdate.Label(UpdateStage.Ready, 1, false));
    }

    [Fact]
    public void Notices_say_it_reopens()
    {
        Assert.Contains("opens again", TrayUpdate.Downloading("Kodiak Cleaner", "0.9.62", "Kodiak"));
        Assert.Contains("Restart to Update", TrayUpdate.Waiting("Kodiak Cleaner", "0.9.62", "Kodiak"));
    }

    private static string App(params string[] path) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. path]));

    [Fact]
    public void Tray_menu_has_Check_for_Updates_before_Exit()
    {
        var tray = App("TrayIcon.cs");
        var check = tray.IndexOf("TrayUpdate.CheckLabel", StringComparison.Ordinal);
        Assert.True(check > 0 && check < tray.IndexOf("\"Exit\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_sub_setting_has_the_arrow()
    {
        var view = App("Views", "SettingsView.xaml");
        var rows = System.Text.RegularExpressions.Regex.Matches(view, @"<DockPanel Style=""\{StaticResource SubSettingRow\}""[^>]*>\s*<Path Style=""\{StaticResource SubSettingArrow\}"" />");
        var all = System.Text.RegularExpressions.Regex.Matches(view, @"<DockPanel Style=""\{StaticResource SubSettingRow\}""");
        Assert.True(all.Count >= 8);
        Assert.Equal(all.Count, rows.Count);
    }

    [Fact]
    public void Review_builds_rank_below_the_release_they_become()
    {
        // Ted, 2026-12-10: work for 0.9.62 is reviewed as 0.9.61.N (tools/release/review-version.sh), so the pushed 0.9.62 is offered.
        static UpdateInfo Site(string v) => new(Version.Parse(v), "https://www.kodiakcleaner.app/x.msi", "00");
        Assert.True(UpdateManifest.IsNewer(Site("0.9.62"), Version.Parse("0.9.61.3")));
        Assert.False(UpdateManifest.IsNewer(Site("0.9.61"), Version.Parse("0.9.61.3"))); // never "updates" a review back to the release it came after
        Assert.True(File.Exists(Repo.File(["tools", "release", "review-version.sh"])));
    }

    [Fact]
    public void Banner_stays_off_the_pages_with_their_own_button()
    {
        // Ted, 2026-12-10: "The progress bar at the top should only appear in the other tools ... The button should handle all the work."
        Assert.True(UpdateBanner.Shows(UpdateStage.Downloading, dismissed: false, onUpdatePage: false));
        Assert.False(UpdateBanner.Shows(UpdateStage.Downloading, dismissed: false, onUpdatePage: true));
        Assert.False(UpdateBanner.Shows(UpdateStage.Ready, dismissed: true, onUpdatePage: false));
        Assert.False(UpdateBanner.Shows(UpdateStage.None, dismissed: false, onUpdatePage: false));
        Assert.True(UpdateBanner.IsUpdatePage("updates"));
        Assert.False(UpdateBanner.IsUpdatePage("general"));
        var main = App("ViewModels", "MainViewModel.cs");
        Assert.Contains("CurrentContent == SettingsPage.About", main);
    }
}
