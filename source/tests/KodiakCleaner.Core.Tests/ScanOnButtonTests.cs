using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Opening a tool doesn't start its scan; only its button does (Ted, 2026-12-23 22:43Z: "when opening a tool, it does not
/// auto-scan just yet. Only scan when you click the button"). Plain lists (Task Manager, Startup, drives) still read on opening,
/// as Ted asked on 2026-12-10.
/// </summary>
public class ScanOnButtonTests
{
    [Theory]
    [InlineData("TroubleshooterViewModel.cs")]
    [InlineData("CheckupViewModel.cs")]
    [InlineData("DriveHealthViewModel.cs")]
    [InlineData("CrashWakeViewModel.cs")]
    public void Opening_the_tool_does_not_scan(string file)
    {
        var text = File.ReadAllText(Repo.File("src", "KodiakCleaner.App", "ViewModels", file));
        var body = Regex.Match(text, @"public void EnsureLoaded\(\)\s*\{(?<b>.*?)\n    \}", RegexOptions.Singleline);
        Assert.True(body.Success, file);
        Assert.DoesNotMatch(@"LoadAsync\(|CheckAsync\(|Command\.Execute|ScanNowAsync\(|CheckNowAsync\(", body.Groups["b"].Value);
    }
}
