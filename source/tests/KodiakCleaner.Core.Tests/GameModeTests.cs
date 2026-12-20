using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Game Mode (Ted, 2026-12-20, from Kodiak Snap): what counts as a game, and the copy label beside it.</summary>
public class GameModeTests
{
    private const string Own = @"C:\Program Files\Kodiak Cleaner\KodiakCleaner.exe";
    private static readonly string[] None = [];

    private static string? Game(GameModeLook look, bool on = true, bool fullScreen = true, bool stores = true, string[]? always = null, string[]? never = null) =>
        GameMode.GameFor(look, on, fullScreen, stores, always ?? None, never ?? None, Own);

    [Fact]
    public void A_full_screen_program_counts_and_its_name_is_shown_without_exe()
    {
        Assert.Equal("eldenring", Game(new GameModeLook(@"D:\Games\ELDEN RING\eldenring.exe", true, false, false)));
        Assert.Equal("game", Game(new GameModeLook(@"D:\Games\game.exe", false, false, true)));
    }

    [Fact]
    public void A_window_that_isnt_full_screen_doesnt_count()
    {
        Assert.Null(Game(new GameModeLook(@"C:\Windows\notepad.exe", false, false, false)));
    }

    [Fact]
    public void Turned_off_it_never_counts()
    {
        Assert.Null(Game(new GameModeLook(@"D:\Games\game.exe", true, false, true), on: false));
        Assert.Null(Game(new GameModeLook(@"D:\Games\game.exe", true, false, true), fullScreen: false));
    }

    [Fact]
    public void The_desktop_and_Kodiak_Cleaner_itself_never_count()
    {
        Assert.Null(Game(new GameModeLook(@"C:\Windows\explorer.exe", true, true, false)));
        Assert.Null(Game(new GameModeLook(Own, true, false, true)));
        Assert.Null(Game(new GameModeLook(null, true, false, true)));
    }

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\Portal 2\portal2.exe")]
    [InlineData(@"D:\Epic Games\Fortnite\FortniteClient.exe")]
    [InlineData(@"C:\XboxGames\Forza\Content\forza.exe")]
    [InlineData("/home/alex/.steam/steam/steamapps/common/Game/game")]
    public void Programs_from_game_stores_count_in_a_window_too(string path)
    {
        Assert.NotNull(Game(new GameModeLook(path, false, false, false)));
        Assert.Null(Game(new GameModeLook(path, false, false, false), stores: false));
    }

    [Fact]
    public void Never_wins_over_everything_and_Always_counts_in_a_window()
    {
        var vlc = new GameModeLook(@"C:\Program Files\VideoLAN\VLC\vlc.exe", true, false, true);
        Assert.Null(Game(vlc, never: ["VLC.EXE"]));
        Assert.Null(Game(vlc, always: ["vlc.exe"], never: ["vlc.exe"]));
        Assert.Equal("chess", Game(new GameModeLook(@"C:\Apps\chess.exe", false, false, false), always: ["chess.exe"]));
    }

    [Fact]
    public void List_entries_match_whole_file_names_with_star_for_any_letters()
    {
        Assert.True(GameMode.Matches("mygame-win64.exe", "mygame*.exe"));
        Assert.True(GameMode.Matches("game.exe", @"D:\Games\game.exe"));
        Assert.False(GameMode.Matches("notgame.exe", "game.exe"));
        Assert.False(GameMode.Matches("game.exe", "  "));
    }

    [Fact]
    public void Lists_save_as_sorted_file_names_and_drop_bad_entries()
    {
        var saved = GameMode.Format([@"D:\Games\Zed.exe", "alpha.exe", "ALPHA.exe", "bad|name.exe", ""]);
        Assert.Equal("alpha.exe|Zed.exe", saved);
        Assert.Equal(["alpha.exe", "Zed.exe"], GameMode.Parse(saved));
        Assert.Empty(GameMode.Parse(null));
    }

    [Fact]
    public void Scheduled_runs_wait_hours_at_most_and_look_again_often()
    {
        Assert.InRange(GameMode.LongestWait, TimeSpan.FromHours(1), TimeSpan.FromHours(8));
        Assert.InRange(GameMode.LookEvery, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));
        Assert.Equal("1 pop-up waited while you played.", GameMode.HeldText(1));
        Assert.Equal("3 pop-ups waited while you played.", GameMode.HeldText(3));
    }

    [Fact]
    public void The_tray_tip_and_About_say_which_copy_is_running()
    {
        Assert.Equal("Installed", InstallKinds.CopyLabel(InstallKind.Installed));
        Assert.Equal("Portable", InstallKinds.CopyLabel(InstallKind.Portable));
        Assert.Equal("Microsoft Store", InstallKinds.CopyLabel(InstallKind.Store));
        Assert.Equal("Kodiak Cleaner 0.9.78 Beta (Portable)", InstallKinds.TrayTip("Kodiak Cleaner", "0.9.78 Beta", InstallKind.Portable));
        Assert.True(InstallKinds.TrayTip("Kodiak Cleaner Dev", "0.9.100 Beta", InstallKind.Store).Length < 128); // NOTIFYICONDATA's szTip
    }
}

/// <summary>Animation Speed (Ted, 2026-12-20, from Kodiak Snap): three speeds, Medium as before, nothing else accepted.</summary>
public class AnimationSpeedTests
{
    [Fact]
    public void Fast_is_quicker_Slow_is_longer_and_Medium_is_unchanged()
    {
        Assert.Equal(1.0, KodiakCleaner.Core.Appearance.AnimationSpeed.Factor("Medium"));
        Assert.True(KodiakCleaner.Core.Appearance.AnimationSpeed.Factor("fast") < 1);
        Assert.True(KodiakCleaner.Core.Appearance.AnimationSpeed.Factor("Slow") > 1);
        Assert.Equal("Medium", KodiakCleaner.Core.Appearance.AnimationSpeed.Normalize("Spring"));
        Assert.Equal("Medium", KodiakCleaner.Core.Appearance.AnimationSpeed.Normalize(null));
    }

    [Fact]
    public void Every_page_motion_time_goes_through_the_speed()
    {
        var fx = File.ReadAllText(Repo.File("src", "KodiakCleaner.App", "Views", "MotionFx.cs"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(fx, @"TimeSpan\.FromMilliseconds\("));
        Assert.Contains("Motion.Instance.Speed", fx);
    }
}

/// <summary>Ted, 2026-12-20: "changing the color schemes doesn't affect the rounded corners". Every scheme, in every mode, has
/// the same corner radii; only colors change between schemes (Window Style's Liquid Glass is a style, not a scheme).</summary>
public class SameCornersInEverySchemeTests
{
    [Fact]
    public void Every_color_scheme_file_has_the_same_radii()
    {
        var folder = Repo.File("src", "KodiakCleaner.App", "Themes");
        var radii = Directory.GetFiles(folder, "*.xaml").Where(f => !f.EndsWith("Controls.xaml", StringComparison.Ordinal))
            .Select(f => (File: Path.GetFileName(f), Radii: string.Join(";", System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f),
                @"<CornerRadius x:Key=""(\w+)"">([^<]*)</CornerRadius>").Select(m => m.Groups[1].Value + "=" + m.Groups[2].Value))))
            .ToList();
        Assert.Equal(12, radii.Count);
        Assert.All(radii, r => Assert.Equal("Radius=10;RadiusCard=16", r.Radii));
    }
}

/// <summary>Even spacing (Ted, 2026-12-20): a status line that wraps and can be empty collapses while empty
/// (Gaps.HideWhenEmpty), unless it binds its own Visibility or keeps a fixed slot (MinHeight), so it never leaves a blank gap.</summary>
public class EvenSpacingTests
{
    [Fact]
    public void EmptyStatusLinesLeaveNoGap()
    {
        var app = Repo.File("src", "KodiakCleaner.App");
        var tag = new System.Text.RegularExpressions.Regex(
            "<TextBlock [^>]*Text=\"\\{Binding [A-Za-z.]*(Summary|Status|StatusText|Note|Message|Hint|Progress|Result|Info|Detail|Details)\\}\"[^>]*>");
        var bad = new List<string>();
        foreach (var file in Directory.GetFiles(app, "*.xaml", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            foreach (System.Text.RegularExpressions.Match m in tag.Matches(File.ReadAllText(file)))
                if (m.Value.Contains("TextWrapping=\"Wrap\"") && !m.Value.Contains("Gaps.HideWhenEmpty") && !m.Value.Contains("Visibility=")
                    && !m.Value.Contains("MinHeight="))
                    bad.Add($"{Path.GetFileName(file)}: {m.Value}");
        }
        Assert.True(bad.Count == 0, "Add Gaps.HideWhenEmpty=\"True\":\n" + string.Join("\n", bad));
    }
}
