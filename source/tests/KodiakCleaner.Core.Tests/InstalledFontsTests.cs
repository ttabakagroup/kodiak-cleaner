using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class InstalledFontsTests
{
    [Theory]
    [InlineData("Arial Bold (TrueType)", "Arial Bold")]
    [InlineData("Fira Code Regular (OpenType)", "Fira Code Regular")]
    [InlineData("Modern (All res)", "Modern")]
    [InlineData("Courier 10,12,15", "Courier 10,12,15")]
    public void Tidy_drops_the_kind(string value, string expected) => Assert.Equal(expected, InstalledFonts.Tidy(value));

    [Fact]
    public void FullPath_handles_bare_names_and_paths()
    {
        Assert.Equal(Path.Combine("F", "arial.ttf"), InstalledFonts.FullPath("arial.ttf", "F"));
        var rooted = Path.Combine(Path.GetTempPath(), "x.ttf");
        Assert.Equal(rooted, InstalledFonts.FullPath(rooted, "F"));
    }

    [Fact]
    public void Only_fonts_for_everyone_need_admin()
    {
        var f = new FontEntry("A (TrueType)", "A", "a.ttf", 2048, false, false);
        Assert.False(f.NeedsAdmin);
        Assert.Equal("Just You", f.ForText);
        Assert.Equal("Added", f.FromText);
        Assert.True((f with { ForEveryone = true }).NeedsAdmin);
    }
}
