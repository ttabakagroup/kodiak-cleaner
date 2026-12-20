using System.Text.RegularExpressions;
using KodiakCleaner.Core.Appearance;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Liquid Glass Accent (Ted, 2026-12-20): glass buttons, switches, chips and card edges in any accent color, still readable.</summary>
public class LiquidAccentTests
{
    private static readonly string[] Themes = Directory.GetFiles(Path.Combine(Repo.Root, "src", "KodiakCleaner.App", "Themes"), "*.xaml")
        .Select(Path.GetFileNameWithoutExtension).Where(n => Regex.IsMatch(n!, "(Light|Medium|Dark)$")).Select(n => n!).ToArray();

    private static Dictionary<string, string> Colors(string theme) =>
        Regex.Matches(Repo.Read("src", "KodiakCleaner.App", "Themes", theme + ".xaml"), @"<SolidColorBrush x:Key=""(\w+)"" Color=""(#\w+)""")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.ToUpperInvariant());

    // The scheme's own accent, every swatch, and the hardest colors someone could pick with the +.
    private static readonly string?[] Accents = new string?[] { null }
        .Concat(AccentShades.Swatches.Select(s => s.Hex)).Concat(new[] { "#FFFF00", "#00FFFF", "#F0F0F0", "#101010", "#FF00FF" }).ToArray();

    private static IEnumerable<(string Theme, string? Accent, Dictionary<string, string> Colors, bool Dark)> Cases()
    {
        foreach (var theme in Themes)
            foreach (var accent in Accents)
            {
                var c = Colors(theme);
                bool dark = !theme.EndsWith("Light");
                if (accent != null)
                {
                    var set = AccentShades.For(accent, new AccentGround(c["Bg"], c["Surface"], c["SurfaceAlt"], dark));
                    c["Accent"] = set.Accent; c["ToggleOn"] = set.Accent; c["Primary"] = set.Primary; c["OnPrimary"] = set.OnPrimary;
                }
                yield return (theme, accent, c, dark);
            }
    }

    private static void Readable(string fg, LookFill fill, string[] grounds, double need, string what)
    {
        foreach (var (hex, _) in fill.Stops)
            foreach (var g in grounds)
                Assert.True(NightLight.Contrast(fg, WindowLooks.Over(hex, g)) >= need, $"{what}: {fg} on {hex} over {g}");
    }

    [Fact]
    public void Text_and_knobs_stay_readable_on_the_glass_in_every_scheme_mode_and_color()
    {
        Assert.Equal(12, Themes.Length);
        foreach (var (theme, accent, c, dark) in Cases())
        {
            var paint = LiquidAccent.Paint(c, dark);
            var grounds = new[] { c["Surface"], c["Bg"] };
            string where = $"{theme} {accent ?? "own"}";
            Readable(c["OnPrimary"], paint["PrimaryFill"], grounds, 4.5, where + " filled button");
            Readable(c["Text"], paint["ButtonFill"], grounds, 4.5, where + " plain button");
            Readable(c["Text"], paint["SegmentOnFill"], grounds, 4.5, where + " picked segment");
            Readable(c.TryGetValue("ChipText", out var chip) ? chip : c["Text"], paint["ChipFill"], grounds, 4.5, where + " chip");
            foreach (var (knob, _) in paint["KnobOn"].Stops)
                Readable(knob, paint["ToggleOnFill"], grounds, 3, where + " switch knob");
        }
    }

    [Fact]
    public void Every_glass_key_has_a_solid_color_for_when_the_switch_is_off()
    {
        var c = Colors("HoneyLight");
        var paint = LiquidAccent.Paint(c, false);
        foreach (var (key, off) in LiquidAccent.Keys)
        {
            Assert.True(paint.ContainsKey(key), key);
            Assert.True(c.ContainsKey(off), off);
        }
        var controls = Repo.Read("src", "KodiakCleaner.App", "Themes", "Controls.xaml");
        foreach (var key in new[] { "PrimaryFill", "PrimaryEdge", "ButtonFill", "ButtonEdge", "ToggleOnFill", "KnobOn", "ChipFill", "SegmentOnFill" })
            Assert.Contains($"{{DynamicResource {key}}}", controls);
    }

    [Fact]
    public void The_glass_is_see_through_and_pearly()
    {
        var paint = LiquidAccent.Paint(Colors("HoneyLight"), false);
        Assert.All(paint["PrimaryFill"].Stops, s => Assert.Equal(9, s.Hex.Length)); // #AARRGGBB: see-through
        Assert.All(paint["ButtonFill"].Stops, s => Assert.True(Convert.ToInt32(s.Hex[1..3], 16) < 255));
        Assert.True(paint["KnobOn"].Stops.Count > 2);
        Assert.False(LiquidAccent.CardEdge(Colors("HoneyLight"), false).IsSolid);
    }

    [Fact]
    public void The_switch_sits_under_the_accent_swatches_on_all_three()
    {
        var settings = Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml");
        Assert.Contains("IsChecked=\"{Binding LiquidAccent}\" AutomationProperties.Name=\"Liquid Glass Accent\"", settings);
        Assert.True(settings.IndexOf("Liquid Glass Accent") < settings.IndexOf("Text=\"Color Scheme\""));
    }
}
