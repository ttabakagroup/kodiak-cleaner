using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class WindowsUpdateRepairTests
{
    [Fact]
    public void One_click_runs_stop_cache_catroot_start_in_order()
    {
        Assert.Equal(new[] { "stop", "cache", "catroot", "start" }, WindowsUpdateRepair.Recommended.Select(s => s.Key));
        Assert.False(WindowsUpdateRepair.Steps.Single(s => s.Key == "dism").Recommended);
    }

    [Fact]
    public void Moving_a_folder_always_stops_and_starts_the_services()
    {
        Assert.Equal(new[] { "stop", "cache", "start" }, WindowsUpdateRepair.Plan(["cache"]).Select(s => s.Key));
        Assert.Equal(new[] { "dism" }, WindowsUpdateRepair.Plan(["DISM", "nope"]).Select(s => s.Key));
        Assert.Empty(WindowsUpdateRepair.Plan(["nope"]));
    }

    [Fact]
    public void Move_aside_renames_and_replaces_the_older_copy()
    {
        var root = Directory.CreateTempSubdirectory("kc-wu-").FullName;
        try
        {
            var windows = Path.Combine(root, "Windows");
            var cache = WindowsUpdateRepair.CacheFolder(windows);
            Directory.CreateDirectory(Path.Combine(cache, "Download"));
            File.WriteAllBytes(Path.Combine(cache, "Download", "a.cab"), new byte[1000]);
            Directory.CreateDirectory(cache + WindowsUpdateRepair.OldSuffix);
            File.WriteAllBytes(Path.Combine(cache + WindowsUpdateRepair.OldSuffix, "older.bin"), new byte[50]);

            Assert.Null(WindowsUpdateRepair.MoveAside(cache));
            Assert.False(Directory.Exists(cache));
            Assert.True(File.Exists(Path.Combine(cache + WindowsUpdateRepair.OldSuffix, "Download", "a.cab")));
            Assert.False(File.Exists(Path.Combine(cache + WindowsUpdateRepair.OldSuffix, "older.bin")));
            Assert.Null(WindowsUpdateRepair.MoveAside(WindowsUpdateRepair.CatrootFolder(windows))); // not there: nothing to do

            Assert.Equal(1000, WindowsUpdateRepair.OldCopies(windows).Sum(WindowsUpdateRepair.FolderSize));
            var (freed, problems) = WindowsUpdateRepair.RemoveOldCopies(windows);
            Assert.Equal(1000, freed);
            Assert.Empty(problems);
            Assert.Empty(WindowsUpdateRepair.OldCopies(windows));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Net_already_there_counts_as_done()
    {
        Assert.True(WindowsUpdateRepair.NetDone(2, ["The Windows Update service is not started.", "More help is available by typing NET HELPMSG 3521."], "stop"));
        Assert.True(WindowsUpdateRepair.NetDone(2, ["The requested service has already been started.", "NET HELPMSG 2182."], "start"));
        Assert.False(WindowsUpdateRepair.NetDone(2, ["System error 5 has occurred.", "Access is denied."], "stop"));
        Assert.Equal(["stop", "wuauserv", "/y"], WindowsUpdateRepair.NetArgs("stop", "wuauserv"));
    }

    [Fact]
    public void Summary_says_restart_first_when_windows_waits()
    {
        var services = WindowsUpdateRepair.Services.Select(s => new UpdateServiceInfo(s.Name, s.Title, "Running")).ToList();
        var text = WindowsUpdateRepair.Summary(new WindowsUpdateStatus(services, 3L << 30, 0, RestartPending: true));
        Assert.Contains("restart first", text);
        Assert.Contains("3", text);
        Assert.Equal("Not Found", WindowsUpdateRepair.StateText(""));
        Assert.Equal("Running", WindowsUpdateRepair.StateText("RUNNING"));
    }
}
