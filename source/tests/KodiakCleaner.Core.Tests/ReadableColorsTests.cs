using System.Text.RegularExpressions;
using KodiakCleaner.Core.Appearance;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>WCAG 2.1 AA audit (Ted 2026-12-22): text reads 4.5:1 on every ground it sits on, selected and hovered rows included, in
/// every scheme, mode, accent and Night Light level; labels on the Success fill read 4.5:1 too.</summary>
public class ReadableColorsTests
{
    private static readonly string[] Themes = Directory.GetFiles(Path.Combine(Repo.Root, "src", "KodiakCleaner.App", "Themes"), "*.xaml")
        .Select(Path.GetFileNameWithoutExtension).Where(n => Regex.IsMatch(n!, "(Light|Medium|Dark)$")).Select(n => n!).ToArray();

    private static Dictionary<string, string> Colors(string theme) =>
        Regex.Matches(Repo.Read("src", "KodiakCleaner.App", "Themes", theme + ".xaml"), @"<SolidColorBrush x:Key=""(\w+)"" Color=""(#\w+)""")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.ToUpperInvariant());

    private static readonly string?[] Accents = new string?[] { null }
        .Concat(AccentShades.Swatches.Select(s => s.Hex)).Concat(new[] { "#FFFF00", "#00FFFF", "#F0F0F0", "#101010", "#FF00FF" }).ToArray();

    /// <summary>What ThemeManager.Apply does before the window style: the accent (as AccentColors.ApplyTo), Night Light, then the fit.</summary>
    private static Dictionary<string, string> Applied(string theme, string? accent, int nightLight)
    {
        var c = Colors(theme);
        bool dark = !theme.EndsWith("Light");
        if (accent != null)
        {
            var set = AccentShades.For(accent, new AccentGround(c["Bg"], c["Surface"], c["SurfaceAlt"], dark));
            var oldTint = c["AccentTint"];
            c["Accent"] = c["ToggleOn"] = c["FocusRing"] = set.Accent;
            c["AccentText"] = c["Link"] = set.AccentText;
            c["Primary"] = set.Primary; c["OnPrimary"] = set.OnPrimary; c["AccentTint"] = set.Tint;
            if (c["RowHover"] == oldTint) c["RowHover"] = set.Tint;
        }
        if (nightLight > 0) c = NightLight.Apply(c, nightLight);
        foreach (var (k, v) in ReadableColors.Fit(c, dark)) c[k] = v;
        return c;
    }

    [Fact]
    public void Text_reads_on_selected_and_hovered_rows_in_every_scheme_accent_and_night_light()
    {
        var bad = new List<string>();
        foreach (var theme in Themes)
            foreach (var accent in Accents)
                foreach (var level in new[] { 0, 1, 2, 3 })
                {
                    var c = Applied(theme, accent, level);
                    string Solid(string k) => WindowLooks.Over(c[k], c["Surface"]);
                    foreach (var text in ReadableColors.TextKeys)
                        foreach (var ground in ReadableColors.GroundKeys)
                            if (AccentShades.Contrast(c[text], Solid(ground)) < 4.5)
                                bad.Add($"{theme} {accent ?? "own"} night {level}: {text} on {ground} {AccentShades.Contrast(c[text], Solid(ground)):0.00}");
                    if (AccentShades.Contrast(c["WarnText"], c["WarnBg"]) < 4.5) bad.Add($"{theme} {accent ?? "own"} night {level}: WarnText on WarnBg");
                    if (AccentShades.Contrast(c["OnPrimary"], c["Primary"]) < 4.5) bad.Add($"{theme} {accent ?? "own"} night {level}: button label");
                    if (AccentShades.Contrast(c["DangerFg"], c["DangerBg"]) < 4.5) bad.Add($"{theme} {accent ?? "own"} night {level}: danger button label");
                    if (AccentShades.Contrast(c["OnSuccess"], c["Success"]) < 4.5) bad.Add($"{theme} {accent ?? "own"} night {level}: Healthy chip");
                    if (AccentShades.Contrast(c["Success"], c["Surface"]) < 3) bad.Add($"{theme} {accent ?? "own"} night {level}: tick box on a card");
                }
        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(40)) + $"\n({bad.Count} in all)");
    }

    [Fact]
    public void A_color_that_already_reads_is_kept_exactly()
    {
        // Honey light with its own accent passes everywhere but the Healthy chip, so only Success moves.
        var c = Colors("HoneyLight");
        Assert.Equal(new[] { "Success" }, ReadableColors.Fit(c, dark: false).Keys.ToArray());
        Assert.Empty(ReadableColors.Fit(Colors("LagoonDark"), dark: true));
    }

    [Fact]
    public void The_theme_manager_runs_the_fit_after_the_accent_and_night_light()
    {
        var apply = Repo.Read("src", "KodiakCleaner.App", "ThemeManager.cs");
        int warm = apply.IndexOf("WarmColors(theme, s.NightLightWarmth)", StringComparison.Ordinal);
        int fit = apply.IndexOf("KeepTextReadable(theme);", StringComparison.Ordinal);
        int look = apply.IndexOf("ApplyWindowLook(theme);", StringComparison.Ordinal);
        Assert.True(warm > 0 && fit > warm && look > fit);
    }
}
