using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Safe Mode (Ted, 2026-12-20): pauses risky settings for one run without losing them; starts by itself after start-up crashes.</summary>
public class SafeModeTests : IDisposable
{
    public void Dispose() => SafeMode.End();

    private static readonly DateTime Now = new(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_normal_close_starts_normally()
    {
        var d = SafeMode.Decide(SafeRunState.Empty, Now, false, false, true);
        Assert.False(d.Safe);
        Assert.False(d.LastRunUnclean);
        Assert.True(d.Now.Open);
        Assert.False(d.Now.Settled);
    }

    [Fact]
    public void One_crash_while_starting_only_counts()
    {
        var d = SafeMode.Decide(new SafeRunState(true, false, 0, false, Now), Now, false, false, true);
        Assert.False(d.Safe);
        Assert.True(d.LastRunUnclean);
        Assert.Equal(1, d.Now.StartCrashesInARow);
    }

    [Fact]
    public void Two_crashes_while_starting_turn_it_on_by_itself()
    {
        var d = SafeMode.Decide(new SafeRunState(true, false, 1, false, Now), Now, false, false, true);
        Assert.Equal(SafeReason.CrashedWhileStarting, d.Reason);
        var off = SafeMode.Decide(new SafeRunState(true, false, 1, false, Now), Now, false, false, automaticAfterCrashes: false);
        Assert.False(off.Safe);
    }

    [Fact]
    public void A_crash_after_it_got_going_resets_the_count()
    {
        var d = SafeMode.Decide(new SafeRunState(true, true, 5, false, Now), Now, false, false, true);
        Assert.False(d.Safe);
        Assert.True(d.LastRunUnclean);
        Assert.Equal(0, d.Now.StartCrashesInARow);
    }

    [Fact]
    public void Asked_and_the_switch_win_and_the_request_is_used_once()
    {
        Assert.Equal(SafeReason.Asked, SafeMode.Decide(new SafeRunState(false, true, 0, true, Now), Now, false, false, true).Reason);
        Assert.False(SafeMode.Decide(new SafeRunState(false, true, 0, true, Now), Now, false, false, true).Now.NextStartSafe);
        Assert.Equal(SafeReason.Asked, SafeMode.Decide(SafeRunState.Empty, Now, false, true, true).Reason);
        Assert.Equal(SafeReason.AlwaysOn, SafeMode.Decide(SafeRunState.Empty, Now, true, false, true).Reason);
    }

    [Fact]
    public void Run_state_round_trips()
    {
        var s = new SafeRunState(true, true, 3, true, Now);
        Assert.Equal(s, SafeRunState.Parse(s.Serialize()));
        Assert.Equal(SafeRunState.Empty, SafeRunState.Parse("garbage"));
        Assert.Equal(SafeRunState.Empty, SafeRunState.Parse(null));
    }

    [Fact]
    public void Pause_sets_safe_values_and_skips_ones_already_safe()
    {
        var ini = IniFile.Parse("[Appearance]\nWindowStyle=LiquidGlass\nAnimations=1\nNightLight=0\n[Game Mode]\nOn=1\n");
        var paused = SafeMode.Pause(ini, SafeMode.WindowsItems, null);
        Assert.Equal("Solid", ini.Get("Appearance", "WindowStyle"));
        Assert.Equal("0", ini.Get("Appearance", "Animations"));
        Assert.Equal("0", ini.Get("Game Mode", "On"));
        Assert.DoesNotContain(paused, p => p.Item.Key == "NightLight");
        // A missing key counts as its default: Animations' default is on, so missing Rainbow Progress (default on) is paused too.
        Assert.Contains(paused, p => p.Item.Key == "RainbowProgress" && p.RealValue == "1");
        Assert.All(paused, p => Assert.False(p.ChangedRecently));
    }

    [Fact]
    public void Settings_changed_since_the_last_normal_close_come_first()
    {
        var worked = IniFile.Parse("[Appearance]\nWindowStyle=Solid\nAnimations=1\n");
        var ini = IniFile.Parse("[Appearance]\nWindowStyle=LiquidGlass\nAnimations=1\n[Game Mode]\nOn=1\n");
        var paused = SafeMode.Pause(ini, SafeMode.WindowsItems, worked);
        Assert.Equal("WindowStyle", paused[0].Item.Key);
        Assert.True(paused[0].ChangedRecently);
        Assert.Single(paused, p => p.ChangedRecently);
    }

    [Fact]
    public void Saving_in_safe_mode_keeps_real_values_unless_kept_off_or_changed()
    {
        var ini = IniFile.Parse("[Appearance]\nWindowStyle=LiquidGlass\nAnimations=1\n[Game Mode]\nOn=1\n");
        var paused = SafeMode.Pause(ini, SafeMode.WindowsItems, null);
        paused.Single(p => p.Item.Key == "Animations").KeepOff = true;
        // The app writes its settings: still the safe values, except Game Mode which the person turned back on themselves.
        var written = IniFile.Parse("[Appearance]\nWindowStyle=Solid\nAnimations=0\n[Game Mode]\nOn=1\n[Layout]\nSnapToEdges=0\n");
        var game = paused.Single(p => p.Item.Section == "Game Mode");
        written.Set("Game Mode", "On", "1");
        SafeMode.WriteBack(written, paused);
        Assert.Equal("LiquidGlass", written.Get("Appearance", "WindowStyle"));
        Assert.Equal("0", written.Get("Appearance", "Animations")); // Keep It Off
        Assert.Equal("1", written.Get("Layout", "SnapToEdges"));   // its real value was the default, on
        Assert.True(game.Released); // turned back on in Safe Mode: the person's value stands
        Assert.Equal("1", written.Get("Game Mode", "On"));
    }

    [Fact]
    public void A_setting_changed_in_safe_mode_is_released()
    {
        var ini = IniFile.Parse("[Appearance]\nTextSize=150\n");
        var paused = SafeMode.Pause(ini, SafeMode.WindowsItems, null);
        var text = paused.Single(p => p.Item.Key == "TextSize");
        var written = IniFile.Parse("[Appearance]\nTextSize=120\n");
        SafeMode.WriteBack(written, paused);
        Assert.True(text.Released);
        Assert.Equal("120", written.Get("Appearance", "TextSize"));
    }

    [Fact]
    public void Values_compare_as_settings()
    {
        Assert.True(SafeMode.Same("True", "1"));
        Assert.True(SafeMode.Same("off", "0"));
        Assert.True(SafeMode.Same("solid", "Solid"));
        Assert.False(SafeMode.Same("Glass", "Solid"));
    }

    [Fact]
    public void Words_say_why_and_how_many()
    {
        Assert.Equal("Safe Start, because Always Use Safe Start is on. 3 settings are paused for now, 1 of them changed just before the problem.",
            SafeMode.BannerText(SafeReason.AlwaysOn, 3, 1));
        Assert.Contains("2 times in a row", SafeMode.BannerText(SafeReason.CrashedWhileStarting, 1, 0));
        Assert.Contains("Nothing needed pausing", SafeMode.BannerText(SafeReason.Asked, 0, 0));
        Assert.Equal("Liquid Glass", SafeMode.ValueText("LiquidGlass"));
        Assert.Equal("Gradient", SafeMode.ValueText("gradient"));
        Assert.Equal("On", SafeMode.ValueText("1"));
        Assert.Equal("150%", SafeMode.ValueText("150"));
    }

    [Fact]
    public void Arg_is_recognized()
    {
        Assert.True(SafeMode.IsArg("/SafeMode"));
        Assert.True(SafeMode.IsArg("--safe-mode"));
        Assert.False(SafeMode.IsArg("/safe"));
    }

    /// <summary>Safe Mode never changes anything outside Kodiak Cleaner: none of its settings is a Windows registration.</summary>
    [Fact]
    public void Never_pauses_a_windows_registration()
    {
        string[] registrations = ["RecycleBinMenu", "CleanOnStartup", "StartWithWindows", "CommandLine", "RightClickMenu", "AlwaysAdmin", "SkipUac"];
        Assert.DoesNotContain(SafeMode.WindowsItems, i => registrations.Contains(i.Key));
    }

    /// <summary>Every paused setting is read and written by the app under that section and key, so pausing it really turns it off.</summary>
    [Fact]
    public void Every_item_is_a_real_setting()
    {
        var settings = File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", "Settings.cs"]));
        foreach (var i in SafeMode.WindowsItems)
            Assert.Contains($"ini.Set(\"{i.Section}\", \"{i.Key}\"", settings);
    }

    /// <summary>The names the window shows are the names on the settings pages.</summary>
    [Fact]
    public void Every_item_name_is_on_screen()
    {
        var views = string.Join("\n", Directory.GetFiles(Repo.File(["src", "KodiakCleaner.App", "Views"]), "*.xaml").Select(File.ReadAllText));
        foreach (var i in SafeMode.WindowsItems)
        {
            var name = i.Name.Replace(" (Hidden Activity)", "");
            Assert.True(views.Contains($"Text=\"{name}\"") || views.Contains($"Name=\"{name}\""), i.Name);
        }
    }
}
