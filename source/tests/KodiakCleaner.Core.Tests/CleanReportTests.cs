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
            AppName = "Kodiak Cleaner", Version = "0.9.34 Beta", Title = scan ? "Clean Everything Scan" : "Clean Everything",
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
        Assert.StartsWith("Kodiak Cleaner 0.9.34 Beta: Clean Everything Scan", text);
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
    public void Save_names_files_by_date_and_keeps_the_chosen_days()
    {
        var folder = Path.Combine(Path.GetTempPath(), "kodiak-report-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            var file = CleanReportWriter.Save(Sample(), DetailedReportFormat.Html, folder, null, Style);
            Assert.Equal("2026-12-05 163012 Clean Everything Scan.html", Path.GetFileName(file));
            for (int i = 0; i < 3; i++) File.WriteAllText(Path.Combine(folder, $"2020-01-0{i + 1} 000000 Old.html"), "x");
            File.WriteAllText(Path.Combine(folder, "keep me.txt"), "not ours");
            // Kept by days (Ted, 2026-12-05): 7 days up to 8 Jan 2020 start on the 2nd, so the 1st goes.
            CleanReportWriter.Prune(folder, days: 7, now: new DateTime(2020, 1, 8));
            var left = Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n).ToList();
            Assert.Equal(new[] { "2020-01-02 000000 Old.html", "2020-01-03 000000 Old.html", "2026-12-05 163012 Clean Everything Scan.html", "keep me.txt" }, left);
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

/// <summary>Cleaning records for the Cleaning Reports page and Keep Reports and Logs For (Ted, 2026-12-05).</summary>
public sealed class CleaningRecordsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kc-records-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static CleanReport Report(DateTime started, string title = "Cleaning")
    {
        var r = new CleanReport { AppName = "Kodiak Cleaner", Version = "0.9.36 Beta", Title = title, Started = started, Finished = started.AddMinutes(1) };
        r.Items.Add(new CleanReportItem { Group = "Windows", Name = "Temporary Files", Result = "Removed 3 files, 3 MB", Bytes = 3_000_000, FileCount = 3 });
        r.Items.Add(new CleanReportItem { Group = "Google Chrome", Name = "Cache", Result = "Skipped", Skipped = true, Bytes = 99 });
        r.Problems.Add("Google Chrome was open.");
        return r;
    }

    [Fact]
    public void A_record_saves_and_reads_back_with_names_counts_and_sizes_only()
    {
        var report = Report(new DateTime(2026, 12, 5, 16, 30, 12));
        report.Items[0].SetFiles(new[] { new FoundFile(@"C:\Users\someone\secret.tmp", 3_000_000) });
        var file = CleaningRecords.Save(CleaningRecord.From(report, CleaningSource.Schedule, @"C:\r.html"), _dir);
        Assert.Equal("2026-12-05 163012 Cleaning.json", Path.GetFileName(file));
        Assert.DoesNotContain("secret.tmp", File.ReadAllText(file));
        Assert.Contains("\"Schedule\"", File.ReadAllText(file));
        var back = Assert.Single(CleaningRecords.Load(_dir));
        Assert.Equal(CleaningSource.Schedule, back.Source);
        Assert.Equal(3_000_000, back.Bytes);
        Assert.Equal(2, back.Items.Count);
        Assert.Equal(0, back.Items[1].Bytes); // skipped items count nothing
        Assert.Equal(@"C:\r.html", back.Report);
        Assert.Equal("Google Chrome was open.", Assert.Single(back.Problems));
        Assert.Equal(file, back.File);
    }

    [Fact]
    public void Two_records_in_one_second_both_keep_and_load_newest_first()
    {
        var t = new DateTime(2026, 12, 5, 16, 30, 12);
        CleaningRecords.Save(CleaningRecord.From(Report(t), CleaningSource.CleanerPage, null), _dir);
        CleaningRecords.Save(CleaningRecord.From(Report(t), CleaningSource.CleanerPage, null), _dir);
        CleaningRecords.Save(CleaningRecord.From(Report(t.AddDays(1), "Later"), CleaningSource.TrayIcon, null), _dir);
        File.WriteAllText(Path.Combine(_dir, "2026-12-01 000000 broken.json"), "{ not json");
        var all = CleaningRecords.Load(_dir);
        Assert.Equal(3, all.Count);
        Assert.Equal("Later", all[0].Title);
    }

    [Fact]
    public void PruneAll_keeps_the_chosen_days_of_records_reports_and_run_logs()
    {
        var now = new DateTime(2026, 12, 31, 12, 0, 0);
        var history = Path.Combine(_dir, CleaningRecords.FolderName);
        var runs = Path.Combine(_dir, "Runs");
        Directory.CreateDirectory(history);
        Directory.CreateDirectory(runs);
        foreach (var day in new[] { 1, 10, 20, 31 })
        {
            var d = new DateTime(2026, 12, day);
            File.WriteAllText(Path.Combine(history, $"{d:yyyy-MM-dd} 120000 Cleaning.json"), "{}");
            File.WriteAllText(Path.Combine(_dir, $"{d:yyyy-MM-dd} 120000 Cleaning.html"), "x");
            File.WriteAllText(Path.Combine(runs, $"{d:yyyy-MM-dd} 12-00-00 Clean.log"), "x");
        }
        File.WriteAllText(Path.Combine(_dir, "my notes.txt"), "never dated, never deleted");
        Assert.Equal(6, CleaningRecords.PruneAll(_dir, runs, now, 14)); // Dec 1 and 10 of each kind
        Assert.Equal(2, Directory.GetFiles(history).Length);
        Assert.Equal(2, Directory.GetFiles(runs).Length);
        Assert.True(File.Exists(Path.Combine(_dir, "my notes.txt")));
        Assert.True(File.Exists(Path.Combine(_dir, "2026-12-20 120000 Cleaning.html")));
    }

    [Fact]
    public void Retention_choices_and_dates()
    {
        Assert.Equal(new[] { 7, 14, 30, 60, 90 }, ReportRetention.Choices);
        Assert.Equal(90, ReportRetention.Normalize(0));
        Assert.Equal(90, ReportRetention.Normalize(365));
        Assert.Equal(30, ReportRetention.Normalize(30));
        Assert.Equal("14 Days", ReportRetention.Label(14));
        Assert.Equal(new DateTime(2026, 12, 5), ReportRetention.DateInName("2026-12-05 163012 Clean.html"));
        Assert.Equal(new DateTime(2026, 12, 5), ReportRetention.DateInName("2026-12-05 16-30-12 Clean.log"));
        Assert.Null(ReportRetention.DateInName("notes 2026-12-05.txt"));
        Assert.Equal(new DateTime(2026, 12, 25), ReportRetention.Cutoff(new DateTime(2026, 12, 31, 23, 0, 0), 7));
    }
}
