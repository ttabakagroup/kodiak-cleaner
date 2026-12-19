using System.Text.RegularExpressions;
using KodiakCleaner.Core.Appearance;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Night Light (Ted, 2026-12-19): a blue-light filter over every scheme and mode that keeps text readable.</summary>
public class NightLightTests
{
    private static readonly string[] Themes = Directory.GetFiles(Path.Combine(Repo.Root, "src", "KodiakCleaner.App", "Themes"), "*.xaml")
        .Select(Path.GetFileNameWithoutExtension).Where(n => Regex.IsMatch(n!, "(Light|Medium|Dark)$")).Select(n => n!).ToArray();

    private static Dictionary<string, string> Colors(string theme) =>
        Regex.Matches(Repo.Read("src", "KodiakCleaner.App", "Themes", theme + ".xaml"), @"<SolidColorBrush x:Key=""(\w+)"" Color=""(#\w+)""")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.ToUpperInvariant());

    private static (int R, int G, int B) Rgb(string hex)
    {
        var h = hex.TrimStart('#');
        if (h.Length == 8) h = h[2..];
        return (Convert.ToInt32(h[..2], 16), Convert.ToInt32(h[2..4], 16), Convert.ToInt32(h[4..6], 16));
    }

    [Fact]
    public void Every_scheme_and_mode_loses_blue_and_stays_readable()
    {
        Assert.Equal(12, Themes.Length);
        foreach (var theme in Themes)
            foreach (var (level, _) in NightLight.Levels)
            {
                var before = Colors(theme);
                var after = NightLight.Apply(before, level);
                foreach (var (fg, bg, need) in NightLight.Pairs)
                {
                    if (!before.ContainsKey(fg) || !before.ContainsKey(bg)) continue;
                    double target = Math.Min(need, NightLight.Contrast(before[fg], before[bg]));
                    Assert.True(NightLight.Contrast(after[fg], after[bg]) >= target - 0.01, $"{theme} level {level}: {fg} on {bg}");
                }
                foreach (var (key, hex) in before)
                {
                    var (r0, _, b0) = Rgb(hex);
                    var (r1, _, b1) = Rgb(after[key]);
                    if (r0 < 24 || b0 < 24) continue; // too dark to judge by rounding
                    Assert.True((double)b1 / Math.Max(1, r1) < (double)b0 / r0 + 0.01, $"{theme} level {level}: {key} {hex} -> {after[key]} kept its blue");
                }
            }
    }

    [Fact]
    public void Warmer_levels_take_off_more_blue_and_alpha_is_kept()
    {
        Assert.Equal("#FFEDD4", NightLight.Warm("#FFFFFF", 1));
        Assert.True(Rgb(NightLight.Warm("#FFFFFF", 3)).B < Rgb(NightLight.Warm("#FFFFFF", 2)).B);
        Assert.StartsWith("#29", NightLight.Warm("#29D9A441", 2));
        Assert.Equal("#000000", NightLight.Warm("#000000", 3));
    }

    [Fact]
    public void Only_at_night_follows_the_hours_across_midnight()
    {
        var day = new DateTime(2026, 12, 19);
        Assert.False(NightLight.IsOn(false, false, 21, 7, day.AddHours(22)));
        Assert.True(NightLight.IsOn(true, false, 21, 7, day.AddHours(12)));
        Assert.True(NightLight.IsOn(true, true, 21, 7, day.AddHours(22)));
        Assert.True(NightLight.IsOn(true, true, 21, 7, day.AddHours(3)));
        Assert.False(NightLight.IsOn(true, true, 21, 7, day.AddHours(7)));
        Assert.False(NightLight.IsOn(true, true, 21, 7, day.AddHours(12)));
        Assert.Equal(day.AddHours(21), NightLight.NextChange(21, 7, day.AddHours(12)));
        Assert.Equal(day.AddDays(1).AddHours(7), NightLight.NextChange(21, 7, day.AddHours(22)));
    }

    [Fact]
    public void Title_bar_is_a_step_darker_than_the_page()
    {
        Assert.Equal("#EDEDED", TitleBar.Shade("#FFFFFF", dark: false));
        Assert.Equal("#2E2F33", TitleBar.Shade("#1C1D21", dark: true));
        foreach (var theme in Themes)
        {
            var c = Colors(theme);
            var shade = TitleBar.Shade(c["Bg"], !theme.EndsWith("Light"));
            Assert.True(NightLight.Contrast(c["Text"], shade) >= 4.5, $"{theme} title text");
            Assert.True(NightLight.Contrast(c["Bg"], shade) > 1.1, $"{theme} title bar too close to the page");
        }
    }
}
