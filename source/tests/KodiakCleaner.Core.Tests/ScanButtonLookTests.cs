using System.IO;
using System.Text.RegularExpressions;
using KodiakCleaner.Core.Appearance;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>The big red scan button's glass and gradient outline (Ted, 2026-12-23 22:43Z) keep its label readable in every theme.</summary>
public class ScanButtonLookTests
{
    [Fact]
    public void Every_theme_gets_a_glass_face_its_label_reads_on()
    {
        int seen = 0;
        foreach (var file in Directory.EnumerateFiles(Repo.File("src", "KodiakCleaner.App", "Themes"), "*.xaml"))
        {
            var text = File.ReadAllText(file);
            string? Get(string key) => Regex.Match(text, $@"x:Key=""{key}"" Color=""(#[0-9A-Fa-f]+)""") is { Success: true } m ? m.Groups[1].Value : null;
            if (Get("DangerBg") is not { } bg || Get("DangerFg") is not { } fg) continue;
            seen++;
            var look = ScanButtonLook.Paint(bg, fg);
            Assert.Equal(new[] { "ScanFace", "ScanHalo", "ScanRing", "ScanSheen" }, look.Keys.OrderBy(k => k));
            Assert.Equal(3, look["ScanFace"].Stops.Count);
            Assert.True(look["ScanRing"].Stops.Count >= 3, "the outline is a gradient");
            foreach (var (hex, _) in look["ScanFace"].Stops)
                Assert.True(NightLight.Contrast(fg, hex) >= 4.5, $"{Path.GetFileName(file)}: label on {hex}");
        }
        Assert.True(seen >= 9);
    }
}
