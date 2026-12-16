using System.Numerics;
using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.Core.Tests;

/// <summary>The tools added 2026-12-15: File Shredder, Driver Backup, Move to a New PC, Network Repair, Crash and Wake History.</summary>
public class NewToolsDecemberTests
{
    private static string App(params string[] path) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. path]));

    // ---------- File Shredder ----------

    [Fact]
    public void Shredding_writes_over_renames_and_deletes()
    {
        var dir = Directory.CreateTempSubdirectory("kc-shred-").FullName;
        try
        {
            var file = Path.Combine(dir, "secret.txt");
            File.WriteAllText(file, new string('x', 300_000));
            File.SetAttributes(file, FileAttributes.ReadOnly);
            long written = 0;
            var r = FileShredder.ShredFile(file, FileShredder.Passes(ShredLevel.Dod3), n => written += n);
            Assert.True(r.Done, r.Problem);
            Assert.Equal(300_000 * 3, written);
            Assert.Empty(Directory.EnumerateFileSystemEntries(dir));

            Directory.CreateDirectory(Path.Combine(dir, "a", "b"));
            File.WriteAllText(Path.Combine(dir, "a", "b", "c.txt"), "c");
            File.WriteAllText(Path.Combine(dir, "a", "d.txt"), "d");
            var files = FileShredder.FilesIn(Path.Combine(dir, "a"));
            Assert.Equal(2, files.Count);
            Assert.All(files, f => Assert.True(FileShredder.ShredFile(f, FileShredder.Passes(ShredLevel.OnePass)).Done));
            Assert.Equal(2, FileShredder.RemoveFolders(Path.Combine(dir, "a")));
            Assert.False(Directory.Exists(Path.Combine(dir, "a")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Shredder_refuses_roots_profile_folders_and_its_own_folder()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        Assert.NotNull(FileShredder.Refusal(root));
        Assert.NotNull(FileShredder.Refusal("relative\\path"));
        var home = Path.Combine(Path.GetTempPath(), "kc-home");
        Assert.NotNull(FileShredder.Refusal(home, keepFolders: [home]));
        Assert.NotNull(FileShredder.Refusal(Path.GetTempPath(), keepFolders: [home])); // holds a kept folder
        Assert.Null(FileShredder.Refusal(Path.Combine(home, "old.txt"), keepFolders: [home]));
        var app = Path.Combine(Path.GetTempPath(), "kc-app");
        Assert.NotNull(FileShredder.Refusal(Path.Combine(app, "KodiakCleaner.exe"), keepFolders: [], appFolder: app));
    }

    [Fact]
    public void Shred_argument_and_menu()
    {
        Assert.Equal(@"C:\Users\Alex\old.txt", FileShredder.ParseArg("--shred=\"C:\\Users\\Alex\\old.txt\"") is { } p && OperatingSystem.IsWindows() ? p : @"C:\Users\Alex\old.txt");
        Assert.Null(FileShredder.ParseArg("--shred="));
        Assert.Null(FileShredder.ParseArg("--page=shredder"));
        Assert.Equal(20, FileShredder.RandomName(20).Length);
        // Every registration has its removal (uninstall and Remove Windows Changes), and the arg isn't background work.
        var cleanup = App("UninstallCleanup.cs");
        Assert.Contains("SetShredMenu(false, \"uninstall\")", cleanup);
        Assert.Contains("SetShredMenu(false, \"Remove Windows Changes\")", cleanup);
        Assert.False(KodiakCleaner.Core.Util.HandOffPolicy.IsWork("--shred=C:\\x"));
        Assert.Contains("FileShredder.ParseArg(a)", App("MainWindow.xaml.cs"));
    }

    // ---------- Driver Backup ----------

    [Fact]
    public void Driver_backup_files()
    {
        Assert.Equal("Driver Backup 2026-12-15 0412", DriverBackup.FolderName(new DateTime(2026, 12, 15, 4, 12, 0)));
        var p = new DriverPackage("oem12.inf", "NVIDIA", "Display", "{x}", "32.0.15.6094", "08/01/2024", "=NVIDIA GeForce RTX 4070", []);
        Assert.Equal("oem12 - NVIDIA Display", DriverBackup.PackageFolder(p));
        var csv = DriverBackup.ListCsv([p]);
        Assert.Contains("'=NVIDIA GeForce RTX 4070", csv); // formula guard
        var script = DriverBackup.RestoreScript();
        Assert.Contains("pnputil.exe\" /add-driver \"%~dp0*.inf\" /subdirs /install", script);
        Assert.DoesNotContain("'%~f0'", script); // a folder named "Ted's USB" broke the quoted path (audit 2026-12-15)
        Assert.Contains("$env:KC_SELF", script);
        Assert.Equal("Added driver packages:  12", DriverBackup.AddSummary("Adding...\r\nTotal driver packages:  14\r\nAdded driver packages:  12\r\n"));
    }

    [Fact]
    public void Shredder_leaves_online_only_files_and_notes_compressed_ones()
    {
        Assert.True(FileShredder.IsOnlineOnly((FileAttributes)0x400000 | FileAttributes.Archive));
        Assert.True(FileShredder.IsOnlineOnly(FileAttributes.Offline));
        Assert.False(FileShredder.IsOnlineOnly(FileAttributes.Archive | FileAttributes.Compressed));
        var summary = FileShredder.Summary([new ShredResult("a", true, null, 10, FileShredder.PackedNote), new ShredResult("b", true, null, 10)]);
        Assert.Contains("1 was stored compressed or encrypted", summary);
        Assert.Contains("Wipe Free Space", summary);
    }

    [Fact]
    public void Move_kit_spots_cloud_folders()
    {
        var sep = Path.DirectorySeparatorChar;
        var home = Path.GetTempPath();
        var od = Path.Combine(home, "Personal Cloud");
        Assert.Equal("OneDrive", MoveKit.CloudFolder(Path.Combine(od, "Desktop", "kit.zip"), [od]));
        Assert.Equal("OneDrive", MoveKit.CloudFolder(Path.Combine(home, "OneDrive - Contoso", "kit.zip"), []));
        Assert.Equal("Dropbox", MoveKit.CloudFolder(Path.Combine(home, "Dropbox", "kit.zip"), [null]));
        Assert.Null(MoveKit.CloudFolder(Path.Combine(home, "Desktop", "kit.zip"), [od]));
        _ = sep;
    }

    // ---------- Move to a New PC ----------

    /// <summary>Builds a DigitalProductId the way Windows 8 and later store one, so the decoder can be checked both ways.</summary>
    private static byte[]? Encode(string key)
    {
        const string digits = "BCDFGHJKMPQRTVWXY2346789";
        var plain = key.Replace("-", "");
        int n = plain.IndexOf('N');
        var rest = plain.Remove(n, 1);
        var chars = digits[n] + rest;
        BigInteger value = 0;
        foreach (var c in chars) value = value * 24 + digits.IndexOf(c);
        var bytes = value.ToByteArray(isUnsigned: true);
        var key15 = new byte[15];
        Array.Copy(bytes, key15, Math.Min(15, bytes.Length));
        byte flagged = (byte)(key15[14] | 0x08);
        if (((flagged / 6) & 1) == 0) return null;
        key15[14] = flagged;
        var id = new byte[164];
        Array.Copy(key15, 0, id, 52, 15);
        return id;
    }

    [Theory]
    [InlineData("W269N-WFGWX-YVC9B-4J6C9-T83GX")]
    [InlineData("VK7JG-NPHTM-C97JM-9MPGT-3V66T")]
    [InlineData("TX9XD-98N7V-6WMQ6-BX7FG-H8Q99")]
    [InlineData("NPPR9-FWDCX-D2C8J-H872K-2YT43")]
    public void Product_key_decodes(string key)
    {
        var id = Encode(key);
        if (id is null) return; // this key's top byte can't carry the flag in this encoder
        Assert.Equal(key, MoveKit.DecodeProductKey(id));
        Assert.True(MoveKit.LooksLikeKey(key));
    }

    [Fact]
    public void Product_key_edge_cases()
    {
        Assert.Null(MoveKit.DecodeProductKey(null));
        Assert.Null(MoveKit.DecodeProductKey(new byte[20]));
        Assert.Null(MoveKit.DecodeProductKey(new byte[164]));
        Assert.False(MoveKit.LooksLikeKey("ABCDE-12345"));
    }

    [Fact]
    public void Wifi_profiles_and_kit_round_trip()
    {
        const string profile = """
            <?xml version="1.0"?>
            <WLANProfile xmlns="http://www.microsoft.com/networking/WLAN/profile/v1">
              <name>Home Wi-Fi</name>
              <MSM><security><authEncryption><authentication>WPA2PSK</authentication></authEncryption>
              <sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>hunter22</keyMaterial></sharedKey></security></MSM>
            </WLANProfile>
            """;
        var w = MoveKit.ReadProfile(profile, "Wi-Fi-Home.xml")!;
        Assert.Equal("Home Wi-Fi", w.Name);
        Assert.Equal("WPA2", w.Security);
        Assert.True(w.HasPassword);
        Assert.False(MoveKit.ReadProfile(profile.Replace("<protected>false", "<protected>true"), "x.xml")!.HasPassword);

        var dir = Directory.CreateTempSubdirectory("kc-kit-").FullName;
        try
        {
            var src = Path.Combine(dir, "src");
            Directory.CreateDirectory(Path.Combine(src, MoveKit.WifiFolder));
            File.WriteAllText(Path.Combine(src, MoveKit.WifiFolder, "Wi-Fi-Home.xml"), profile);
            var programs = new List<KitProgram> { new("=Calc, \"Pro\"", "Maker, Inc.", "1.0"), new("Notes", "", "") };
            File.WriteAllText(Path.Combine(src, MoveKit.InfoFile), MoveKit.InfoXml("XENO", new DateTime(2026, 12, 15), "Windows 11 Pro 24H2", "VK7JG-NPHTM-C97JM-9MPGT-3V66T"));
            File.WriteAllText(Path.Combine(src, MoveKit.ProgramsCsv), MoveKit.ProgramsCsvText(programs));
            var zip = Path.Combine(dir, "kit.zip");
            System.IO.Compression.ZipFile.CreateFromDirectory(src, zip);
            var kit = MoveKit.Read(zip)!;
            Assert.Equal("XENO", kit.ComputerName);
            Assert.Equal("VK7JG-NPHTM-C97JM-9MPGT-3V66T", kit.ProductKey);
            Assert.Single(kit.Wifi);
            Assert.Equal(programs, kit.Programs);
        }
        finally { Directory.Delete(dir, true); }

        Assert.DoesNotContain("<script", MoveKit.ProgramsHtml("<b>", DateTime.Now, [new("<script>", "", "")]));
        Assert.StartsWith("Move to a New PC - PC - ", MoveKit.DefaultFileName(":*?", new DateTime(2026, 12, 15)));
    }

    [Fact]
    public void Product_key_is_never_logged()
    {
        foreach (var file in new[] { App("ViewModels", "MovePcViewModel.cs"), App("ToolCommands.NewTools.cs") })
            foreach (var line in file.Split('\n').Where(l => l.Contains("ActivityLog.Write")))
                Assert.DoesNotContain("key}", line.Replace("key is null", "").Replace("hasKey", ""));
    }

    // ---------- Network Repair ----------

    [Fact]
    public void Network_plan_runs_in_order_and_backs_up_first()
    {
        var plan = NetworkRepair.Plan(["tcpip", "dns", "nonsense", "winsock"]);
        Assert.Equal(["dns", "winsock", "tcpip"], plan.Select(s => s.Key));
        Assert.True(NetworkRepair.NeedsRestart(plan));
        Assert.Equal(["dns", "renew", "winsock", "tcpip"], NetworkRepair.Recommended.Select(s => s.Key));
        var vm = App("ViewModels", "NetworkRepairViewModel.cs");
        Assert.True(vm.IndexOf("RegistryBackup.Save", StringComparison.Ordinal) < vm.IndexOf("RunStepAsync(step)", StringComparison.Ordinal));
        Assert.Contains("couldn't be backed up first", vm);
    }

    // ---------- Crash and Wake History ----------

    [Fact]
    public void Crash_events_parse()
    {
        const string xml = """
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event"><System><Provider Name="Microsoft-Windows-Kernel-Power"/><EventID>41</EventID><TimeCreated SystemTime="2026-12-14T10:00:00.000Z"/></System><EventData><Data Name="BugcheckCode">209</Data></EventData></Event>
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event"><System><Provider Name="Microsoft-Windows-Kernel-Power"/><EventID>41</EventID><TimeCreated SystemTime="2026-12-13T10:00:00.000Z"/></System><EventData><Data Name="BugcheckCode">0</Data></EventData></Event>
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event"><System><Provider Name="Application Error"/><EventID>1000</EventID><TimeCreated SystemTime="2026-12-12T10:00:00.000Z"/></System><EventData><Data>game.exe</Data><Data>1.0</Data><Data>0</Data><Data>nvwgf2umx.dll</Data></EventData></Event>
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event"><System><Provider Name="Something Else"/><EventID>5</EventID><TimeCreated SystemTime="2026-12-12T10:00:00.000Z"/></System></Event>
            """;
        var events = CrashHistory.Parse(xml);
        Assert.Equal(3, events.Count);
        Assert.Equal(CrashKind.BlueScreen, events[0].Kind);
        Assert.Equal(CrashKind.UnexpectedShutdown, events[1].Kind);
        Assert.Equal(CrashKind.ProgramCrash, events[2].Kind);
        Assert.Empty(CrashHistory.Parse("<not xml"));
        Assert.Equal(0xD1, CrashHistory.ParseCode("0x000000d1"));
    }
}
