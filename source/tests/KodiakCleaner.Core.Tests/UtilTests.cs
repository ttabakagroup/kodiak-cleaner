using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

public class CommandLineTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --min", "C:\\Program Files\\App\\app.exe", "--min")]
    [InlineData("C:\\Program Files\\App\\app.exe /background", "C:\\Program Files\\App\\app.exe", "/background")]
    [InlineData("C:\\Tools\\tool.exe", "C:\\Tools\\tool.exe", "")]
    [InlineData("rundll32.exe C:\\x\\y.dll,Entry", "rundll32.exe", "C:\\x\\y.dll,Entry")]
    [InlineData("C:\\Windows\\system32\\foo.dll,Run", "C:\\Windows\\system32\\foo.dll", "Run")]
    [InlineData("MsiExec.exe /X{1234}", "MsiExec.exe", "/X{1234}")]
    [InlineData("\"C:\\unterminated\\app.exe", "C:\\unterminated\\app.exe", "")]
    [InlineData("", "", "")]
    // The earliest program path wins, whatever its extension: a script that takes a program as its argument.
    [InlineData("C:\\Tools\\start.cmd C:\\Apps\\app.exe", "C:\\Tools\\start.cmd", "C:\\Apps\\app.exe")]
    [InlineData("C:\\Scripts\\sync.bat --run C:\\Apps\\app.exe /quiet", "C:\\Scripts\\sync.bat", "--run C:\\Apps\\app.exe /quiet")]
    public void Split_extracts_executable_and_arguments(string input, string exe, string args)
    {
        var (e, a) = CommandLine.Split(input);
        Assert.Equal(exe, e);
        Assert.Equal(args, a);
    }
}

public class PathSafetyTests
{
    [Fact]
    public void Is_inside_means_below_the_folder_only()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        var a = Path.Combine(root, "data");
        Assert.True(PathSafety.IsInside(Path.Combine(a, "x"), a));
        Assert.True(PathSafety.IsInside(a, root));
        Assert.False(PathSafety.IsInside(a, a));
        Assert.False(PathSafety.IsInside(a + "2", a));
    }

    [Fact]
    public void Rejects_root_relative_and_unexpanded_paths()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        Assert.False(PathSafety.IsSafeCleanRoot(root, recursive: true, "*"));
        Assert.False(PathSafety.IsSafeCleanRoot("relative/dir", recursive: true, "*"));
        Assert.False(PathSafety.IsSafeCleanRoot(Path.Combine(root, "%TEMP%", "x"), recursive: true, "*"));
        Assert.False(PathSafety.IsSafeCleanRoot(null, recursive: true, "*"));
    }

    [Fact]
    public void Recursive_needs_two_levels_non_recursive_needs_a_pattern()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        var oneLevel = Path.Combine(root, "Windows");
        Assert.False(PathSafety.IsSafeCleanRoot(oneLevel, recursive: true, "*"));
        Assert.True(PathSafety.IsSafeCleanRoot(Path.Combine(oneLevel, "Temp"), recursive: true, "*"));
        Assert.True(PathSafety.IsSafeCleanRoot(oneLevel, recursive: false, "MEMORY.DMP"));
        Assert.False(PathSafety.IsSafeCleanRoot(oneLevel, recursive: false, "*"));
    }
}

public class ByteSizeTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(5L * 1024 * 1024 * 1024, "5.0 GB")]
    public void Formats(long bytes, string expected) => Assert.Equal(expected, ByteSize.Format(bytes));
}

public class StartupApprovedValueTests
{
    [Fact]
    public void Missing_value_means_enabled() => Assert.True(StartupApprovedValue.IsEnabled(null));

    [Fact]
    public void Round_trips()
    {
        Assert.True(StartupApprovedValue.IsEnabled(StartupApprovedValue.Create(true)));
        var disabled = StartupApprovedValue.Create(false, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.False(StartupApprovedValue.IsEnabled(disabled));
        Assert.Equal(12, disabled.Length);
        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc(), BitConverter.ToInt64(disabled, 4));
    }

    [Theory]
    [InlineData(new byte[] { 0x02, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 0x06, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 0x03, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x07, 0, 0, 0 }, false)]
    public void Reads_values_written_by_task_manager(byte[] data, bool enabled) =>
        Assert.Equal(enabled, StartupApprovedValue.IsEnabled(data));
}

public class CheckablePathTests
{
    [Theory]
    [InlineData(@"C:\Tools\updater --quiet", "")]                              // no extension: only a guess
    [InlineData(@"C:\Program Files\App\app.exe /min", @"C:\Program Files\App\app.exe")]
    [InlineData(@"""C:\Odd Name\runner"" --x", @"C:\Odd Name\runner")]       // quoted: not a guess
    [InlineData(@"wscript.exe C:\s\a.vbs", "wscript.exe")]
    public void Checkable_path_is_empty_when_the_program_was_guessed(string command, string expected) =>
        Assert.Equal(expected, CommandLine.CheckablePath(command));
}

public class SettingsSearchTests
{
    private static readonly string[] Appearance = ["Appearance", "Color scheme, accent color and light or dark mode.", "Accent Color", "Animations"];

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("dark")]
    [InlineData("DARK MODE")]
    [InlineData("mode dark")]
    [InlineData("accent")]
    public void Every_typed_word_must_appear(string query) => Assert.True(SettingsSearch.Matches(query, Appearance));

    [Theory]
    [InlineData("tray")]
    [InlineData("dark tray")]
    public void A_missing_word_hides_the_page(string query) => Assert.False(SettingsSearch.Matches(query, Appearance));

    [Fact]
    public void Hints_name_the_matching_labels()
    {
        Assert.Equal(["Accent Color"], SettingsSearch.Hints("accent", ["Accent Color", "Animations", "accent color"]));
        Assert.Empty(SettingsSearch.Hints("", ["Accent Color"]));
        Assert.Equal(2, SettingsSearch.Hints("a", ["Accent Color", "Animations", "Appearance"]).Count);
        Assert.Equal(["Light or Dark"], SettingsSearch.Hints("dark", ["Honey theme in light and dark, with a long description after it.", "Light or Dark"], max: 1));
    }
}

public class SettingsPageFilterTests
{
    private static SettingsCardPart Row(string t) => new(SettingsPart.Row, t);
    private static readonly SettingsCardPart Line = new(SettingsPart.Divider, "");

    private static readonly SettingsCardPart[] Tray =
    [
        new(SettingsPart.Header, "Window and System Tray"),
        Row("Minimize to the System Tray Hides the window."),
        Line,
        Row("Close to the System Tray Keeps running."),
        Line,
        Row("Remember the Window Size"),
    ];

    [Fact]
    public void Only_matching_settings_stay_with_their_card_title()
    {
        var v = SettingsPageFilter.Card("close", "General", "Window and System Tray", Tray);
        Assert.True(v.Shown);
        Assert.Equal([true, false, false, true, false, false], v.Parts);
    }

    [Fact]
    public void Similar_settings_show_on_the_page_but_a_related_card_title_keeps_nothing()
    {
        // "notification area" is related to "tray": each setting with "System Tray" in its own words shows...
        var v = SettingsPageFilter.Card("notification area", "General", "Window", Tray, related: true);
        Assert.Equal([true, true, true, true, false, false], v.Parts);
        // ...but a card titled with a related word doesn't keep its other settings.
        v = SettingsPageFilter.Card("notification area", "General", "Window and System Tray", Tray, related: true);
        Assert.False(v.Parts[5]);
    }

    [Fact]
    public void A_line_stays_only_between_two_shown_settings()
    {
        var v = SettingsPageFilter.Card("system tray minimize", "General", "Window", Tray);
        Assert.Equal([true, true, false, false, false, false], v.Parts);
        v = SettingsPageFilter.Card("the", "General", "Window", Tray);
        Assert.Equal([true, true, true, true, true, true], v.Parts);
        v = SettingsPageFilter.Card("tray", "General", "Window", Tray);
        Assert.Equal([true, true, true, true, false, false], v.Parts);
    }

    [Fact]
    public void Lines_left_side_by_side_become_one()
    {
        SettingsCardPart[] parts = [new(SettingsPart.Header, "Card"), Row("alpha"), Line, Row("beta"), Line, Row("alpha two")];
        Assert.Equal([true, true, true, false, false, true], SettingsPageFilter.Card("alpha", "", "Card", parts).Parts);
    }

    [Fact]
    public void A_card_or_page_name_that_matches_keeps_everything()
    {
        Assert.DoesNotContain(false, SettingsPageFilter.Card("tray", "General", "Window and System Tray", Tray).Parts);
        Assert.DoesNotContain(false, SettingsPageFilter.Card("general", "General", "Window", Tray).Parts);
        Assert.False(SettingsPageFilter.Card("", "General", "Window", Tray).HidesAnything);
    }

    [Fact]
    public void A_card_with_nothing_that_matches_is_hidden()
    {
        var v = SettingsPageFilter.Card("accent", "General", "Window", Tray);
        Assert.False(v.Shown);
        Assert.DoesNotContain(true, v.Parts);
    }

    [Fact]
    public void Lists_are_filtered_one_entry_at_a_time_and_keep_their_heading_and_help()
    {
        SettingsCardPart[] parts =
        [
            new(SettingsPart.Header, "Commands"),
            new(SettingsPart.Text, "Run these in Command Prompt."),
            new(SettingsPart.List, "", ["/clean Cleans", "/scan Looks only"]),
            Line,
            new(SettingsPart.Heading, "Tools"),
            new(SettingsPart.Text, "Every tool opens with its key."),
            new(SettingsPart.List, "", ["/wiper Drive Wiper", "/dupes Duplicate Finder"]),
        ];
        var v = SettingsPageFilter.Card("wiper", "Command Line", "Commands", parts);
        Assert.Equal([true, false, false, false, true, true, true], v.Parts);
        Assert.Equal([false, false], v.Entries[2]);
        Assert.Equal([true, false], v.Entries[6]);

        // The small heading matches: its whole group stays.
        v = SettingsPageFilter.Card("tools", "Command Line", "Commands", parts);
        Assert.Equal([true, true], v.Entries[6]);
        Assert.False(v.Parts[2]);
    }
}

public class SettingsFinderTests
{
    private static readonly SettingEntry Dark = new("appearance", "Appearance", "Light or Dark", "Light or Dark", "Follow Windows, or always light or dark.");
    private static readonly SettingEntry Tray = new("general", "General", "Window and System Tray", "Close to System Tray", "The close button hides Kodiak Cleaner.");
    private static readonly SettingEntry Size = new("appearance", "Appearance", "Text Size", "Text Size", "Makes every word bigger or smaller.");
    private static readonly SettingEntry Every = new("general", "General", "Reports", "Keep Reports and Logs For", "Older ones are deleted every time Kodiak Cleaner starts, after each cleaning and at night when it is open long enough.");
    private static readonly SettingEntry[] All = [Dark, Tray, Size, Every];
    private static readonly Dictionary<string, int> None = new();

    [Fact]
    public void Exact_matches_come_first_and_related_words_find_similar_settings()
    {
        var r = SettingsFinder.Find("dark", All, [], None, new());
        Assert.Equal([Dark], r.Matches);
        r = SettingsFinder.Find("night", All, [], None, new());
        Assert.DoesNotContain(Dark, r.Matches);
        Assert.Contains(Dark, r.Similar);
        Assert.Equal([Tray], SettingsFinder.Find("notification area", All, [], None, new()).Similar);
        Assert.DoesNotContain("notify", SettingsRelated.For("notification area"));
        Assert.Equal([Size], SettingsFinder.Find("zoom", All, [], None, new()).Similar);
    }

    [Fact]
    public void Related_words_in_long_help_text_dont_count()
    {
        // "night" is in Every's help text (an exact match), but "hourly" (related to "every") must not pull it in.
        Assert.DoesNotContain(Every, SettingsFinder.Find("hourly", All, [], None, new()).Similar);
    }

    [Fact]
    public void Cards_without_settings_are_only_similar_by_their_name()
    {
        var free = new SettingEntry("supporter", "Supporter", "Free", "Free", "Honey theme in light and dark.", HelpOnly: true);
        Assert.DoesNotContain(free, SettingsFinder.Find("night mode", [Dark, free], [], None, new()).Similar);
        Assert.Contains(free, SettingsFinder.Find("dark", [Dark, free], [], None, new()).Matches);
    }

    [Fact]
    public void Exact_terms_only_turns_similar_off()
    {
        var r = SettingsFinder.Find("night", All, [], None, new(ShowSimilar: false));
        Assert.DoesNotContain(Dark, r.Similar);
        Assert.DoesNotContain(Dark, r.Matches);
    }

    [Fact]
    public void Recent_and_most_changed_have_their_own_sections_and_can_be_turned_off()
    {
        var changed = new Dictionary<string, int> { [Tray.Key] = 5, [Size.Key] = 1 };
        var r = SettingsFinder.Find("", All, [Dark.Key], changed, new());
        Assert.Equal([Dark], r.Recent);
        Assert.Equal([Tray], r.MostChanged); // changed once isn't "often"
        Assert.Empty(r.Matches);
        r = SettingsFinder.Find("", All, [Dark.Key], changed, new(ShowRecent: false, ShowMostChanged: false));
        Assert.True(r.IsEmpty);
        // While typing they keep only what matches, and a setting shows in one section only.
        r = SettingsFinder.Find("tray", All, [Tray.Key], changed, new());
        Assert.Equal([Tray], r.Recent);
        Assert.Empty(r.MostChanged);
        Assert.Empty(r.Matches);
    }

    [Fact]
    public void Recent_shows_only_the_two_newest_settings()
    {
        var recent = new[] { Dark.Key, Tray.Key, Size.Key }.Aggregate(new List<string>(), SettingsUsage.AddRecent);
        Assert.Equal(2, SettingsUsage.RecentMax);
        Assert.Equal([Size.Key, Tray.Key], recent);
        Assert.Equal([Size, Tray], SettingsFinder.Find("", All, [Size.Key, Tray.Key, Dark.Key], new Dictionary<string, int>(), new()).Recent);
        Assert.Equal(2, SettingsUsage.ParseRecent("a|1;b|2;c|3").Count); // older files with more keep the newest two
    }

    [Fact]
    public void Usage_round_trips_through_the_settings_file()
    {
        var recent = SettingsUsage.AddRecent(SettingsUsage.AddRecent([], "a|One"), "b|Two");
        Assert.Equal(["b|Two", "a|One"], SettingsUsage.ParseRecent(SettingsUsage.FormatRecent(recent)));
        var counts = new Dictionary<string, int> { ["a|One"] = 3, ["b|Two = x"] = 1 };
        Assert.Equal(counts, SettingsUsage.ParseCounts(SettingsUsage.FormatCounts(counts)));
        Assert.Equal(SettingsUsage.RecentMax, Enumerable.Range(0, 20).Aggregate(new List<string>(), (l, i) => SettingsUsage.AddRecent(l, "p|" + i)).Count);
    }
}

public class ProgressClockTests
{
    private static readonly DateTime T0 = new(2026, 10, 23, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Elapsed_and_remaining_read_plainly()
    {
        Assert.Equal("0:42", KodiakCleaner.Core.Util.ProgressClock.FormatElapsed(TimeSpan.FromSeconds(42)));
        Assert.Equal("12:05", KodiakCleaner.Core.Util.ProgressClock.FormatElapsed(TimeSpan.FromSeconds(725)));
        Assert.Equal("1:02:03", KodiakCleaner.Core.Util.ProgressClock.FormatElapsed(new TimeSpan(1, 2, 3)));
        Assert.Equal("almost done", KodiakCleaner.Core.Util.ProgressClock.FormatRemaining(TimeSpan.FromSeconds(3)));
        Assert.Equal("less than a minute left", KodiakCleaner.Core.Util.ProgressClock.FormatRemaining(TimeSpan.FromSeconds(40)));
        Assert.Equal("about 3 min left", KodiakCleaner.Core.Util.ProgressClock.FormatRemaining(TimeSpan.FromSeconds(150)));
        Assert.Equal("about 1 h 20 min left", KodiakCleaner.Core.Util.ProgressClock.FormatRemaining(TimeSpan.FromMinutes(80)));
        Assert.Equal("about 2 h left", KodiakCleaner.Core.Util.ProgressClock.FormatRemaining(TimeSpan.FromMinutes(120)));
    }

    [Fact]
    public void Time_left_waits_for_enough_progress_then_counts_down()
    {
        var c = new KodiakCleaner.Core.Util.ProgressClock(T0);
        Assert.Equal("0:00 elapsed", c.Text(T0));
        c.Report(0, T0);
        c.Report(1, T0.AddSeconds(10));
        Assert.Null(c.Remaining(T0.AddSeconds(10))); // 1% isn't enough to go on
        Assert.Equal("0:10 elapsed · working out the time left", c.Text(T0.AddSeconds(10)));
        c.Report(25, T0.AddSeconds(60));
        Assert.Equal(TimeSpan.FromSeconds(180), c.Remaining(T0.AddSeconds(60)));
        Assert.Equal(TimeSpan.FromSeconds(170), c.Remaining(T0.AddSeconds(70)));
        Assert.Equal("1:10 elapsed · about 3 min left (rough guess)", c.Text(T0.AddSeconds(70), rough: true));
    }

    [Fact]
    public void A_new_stage_starts_the_speed_over()
    {
        var c = new KodiakCleaner.Core.Util.ProgressClock(T0);
        c.Report(50, T0.AddSeconds(100));
        c.Report(5, T0.AddSeconds(120)); // the next stage starts again near 0
        Assert.Null(c.Remaining(T0.AddSeconds(120)));
        c.Report(55, T0.AddSeconds(140));
        Assert.Equal(TimeSpan.FromSeconds(18), c.Remaining(T0.AddSeconds(140)));
        c.Report(null, T0.AddSeconds(150));
        Assert.Equal("2:30 elapsed", c.Text(T0.AddSeconds(150)));
    }

    [Fact]
    public void A_stalled_percentage_makes_the_estimate_grow_instead_of_sitting_at_zero()
    {
        var c = new KodiakCleaner.Core.Util.ProgressClock(T0);
        c.Report(0, T0);
        c.Report(50, T0.AddSeconds(60)); // 60 s left by that speed
        Assert.Equal(TimeSpan.FromSeconds(120), c.Remaining(T0.AddSeconds(120))); // still 50% a minute later: 2 min left by the slower speed
    }
}
