using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>Two copies starting at once must never read each other's half-written settings (Ted, 2026-12-05: the Recycle Bin
/// menu disappeared after an update and came back at the next start).</summary>
public class SettingsFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kodiak-settingsfile-" + Guid.NewGuid().ToString("N"));
    private string Ini => Path.Combine(_dir, "KodiakCleaner.ini");
    private static readonly TimeSpan NoPause = TimeSpan.Zero;

    public SettingsFileTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } }

    [Fact]
    public void MissingFileIsFineAndEmpty()
    {
        var r = SettingsFile.Read(Ini, pause: NoPause);
        Assert.True(r.Ok);
        Assert.Equal("", r.Text);
    }

    [Fact]
    public void WriteThenReadRoundTrips()
    {
        SettingsFile.Write(Ini, "[General]\nRecycleBinMenu=1\n");
        var r = SettingsFile.Read(Ini, pause: NoPause);
        Assert.True(r.Ok);
        Assert.Contains("RecycleBinMenu=1", r.Text);
    }

    [Fact]
    public void ShorterWriteLeavesNoOldTail()
    {
        SettingsFile.Write(Ini, new string('x', 5000));
        SettingsFile.Write(Ini, "[General]\n");
        Assert.Equal("[General]\n", File.ReadAllText(Ini));
    }

    [Fact]
    public void ReaderWaitsWhileFileIsLocked()
    {
        File.WriteAllText(Ini, "[General]\nRecycleBinMenu=1\n");
        var writer = new FileStream(Ini, FileMode.Open, FileAccess.Write, FileShare.None);
        int sleeps = 0;
        var r = SettingsFile.Read(Ini, attempts: 10, pause: NoPause, sleep: _ =>
        {
            if (++sleeps == 3) writer.Dispose(); // the other copy finishes writing
        });
        Assert.True(r.Ok);
        Assert.Contains("RecycleBinMenu=1", r.Text);
        Assert.Equal(3, sleeps);
    }

    [Fact]
    public void ReaderGivesUpOnALockedFileInsteadOfUsingDefaults()
    {
        File.WriteAllText(Ini, "[General]\nRecycleBinMenu=1\n");
        using var writer = new FileStream(Ini, FileMode.Open, FileAccess.Write, FileShare.None);
        var r = SettingsFile.Read(Ini, attempts: 3, pause: NoPause, sleep: _ => { });
        Assert.False(r.Ok);
        Assert.NotNull(r.Problem);
    }

    [Fact]
    public void EmptyFileIsReadAgainBeforeDefaults()
    {
        File.WriteAllText(Ini, ""); // an older version empties the file before writing it
        int sleeps = 0;
        var r = SettingsFile.Read(Ini, attempts: 10, pause: NoPause, sleep: _ =>
        {
            if (++sleeps == 2) File.WriteAllText(Ini, "[General]\nRecycleBinMenu=1\n");
        });
        Assert.True(r.Ok);
        Assert.Contains("RecycleBinMenu=1", r.Text);
    }

    [Fact]
    public void FileThatStaysEmptyMeansDefaults()
    {
        File.WriteAllText(Ini, "");
        var r = SettingsFile.Read(Ini, attempts: 3, pause: NoPause, sleep: _ => { });
        Assert.True(r.Ok);
        Assert.Equal("", r.Text);
    }

    [Fact]
    public void WriterWaitsForAReader()
    {
        File.WriteAllText(Ini, "old");
        var reader = new FileStream(Ini, FileMode.Open, FileAccess.Read, FileShare.Read);
        int sleeps = 0;
        SettingsFile.Write(Ini, "new", attempts: 10, pause: NoPause, sleep: _ =>
        {
            if (++sleeps == 2) reader.Dispose();
        });
        Assert.Equal("new", File.ReadAllText(Ini));
        Assert.True(sleeps >= 1);
    }

    [Fact]
    public void AppNeverActsOnDefaultsFromAnUnreadFile()
    {
        var settings = Repo.Read("src", "KodiakCleaner.App", "Settings.cs");
        Assert.Contains("SettingsFile.Read(FilePath)", settings);
        Assert.Contains("SettingsFile.Write(FilePath", settings);
        Assert.DoesNotContain("File.WriteAllText(FilePath", settings);
        Assert.DoesNotContain("File.ReadAllText(FilePath", settings);
        var integration = Repo.Read("src", "KodiakCleaner.App", "Integration.cs");
        var sync = integration[integration.IndexOf("public static void SyncAll()", StringComparison.Ordinal)..];
        Assert.True(sync.IndexOf("Settings.LoadProblem", StringComparison.Ordinal) < sync.IndexOf("SetRecycleBinMenu", StringComparison.Ordinal));
    }
}
