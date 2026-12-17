using System.IO.Compression;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Move to a New PC round 2 (Ted, 2026-12-17: "a static report ... to transfer backup information so we can perform a proper restore ...
/// set a direct backup ... a record of everything"): Everything on This PC, Kodiak Cleaner's settings and backups in the kit, Restore
/// Everything, Save Kits To and the automatic kit.
/// </summary>
public class MoveKitRecordTests
{
    private static string App(params string[] path) => File.ReadAllText(Repo.File(["src", "KodiakCleaner.App", .. path]));

    private static PcRecordInput Sample() => new()
    {
        Computer = "OLDPC", Made = new DateTime(2026, 12, 17, 14, 0, 0), Windows = "Windows 11 Pro 24H2", KeyInKit = true, PasswordsInKit = true,
        Folders = [new RecordFolder("Documents", @"C:\Users\Alex\Documents", 5L << 30, 1200), new RecordFolder("Pictures", @"C:\Users\Alex\OneDrive\Pictures", 1L << 30, 300, "OneDrive")],
        Programs = [new KitProgram("Zebra Paint", "Zebra Ltd", "2.1"), new KitProgram("Acme Office", "Acme", "")],
        Startup = [new RecordStartup("Chat App", "chat.exe --tray", "Startup Folder (You)", true)],
        Tasks = [new RecordTask("Backup Job", @"\", @"C:\Tools\backup.exe", "At sign-in")],
        Services = [new RecordService("Printer Helper", "Automatic", "helper.exe")],
        Drivers = [new RecordDriver("Sound Card", "Realtek", "6.0.1", "MEDIA")],
        Printers = [new RecordPrinter("Office Laser", "IP_192.168.1.20", true)],
        NetworkDrives = [new RecordNetworkDrive("Z:", @"\\nas\share")],
        Wifi = [new WifiNetwork("Home", "WPA2", true, "Home.xml")],
        Extensions = [new RecordExtension("Google Chrome", "Ad Blocker", "1.2")],
        Fonts = [new RecordFont("Fancy Script", "fancy.ttf")],
        Hardware = [new SystemFact("Processor", "Name", "Some CPU"), new SystemFact("Storage", "Size", "1 TB", "Disk 0")],
        KodiakBackups = [("Registry", 4)], KodiakSettings = true,
        Missing = ["Scheduled Tasks"],
    };

    [Fact]
    public void Record_lists_every_section_in_order_and_starts_with_a_checklist()
    {
        var facts = PcRecord.Facts(Sample());
        Assert.Equal(PcRecord.Groups, facts.Select(f => f.Group).Distinct().ToArray());
        var start = facts.Where(f => f.Group == PcRecord.StartHere).ToList();
        Assert.Contains(start, f => f.Name == "1. Copy Your Files" && f.Value.Contains("6.0 GB"));
        Assert.Contains(start, f => f.Name == "6. Kodiak Cleaner" && f.Value.Contains("Restore Everything"));
        Assert.Contains(start, f => f.Name == "Couldn't Be Read" && f.Value.Contains("Scheduled Tasks"));
        // A–Z inside a section, and a section with nothing says so rather than vanishing.
        Assert.Equal(["Acme Office", "Zebra Paint"], facts.Where(f => f.Group == PcRecord.ProgramsGroup).Select(f => f.Name));
        var empty = PcRecord.Facts(new PcRecordInput { Computer = "X" });
        Assert.All(PcRecord.Groups.Where(g => g != PcRecord.StartHere && g != PcRecord.KodiakGroup), g => Assert.Contains(empty, f => f.Group == g));
        // Hardware keeps System Information's part and item.
        Assert.Contains(facts, f => f.Group == PcRecord.HardwareGroup && f.Item == "Storage: Disk 0");
    }

    [Fact]
    public void Record_never_holds_a_password_or_the_key()
    {
        var html = SystemReport.ToHtml(PcRecord.Facts(Sample()), PcRecord.Title("OLDPC"), DateTime.Now, new ReportStyle("", "", "", "", "", "", "", ""));
        Assert.Contains("Office Laser", html);
        Assert.Contains("password in the kit", html);
        Assert.DoesNotContain("keyMaterial", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        // The builder gets the key and the profiles only as "is it in the kit", never their text.
        Assert.DoesNotContain("ProductKey", typeof(PcRecordInput).GetProperties().Select(p => p.Name));
    }

    [Fact]
    public void Kodiak_data_goes_into_the_kit_and_back_out_without_overwriting()
    {
        var root = Directory.CreateTempSubdirectory("kc-movekit-").FullName;
        try
        {
            var oldPc = new DataFolders(Path.Combine(root, "old"));
            Directory.CreateDirectory(oldPc.Registry);
            File.WriteAllText(Path.Combine(oldPc.Registry, "a.reg"), "reg a");
            Directory.CreateDirectory(Path.Combine(oldPc.ScheduledTasks, "sub"));
            File.WriteAllText(Path.Combine(oldPc.ScheduledTasks, "sub", "t.xml"), "task");
            Directory.CreateDirectory(oldPc.Drivers);
            File.WriteAllText(Path.Combine(oldPc.Drivers, "d.inf"), "driver"); // belongs to the old PC: left behind
            var ini = Path.Combine(root, "KodiakCleaner.ini");
            File.WriteAllText(ini, "[General]\r\nTheme=Dark\r\n[Updates]\r\nScheduledTaskFor=C:\\old\\KodiakCleaner.exe\r\n");

            var kitDir = Path.Combine(root, "kit");
            Directory.CreateDirectory(kitDir);
            File.WriteAllText(Path.Combine(kitDir, MoveKit.InfoFile), MoveKit.InfoXml("OLDPC", DateTime.Now, "Windows 11", null));
            File.WriteAllText(Path.Combine(kitDir, PcRecord.PageFile), "<html></html>");
            var counts = MoveKit.CopyKodiakData(kitDir, ini, oldPc);
            Assert.Equal([(DataFolders.RegistryName, 1), (DataFolders.ScheduledTasksName, 1)], counts);
            var zip = Path.Combine(root, "kit.zip");
            ZipFile.CreateFromDirectory(kitDir, zip);

            var kit = MoveKit.Read(zip)!;
            Assert.True(kit.HasSettings);
            Assert.True(kit.HasRecord);
            Assert.Equal(2, kit.BackupFiles);
            Assert.True(kit.CanRestore);

            var newPc = new DataFolders(Path.Combine(root, "new"));
            Directory.CreateDirectory(newPc.Registry);
            File.WriteAllText(Path.Combine(newPc.Registry, "a.reg"), "mine");
            var (copied, kept) = MoveKit.RestoreBackups(zip, newPc);
            Assert.Equal((1, 1), (copied, kept));
            Assert.Equal("mine", File.ReadAllText(Path.Combine(newPc.Registry, "a.reg")));
            Assert.Equal("task", File.ReadAllText(Path.Combine(newPc.ScheduledTasks, "sub", "t.xml")));
            Assert.False(Directory.Exists(newPc.Drivers));

            var settings = MoveKit.ExtractSettings(zip, newPc.Settings, new DateTime(2026, 12, 17, 9, 30, 0))!;
            Assert.EndsWith("_Settings.ini", settings);
            var text = File.ReadAllText(settings);
            Assert.Contains("Theme=Dark", text);
            Assert.Contains("ScheduledTaskFor=\r\n", text); // tasks are made again on the new PC
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Only_carried_backup_kinds_inside_their_folder_are_restored()
    {
        Assert.Equal(("Registry", "a.reg"), MoveKit.BackupEntry("Kodiak Cleaner/Backups/Registry/a.reg"));
        Assert.Equal(("Scheduled Tasks", "x/y.xml"), MoveKit.BackupEntry("Kodiak Cleaner/Backups/scheduled tasks/x/y.xml"));
        Assert.Null(MoveKit.BackupEntry("Kodiak Cleaner/Backups/Registry/../../evil.reg"));
        Assert.Null(MoveKit.BackupEntry("Kodiak Cleaner/Backups/Drivers/d.inf"));
        Assert.Null(MoveKit.BackupEntry("Kodiak Cleaner/Backups/Registry/"));
        Assert.Null(MoveKit.BackupEntry("Wi-Fi/Home.xml"));
        Assert.Equal(MoveKit.CarriedBackups.OrderBy(k => k, StringComparer.Ordinal), MoveKit.CarriedBackups);
        Assert.All(MoveKit.CarriedBackups, k => Assert.Contains(k, DataFolders.BackupKinds));
    }

    [Fact]
    public void Save_kits_to_picks_a_free_name_and_keeps_only_the_newest_of_this_pc()
    {
        var dir = Directory.CreateTempSubdirectory("kc-kits-").FullName;
        try
        {
            var when = new DateTime(2026, 12, 17, 12, 0, 0);
            var first = MoveKit.FreePath(dir, "OLDPC", when);
            Assert.Equal("Move to a New PC - OLDPC - 2026-12-17.zip", Path.GetFileName(first));
            File.WriteAllText(first, "1");
            Assert.Equal("Move to a New PC - OLDPC - 2026-12-17 1200.zip", Path.GetFileName(MoveKit.FreePath(dir, "OLDPC", when)));

            var other = Path.Combine(dir, "Move to a New PC - LAPTOP - 2026-01-01.zip");
            var mine = Path.Combine(dir, "holiday photos.zip");
            File.WriteAllText(other, "x");
            File.WriteAllText(mine, "x");
            for (int i = 1; i <= 4; i++)
            {
                var f = Path.Combine(dir, $"Move to a New PC - OLDPC - 2026-11-0{i}.zip");
                File.WriteAllText(f, "k");
                File.SetLastWriteTimeUtc(f, new DateTime(2026, 11, i, 0, 0, 0, DateTimeKind.Utc));
            }
            File.SetLastWriteTimeUtc(first, new DateTime(2026, 12, 17, 0, 0, 0, DateTimeKind.Utc));
            var old = MoveKit.OldKits(dir, "OLDPC", 3).Select(Path.GetFileName).ToList();
            Assert.Equal(["Move to a New PC - OLDPC - 2026-11-01.zip", "Move to a New PC - OLDPC - 2026-11-02.zip"], old);
            Assert.DoesNotContain(Path.GetFileName(other), old);
            Assert.DoesNotContain(Path.GetFileName(mine), old);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Page_command_and_task_share_one_builder_and_restore_is_one_touch()
    {
        var vm = App("ViewModels", "MovePcViewModel.cs");
        var cli = App("ToolCommands.NewTools.cs");
        var task = App("MoveKitSchedule.cs");
        Assert.Contains("MoveKitBuilder.Make", vm);
        Assert.Contains("MoveKitBuilder.Make", cli);
        Assert.Contains("MoveKitBuilder.MakeInFolder", task);
        Assert.DoesNotContain("ZipFile.CreateFromDirectory", vm + cli + task);
        var xaml = App("Views", "MovePcView.xaml");
        Assert.Contains("RestoreAllCommand}\" Style=\"{StaticResource AccentButton}\"", xaml);
        Assert.Contains("MakeCommand}\" Style=\"{StaticResource AccentButton}\"", xaml);
        Assert.Contains("Save Kits To", xaml);
        Assert.Contains("Make a New Kit Automatically", xaml);
        // The automatic kit never asks for administrator rights, and its task is removed with the other Windows changes.
        Assert.Contains("<RunLevel>LeastPrivilege</RunLevel>", task);
        Assert.Contains("MoveKitSchedule.RemoveTask", App("UninstallCleanup.cs"));
        Assert.Contains("MoveKitSchedule.SyncTask", App("Integration.cs"));
    }

    [Fact]
    public void Settings_from_the_old_pc_make_their_tasks_again()
    {
        var text = "[Updates]\nScheduledTaskFor=C:\\a.exe\nScheduledCheck=1\n[Drive Health]\nQuickTaskFor=C:\\a.exe\r\n[Move to a New PC]\nTaskFor=C:\\a.exe\nSaveTo=E:\\Kits\n";
        var fixedText = MoveKit.ForNewPc(text);
        Assert.Contains("ScheduledTaskFor=\n", fixedText);
        Assert.Contains("QuickTaskFor=\r\n", fixedText);
        Assert.Contains("[Move to a New PC]\nTaskFor=\n", fixedText);
        Assert.Contains("SaveTo=E:\\Kits", fixedText);
        Assert.Contains("ScheduledCheck=1", fixedText);
    }
}
