using System.Diagnostics;
using System.Xml.Linq;
using KodiakCleaner.Core.Tools.Discs;

namespace KodiakCleaner.Core.Tests;

public sealed class DiscToolsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "kc-disc-" + Guid.NewGuid().ToString("N"));

    public DiscToolsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void Windows_usb_script_cleans_partitions_and_caps_fat32_at_32_gb()
    {
        var o = new BootableUsbOptions { Gpt = false, Target = TargetSystem.BiosAndUefi, FileSystem = "FAT32", Label = "win11 setup!", QuickFormat = true };
        var script = UsbPlans.SetupDriveScript(3, 64L << 30, o);
        Assert.Equal("select disk 3", script[1]);
        Assert.Contains("clean", script);
        Assert.Contains("convert mbr noerr", script);
        Assert.Contains($"create partition primary size={UsbPlans.Fat32MaxMb}", script);
        Assert.Contains("active", script);
        Assert.Contains("format fs=fat32 quick label=\"WIN11 SETUP\"", script);
        Assert.Equal("assign", script[^1]);

        var gpt = UsbPlans.SetupDriveScript(3, 16L << 30, o with { Gpt = true, FileSystem = "NTFS", ClusterSize = 4096, QuickFormat = false, Label = "" });
        Assert.Contains("convert gpt", gpt);
        Assert.Contains("create partition primary", gpt);
        Assert.DoesNotContain("active", gpt);
        Assert.Contains("format fs=ntfs unit=4096", gpt);
    }

    [Fact]
    public void Windows_to_go_script_makes_a_start_up_partition_and_an_ntfs_one()
    {
        var gpt = UsbPlans.WindowsToGoScript(2, gpt: true, 'S', 'W', "Windows");
        Assert.Contains("create partition efi size=300", gpt);
        Assert.Contains("assign letter=S", gpt);
        Assert.Contains("create partition msr size=16", gpt);
        Assert.Contains("format fs=ntfs quick label=\"Windows\"", gpt);
        Assert.Equal("assign letter=W", gpt[^1]);
        var mbr = UsbPlans.WindowsToGoScript(2, gpt: false, 'S', 'W', "Windows");
        Assert.Contains("active", mbr);
        Assert.DoesNotContain(mbr, l => l.Contains("efi"));
    }

    [Fact]
    public void Drive_names_and_account_names_are_made_safe()
    {
        Assert.Equal("ABCDEFGHIJK", UsbPlans.Label("abcdefghijklmnop", "FAT32"));
        Assert.Equal("My Drive", UsbPlans.Label("My \"Drive", "NTFS"));
        Assert.Equal("Ted", UsbPlans.SafeAccountName("Ted"));
        Assert.Equal("badname", UsbPlans.SafeAccountName("bad/name"));
        Assert.Equal("User", UsbPlans.SafeAccountName("@@@"));
        Assert.Equal(20, UsbPlans.SafeAccountName(new string('a', 40)).Length);
    }

    [Fact]
    public void Answer_file_has_only_the_picked_steps_and_is_valid_xml()
    {
        var none = UsbPlans.Autounattend(new WindowsSetupChoices());
        Assert.DoesNotContain("<settings", none);

        var all = UsbPlans.Autounattend(new WindowsSetupChoices
        {
            SkipHardwareChecks = true, SkipOnlineAccount = true, SkipPrivacyQuestions = true, LocalAccount = "Ted <x>", Locale = "en-US",
        }, "arm64");
        var doc = XDocument.Parse(all);
        XNamespace u = "urn:schemas-microsoft-com:unattend";
        var passes = doc.Root!.Elements(u + "settings").Select(e => (string)e.Attribute("pass")!).ToList();
        Assert.Equal(new[] { "windowsPE", "specialize", "oobeSystem" }, passes);
        Assert.Contains("BypassTPMCheck", all);
        Assert.Contains("BypassSecureBootCheck", all);
        Assert.Contains("BypassRAMCheck", all);
        Assert.Contains("BypassNRO", all);
        Assert.Contains("<ProtectYourPC>3</ProtectYourPC>", all);
        Assert.Contains("<Name>Ted x</Name>", all);
        Assert.Contains("/logonpasswordchg:yes", all);
        Assert.Contains("<SystemLocale>en-US</SystemLocale>", all);
        Assert.Contains("processorArchitecture=\"arm64\"", all);
        Assert.DoesNotContain("<Value>x", all);
        Assert.DoesNotContain("PreventDeviceEncryption", all);

        // Ted, 2026-11-28: three more choices, each only when picked; still valid XML with cmd's & escaped.
        var more = UsbPlans.Autounattend(new WindowsSetupChoices { NoAutoEncryption = true, LeaveOutExtras = true, BlockOldBootManagers = true });
        XDocument.Parse(more);
        Assert.True(new WindowsSetupChoices { LeaveOutExtras = true }.Any);
        Assert.Contains("PreventDeviceEncryption", more);
        Assert.Contains("TurnOffWindowsCopilot", more);
        Assert.Contains("OutlookUpdate", more);
        Assert.Contains("OneDriveSetup", more);
        Assert.Contains("HiberbootEnabled /t REG_DWORD /d 0", more);
        Assert.Contains("SkuSiPolicy.p7b", more);
        Assert.Contains("&amp;", more);
        Assert.DoesNotContain("BypassNRO", more);
        Assert.Equal(UsbPlans.ExtrasCommands.Count + 2, XDocument.Parse(more).Descendants(u + "RunSynchronousCommand").Count());
    }

    [Fact]
    public void Linux_live_kinds_and_boot_options_are_found()
    {
        Assert.Equal(LinuxLive.Casper, UsbPlans.DetectLinux(new[] { "casper/vmlinuz", "boot/grub/grub.cfg" }));
        Assert.Equal(LinuxLive.DebianLive, UsbPlans.DetectLinux(new[] { "live/vmlinuz-6.1", "isolinux/isolinux.cfg" }));
        Assert.Null(UsbPlans.DetectLinux(new[] { "sources/install.wim" }));

        var grub = "menuentry \"Try\" {\n\tlinux\t/casper/vmlinuz boot=casper quiet splash ---\n\tinitrd\t/casper/initrd\n}\n";
        var tab = grub.Replace("\tlinux\t", "\tlinux ");
        var once = UsbPlans.AddBootOption(tab, "persistent");
        Assert.Contains("quiet splash persistent ---", once);
        Assert.Equal(once, UsbPlans.AddBootOption(once, "persistent"));
        Assert.Contains("initrd\t/casper/initrd", once);
        Assert.EndsWith("append boot=live components persistence", UsbPlans.AddBootOption("append boot=live components", "persistence"));
    }

    [Fact]
    public void Windows_setup_images_and_their_architecture_are_recognized()
    {
        var win = new[] { "sources/install.wim", "boot/bcd", "efi/boot/bootx64.efi" };
        Assert.True(UsbPlans.IsWindowsSetup(win));
        Assert.Equal("amd64", UsbPlans.WindowsArchitecture(win));
        Assert.Equal("arm64", UsbPlans.WindowsArchitecture(new[] { "efi/boot/bootaa64.efi" }));
        Assert.False(UsbPlans.IsWindowsSetup(new[] { "casper/vmlinuz" }));
        Assert.Equal(new[] { "FAT32" }, UsbPlans.FileSystemsFor(TargetSystem.Uefi, linux: true));
        Assert.Contains("NTFS", UsbPlans.FileSystemsFor(TargetSystem.Bios, linux: true));
        Assert.Contains("NTFS", UsbPlans.FileSystemsFor(TargetSystem.Uefi));
        Assert.Contains("exFAT", UsbPlans.FileSystemsFor(TargetSystem.BiosAndUefi));
    }

    [Fact]
    public void Ntfs_for_uefi_gets_a_fat32_start_up_partition()
    {
        var o = new BootableUsbOptions { Gpt = false, Target = TargetSystem.BiosAndUefi, FileSystem = "NTFS", Label = "Win Setup" };
        Assert.True(UsbPlans.NeedsStartPartition(o));
        Assert.False(UsbPlans.NeedsStartPartition(o with { Target = TargetSystem.Bios }));
        Assert.False(UsbPlans.NeedsStartPartition(o with { FileSystem = "FAT32" }));
        var script = UsbPlans.SetupDriveScript(2, 16L << 30, o, 900);
        Assert.Contains($"create partition primary size={16 * 1024 - 900 - 8}", script);
        Assert.True(script.IndexOf("active") < script.IndexOf("format fs=fat32 quick label=\"UEFI START\""));
        Assert.Contains("format fs=ntfs quick label=\"Win Setup\"", script);
        Assert.Equal(2, script.Count(l => l == "assign"));
        Assert.True(UsbPlans.IsStartFile("efi/boot/bootx64.efi"));
        Assert.True(UsbPlans.IsStartFile("sources/boot.wim"));
        Assert.True(UsbPlans.IsStartFile("bootmgr"));
        Assert.False(UsbPlans.IsStartFile("sources/install.wim"));
        Assert.False(UsbPlans.IsStartFile("setup.exe"));
        Assert.Equal(300, UsbPlans.StartPartitionMb(10 << 20));
        Assert.Equal(828, UsbPlans.StartPartitionMb(700L << 20));
    }

    [Fact]
    public void Dism_edition_list_progress_and_paths_are_read()
    {
        var info = "Deployment Image Servicing and Management tool\r\nVersion: 10.0.26100.1\r\n\r\nDetails for image : D:\\sources\\install.wim\r\n\r\n"
            + "Index : 1\r\nName : Windows 11 Home\r\nDescription : Windows 11 Home\r\nSize : 18,520,402,105 bytes\r\n\r\n"
            + "Index : 6\r\nName : Windows 11 Pro\r\nDescription : Windows 11 Pro\r\nSize : 18,781,005,412 bytes\r\n\r\nThe operation completed successfully.\r\n";
        var images = Dism.ParseImages(info);
        Assert.Equal(2, images.Count);
        Assert.Equal(new WimImage(6, "Windows 11 Pro", "Windows 11 Pro", 18_781_005_412), images[1]);
        Assert.Equal(42.5, Dism.ParsePercent("[=====================     42.5%                ]"));
        Assert.Null(Dism.ParsePercent("Applying image"));
        Assert.Equal("W:\\", Dism.Q("W:\\"));
        Assert.Equal("\"C:\\x y\"", Dism.Q("C:\\x y\\"));
        Assert.Contains("The parameter is incorrect.", Dism.Problem("apply", 87, "Error: 87\r\n\r\nThe parameter is incorrect.\r\n"));
    }

    [Fact]
    public void Cd_track_list_and_wav_header_are_right()
    {
        // TOC: tracks 1-3; 1 and 2 audio, 3 data (enhanced CD), lead-out at 60:00:00.
        static byte[] Entry(int control, int number, int m, int sec, int f) => new byte[] { 0, (byte)control, (byte)number, 0, 0, (byte)m, (byte)sec, (byte)f };
        var toc = new byte[] { 0, 34, 1, 3 }
            .Concat(Entry(0, 1, 0, 2, 0)).Concat(Entry(0, 2, 4, 2, 0)).Concat(Entry(4, 3, 50, 0, 0)).Concat(Entry(4, 0xAA, 60, 0, 0)).ToArray();
        var tracks = AudioCd.ParseToc(toc);
        Assert.Equal(3, tracks.Count);
        Assert.Equal(0, tracks[0].StartSector);
        Assert.Equal(4 * 60 * 75, tracks[0].Sectors);
        Assert.Equal("4:00", tracks[0].DurationText);
        Assert.Equal((46 * 60 - 2) * 75 - 11400, tracks[1].Sectors);
        Assert.False(tracks[2].IsAudio);
        Assert.Equal("Track 02.mp3", AudioCd.TrackFileName(tracks[1], ".mp3"));

        var h = AudioCd.WavHeader(2352);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(h, 0, 4));
        Assert.Equal(2352u + 36, BitConverter.ToUInt32(h, 4));
        Assert.Equal(44100u, BitConverter.ToUInt32(h, 24));
        Assert.Equal(2352u, BitConverter.ToUInt32(h, 40));
        var info = AudioCd.RawReadInfo(10, 20);
        Assert.Equal(20480L, BitConverter.ToInt64(info, 0));
        Assert.Equal(2, BitConverter.ToInt32(info, 12));
    }

    [Fact]
    public void Sector_viewer_explains_mbr_fat32_and_iso_sectors()
    {
        var mbr = new byte[512];
        mbr[446] = 0x80; mbr[446 + 4] = 0x0C;
        BitConverter.GetBytes(2048u).CopyTo(mbr, 446 + 8);
        BitConverter.GetBytes(2097152u).CopyTo(mbr, 446 + 12);
        mbr[510] = 0x55; mbr[511] = 0xAA;
        Assert.Equal("Master Boot Record", SectorViewer.Kind(mbr, 0, 512));
        var fields = SectorViewer.Describe(mbr, 0, 512);
        Assert.Contains(fields, x => x.Name == "Partition 1" && x.Value.StartsWith("FAT32 (0x0C), active, starts at sector 2,048, 1.0 GB"));
        Assert.Contains(fields, x => x.Name == "Partition 2" && x.Value == "Empty");
        Assert.Null(SectorViewer.Kind(mbr, 5, 512));

        var lines = SectorViewer.HexLines(mbr.AsSpan(0, 20), 0x1000);
        Assert.Equal(2, lines.Count);
        Assert.StartsWith("00001000  00 00", lines[0]);

        var path = Path.Combine(_dir, "t.iso");
        var iso = new byte[18 * 2048];
        iso[16 * 2048] = 1; System.Text.Encoding.ASCII.GetBytes("CD001").CopyTo(iso, 16 * 2048 + 1);
        System.Text.Encoding.ASCII.GetBytes("MY DISC".PadRight(32)).CopyTo(iso, 16 * 2048 + 40);
        File.WriteAllBytes(path, iso);
        using var src = SectorSource.OpenFile(path);
        Assert.Equal(2048, src.SectorSize);
        Assert.Equal(18, src.SectorCount);
        var vd = src.Read(16);
        Assert.Equal("ISO 9660 Primary Volume Descriptor", SectorViewer.Kind(vd, 16, 2048));
        Assert.Contains(SectorViewer.Describe(vd, 16, 2048), x => x.Name == "Volume Name" && x.Value == "MY DISC");
    }

    [Fact]
    public void Wim_editions_are_read_from_the_header_without_dism()
    {
        var xml = System.Text.Encoding.Unicode.GetBytes("\uFEFF<WIM><TOTALBYTES>9</TOTALBYTES><IMAGE INDEX=\"2\"><NAME>Windows 11 Pro</NAME><DISPLAYNAME>Windows 11 Pro</DISPLAYNAME><TOTALBYTES>5000</TOTALBYTES></IMAGE>"
            + "<IMAGE INDEX=\"1\"><NAME>Windows 11 Home</NAME><DESCRIPTION>Home</DESCRIPTION><TOTALBYTES>4000</TOTALBYTES></IMAGE></WIM>");
        var wim = new byte[208 + 100 + xml.Length];
        System.Text.Encoding.ASCII.GetBytes("MSWIM\0\0\0").CopyTo(wim, 0);
        BitConverter.GetBytes((ulong)xml.Length).CopyTo(wim, 72);
        BitConverter.GetBytes(308L).CopyTo(wim, 80);
        xml.CopyTo(wim, 308);
        var editions = Dism.ReadEditions(new MemoryStream(wim));
        Assert.Equal(new[] { 1, 2 }, editions.Select(e => e.Index));
        Assert.Equal("Windows 11 Pro", editions[1].Name);
        Assert.Equal(4000, editions[0].SizeBytes);
        Assert.Empty(Dism.ReadEditions(new MemoryStream(new byte[300])));
    }

    [Fact]
    public void Wav_samples_are_found_and_padded_to_cd_sectors()
    {
        var path = Path.Combine(_dir, "a.wav");
        using (var fs = File.Create(path))
        {
            var h = AudioCd.WavHeader(1000);
            // an extra LIST chunk before data, as many encoders write
            fs.Write(h, 0, 36);
            fs.Write("LIST"u8); fs.Write(BitConverter.GetBytes(4)); fs.Write("INFO"u8);
            fs.Write(h, 36, 8);
            fs.Write(Enumerable.Repeat((byte)7, 1000).ToArray());
        }
        var pcm = WavPcm.Read(path);
        Assert.True(pcm.IsCdAudio);
        Assert.Equal(56, pcm.DataOffset);
        Assert.Equal(1000, pcm.DataLength);
        using var padded = pcm.OpenPadded(path);
        Assert.Equal(2352, padded.Length);
        var all = new byte[2352];
        int got = 0; while (got < all.Length) { int n = padded.Read(all, got, all.Length - got); if (n == 0) break; got += n; }
        Assert.Equal(2352, got);
        Assert.Equal(7, all[999]);
        Assert.Equal(0, all[1000]);
        Assert.Equal(0, all[2351]);
    }

    [Theory]
    [InlineData(64)]
    [InlineData(200)]
    [InlineData(129)]
    public void Persistence_file_is_a_clean_ext2_file_system(int mb)
    {
        var path = Path.Combine(_dir, "persistence");
        Ext2Image.Write(path, mb * (1L << 20), "persistence", "persistence.conf", "/ union\n");
        Assert.InRange(new FileInfo(path).Length, (mb - 32) * (1L << 20), mb * (1L << 20));
        var e2fsck = new[] { "/usr/sbin/e2fsck", "/sbin/e2fsck" }.FirstOrDefault(File.Exists);
        if (e2fsck is null) return; // checked where e2fsprogs is installed
        var (code, output) = Run(e2fsck, $"-fn \"{path}\"");
        Assert.True(code == 0, output);
        Assert.Contains("Pass 5", output);
        var (_, cat) = Run(Path.Combine(Path.GetDirectoryName(e2fsck)!, "debugfs"), $"-R \"cat /persistence.conf\" \"{path}\"");
        Assert.Contains("/ union", cat);
    }

    private static (int Code, string Output) Run(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, output);
    }
}
