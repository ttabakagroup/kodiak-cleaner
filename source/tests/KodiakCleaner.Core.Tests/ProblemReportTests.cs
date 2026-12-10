using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class ProblemReportTests
{
    private static readonly ReportDetails Details = new("Kodiak Cleaner", "0.9.60 Beta", "Windows 11 Pro 24H2", "Free", "Installer", false, "Honey Light");
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0);

    [Fact]
    public void Picks_only_recent_error_lines()
    {
        var lines = new[]
        {
            "Kodiak Cleaner activity log for December 2026.",
            "2026-11-01 10:00:00  Error       Error: NullReferenceException: old one",
            "2026-12-09 10:00:00  Cleaner     Cleaned 12 items, 300 MB",
            "2026-12-09 11:00:00  Error       Error: NullReferenceException: Object reference not set (at A.B < C.D)",
            "2026-12-09 12:00:00  Registry    Error: UnauthorizedAccessException: Access to the key is denied",
        };
        var errors = ProblemReport.ErrorLines(lines, Now);
        Assert.Equal(2, errors.Count);
        Assert.Contains("NullReferenceException", errors[0]);
        Assert.Contains("UnauthorizedAccessException", errors[1]);
    }

    [Fact]
    public void Keeps_only_the_newest_errors()
    {
        var lines = Enumerable.Range(0, 40).Select(i => $"2026-12-09 10:{i:00}:00  Error       Error: IOException: number {i}");
        var errors = ProblemReport.ErrorLines(lines, Now);
        Assert.Equal(ProblemReport.MaxErrors, errors.Count);
        Assert.EndsWith("number 39", errors[^1]);
    }

    [Fact]
    public void Reads_this_and_last_month_logs()
    {
        var dir = Directory.CreateTempSubdirectory("kc-problem").FullName;
        try
        {
            File.WriteAllLines(Path.Combine(dir, ActivityLog.FileName(Now.AddMonths(-1))), ["2026-11-30 23:00:00  Error       Error: IOException: late November"]);
            File.WriteAllLines(Path.Combine(dir, ActivityLog.FileName(Now)), ["2026-12-01 01:00:00  Error       Error: IOException: early December"]);
            var errors = ProblemReport.RecentErrors(dir, Now);
            Assert.Equal(2, errors.Count);
            Assert.Contains("late November", errors[0]);
            Assert.Empty(ProblemReport.RecentErrors(Path.Combine(dir, "missing"), Now));
            Assert.Empty(ProblemReport.RecentErrors(null, Now));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Scrub_takes_out_the_user_and_pc()
    {
        var text = @"Error: IOException: C:\Users\Alex\Documents\x.txt is open by ALEX on ALEX-PC";
        var clean = ProblemReport.Scrub(text, @"C:\Users\Alex", "Alex", "ALEX-PC");
        Assert.DoesNotContain("Alex", clean, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"%USERPROFILE%\Documents", clean);
        Assert.Contains("<pc>", clean);
    }

    [Fact]
    public void Report_has_details_errors_and_stays_short()
    {
        var report = ProblemReport.Build(Details, ["2026-12-09 11:00:00  Error       Error: IOException: x"]);
        Assert.StartsWith("What happened", report);
        Assert.Contains("0.9.60 Beta", report);
        Assert.Contains("IOException", report);

        var none = ProblemReport.Build(Details, []);
        Assert.Contains("Recent errors: none", none);

        var many = Enumerable.Range(0, 15).Select(i => $"2026-12-09 10:{i:00}:00  Error       Error: IOException: " + new string('x', 600) + i).ToList();
        var big = ProblemReport.Build(Details, many);
        Assert.True(big.Length <= ProblemReport.MaxLength + 2, $"{big.Length}");
        Assert.Contains("x14", big); // the newest error is kept
    }
}
