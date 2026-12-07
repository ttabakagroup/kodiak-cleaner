using System.Text.RegularExpressions;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Animation polish and the theming audit (Ted, 2026-12-06): motion never moves the layout or keeps running when idle, and every
/// tool uses the same controls and sizes ("everything stays in its own place").
/// </summary>
public class MotionPolishTests
{
    private static IEnumerable<string> XamlFiles() =>
        Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                        && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));

    private static string Read(string f) => File.ReadAllText(f);

    [Fact]
    public void BusyBarsKeepTheirSpace()
    {
        // A busy bar that is Collapsed while idle pushes the table down when work starts; Hidden keeps its line.
        foreach (var f in XamlFiles())
            foreach (Match m in Regex.Matches(Read(f), @"<ProgressBar\b[^>]*>", RegexOptions.Singleline))
                Assert.False(m.Value.Contains("Converter={StaticResource BoolToVis}"),
                    $"{Path.GetFileName(f)}: a ProgressBar shown with BoolToVis jumps the layout; use BoolToVisHidden");
    }

    [Fact]
    public void ChoicesAreSegmentsOrCards()
    {
        // Round radio buttons looked off beside every other tool (Mass Rename, Duplicate Finder): one-of-several choices are
        // Segment, ChoiceCard, Swatch or the sidebar's NavButton.
        foreach (var f in XamlFiles())
            foreach (Match m in Regex.Matches(Read(f), @"<RadioButton\b[^>]*>", RegexOptions.Singleline))
                Assert.True(m.Value.Contains("Style="), $"{Path.GetFileName(f)}: plain RadioButton ({m.Value[..Math.Min(80, m.Value.Length)]})");
    }

    [Fact]
    public void FilledButtonsShareOneSize()
    {
        // Every AccentButton has the standard size; a tool's big start button uses StepButton (theming audit 2026-12-06).
        foreach (var f in XamlFiles())
            foreach (Match m in Regex.Matches(Read(f), @"<Button\b[^>]*Style=""\{StaticResource AccentButton\}""[^>]*>", RegexOptions.Singleline))
                foreach (var attr in new[] { " Padding=", " MinHeight=", " FontSize=" })
                    Assert.False(m.Value.Contains(attr), $"{Path.GetFileName(f)}: AccentButton sets{attr.TrimEnd('=')}; use the standard size or StepButton");
    }

    [Fact]
    public void TextSizesAreWholeNumbers()
    {
        foreach (var f in XamlFiles())
            Assert.DoesNotMatch(@"FontSize=""\d+\.\d+""", Read(f));
    }

    [Fact]
    public void MotionNeverRunsWhenOffOrForeverWhenIdle()
    {
        var fx = Repo.Read("src", "KodiakCleaner.App", "Views", "MotionFx.cs");
        // Every effect checks the Animations switch and Windows' Animation effects.
        Assert.True(Regex.Matches(fx, @"Motion\.Instance\.Enabled").Count >= 5);
        // One-off effects only: nothing here repeats.
        Assert.DoesNotContain("RepeatBehavior", fx);
        // Only opacity and render transforms: never width, height, margin or position in the layout.
        Assert.DoesNotMatch(@"(WidthProperty|HeightProperty|MarginProperty|LayoutTransform)", fx);

        // The update button's turning and sweep are its only repeating motion, started and removed in one place.
        var button = Repo.Read("src", "KodiakCleaner.App", "Views", "UpdateButton.cs");
        var loop = Regex.Match(button, @"private void Loop\(\)(.|\n)*?\n    }").Value;
        Assert.Equal(Regex.Matches(button, "RepeatBehavior.Forever").Count, Regex.Matches(loop, "RepeatBehavior.Forever").Count
            + Regex.Matches(Regex.Match(button, @"private static DoubleAnimationUsingKeyFrames Fade\(\)(.|\n)*?\n    }").Value, "RepeatBehavior.Forever").Count);
        Assert.Contains("Phase == UpdatePhase.Checking && IsLoaded && IsVisible && Motion.Instance.Enabled", loop);
    }

    [Fact]
    public void CheckForUpdatesAnimatesInPlace()
    {
        // About and Settings > Updates use the one update button with a fixed width and no busy bar under it.
        foreach (var view in new[] { "AboutPage.xaml", "SettingsView.xaml" })
        {
            var x = Repo.Read("src", "KodiakCleaner.App", "Views", view);
            Assert.Matches(@"<views:UpdateButton[^>]*Width=""\d+""", x);
            Assert.DoesNotContain("IsCheckingUpdates", x);
            Assert.DoesNotContain("CheckForUpdatesCommand", x);
        }
    }

    [Fact]
    public void PagesAnimateIn()
    {
        Assert.Contains("MotionFx.EnterPage", Repo.Read("src", "KodiakCleaner.App", "Views", "PageHost.cs"));
        Assert.Contains("MotionFx.Register()", Repo.Read("src", "KodiakCleaner.App", "App.xaml.cs"));
    }
}
