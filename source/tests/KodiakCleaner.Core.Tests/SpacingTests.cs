using System.Text.RegularExpressions;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Room between buttons (Ted, 2026-12-20: "add more negative space between buttons and similar elements ... no buttons overlap or
/// appear overly consolidated").
/// </summary>
public class SpacingTests
{
    private static IEnumerable<string> Xaml() =>
        Directory.GetFiles(Repo.File("src", "KodiakCleaner.App"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    [Fact]
    public void Wrapped_rows_leave_room()
    {
        // WPF's WrapPanel stacks wrapped rows with no gap, so a wrapped button sat right on the one above it.
        var bad = Xaml().Where(f => Regex.IsMatch(File.ReadAllText(f), "<WrapPanel\\b")).Select(Path.GetFileName).ToList();
        Assert.True(bad.Count == 0, "Use GapWrapPanel instead of WrapPanel in: " + string.Join(", ", bad));
        var code = Directory.GetFiles(Repo.File("src", "KodiakCleaner.App"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && Regex.IsMatch(File.ReadAllText(f), "new WrapPanel\\b"));
        Assert.Empty(code);
    }

    [Fact]
    public void Buttons_keep_twelve_apart()
    {
        var controls = File.ReadAllText(Repo.File("src", "KodiakCleaner.App", "Themes", "Controls.xaml"));
        var style = Regex.Match(controls, "<Style TargetType=\"Button\">[\\s\\S]*?</Style>").Value;
        Assert.Contains("<Setter Property=\"Margin\" Value=\"0,0,12,0\" />", style);
        var tight = new List<string>();
        foreach (var f in Xaml())
            foreach (Match m in Regex.Matches(File.ReadAllText(f), "<Button\\b[^>]*Margin=\"(\\d+,\\d+,[468],\\d+|[468],\\d+,\\d+,\\d+)\"[^>]*>"))
                if (!m.Value.Contains("SidebarIconButton")) tight.Add($"{Path.GetFileName(f)}: {m.Value}"); // the sidebar's own corner button sits alone
        Assert.True(tight.Count == 0, "Buttons sit 12 apart:\n" + string.Join("\n", tight));
    }

    [Fact]
    public void Switches_have_a_visible_label()
    {
        // The ToggleSwitch template draws only the track and knob, so Content="..." never showed: Fonts, Services and Right-Click
        // Menu Cleanup had a bare switch with no words beside it (polish audit, Ted 2026-12-21). Put the label in a TextBlock.
        var bad = new List<string>();
        foreach (var f in Xaml())
            foreach (Match m in Regex.Matches(File.ReadAllText(f), "<CheckBox\\b[^>]*StaticResource ToggleSwitch[^>]*>"))
                if (Regex.IsMatch(m.Value, "\\sContent=\"")) bad.Add($"{Path.GetFileName(f)}: {m.Value}");
        Assert.True(bad.Count == 0, "Switch labels go in a TextBlock beside the switch:\n" + string.Join("\n", bad));
    }

    [Fact]
    public void About_offers_error_reports_under_check_for_updates()
    {
        var about = File.ReadAllText(Repo.File("src", "KodiakCleaner.App", "Views", "AboutPage.xaml"));
        int updates = about.IndexOf("UpdateButtonCommand", StringComparison.Ordinal), report = about.IndexOf("Text=\"Report a Problem\"", StringComparison.Ordinal);
        Assert.True(updates > 0 && report > updates && report < about.IndexOf("Text=\"Your Plan\"", StringComparison.Ordinal));
        Assert.Contains("SendErrorReportCommand", about);
        Assert.Contains("SendFeedbackCommand", about);
    }
}
