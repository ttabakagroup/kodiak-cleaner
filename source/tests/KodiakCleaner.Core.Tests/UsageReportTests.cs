using KodiakCleaner.Core.About;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Send Usage Report and Send Log Report (Ted, 2026-12-11): counts, the report text and what goes to the website.</summary>
public class UsageReportTests
{
    private static readonly ReportDetails Details = new("Kodiak Cleaner", "0.9.67 Beta", "Windows 11 Pro 24H2", "Free", "MSI installer", false, "Honey, light");
    private static readonly DateTime Now = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Counts_pages_tools_and_days_and_round_trips_through_the_ini()
    {
        var u = new UsageCounts();
        u.CountPage("cleaner", Now);
        u.CountPage("Cleaner", Now);
        u.CountPage("startup", Now);
        u.CountTool("integrity", Now);
        u.CountPage("C:\\Users\\Pat", Now); // never a key the app makes; only safe characters survive
        Assert.True(u.CountDay(new DateTime(2026, 12, 11, 9, 0, 0), Now));
        Assert.False(u.CountDay(new DateTime(2026, 12, 11, 20, 0, 0), Now));
        Assert.True(u.CountDay(new DateTime(2026, 12, 12, 9, 0, 0), Now));
        Assert.Equal(2, u.Pages["cleaner"]);
        Assert.DoesNotContain(u.Pages.Keys, k => k.Contains('\\') || k.Contains(':'));

        var ini = new IniFile();
        u.Write(ini);
        var back = UsageCounts.Read(IniFile.Parse(ini.Serialize()));
        Assert.Equal(u.Pages, back.Pages);
        Assert.Equal(u.Tools, back.Tools);
        Assert.Equal(2, back.DaysUsed);
        Assert.Equal("2026-12-12", back.LastDay);
        Assert.Equal(Now, back.SinceUtc);

        back.Clear(Now.AddDays(1));
        Assert.Empty(back.Pages);
        Assert.Equal(0, back.DaysUsed);
        Assert.Equal(Now.AddDays(1), back.SinceUtc);
    }

    [Fact]
    public void Usage_report_lists_counts_most_first_with_names()
    {
        var u = new UsageCounts();
        for (int i = 0; i < 5; i++) u.CountPage("cleaner", Now.AddDays(-3));
        u.CountPage("startup", Now);
        u.CountTool("integrity", Now);
        u.CountDay(new DateTime(2026, 12, 8), Now);
        var input = new UsageInput(Details, u, 12, [("Text Size", "100%")],
            k => k switch { "cleaner" => "Cleaner", "startup" => "Startup", "integrity" => "Integrity Check", _ => k },
            new Dictionary<string, int> { ["Cleaner page"] = 3, ["Schedule"] = 1 }, 90, Now);
        var text = UsageReport.Build(input);
        Assert.Contains("Kodiak Cleaner Usage Report", text);
        Assert.Contains("counting since 2026-12-08 (3 days)", text);
        Assert.Contains("App: Kodiak Cleaner 0.9.67 Beta", text);
        Assert.Contains("Started: 12 times", text);
        Assert.Contains("Cleanings in the last 90 days: 4 (Cleaner page 3, Schedule 1)", text);
        Assert.True(text.IndexOf("Cleaner: 5", StringComparison.Ordinal) is > 0 and var a && a < text.IndexOf("Startup: 1", StringComparison.Ordinal));
        Assert.Contains("Integrity Check (integrity): 1", text);
        Assert.Contains("Text Size: 100%", text);
        Assert.Equal("Started 12 times, used on 1 day. Most opened: Cleaner 5, Startup 1.", UsageReport.Summary(input));
    }

    [Fact]
    public void Log_report_has_errors_and_keeps_the_newest_lines_of_long_logs()
    {
        var month = string.Join("\n", Enumerable.Range(0, 20_000).Select(i => $"2026-12-11 10:00:00  Cleaner     line {i:D5} " + new string('x', 20)));
        var text = LogReport.Build(Details, ["2026-12-10 10:00:00  Error  Error: IOException: busy"], month, ("2026-12-11 09-00-00 Clean.log", "step 1\nstep 2\n"));
        Assert.Contains("Recent Errors (Last 14 Days)", text);
        Assert.Contains("IOException: busy", text);
        Assert.Contains("Newest Run Log: 2026-12-11 09-00-00 Clean.log", text);
        Assert.Contains("(older lines left out)", text);
        Assert.Contains("line 19999", text);
        Assert.DoesNotContain("line 00000", text);
        Assert.True(text.Length <= LogReport.MaxLength);
        Assert.Contains("None", LogReport.Build(Details, []));
    }

    [Fact]
    public void Payload_matches_the_website_and_answers_read_plainly()
    {
        var json = ReportSender.ToJson(new ReportPayload("usage", "Kodiak Cleaner", "Windows", "0.9.67 Beta", "Windows 11", "s", "n", "", "report"));
        foreach (var field in new[] { "\"kind\":\"usage\"", "\"app\":\"Kodiak Cleaner\"", "\"platform\":\"Windows\"", "\"version\":\"0.9.67 Beta\"", "\"report\":\"report\"", "\"email\":\"\"" })
            Assert.Contains(field, json);
        Assert.Equal("https://www.kodiakcleaner.app/api/report", ReportSender.Endpoint);

        Assert.True(ReportSender.Read(true, 200, "{\"ok\":true}").Ok);
        var refused = ReportSender.Read(false, 429, "{\"ok\":false,\"error\":\"Several reports were already sent\"}");
        Assert.False(refused.Ok);
        Assert.Contains("Several reports", refused.Message);
        Assert.Contains("error 502", ReportSender.Read(false, 502, "<html>").Message);

        Assert.True(ReportSender.EmailLooksRight(""));
        Assert.True(ReportSender.EmailLooksRight("pat@example.com"));
        Assert.False(ReportSender.EmailLooksRight("pat"));
        Assert.False(ReportSender.EmailLooksRight("pat@@example.com"));
        Assert.False(ReportSender.EmailLooksRight("pat <pat@example.com>"));
    }

    [Fact]
    public void Nothing_sends_a_report_except_the_report_window()
    {
        // Ted, 2026-12-11: opt-in, the person explicitly asks. Only SendReports may call the sender, and only ReportWindow calls SendReports.SendAsync.
        var app = Repo.File("src", "KodiakCleaner.App");
        var callers = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("ReportSender.SendAsync", StringComparison.Ordinal)).Select(Path.GetFileName).ToList();
        Assert.Equal(["SendReports.cs"], callers);
        var senders = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("SendReports.SendAsync", StringComparison.Ordinal)).Select(Path.GetFileName).ToList();
        Assert.Equal(["ReportWindow.xaml.cs"], senders);
    }
}
