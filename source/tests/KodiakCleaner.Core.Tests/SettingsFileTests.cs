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
        Assert.Contains("SettingsFile.Read(FilePath, lastGood: LastGoodPath)", settings);
        Assert.Contains("SettingsFile.Write(FilePath", settings);
        Assert.DoesNotContain("File.WriteAllText(FilePath", settings);
        Assert.DoesNotContain("File.ReadAllText(FilePath", settings);
        var integration = Repo.Read("src", "KodiakCleaner.App", "Integration.cs");
        var sync = integration[integration.IndexOf("public static void SyncAll()", StringComparison.Ordinal)..];
        Assert.True(sync.IndexOf("Settings.LoadProblem", StringComparison.Ordinal) < sync.IndexOf("SetRecycleBinMenu", StringComparison.Ordinal));
    }
}

/// <summary>Installers earlier updates left in Temp are deleted at start (Ted, 2026-12-05), never one still in use.</summary>
public class UpdateDownloadsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kodiak-updatedl-" + Guid.NewGuid().ToString("N"));
    public UpdateDownloadsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } }

    private string Make(string name, TimeSpan age)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, new byte[100]);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow - age);
        return path;
    }

    [Fact]
    public void OldInstallersGoNewOnesStay()
    {
        var old1 = Make("KodiakCleaner.Beta-0.9.25.msi", TimeSpan.FromDays(9));
        var old2 = Make("abcd1234.xyz.msi", TimeSpan.FromHours(1));
        var zip = Make("KodiakCleaner.Beta-0.9.30-Portable.zip", TimeSpan.FromDays(2));
        var fresh = Make("KodiakCleaner.Beta-0.9.35.msi", TimeSpan.FromMinutes(2));
        var other = Make("notes.txt", TimeSpan.FromDays(9));
        var (files, bytes) = KodiakCleaner.Core.Updates.UpdateDownloads.CleanUp(_dir, DateTime.UtcNow);
        Assert.Equal(3, files);
        Assert.Equal(300, bytes);
        Assert.False(File.Exists(old1));
        Assert.False(File.Exists(old2));
        Assert.False(File.Exists(zip));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void EmptyFolderIsRemovedAndMissingFolderIsFine()
    {
        Make("a.msi", TimeSpan.FromDays(1));
        KodiakCleaner.Core.Updates.UpdateDownloads.CleanUp(_dir, DateTime.UtcNow);
        Assert.False(Directory.Exists(_dir));
        Assert.Equal((0, 0L), KodiakCleaner.Core.Updates.UpdateDownloads.CleanUp(_dir, DateTime.UtcNow));
    }
}

/// <summary>The Recycle Bin entry is watched while Kodiak Cleaner runs and every add or remove is logged (Ted, 2026-12-05).</summary>
public class RecycleBinMenuWatchTests
{
    [Fact]
    public void WatchStartsFromSyncAllAndEveryChangeSaysWhy()
    {
        var integration = Repo.Read("src", "KodiakCleaner.App", "Integration.cs");
        Assert.Contains("RecycleBinMenuWatch.Start()", integration);
        Assert.Contains("RecentlyRemovedOnPurpose", integration);
        var watch = Repo.Read("src", "KodiakCleaner.App", "RecycleBinMenuWatch.cs");
        Assert.Contains("RegNotifyChangeKeyValue", watch);
        Assert.Contains("Settings.LoadProblem is not null || !s.RecycleBinMenu || Integration.RecentlyRemovedOnPurpose", watch);
        foreach (var file in new[] { "UninstallCleanup.cs", "ViewModels/SettingsViewModel.cs" })
            Assert.DoesNotContain("SetRecycleBinMenu(false)", Repo.Read(new[] { "src", "KodiakCleaner.App" }.Concat(file.Split('/')).ToArray()));
    }

    [Fact]
    public void MachineWideCopyOnlyForTheInstalledCopyAsAdminAndUninstallRemovesIt()
    {
        var integration = Repo.Read("src", "KodiakCleaner.App", "Integration.cs");
        Assert.Contains("UsesMachineRecycleBinMenu => Kind == InstallKind.Installed", integration);
        Assert.Contains("if (UsesMachineRecycleBinMenu && Elevation.IsAdministrator)", integration);
        Assert.Contains("RemoveMachineCopy(because);", integration);
        Assert.Contains(@"SOFTWARE\Classes\CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\shell", integration);
        var uninstall = Repo.Read("src", "KodiakCleaner.App", "UninstallCleanup.cs");
        var system = uninstall[uninstall.IndexOf("if (args[0].Equals(SystemArg", StringComparison.Ordinal)..];
        Assert.Contains("Integration.RemoveMachineRecycleBinMenu", system[..system.IndexOf("return true;", StringComparison.Ordinal)]);
    }
}
