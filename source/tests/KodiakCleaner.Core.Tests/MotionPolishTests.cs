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

        // The update button's turning, sweep and (while an update downloads, Ted 2026-12-10) dropping arrow are its only repeating
        // motion, started and removed in one place.
        var button = Repo.Read("src", "KodiakCleaner.App", "Views", "UpdateButton.cs");
        var loop = Regex.Match(button, @"private void Loop\(\)(.|\n)*?\n    }").Value;
        int Helper(string name) => Regex.Matches(Regex.Match(button, $@"private static DoubleAnimationUsingKeyFrames {name}\(\)(.|\n)*?\n    }}").Value, "RepeatBehavior.Forever").Count;
        Assert.Equal(Regex.Matches(button, "RepeatBehavior.Forever").Count, Regex.Matches(loop, "RepeatBehavior.Forever").Count + Helper("Fade") + Helper("Blink"));
        Assert.Contains("bool on = IsLoaded && IsVisible && Motion.Instance.Enabled;", loop);
        Assert.Contains("on && Phase == UpdatePhase.Checking", loop);
        Assert.Contains("on && Phase == UpdatePhase.Downloading", loop);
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

    private static IEnumerable<string> CsFiles() =>
        Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                        && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));

    [Fact]
    public void NothingBounces()
    {
        // Ted, 2026-12-07: the highlight "bounces up instead of transitioning smoothly". Every motion eases out without overshoot.
        foreach (var f in CsFiles().Concat(XamlFiles()))
            Assert.False(Regex.IsMatch(Read(f), @"\b(BackEase|ElasticEase|BounceEase)\b"), $"{Path.GetFileName(f)}: overshooting easing");
        var fx = Read(Repo.File("src", "KodiakCleaner.App", "Views", "MotionFx.cs"));
        Assert.Contains("RadioLeft", fx);          // the old highlight fades out ...
        Assert.Contains("TranslatePoint", fx);     // ... and the accent bar glides over from it
        Assert.Contains("x:Name=\"Hl\"", Read(Repo.File("src", "KodiakCleaner.App", "Themes", "Controls.xaml")));
    }

    [Fact]
    public void DeletingUsesTheOneDangerPrompt()
    {
        // Ted, 2026-12-07: "the same warning prompt or banner throughout". A Yes/No that deletes, removes, erases, uninstalls or
        // forgets goes through Dialogs.Delete, which ends with DangerText.Standard.
        var words = new Regex(@"\b(Delete|Remove|Uninstall|Forget|erased|Recycle Bin\?)", RegexOptions.IgnoreCase);
        var allowed = new[] { "Restart in Safe Mode", "Overwrite the", "Turn off Clean When Windows Starts" };
        foreach (var f in CsFiles())
            foreach (Match m in Regex.Matches(Read(f), @"Dialogs\.(Confirm|Warn)\((?:[^;]|\n){0,300}"))
                if (words.IsMatch(m.Value[..Math.Min(m.Value.Length, 160)]) && !allowed.Any(a => m.Value.Contains(a)))
                    Assert.Fail($"{Path.GetFileName(f)}: delete prompt not using Dialogs.Delete: {m.Value[..Math.Min(100, m.Value.Length)]}");
        var dialogs = Read(Repo.File("src", "KodiakCleaner.App", "MessageWindow.xaml.cs"));
        Assert.Contains("DangerText.Standard", dialogs);
    }

    [Fact]
    public void DangerBannersShareOneLook()
    {
        // In-page warnings about erasing or deleting use the DangerBanner style, never a hand-made red box.
        foreach (var f in XamlFiles().Where(f => !f.EndsWith("Controls.xaml")))
            foreach (Match m in Regex.Matches(Read(f), @"<Border\b[^>]*BorderBrush=""\{DynamicResource Danger\}""[^>]*>", RegexOptions.Singleline))
                Assert.True(m.Value.Contains("RadiusCard") || m.Value.Contains("ListCard"),
                    $"{Path.GetFileName(f)}: hand-made danger box; use Style=DangerBanner");
        Assert.Contains("DangerText.Standard", Read(Repo.File("src", "KodiakCleaner.App", "Themes", "Controls.xaml")));
    }

    [Fact]
    public void StrongDangerWarningsStartOn()
    {
        var settings = Read(Repo.File("src", "KodiakCleaner.App", "Settings.cs"));
        Assert.Contains("public bool StrongDangerCues { get; set; } = true;", settings);
        Assert.Contains("DangerOnSince", settings);
    }
}
