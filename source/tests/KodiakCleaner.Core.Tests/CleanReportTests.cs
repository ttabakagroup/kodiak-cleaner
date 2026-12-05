using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Scan reports and detailed reports for command-line runs (Ted, 2026-12-05).</summary>
public sealed class CleanReportTests
{
    private static readonly ReportStyle Style = new("#FFFFFF", "#F5F5F5", "#111111", "#666666", "#DDDDDD", "#2563EB", "#1558E9", "Fredoka");

    private static CleanReport Sample(bool scan = true)
    {
        var r = new CleanReport
        {
            AppName = "Kodiak Cleaner", Version = "0.9.34 Beta", Title = scan ? "Deep Cleaning Scan" : "Deep Cleaning",
            Command = "/deepcleaning /scan /report", ScanOnly = scan, Administrator = true,
            Started = new DateTime(2026, 12, 5, 16, 30, 12), Finished = new DateTime(2026, 12, 5, 16, 31, 2),
        };
        var temp = new CleanReportItem { Group = "Windows", Name = "Temporary Files", Result = "Would remove 3 files, 3 MB", Bytes = 3_000_000, FileCount = 3 };
        temp.SetFiles(new[] { new FoundFile(@"C:\Temp\a.tmp", 1_000_000), new FoundFile(@"C:\Temp\b<script>.tmp", 2_000_000), new FoundFile(@"C:\Temp\c.tmp", 0) });
        r.Items.Add(temp);
        r.Items.Add(new CleanReportItem { Group = "Google Chrome", Name = "Cache", Result = "Skipped: close Google Chrome first (chrome.exe is running)", Skipped = true });
        r.Items.Add(new CleanReportItem { Group = "Windows", Name = "Recycle Bin", Result = "Nothing to remove" });
        r.RegistryChecks.AddRange(new[] { "Fonts", "Help Files" });
        r.RegistryIssues.Add(new CleanReportRegistryIssue("Fonts", "Missing font file: x.ttf", @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts"));
        return r;
    }

    [Fact]
    public void Summary_says_what_a_scan_would_free_and_that_nothing_changed()
    {
        var lines = Sample().Summary();
        Assert.Equal("Scan report (nothing was changed):", lines[0]);
        Assert.Contains(lines, l => l.Contains("Would free 2.9 MB from 3 files in 1 of 3 items."));
        Assert.Contains(lines, l => l.Contains("Windows: Temporary Files"));
        Assert.Contains(lines, l => l.Contains("Skipped 1 item"));
        Assert.Contains(lines, l => l.Contains("Registry: 1 issue (Fonts 1), none fixed."));
        Assert.StartsWith("Cleaning report:", Sample(scan: false).Summary()[0]);
    }

    [Fact]
    public void Files_are_listed_biggest_first_and_capped()
    {
        var item = new CleanReportItem { Group = "G", Name = "N" };
        item.SetFiles(Enumerable.Range(0, CleanReport.FilesShown + 5).Select(i => new FoundFile($"C:\\f{i}", i)));
        Assert.Equal(CleanReport.FilesShown, item.Files.Count);
        Assert.Equal(CleanReport.FilesShown + 4, item.Files[0].Size);
        Assert.Equal(5, item.MoreFiles);
        Assert.Equal(0 + 1 + 2 + 3 + 4, item.MoreBytes);
    }

    [Fact]
    public void Html_is_self_contained_and_escapes_names()
    {
        var html = CleanReportWriter.ToHtml(Sample(), Style);
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("default-src 'none'", html);
        Assert.DoesNotContain("<script", html);
        Assert.Contains("b&lt;script&gt;.tmp", html);
        Assert.DoesNotContain("http", html.Replace("http-equiv", ""));
        Assert.Contains("Scan only: nothing was changed", html);
        Assert.Contains("<details>", html);
        Assert.Contains("Missing font file: x.ttf", html);
    }

    [Fact]
    public void Text_holds_the_same_items_files_and_registry()
    {
        var text = CleanReportWriter.ToText(Sample());
        Assert.StartsWith("Kodiak Cleaner 0.9.34 Beta: Deep Cleaning Scan", text);
        Assert.Contains(@"C:\Temp\b<script>.tmp", text);
        Assert.Contains("Registry (Fonts, Help Files)", text);
        Assert.Contains("\r\n", text);
    }

    [Theory]
    [InlineData(null, DetailedReportFormat.Off, DetailedReportFormat.Html, null)]
    [InlineData("", DetailedReportFormat.Log, DetailedReportFormat.Log, null)]
    [InlineData("txt", DetailedReportFormat.Html, DetailedReportFormat.Text, null)]
    [InlineData("HTML", DetailedReportFormat.Text, DetailedReportFormat.Html, null)]
    [InlineData(@"""C:\Reports\scan.log""", DetailedReportFormat.Off, DetailedReportFormat.Log, @"C:\Reports\scan.log")]
    [InlineData(@"D:\x\report.htm", DetailedReportFormat.Off, DetailedReportFormat.Html, @"D:\x\report.htm")]
    [InlineData(@"D:\x\report", DetailedReportFormat.Off, DetailedReportFormat.Text, @"D:\x\report")]
    public void Report_switch_picks_a_format_or_a_file(string? value, DetailedReportFormat setting, DetailedReportFormat format, string? path)
    {
        var (f, p) = CleanReportWriter.Parse(value, setting);
        Assert.Equal(format, f);
        Assert.Equal(path, p);
    }

    [Fact]
    public void Setting_and_switches_decide_whether_a_report_is_saved()
    {
        Assert.False(CleanReportWriter.Wanted(DetailedReportFormat.Off, report: false, noReport: false));
        Assert.True(CleanReportWriter.Wanted(DetailedReportFormat.Off, report: true, noReport: false));
        Assert.True(CleanReportWriter.Wanted(DetailedReportFormat.Html, report: false, noReport: false));
        Assert.False(CleanReportWriter.Wanted(DetailedReportFormat.Html, report: true, noReport: true));
    }

    [Fact]
    public void Save_names_files_by_date_and_keeps_the_newest()
    {
        var folder = Path.Combine(Path.GetTempPath(), "kodiak-report-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            for (int i = 0; i < 3; i++) File.WriteAllText(Path.Combine(folder, $"2020-01-0{i + 1} 000000 Old.html"), "x");
            File.WriteAllText(Path.Combine(folder, "keep me.txt"), "not ours");
            var file = CleanReportWriter.Save(Sample(), DetailedReportFormat.Html, folder, null, Style);
            Assert.Equal("2026-12-05 163012 Deep Cleaning Scan.html", Path.GetFileName(file));
            CleanReportWriter.Prune(folder, keep: 2);
            var left = Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n).ToList();
            Assert.Equal(new[] { "2020-01-03 000000 Old.html", "2026-12-05 163012 Deep Cleaning Scan.html", "keep me.txt" }, left);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Last_progress_line_carries_the_report_path()
    {
        var line = TerminalBar.ProgressLine("done", 3, 3, "x", null, null, null, TimeSpan.FromSeconds(5), 0, Array.Empty<string>(), @"C:\r.html");
        Assert.Contains("\"report\":\"C:\\\\r.html\"", line);
        Assert.Contains("\"report\":null", TerminalBar.ProgressLine("running", 1, 3, "x", null, null, null, TimeSpan.Zero));
    }
}
