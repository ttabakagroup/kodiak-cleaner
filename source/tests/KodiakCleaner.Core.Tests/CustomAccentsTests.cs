using KodiakCleaner.Core.Appearance;

namespace KodiakCleaner.Core.Tests;

/// <summary>The + after the accent swatches (Ted, 2026-12-20): a swatch of any color, saved as #RRGGBB.</summary>
public class CustomAccentsTests
{
    [Theory]
    [InlineData("#0d9488", "#0D9488")]
    [InlineData(" 0D9488 ", "#0D9488")]
    [InlineData("#abc", "#AABBCC")]
    [InlineData("Blue", null)]
    [InlineData("#12345", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalize_reads_color_codes(string? text, string? expected) => Assert.Equal(expected, CustomAccents.Normalize(text));

    [Fact]
    public void Custom_colors_never_clash_with_swatch_names()
    {
        Assert.True(CustomAccents.IsCustom("#7C3AED"));
        foreach (var (name, _) in AccentShades.Swatches) Assert.False(CustomAccents.IsCustom(name));
        Assert.False(CustomAccents.IsCustom(""));
        Assert.False(CustomAccents.IsCustom("Windows"));
    }

    [Fact]
    public void Parse_drops_bad_entries_and_repeats_and_keeps_the_newest()
    {
        Assert.Equal(new[] { "#112233", "#AABBCC" }, CustomAccents.Parse("#112233, nonsense,#aabbcc,#112233"));
        var many = string.Join(",", Enumerable.Range(1, 12).Select(i => $"#0000{i:X2}"));
        var list = CustomAccents.Parse(many);
        Assert.Equal(CustomAccents.Max, list.Count);
        Assert.Equal("#00000C", list[^1]);
        Assert.Equal(list, CustomAccents.Parse(CustomAccents.Format(list)));
    }

    [Fact]
    public void Add_puts_a_color_at_the_end_once_and_drops_the_oldest_past_the_limit()
    {
        var list = new List<string>();
        Assert.Equal("#AABBCC", CustomAccents.Add(list, "aabbcc"));
        Assert.Equal("#AABBCC", CustomAccents.Add(list, "#AABBCC"));
        Assert.Single(list);
        Assert.Null(CustomAccents.Add(list, "not a color"));
        for (var i = 0; i < CustomAccents.Max; i++) CustomAccents.Add(list, $"#1000{i:X2}");
        Assert.Equal(CustomAccents.Max, list.Count);
        Assert.DoesNotContain("#AABBCC", list);
    }

    [Fact]
    public void Removing_the_color_in_use_goes_back_to_the_schemes_own_accent()
    {
        var list = new List<string> { "#112233", "#445566" };
        Assert.Equal("", CustomAccents.Remove(list, "#112233", "#112233"));
        Assert.Equal(new[] { "#445566" }, list);
        Assert.Equal("Teal", CustomAccents.Remove(list, "#445566", "Teal"));
        Assert.Empty(list);
    }

    [Theory]
    [InlineData("#0D9488")]
    [InlineData("#DB2777")]
    [InlineData("#808080")]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    public void Sliders_round_trip_a_color(string hex)
    {
        var (h, s, l) = CustomAccents.ToHsl(hex);
        var back = CustomAccents.FromHsl(h, s, l);
        static int[] Rgb(string x) => new[] { 1, 3, 5 }.Select(i => Convert.ToInt32(x.Substring(i, 2), 16)).ToArray();
        Assert.All(Rgb(hex).Zip(Rgb(back)), p => Assert.InRange(Math.Abs(p.First - p.Second), 0, 2));
    }

    [Theory]
    [InlineData("#FFFF00")]
    [InlineData("#F0F0F0")]
    [InlineData("#00FFFF")]
    [InlineData("#101010")]
    public void Any_picked_color_stays_readable_in_every_scheme(string hex)
    {
        foreach (var dark in new[] { false, true })
        {
            var ground = dark ? new AccentGround("#1E1815", "#2C2420", "#241D19", true) : new AccentGround("#F5EFE6", "#FFFFFF", "#FBF7F0", false);
            var set = AccentShades.For(hex, ground);
            Assert.True(AccentShades.Contrast(set.Primary, set.OnPrimary) >= 4.5, $"{hex} button label");
            Assert.True(AccentShades.Contrast(set.AccentText, ground.Surface) >= 4.5, $"{hex} link");
            Assert.True(AccentShades.Contrast(set.Accent, ground.Bg) >= 3, $"{hex} switch");
        }
    }

    [Fact]
    public void The_note_says_when_a_color_was_changed()
    {
        var light = new AccentGround("#F5EFE6", "#FFFFFF", "#FBF7F0", false);
        Assert.Equal("Used exactly as picked.", CustomAccents.AdjustNote("#2563EB", AccentShades.For("#2563EB", light)));
        Assert.StartsWith("Made a little darker", CustomAccents.AdjustNote("#FFFF00", AccentShades.For("#FFFF00", light)));
    }
}
