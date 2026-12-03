using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Run Kodiak Cleaner From the Command Line (Ted, 0.9.23): PATH entry and the kodiak.cmd command.</summary>
public sealed class CommandLinePathTests
{
    private const string Folder = @"C:\Program Files\Kodiak Cleaner";

    [Fact]
    public void Adds_once_and_keeps_everything_else()
    {
        var (v, changed) = CommandLinePath.Update(@"%USERPROFILE%\bin;C:\Tools", Folder, null, on: true);
        Assert.True(changed);
        Assert.Equal(@"%USERPROFILE%\bin;C:\Tools;C:\Program Files\Kodiak Cleaner", v);
        (v, changed) = CommandLinePath.Update(v, Folder + @"\", Folder, on: true);
        Assert.False(changed);
        (v, changed) = CommandLinePath.Update("", Folder, null, on: true);
        Assert.Equal(Folder, v);
        Assert.True(CommandLinePath.Has(@"C:\a;""C:\Program Files\Kodiak Cleaner\""", Folder));
    }

    [Fact]
    public void Off_takes_out_only_our_entries_and_a_moved_copy_is_followed()
    {
        var (v, changed) = CommandLinePath.Update(@"C:\Tools;c:\program files\kodiak cleaner\;D:\Bin", Folder, Folder, on: false);
        Assert.True(changed);
        Assert.Equal(@"C:\Tools;D:\Bin", v);
        (v, changed) = CommandLinePath.Update(@"C:\Tools;E:\Old Portable", @"F:\Kodiak", @"E:\Old Portable", on: true);
        Assert.Equal(@"C:\Tools;F:\Kodiak", v);
        // Nothing of ours there: nothing changes.
        (_, changed) = CommandLinePath.Update(@"C:\Tools;D:\Bin", "", null, on: false);
        Assert.False(changed);
    }

    [Fact]
    public void Shipped_kodiak_cmd_is_the_one_the_app_writes_and_is_packaged()
    {
        Assert.Equal(CommandLinePath.Shim, File.ReadAllText(Repo.File("installer", "kodiak.cmd")));
        Assert.Contains("\"%~dp0KodiakCleaner.exe\" %*", CommandLinePath.Shim);
        Assert.Contains("exit /b %ERRORLEVEL%", CommandLinePath.Shim);
        Assert.Contains("Source=\"kodiak.cmd\"", File.ReadAllText(Repo.File("installer", "Package.wxs")));
        // The Portable ZIP leaves it out (Ted, 0.9.31): a portable copy writes it when the setting is on and removes it when off.
        Assert.DoesNotContain("installer/kodiak.cmd", File.ReadAllText(Repo.File("installer", "package-linux.sh")));
        Assert.DoesNotContain(@"installer\kodiak.cmd", File.ReadAllText(Repo.File("build.ps1")));
        var integration = File.ReadAllText(Repo.File("src", "KodiakCleaner.App", "Integration.cs"));
        Assert.Contains("if (on) EnsureShim(folder);", integration);
        Assert.Contains("else if (Kind == InstallKind.Portable) RemoveShim(folder);", integration);
        Assert.Contains("else if (Kind == InstallKind.Portable) TryQuietly(() => RemoveShim(Path.GetDirectoryName(ExePath)!));", integration);
        var cleanup = File.ReadAllText(Repo.File("src", "KodiakCleaner.App", "UninstallCleanup.cs"));
        Assert.Equal(2, cleanup.Split("Integration.SetCommandLine(false)").Length - 1);
    }
}
