using System.Text.RegularExpressions;
using KodiakCleaner.Core.Appearance;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Window Style (Ted, 2026-12-19, from Kodiak Snap): Solid, Gradient and three glass styles that keep text readable.</summary>
public class WindowLookTests
{
    private static readonly string[] Themes = Directory.GetFiles(Path.Combine(Repo.Root, "src", "KodiakCleaner.App", "Themes"), "*.xaml")
        .Select(Path.GetFileNameWithoutExtension).Where(n => Regex.IsMatch(n!, "(Light|Medium|Dark)$")).Select(n => n!).ToArray();

    private static Dictionary<string, string> Colors(string theme) =>
        Regex.Matches(Repo.Read("src", "KodiakCleaner.App", "Themes", theme + ".xaml"), @"<SolidColorBrush x:Key=""(\w+)"" Color=""(#\w+)""")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.ToUpperInvariant());

    // The system backdrop behind a glass window: Windows' Mica and Acrylic (and macOS's materials) follow the light or dark mode,
    // so a light window sits on a light-grey backdrop and a dark (or Medium) one on a dark-grey one. The extremes checked here are
    // a little past what Windows draws.
    private static readonly string[] LightBackdrops = WindowLooks.LightBackdrops, DarkBackdrops = WindowLooks.DarkBackdrops;

    [Fact]
    public void Every_style_keeps_text_readable_in_every_scheme_and_mode()
    {
        Assert.Equal(12, Themes.Length);
        foreach (var theme in Themes)
        {
            var c = Colors(theme);
            bool light = theme.EndsWith("Light");
            foreach (var (look, _, _) in WindowLooks.All)
            {
                var paint = WindowLooks.Paint(look, c);
                foreach (var backdrop in WindowLooks.IsGlass(look) ? light ? LightBackdrops : DarkBackdrops : new[] { "#808080" })
                    foreach (var (part, fill) in new[] { ("window", paint.Window), ("sidebar", paint.Sidebar), ("card", paint.Card),
                                                                 ("pointer light", KodiakCleaner.Core.Appearance.LookFill.Solid(paint.PointerLightHex ?? paint.Card.Stops[0].Hex)) })
                        foreach (var (hex, _) in fill.Stops)
                        {
                            var seen = WindowLooks.Over(hex, backdrop);
                            foreach (var text in new[] { "Text", "Muted" })
                                Assert.True(NightLight.Contrast(c[text], seen) >= 4.5,
                                    $"{theme} {look}: {text} on {part} {hex} over {backdrop} = {NightLight.Contrast(c[text], seen):0.00}");
                        }
            }
        }
    }

    [Fact]
    public void Solid_is_the_theme_itself_and_glass_needs_supporter_and_a_system_that_draws_it()
    {
        var c = Colors("HoneyLight");
        var solid = WindowLooks.Paint(WindowLook.Solid, c);
        Assert.Equal(c["Bg"], solid.Window.Stops.Single().Hex);
        Assert.Equal(c["Surface"], solid.Card.Stops.Single().Hex);
        Assert.Null(solid.RadiusCard);

        Assert.Equal(WindowLook.Gradient, WindowLooks.Effective(WindowLook.Gradient, supporter: false, glassAvailable: false));
        Assert.Equal(WindowLook.Solid, WindowLooks.Effective(WindowLook.Glass, supporter: false, glassAvailable: true));
        Assert.Equal(WindowLook.Gradient, WindowLooks.Effective(WindowLook.GradientGlass, supporter: true, glassAvailable: false));
        Assert.Equal(WindowLook.Solid, WindowLooks.Effective(WindowLook.LiquidGlass, supporter: true, glassAvailable: false));
        Assert.Equal(WindowLook.LiquidGlass, WindowLooks.Effective(WindowLook.LiquidGlass, supporter: true, glassAvailable: true));

        Assert.True(WindowLooks.Paint(WindowLook.Glass, c).Window.Stops.All(s => s.Hex.Length == 9), "glass fills are see-through");
        Assert.True(WindowLooks.Paint(WindowLook.Gradient, c).Window.Stops.All(s => s.Hex.Length == 7), "Gradient stays opaque");
        var liquid = WindowLooks.Paint(WindowLook.LiquidGlass, c);
        Assert.Equal(30, liquid.RadiusCard);
        Assert.True(liquid.PointerLight);

        Assert.Equal(WindowLook.GradientGlass, WindowLooks.Parse("gradient-glass"));
        Assert.Equal(WindowLook.LiquidGlass, WindowLooks.Parse("LiquidGlass"));
        Assert.Equal(WindowLook.Solid, WindowLooks.Parse("nonsense"));
        Assert.Equal(new[] { "Solid", "Gradient", "Glass", "Gradient Glass", "Liquid Glass" }, WindowLooks.All.Select(l => l.Name));
    }

    [Fact]
    public void Windows_card_sidebar_and_window_use_the_style_brushes()
    {
        var controls = Repo.Read("src", "KodiakCleaner.App", "Themes", "Controls.xaml");
        Assert.Matches(@"x:Key=""Card""[^>]*>\s*<Setter Property=""Background"" Value=""\{DynamicResource CardBg\}""", controls);
        var main = Repo.Read("src", "KodiakCleaner.App", "MainWindow.xaml");
        Assert.Contains(@"Background=""{DynamicResource WindowBg}""", main);
        Assert.Contains(@"Background=""{DynamicResource SidebarBg}""", main);
        var settings = Repo.Read("src", "KodiakCleaner.App", "Views", "SettingsView.xaml");
        Assert.Contains(@"Text=""Window Style""", settings);
        Assert.Contains(@"Text=""Glass Backdrop""", settings);
    }
}
