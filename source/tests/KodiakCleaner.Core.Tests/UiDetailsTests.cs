using System.Text.RegularExpressions;
using KodiakCleaner.Core.Appearance;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// The UI details Ted asked for (0.9.9 Beta, from a video of nine details): tabular digits, concentric corners and empty states
/// that say what's missing and how to fill it.
/// </summary>
public class UiDetailsTests
{
    private static IEnumerable<string> XamlFiles() =>
        Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                        && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));

    [Fact]
    public void FredokaHasTabularDigits()
    {
        // Fredoka's own digits are proportional ("1" is narrow), so changing numbers jumped sideways; tools/design/add_tabular_digits.py
        // adds the 'tnum' feature the windows ask for.
        foreach (var file in new[] { "Fredoka-Regular.ttf", "Fredoka-SemiBold.ttf" })
        {
            var bytes = File.ReadAllBytes(Repo.File("src", "KodiakCleaner.App", "Assets", "Fonts", file));
            Assert.True(System.Text.Encoding.ASCII.GetString(bytes).Contains("tnum"), file + " has no tnum feature");
        }
    }

    [Fact]
    public void EveryWindowUsesTabularDigits()
    {
        var missing = XamlFiles().Where(f => Regex.IsMatch(File.ReadAllText(f), @"^\s*<Window\b", RegexOptions.Multiline))
            .Where(f => !Regex.IsMatch(Regex.Match(File.ReadAllText(f), @"<Window\b[^>]*>", RegexOptions.Singleline).Value, @"Typography\.NumeralAlignment=""Tabular"""))
            .Select(Path.GetFileName).ToList();
        Assert.Empty(missing);
        Assert.Contains("SetNumeralAlignment", Repo.Read("src", "KodiakCleaner.App", "TextPrompt.cs"));
        var controls = Repo.Read("src", "KodiakCleaner.App", "Themes", "Controls.xaml");
        Assert.Equal(2, Regex.Matches(controls, @"Property=""Typography\.NumeralAlignment"" Value=""Tabular""").Count); // menus and tooltips
    }

    [Fact]
    public void ClosedDropDownsShowTheDisplayMember()
    {
        // Ted 2026-12-19: the closed tray-click choices showed "TrayClickOption { Value = ... }". WPF hands
        // DisplayMemberPath to the selection box only through ItemTemplateSelector.
        var controls = Repo.Read("src", "KodiakCleaner.App", "Themes", "Controls.xaml");
        Assert.Matches(@"Content=""\{TemplateBinding SelectionBoxItem\}""[^>]*ContentTemplateSelector=""\{TemplateBinding ItemTemplateSelector\}""", controls);
    }

    [Theory]
    [InlineData(10, 5, 5)]
    [InlineData(6, 5, 2)]
    [InlineData(16, 18, 2)]
    [InlineData(0, 5, 0)]
    public void InnerCornersFollowTheOuterOnes(double outer, double inset, double inner) => Assert.Equal(inner, Concentric.Inner(outer, inset));

    [Fact]
    public void RingsAndSegmentsUseTheWorkedOutRadii()
    {
        Assert.Equal(14, Concentric.Outer(10, Concentric.FocusOutset));
        var controls = Repo.Read("src", "KodiakCleaner.App", "Themes", "Controls.xaml");
        Assert.Matches(@"Margin=""-4""[^>]*CornerRadius=""\{DynamicResource RadiusRing\}""", controls);
        Assert.Matches(@"Margin=""8,0""[^>]*CornerRadius=""\{DynamicResource RadiusRingNav\}""", controls);
        Assert.Equal(2, Regex.Matches(controls, @"x:Name=""Bd"" CornerRadius=""\{DynamicResource RadiusInner\}""").Count);
        Assert.Contains("AddConcentricRadii(theme);", Repo.Read("src", "KodiakCleaner.App", "ThemeManager.cs"));
    }

    [Fact]
    public void EmptyStateActionsHaveACommand()
    {
        foreach (var file in XamlFiles())
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"<[^>]*Placeholder\.Action=""[^""]+""[^>]*>", RegexOptions.Singleline))
                Assert.Matches(@"Placeholder\.Command=""\{Binding \w+Command\}""", m.Value);
    }

    [Fact]
    public void EmptyStateTitlesAreTitleCase()
    {
        foreach (var file in XamlFiles())
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"Placeholder\.(?:Title|Action)=""([^""{][^""]*)"""))
                foreach (var word in m.Groups[1].Value.Split(' ').Where(w => w.Length > 3))
                    Assert.True(char.IsUpper(word[0]), $"{Path.GetFileName(file)}: {m.Groups[1].Value}");
    }

    [Fact]
    public void BoundEmptyStatesFollowTheSameRules()
    {
        // Archives and Discs words its file list's empty state by what's open, so its strings live in the view model.
        var vm = Repo.Read("src", "KodiakCleaner.App", "ViewModels", "ArchivesViewModel.cs");
        foreach (var name in new[] { "EmptyTitle", "EmptyAction" })
            foreach (Match m in Regex.Matches(Regex.Match(vm, $@"public string {name} =>[^;]+;").Value, @"""([^""]+)"""))
                foreach (var word in m.Groups[1].Value.Split(' ').Where(w => w.Length > 3))
                    Assert.True(char.IsUpper(word[0]), $"{name}: {m.Groups[1].Value}");
        var sentences = Regex.Matches(Regex.Match(vm, @"public string EmptyText =>[^;]+;").Value, @"""([^""]+)""").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(3, sentences.Count);
        Assert.All(sentences, t => Assert.True(t.EndsWith('.') && char.IsUpper(t[0]), t));
    }
}
