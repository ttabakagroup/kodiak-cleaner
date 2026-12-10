using KodiakCleaner.Core.Updates;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Ted, 2026-12-10: the update banner shows what it is doing with a thin progress bar and Restart to Update beside Dismiss; the
/// Check for Updates button animates while an update downloads; the Time Guide line has an X; Settings › Appearance › Size.
/// </summary>
public class SizeAndUpdateBannerTests
{
    private static string App(params string[] path) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. path]));

    [Theory]
    [InlineData("Compact", AppSize.Compact)]
    [InlineData("large", AppSize.Large)]
    [InlineData(" Medium ", AppSize.Medium)]
    [InlineData("", AppSize.Medium)]
    [InlineData(null, AppSize.Medium)]
    [InlineData("Huge", AppSize.Medium)]
    [InlineData("7", AppSize.Medium)]
    public void Saved_sizes_read_back_or_fall_back_to_medium(string? saved, AppSize expected) => Assert.Equal(expected, AppSizes.Parse(saved));

    [Fact]
    public void Every_size_round_trips_and_medium_is_the_default()
    {
        Assert.Equal(AppSize.Medium, AppSizes.Default);
        Assert.Equal(["Compact", "Medium", "Large"], AppSizes.All.Select(a => a.Name));
        foreach (var (size, name) in AppSizes.All) Assert.Equal(size, AppSizes.Parse(AppSizes.Name(size)));
    }

    [Fact]
    public void Compact_is_smaller_with_tighter_edges_and_the_others_keep_the_laid_out_size()
    {
        Assert.InRange(AppSizes.Scale(AppSize.Compact), 0.8, 0.95);
        Assert.Equal(1, AppSizes.Scale(AppSize.Medium));
        Assert.Equal(1, AppSizes.Scale(AppSize.Large));
        Assert.True(AppSizes.PageMargin(AppSize.Compact).Left < AppSizes.PageMargin(AppSize.Medium).Left);
        Assert.True(AppSizes.PageMargin(AppSize.Compact).Top < AppSizes.PageMargin(AppSize.Medium).Top);
        Assert.Equal(AppSizes.PageMargin(AppSize.Medium), AppSizes.PageMargin(AppSize.Large));
        // Medium's margin is the one the main window always had.
        Assert.Equal((32d, 28d, 32d, 24d), AppSizes.PageMargin(AppSize.Medium));
    }

    [Theory]
    [InlineData(1280, 800, 1.15)]  // never below 115%: Large is always clearly bigger than Medium
    [InlineData(1000, 640, 1.15)]  // a small window too
    [InlineData(1600, 960, 1.2)]   // the comfortable size
    [InlineData(1920, 1030, 1.25)] // a maximized 1920 by 1080 screen, limited by the height
    [InlineData(2560, 1400, 1.5)]
    [InlineData(3840, 2100, 1.5)]  // never past the top
    [InlineData(0, 0, 1.15)]
    [InlineData(double.NaN, 900, 1.15)]
    public void Large_grows_with_the_window_in_steps(double width, double height, double expected) =>
        Assert.Equal(expected, AppSizes.LargeScale(width, height), 3);

    [Fact]
    public void Large_doesnt_change_for_a_pixel_of_drag()
    {
        Assert.Equal(AppSizes.LargeScale(1760, 1100), AppSizes.LargeScale(1761, 1101));
    }

    [Fact]
    public void The_banner_says_how_far_the_download_has_got_in_full()
    {
        var text = UpdateBanner.Downloading("Kodiak Cleaner", "0.9.61", 12 * 1024 * 1024, 60 * 1024 * 1024);
        Assert.StartsWith("Downloading Kodiak Cleaner 0.9.61: ", text);
        Assert.Contains(" of ", text);
        Assert.EndsWith("(20%).", text);
        Assert.EndsWith("so far.", UpdateBanner.Downloading("Kodiak Cleaner", "0.9.61", 1024, 0));
        Assert.Equal(99, UpdateBanner.Percent(999, 1000));
        Assert.Equal(100, UpdateBanner.Percent(1000, 1000));
        Assert.Equal(0, UpdateBanner.Percent(5, 0));
    }

    [Fact]
    public void Every_stage_says_what_happens_next()
    {
        Assert.Contains("Restart to Update", UpdateBanner.Ready("Kodiak Cleaner", "Kodiak Cleaner", "0.9.61", portable: false));
        Assert.Contains("settings and backups stay", UpdateBanner.Ready("Kodiak Cleaner", "Kodiak Cleaner", "0.9.61", portable: true));
        Assert.Contains("Download Update", UpdateBanner.Available("Kodiak Cleaner 0.9.61 Beta is available.", true, "Kodiak Cleaner"));
        Assert.Contains("website", UpdateBanner.Available("Kodiak Cleaner 0.9.61 Beta is available.", false, "Kodiak Cleaner"));
        Assert.Contains("Try Again", UpdateBanner.Failed("Kodiak Cleaner", "0.9.61", "The website didn't send the installer (500)."));
        Assert.DoesNotContain("..", UpdateBanner.Failed("Kodiak Cleaner", "0.9.61", "Gone."));
        Assert.Contains("checksum", UpdateBanner.Verifying("Kodiak Cleaner", "0.9.61"));
    }

    [Fact]
    public void The_bar_shows_only_while_working_and_moves_only_without_a_percentage()
    {
        foreach (var s in Enum.GetValues<UpdateStage>())
            Assert.Equal(s is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Verifying, UpdateBanner.ShowsBar(s));
        Assert.False(UpdateBanner.BarMoves(UpdateStage.Downloading, 1000));
        Assert.True(UpdateBanner.BarMoves(UpdateStage.Downloading, 0));
        Assert.True(UpdateBanner.BarMoves(UpdateStage.Verifying, 1000));
        Assert.False(UpdateBanner.BarMoves(UpdateStage.Ready, 0));
        Assert.False(UpdateBanner.BarMoves(UpdateStage.None, 0));
    }

    [Fact]
    public void The_banner_has_its_bar_on_top_and_restart_to_update_left_of_dismiss()
    {
        var main = App("MainWindow.xaml");
        var start = main.IndexOf("x:Name=\"UpdateBanner\"", StringComparison.Ordinal);
        Assert.True(start > 0);
        var banner = main[start..main.IndexOf("</Border>", main.IndexOf("Binding Text}", start, StringComparison.Ordinal), StringComparison.Ordinal)];
        Assert.True(banner.IndexOf("<ProgressBar", StringComparison.Ordinal) < banner.IndexOf("<DockPanel", StringComparison.Ordinal));
        // DockPanel.Dock="Right": the first one docked is furthest right, so Dismiss comes first and Restart to Update next.
        var dismiss = banner.IndexOf("Content=\"Dismiss\"", StringComparison.Ordinal);
        var restart = banner.IndexOf("RestartCommand", StringComparison.Ordinal);
        Assert.True(dismiss > 0 && restart > dismiss);
        Assert.Contains("BoolToVisHidden", banner); // the bar's space is kept, so the words never jump
    }

    [Fact]
    public void The_check_for_updates_button_follows_every_download_and_moves_while_it_runs()
    {
        var settings = App("ViewModels", "SettingsViewModel.cs");
        Assert.Contains("UpdateFlow.Current.PropertyChanged", settings);
        Assert.Contains("UpdateFlow.Current.DownloadAsync", settings);
        Assert.Contains("UpdateFlow.Current.DownloadAsync", App("UpdateService.cs"));
        var button = App("Views", "UpdateButton.cs");
        Assert.Contains("Phase == UpdatePhase.Downloading", button);
        Assert.Contains("RepeatBehavior.Forever", button);
        Assert.Contains("Motion.Instance.Enabled", button);
    }

    [Fact]
    public void The_time_guide_has_an_x_and_its_switch_stays_in_settings()
    {
        var main = App("MainWindow.xaml");
        var guide = main[main.IndexOf("x:Name=\"TimeGuideBar\"", StringComparison.Ordinal)..];
        Assert.Contains("HideTimeGuideCommand", guide[..guide.IndexOf("</Border>", StringComparison.Ordinal)]);
        Assert.Contains("IsChecked=\"{Binding ShowTimeGuide}\"", App("Views", "SettingsView.xaml"));
        Assert.Contains("Settings › Tools › Time Guide", App("ViewModels", "MainViewModel.cs"));
    }

    [Fact]
    public void Size_is_saved_and_appearance_offers_it()
    {
        var settings = App("Settings.cs");
        Assert.Contains("ini.Set(\"Appearance\", \"Size\"", settings);
        Assert.Contains("ini.Get(\"Appearance\", \"Size\")", settings);
        Assert.Contains("AppSizeChoices", App("Views", "SettingsView.xaml"));
        Assert.Contains("AppSizes.Scale(Settings.Current.AppSize)", App("TextScale.cs"));
    }
}
