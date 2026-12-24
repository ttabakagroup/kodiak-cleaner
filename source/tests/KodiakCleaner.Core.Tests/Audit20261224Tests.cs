using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Xunit;

namespace KodiakCleaner.Core.Tests;

/// <summary>Audit 2026-12-24: Recycle Bin honesty, whole-profile clean roots, linked folders in File Shredder, Drive Wiper wording.</summary>
public class Audit20261224Tests
{
    [Theory]
    [InlineData(DriveType.Fixed, "NTFS", true)]
    [InlineData(DriveType.Fixed, "ReFS", true)]
    [InlineData(DriveType.Fixed, "FAT32", false)]
    [InlineData(DriveType.Removable, "NTFS", false)]
    [InlineData(DriveType.Removable, "exFAT", false)]
    [InlineData(DriveType.Network, "NTFS", false)]
    public void Recycle_Bin_only_on_fixed_NTFS_or_ReFS(DriveType type, string format, bool expected) =>
        Assert.Equal(expected, RecycleBinSupport.Supported(type, format));

    [Fact]
    public void Network_paths_have_no_Recycle_Bin() =>
        Assert.False(RecycleBinSupport.HasRecycleBin(@"\\server\share\file.txt"));

    [Fact]
    public void A_whole_profile_or_OneDrive_folder_is_never_a_clean_root()
    {
        var profile = Path.Combine(Path.GetTempPath(), "Users", "Alex");
        Assert.True(PathSafety.IsWholeProfileOrSyncRoot(profile, profile, []));
        Assert.True(PathSafety.IsWholeProfileOrSyncRoot(Path.Combine(Path.GetTempPath(), "Users", "Sam"), profile, []));
        Assert.True(PathSafety.IsWholeProfileOrSyncRoot(Path.Combine(profile, "OneDrive"), profile, [Path.Combine(profile, "OneDrive")]));
        Assert.False(PathSafety.IsWholeProfileOrSyncRoot(Path.Combine(profile, "AppData", "Local", "Temp"), profile, []));
    }

    [Fact]
    public void File_Shredder_refuses_a_linked_folder_and_never_walks_into_it()
    {
        var root = Path.Combine(Path.GetTempPath(), "kc-shred-" + Guid.NewGuid().ToString("N"));
        var real = Directory.CreateDirectory(Path.Combine(root, "Real", "Deeper")).Parent!.FullName;
        File.WriteAllText(Path.Combine(real, "keep.txt"), "precious");
        var link = Path.Combine(root, "Link", "Inside");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        try
        {
            Directory.CreateSymbolicLink(link, real);
            Assert.NotNull(FileShredder.Refusal(link, keepFolders: [], appFolder: null));
            Assert.Empty(FileShredder.FilesIn(link));
            Assert.Equal("precious", File.ReadAllText(Path.Combine(real, "keep.txt")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Drive_Wiper_names_two_ticked_drives_as_both() =>
        Assert.Equal("2 drives are ticked. Both will be erased, one after another.", WipeMethods.SelectedWarning(2));

    // Round 2: Also Clean while running as administrator, crash-safe settings saves.
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "kc-admin-test");
    private static string P(params string[] parts) => Path.Combine([Root, .. parts]);

    [Fact]
    public void Admin_Cleaner_leaves_ProgramData_and_other_profiles_alone()
    {
        string pd = P("ProgramData"), me = P("Users", "ted");
        Assert.NotNull(KodiakCleaner.Core.Cleaning.OwnFolders.AdminRefusal(P("ProgramData", "Vendor", "Cache"), pd, P("Users"), me));
        Assert.NotNull(KodiakCleaner.Core.Cleaning.OwnFolders.AdminRefusal(P("Users", "amy", "Downloads"), pd, P("Users"), me));
        Assert.Null(KodiakCleaner.Core.Cleaning.OwnFolders.AdminRefusal(P("Users", "ted", "Downloads"), pd, P("Users"), me));
        Assert.Null(KodiakCleaner.Core.Cleaning.OwnFolders.AdminRefusal(P("Temp", "Old"), pd, P("Users"), me));
    }

    [Fact]
    public void Settings_cut_off_mid_save_are_told_apart() 
    {
        Assert.True(SettingsFile.LooksCutOff("[General]\nA=1\0\0\0", null));
        Assert.True(SettingsFile.LooksCutOff("[General]\nA=1\nB=old tail", "[General]\nA=1\n"));
        Assert.False(SettingsFile.LooksCutOff("[General]\nA=1\n", "[General]\nA=1\n"));
        Assert.False(SettingsFile.LooksCutOff("[General]\nA=2\n", "[General]\nA=1\n"));
    }

    [Fact]
    public void Settings_read_falls_back_to_the_last_good_copy()
    {
        var dir = Directory.CreateTempSubdirectory("kc-lastgood").FullName;
        try
        {
            string ini = Path.Combine(dir, "KodiakCleaner.ini"), last = Path.Combine(dir, "last", "KodiakCleaner.ini.last");
            SettingsFile.Write(ini, "[General]\nA=1\n", lastGood: last);
            Assert.Equal("[General]\nA=1\n", File.ReadAllText(last));
            File.WriteAllText(ini, "[General]\nA=1\n\0\0\0\0");
            var read = SettingsFile.Read(ini, lastGood: last);
            Assert.True(read.Recovered);
            Assert.Equal("[General]\nA=1\n", read.Text);
            File.WriteAllText(ini, "[General]\nA=5\n");
            Assert.False(SettingsFile.Read(ini, lastGood: last).Recovered);
        }
        finally { Directory.Delete(dir, true); }
    }

    private const string SystemTask = "<Task><Principals><Principal id=\"Author\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                                      "<Actions><Exec><Command>C:\\App\\up.exe</Command><Arguments>/quiet</Arguments></Exec></Actions></Task>";
    private const string UserTask = "<Task><Principals><Principal id=\"Author\"><UserId>PC\\ted</UserId><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
                                    "<Actions><Exec><Command>notepad.exe</Command></Exec></Actions></Task>";

    [Fact]
    public void Task_restore_says_what_runs_and_guards_system_tasks()
    {
        Assert.True(ScheduledTaskBackups.RunsPrivileged(SystemTask));
        Assert.False(ScheduledTaskBackups.RunsPrivileged(UserTask));
        Assert.Equal("C:\\App\\up.exe /quiet, as SYSTEM", ScheduledTaskBackups.Describe(SystemTask));
        Assert.Equal("notepad.exe, as PC\\ted", ScheduledTaskBackups.Describe(UserTask));
        var saved = new TaskBackup("a.xml", "\\A", "", DateTime.Now, "Backed Up", ScheduledTaskBackups.Hash(SystemTask));
        Assert.True(ScheduledTaskBackups.IsRecorded(saved, SystemTask));
        Assert.False(ScheduledTaskBackups.IsRecorded(saved, SystemTask.Replace("up.exe", "evil.exe")));
        Assert.False(ScheduledTaskBackups.IsRecorded(saved with { Sha256 = null }, SystemTask));
    }

    [Fact]
    public void Task_backup_records_its_hash()
    {
        var dir = Directory.CreateTempSubdirectory("kc-taskbak").FullName;
        try
        {
            var backups = new ScheduledTaskBackups(dir);
            var path = backups.Save("\\Vendor\\Update", SystemTask, "Vendor", "Backed Up", DateTime.Now);
            var b = Assert.Single(backups.List());
            Assert.True(ScheduledTaskBackups.IsRecorded(b, File.ReadAllText(path)));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void More_Tools_names_real_tools_and_leaves_the_everyday_ones_out()
    {
        Assert.All(ToolGroups.MoreTools, k => Assert.True(ToolGroups.Keywords.ContainsKey(k), k));
        foreach (var everyday in new[] { "cleaner", "programs", "startup", "registry", "duplicates", "disk", "troubleshoot", "checkup" })
            Assert.False(ToolGroups.InMore(everyday), everyday);
    }
}
