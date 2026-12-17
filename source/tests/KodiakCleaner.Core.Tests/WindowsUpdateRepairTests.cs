using KodiakCleaner.Core.Util;
using KodiakCleaner.Core.Tools;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class WindowsUpdateRepairTests
{
    [Fact]
    public void One_click_runs_stop_cache_catroot_uso_start_in_order()
    {
        Assert.Equal(new[] { "stop", "cache", "catroot", "uso", "start" }, WindowsUpdateRepair.Recommended.Select(s => s.Key));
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

            Assert.Equal(1000, WindowsUpdateRepair.OldCopies(windows).Sum(FolderSize.Of));
            var (freed, problems) = WindowsUpdateRepair.RemoveOldCopies(windows);
            Assert.Equal(1000, freed);
            Assert.Empty(problems);
            Assert.Empty(WindowsUpdateRepair.OldCopies(windows));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Update_store_is_copied_before_it_is_emptied()
    {
        var root = Directory.CreateTempSubdirectory("kc-wu-").FullName;
        try
        {
            var windows = Directory.CreateDirectory(Path.Combine(root, "Windows")).FullName;
            var store = WindowsUpdateRepair.UpdateStore(root);
            Assert.Null(WindowsUpdateRepair.ClearUpdateStore(store, windows)); // not there: nothing to do
            Directory.CreateDirectory(store);
            File.WriteAllBytes(Path.Combine(store, "store.db"), new byte[100]);
            using (File.Open(Path.Combine(store, "store.db"), FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.NotNull(WindowsUpdateRepair.ClearUpdateStore(store, windows)); // in use: said, and kept
            Assert.True(File.Exists(Path.Combine(store, "store.db")));
            Assert.Null(WindowsUpdateRepair.ClearUpdateStore(store, windows));
            Assert.Empty(Directory.GetFiles(store));
            Assert.Equal(100, WindowsUpdateRepair.OldCopies(windows).Sum(FolderSize.Of));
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
    public void Button_names_the_ticked_set_and_lists_its_steps()
    {
        Assert.Equal("Default", WindowsUpdateRepair.SetName(new[] { "stop", "cache", "catroot", "uso", "start" }));
        Assert.Equal("Default", WindowsUpdateRepair.SetName(new[] { "cache", "catroot", "uso" })); // stop and start are added, so it's the same run
        Assert.Equal("All", WindowsUpdateRepair.SetName(WindowsUpdateRepair.Steps.Select(s => s.Key)));
        Assert.Equal("Custom", WindowsUpdateRepair.SetName(new[] { "dism" }));
        Assert.Equal("None", WindowsUpdateRepair.SetName(Array.Empty<string>()));
        var tip = WindowsUpdateRepair.SetTip(new[] { "cache" });
        Assert.Contains("2. Clear the Download Cache", tip);
        Assert.DoesNotContain("Signature Store", tip);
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

public class DriverVersionsTests
{
    private static DriverPackage P(string inf, string version, string date = "01/01/2024") =>
        new(inf, "Maker", "Display", "{guid}", version, date, "Graphics " + inf, []);

    [Fact]
    public void Original_name_comes_from_the_store_folder()
    {
        Assert.Equal("nvlddmkm.inf", DriverVersions.OriginalName("nvlddmkm.inf_amd64_8f2e0c1d5a7b3e9f"));
        Assert.Equal("", DriverVersions.OriginalName("nothing_here"));
    }

    [Fact]
    public void Keeps_the_newest_and_every_version_in_use()
    {
        var packages = new[] { P("oem1.inf", "31.0.15.1000"), P("oem2.inf", "31.0.15.3699"), P("oem3.inf", "30.0.1.1"), P("oem4.inf", "9.9"), P("oem5.inf", "1.0") };
        var original = new Dictionary<string, string>
        {
            ["oem1.inf"] = "nv.inf", ["oem2.inf"] = "nv.inf", ["oem3.inf"] = "nv.inf", ["oem4.inf"] = "audio.inf", // oem5 unknown: never offered
        };
        var old = DriverVersions.Old(packages, original, SameDevice(packages), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "OEM3.inf" });
        var only = Assert.Single(old);
        Assert.Equal("oem1.inf", only.PublishedName);
        Assert.Equal("31.0.15.3699", only.KeptVersion);
    }

    [Fact]
    public void Same_version_breaks_ties_by_date()
    {
        var packages = new[] { P("oem1.inf", "1.0", "01/01/2023"), P("oem2.inf", "1.0", "06/01/2024") };
        var old = DriverVersions.Old(packages,
            new Dictionary<string, string> { ["oem1.inf"] = "a.inf", ["oem2.inf"] = "a.inf" }, SameDevice(packages), new HashSet<string>());
        Assert.Equal("oem1.inf", Assert.Single(old).PublishedName);
    }

    private static Dictionary<string, IReadOnlySet<string>> SameDevice(IEnumerable<DriverPackage> packages) =>
        packages.ToDictionary(p => p.PublishedName, _ => (IReadOnlySet<string>)new HashSet<string> { "PCI\\VEN_1" });

    [Fact]
    public void Packages_for_other_devices_are_not_old_versions()
    {
        // Intel's ibtusb.inf on Ted's PC: one package per Bluetooth chip, the same .inf name and version.
        var packages = new[] { P("oem17.inf", "24.80.0.2"), P("oem72.inf", "24.80.0.2"), P("oem49.inf", "23.160.0.9"), P("oem60.inf", "23.160.0.9"), P("oem8.inf", "1.0") };
        var original = packages.ToDictionary(p => p.PublishedName, _ => "ibtusb.inf");
        IReadOnlySet<string> Id(params string[] ids) => new HashSet<string>(ids);
        var ids = new Dictionary<string, IReadOnlySet<string>>
        {
            ["oem17.inf"] = Id("PID_0025"), ["oem72.inf"] = Id("PID_0038"), ["oem49.inf"] = Id("PID_0029"), ["oem60.inf"] = Id("PID_0038"),
            ["oem8.inf"] = Id(), // devices unknown: never offered
        };
        var only = Assert.Single(DriverVersions.Old(packages, original, ids, new HashSet<string>()));
        Assert.Equal("oem60.inf", only.PublishedName);
        Assert.Equal("oem72.inf", only.Kept.PublishedName);
    }

    [Fact]
    public void Hardware_ids_come_from_the_model_sections()
    {
        const string inf = "[Manufacturer]\n%Intel%=Intel, NTamd64.10.0\n[Intel.NTamd64.10.0]\n" +
                           "%Dev% = Install, USB\\VID_8087&PID_0025&REV_0001, \"usb\\vid_8087&pid_0025\" ; a comment\n[Strings]\nIntel=\"Intel\"\nDev=\"Bluetooth\"\n";
        Assert.Equal(new[] { "USB\\VID_8087&PID_0025", "USB\\VID_8087&PID_0025&REV_0001" }, InfReader.HardwareIds(inf).Order(StringComparer.Ordinal));
        Assert.Empty(InfReader.HardwareIds("[Manufacturer]\nA=A\n[A]\nx=Install, %Missing%\n"));
    }
}

public class DriveSpeedTestTests
{
    [Fact]
    public void Size_is_a_quarter_of_free_space_up_to_1_GB()
    {
        Assert.Equal(1L << 30, DriveSpeedTest.SizeFor(100L << 30));
        Assert.Equal(64L << 20, DriveSpeedTest.SizeFor(256L << 20));
        Assert.Equal(0, DriveSpeedTest.SizeFor(200L << 20));
        Assert.Equal(0, DriveSpeedTest.SizeFor(1L << 30) % (4 << 20));
    }

    [Fact]
    public void Runs_and_leaves_no_file_behind()
    {
        var dir = Directory.CreateTempSubdirectory("kc-speed-").FullName;
        try
        {
            var s = DriveSpeedTest.Run(dir, 8L << 20, null, CancellationToken.None);
            Assert.True(s.WriteMBps > 0 && s.ReadMBps > 0 && s.RandomReadMBps > 0);
            Assert.Empty(Directory.EnumerateFileSystemEntries(dir));
            Assert.Contains("typical of", DriveSpeedTest.Verdict(s));
            Assert.Throws<OperationCanceledException>(() => DriveSpeedTest.Run(dir, 8L << 20, null, new CancellationToken(true)));
            Assert.Empty(Directory.EnumerateFileSystemEntries(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Verdict_names_the_kind_of_drive()
    {
        Assert.Contains("SATA SSD", DriveSpeedTest.Verdict(new DriveSpeed(450, 520, 30, 1 << 30)));
        Assert.Contains("hard drive", DriveSpeedTest.Verdict(new DriveSpeed(150, 160, 0.8, 1 << 30)));
        Assert.Equal("–", DriveSpeedTest.Rate(0));
    }
}
