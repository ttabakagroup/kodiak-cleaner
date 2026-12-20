using System.IO.Compression;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>The error log and error reports (Ted, 2026-12-20): saved locally, counted not repeated, never anything personal.</summary>
[Collection("ErrorLog")]
public class ErrorLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kc-errors-" + Guid.NewGuid().ToString("N"));

    public ErrorLogTests()
    {
        ErrorLog.Folder = _dir;
        ErrorLog.Context = () => new ErrorContext("0.9.78 Beta", "Windows 11 Pro 24H2 (64-bit)", false);
        ErrorPrivacy.UserProfile = @"C:\Users\alex";
        ErrorPrivacy.UserName = "alex";
        ErrorPrivacy.MachineName = "ALEX-PC";
    }

    public void Dispose()
    {
        ErrorLog.Folder = null;
        ErrorLog.Context = null;
        ErrorPrivacy.UserProfile = ErrorPrivacy.UserName = ErrorPrivacy.MachineName = null;
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static Exception Thrown(string message)
    {
        try { throw new InvalidOperationException(message, new FormatException("inner bit")); }
        catch (Exception e) { return e; }
    }

    [Fact]
    public void Records_an_error_with_tool_steps_and_code_locations()
    {
        ErrorLog.Step("Opened Disk Analyzer");
        var r = ErrorLog.Record(Thrown("Scan stopped"), ErrorKind.Caught, "Disk Analyzer", "Scanning a drive");
        Assert.NotNull(r);
        var all = ErrorLog.LoadAll();
        var one = Assert.Single(all);
        Assert.Equal("Disk Analyzer", one.Tool);
        Assert.Equal("InvalidOperationException", one.Type);
        Assert.Equal("0.9.78 Beta", one.Version);
        Assert.Contains(one.Where, w => w.Contains(nameof(Thrown)));
        Assert.Contains("FormatException: inner bit", one.Causes);
        Assert.Contains(one.Steps, s => s.EndsWith("Opened Disk Analyzer"));
    }

    [Fact]
    public void The_same_mistake_is_counted_on_one_record()
    {
        for (int i = 0; i < 3; i++) ErrorLog.Record(Thrown("Same"), ErrorKind.Caught, "Startup");
        var one = Assert.Single(ErrorLog.LoadAll());
        Assert.Equal(3, one.Times);
    }

    [Fact]
    public void Nothing_personal_is_saved_or_reported()
    {
        var e = new IOException(@"Couldn't open C:\Users\alex\Documents\Taxes 2026\return.pdf on \\ALEX-PC\share\x.doc for alex@example.com from 192.168.1.20");
        var r = ErrorLog.Record(e, ErrorKind.Unhandled, "Duplicate Finder")!;
        foreach (var text in new[] { r.Message, ErrorReport.Build("Kodiak Cleaner", ErrorLog.Context!(), [r], DateTime.Now), File.ReadAllText(Directory.GetFiles(_dir, "*.json")[0]) })
        {
            Assert.DoesNotContain("alex", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Taxes", text);
            Assert.DoesNotContain("return", text);
            Assert.DoesNotContain("192.168", text);
            Assert.DoesNotContain("example.com", text);
        }
        Assert.Contains(".pdf", r.Message);
        Assert.Contains("<email>", r.Message);
    }

    [Fact]
    public void System_folders_stay_readable()
    {
        Assert.Equal(@"Access denied: C:\Windows\System32\drivers\etc\hosts",
            ErrorPrivacy.Clean(@"Access denied: C:\Windows\System32\drivers\etc\hosts"));
        Assert.Equal(@"D:\<folder>\<file>.mp4 is in use", ErrorPrivacy.Clean(@"D:\Videos\Family\beach.mp4 is in use"));
        Assert.Equal("~/<folder>/<file>.txt", ErrorPrivacy.Clean("/home/alex/notes/secret.txt", "/home/alex", "alex", "box"));
        Assert.Equal("read and/or write", ErrorPrivacy.Clean("read and/or write"));
    }

    [Fact]
    public void Crashes_are_offered_once_at_the_next_start()
    {
        ErrorLog.Record(Thrown("bang"), ErrorKind.Crash);
        ErrorLog.Record(Thrown("quiet"), ErrorKind.Caught, "Other");
        var unseen = ErrorLog.UnseenClosings();
        Assert.Single(unseen);
        ErrorLog.MarkSeen(unseen);
        Assert.Empty(ErrorLog.UnseenClosings());
    }

    [Fact]
    public void Old_records_are_pruned()
    {
        for (int i = 0; i < ErrorLog.MaxKept + 5; i++)
            ErrorLog.Save(new ErrorRecord { WhenUtc = DateTime.UtcNow.AddMinutes(-i), LastUtc = DateTime.UtcNow.AddMinutes(-i), Type = "T" + i, Message = "m" });
        ErrorLog.Save(new ErrorRecord { WhenUtc = DateTime.UtcNow.AddDays(-200), LastUtc = DateTime.UtcNow.AddDays(-200), Type = "Old", Message = "m" });
        ErrorLog.Prune(_dir, DateTime.UtcNow);
        var all = ErrorLog.LoadAll();
        Assert.Equal(ErrorLog.MaxKept, all.Count);
        Assert.DoesNotContain(all, r => r.Type == "Old");
    }

    [Fact]
    public void Zip_holds_the_report_text_and_records()
    {
        var r = ErrorLog.Record(Thrown("zip me"), ErrorKind.Unhandled, "Hash Checker")!;
        var text = ErrorReport.Build("Kodiak Cleaner", ErrorLog.Context!(), [r], new DateTime(2026, 12, 20, 7, 12, 0));
        var zipPath = Path.Combine(_dir, ErrorReport.ZipName("Kodiak Cleaner", new DateTime(2026, 12, 20, 7, 12, 0)));
        Assert.EndsWith("Kodiak Cleaner Error Report 2026-12-20 0712.zip", zipPath);
        ErrorReport.SaveZip(zipPath, text, [r]);
        using var zip = ZipFile.OpenRead(zipPath);
        Assert.Equal(["Error Report.txt", "errors.json"], zip.Entries.Select(x => x.FullName).ToArray());
        using var reader = new StreamReader(zip.Entries[0].Open());
        var inside = reader.ReadToEnd();
        Assert.Contains("Tool: Hash Checker", inside);
        Assert.Contains("Where in the Code:", inside);
    }

    [Fact]
    public void Unexpected_errors_logged_by_tools_reach_the_error_log()
    {
        ActivityLog.Error("Drive Wiper", new NullReferenceException("oops"));
        ActivityLog.Error("Drive Wiper", new UnauthorizedAccessException("Windows refused"));
        var one = Assert.Single(ErrorLog.LoadAll());
        Assert.Equal("Drive Wiper", one.Tool);
        Assert.Equal(nameof(NullReferenceException), one.Type);
    }

    [Fact]
    public void Recording_never_throws_without_a_folder()
    {
        ErrorLog.Folder = null;
        var saved = ActivityLog.Folder;
        ActivityLog.Folder = null;
        try { Assert.Null(ErrorLog.Record(Thrown("x"), ErrorKind.Crash)); }
        finally { ActivityLog.Folder = saved; }
    }
}

/// <summary>The error log is one static folder, so its tests never run beside others that log errors.</summary>
[CollectionDefinition("ErrorLog", DisableParallelization = true)]
public class ErrorLogCollection { }
