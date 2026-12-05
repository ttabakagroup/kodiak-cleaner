using KodiakCleaner.Core.Tools.Discs;
using KodiakCleaner.Core.Tools.UpdateHistory;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>CSV exports never let a name run as a spreadsheet formula (audit, 2026-12-05).</summary>
public class CsvCellTests
{
    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("+1", "'+1")]
    [InlineData("-cmd", "'-cmd")]
    [InlineData("@sum", "'@sum")]
    [InlineData("plain", "plain")]
    [InlineData("a, b", "\"a, b\"")]
    [InlineData("", "")]
    public void Formulas_become_text(string value, string cell) => Assert.Equal(cell, CsvCell.Of(value));

    [Fact]
    public void Always_quote_keeps_the_guard() => Assert.Equal("\"'=1+1\"", CsvCell.Of("=1+1", alwaysQuote: true));

    [Fact]
    public void Every_export_uses_the_guard()
    {
        var history = UpdateHistoryReader.ToCsv([new HistoryEntry { Id = "1", When = new DateTime(2026, 12, 5), Name = "=cmd|' /c calc'!A0", Change = HistoryChange.Installed }]);
        Assert.Contains("'=cmd", history);
        var jobs = JobHistory.ToCsv([new JobRecord { Outcome = "Done", Image = "@evil.iso" }]);
        Assert.Contains("\"'@evil.iso\"", jobs);
        // The source must not hand-roll CSV quoting anywhere else.
        var root = Repo.File("src");
        var rolled = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("Replace(\"\\\"\", \"\\\"\\\"\")") && !f.EndsWith("CsvCell.cs"))
            .Select(Path.GetFileName).ToList();
        Assert.Empty(rolled);
    }
}
