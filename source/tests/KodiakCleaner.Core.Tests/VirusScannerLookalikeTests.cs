using System.Text.RegularExpressions;
using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Virus scanners flagged KodiakCleaner.exe as a miner and as ransomware (Kaspersky, Rising, VBA32; 2026-12-25) because of text
/// inside it that malware also carries. These keep that text out of the shipped code. Comments don't reach the exe, so only
/// string literals are checked.
/// </summary>
public class VirusScannerLookalikeTests
{
    private static readonly Regex Literal = new("\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.Compiled);

    private static IEnumerable<(string File, string Text)> ShippedStrings()
    {
        foreach (var project in new[] { "KodiakCleaner.App", "KodiakCleaner.Core" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Repo.Root, "src", project), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
                var code = string.Join('\n', File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
                foreach (Match m in Literal.Matches(code)) yield return (Path.GetFileName(file), m.Value);
            }
    }

    [Theory]
    [InlineData("vssadmin")]          // shadow copy deletion: ShadowCopies uses Windows' own provider instead
    [InlineData("delete shadows")]
    [InlineData("-WindowStyle Hidden")] // the updater's PowerShell has no window anyway (CreateNoWindow)
    [InlineData("stratum+tcp")]        // miner lists are packed (MinerCheck)
    [InlineData("xmrig")]
    public void Shipped_code_has_no_malware_lookalike_text(string text)
    {
        var hits = ShippedStrings().Where(s => s.Text.Contains(text, StringComparison.OrdinalIgnoreCase)).Select(s => s.File).Distinct().ToList();
        Assert.True(hits.Count == 0, $"\"{text}\" is in {string.Join(", ", hits)}");
    }

    [Fact]
    public void Event_logs_are_not_cleared_with_wevtutil()
    {
        var tasks = File.ReadAllText(Path.Combine(Repo.Root, "src", "KodiakCleaner.App", "SystemTasks.cs"));
        Assert.DoesNotContain("$\"cl {log}\"", tasks);
        Assert.Contains("session.ClearLog(log)", tasks);
    }

    [Fact]
    public void Every_shadow_copy_but_the_newest_goes_oldest_first()
    {
        var day = new DateTime(2026, 12, 1);
        var copies = new[] { new ShadowCopies.Copy("b", day.AddDays(2)), new ShadowCopies.Copy("c", day.AddDays(5)), new ShadowCopies.Copy("a", day) };
        Assert.Equal(new[] { "a", "b" }, ShadowCopies.AllButNewest(copies).Select(c => c.Id));
        Assert.Empty(ShadowCopies.AllButNewest(new[] { new ShadowCopies.Copy("only", day) }));
        Assert.Empty(ShadowCopies.AllButNewest(Array.Empty<ShadowCopies.Copy>()));
    }
}
