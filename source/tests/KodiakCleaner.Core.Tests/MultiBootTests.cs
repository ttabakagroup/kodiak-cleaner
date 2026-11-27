using System.Diagnostics;
using System.Security.Cryptography;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.Discs;

namespace KodiakCleaner.Core.Tests;

/// <summary>Ted's 2026-11-27 round: Multi-Boot USB, the drive pickers (letter, name, details) and the Drive Info pop-up.</summary>
public sealed class MultiBootTests
{
    private const long Gb = 1L << 30;

    [Fact]
    public void Small_isos_on_a_small_drive_go_on_fat32_and_anything_bigger_on_ntfs()
    {
        Assert.Equal("FAT32", MultiBoot.Plan([2 * Gb, 3 * Gb], 16 * Gb).DataFileSystem);
        Assert.Equal("NTFS", MultiBoot.Plan([2 * Gb, 6 * Gb], 64 * Gb).DataFileSystem); // an ISO FAT32 can't hold
        Assert.Equal("NTFS", MultiBoot.Plan([2 * Gb], 64 * Gb).DataFileSystem);         // over FAT32's 32 GB
        Assert.Equal("NTFS", MultiBoot.Plan([4 * Gb], 16 * Gb).DataFileSystem);         // exactly 4 GB doesn't fit either
        Assert.Contains("4 GB", MultiBoot.Plan([5 * Gb], 64 * Gb).Why);
    }

    [Fact]
    public void The_drive_gets_the_start_up_partition_first_then_the_iso_partition_on_mbr()
    {
        var script = MultiBoot.Script(3, "NTFS");
        Assert.Equal("select disk 3", script[1]);
        Assert.Contains("clean", script);
        Assert.Contains("convert mbr noerr", script);
        int boot = script.IndexOf($"create partition primary size={MultiBoot.BootMb}"), data = script.IndexOf("create partition primary");
        Assert.True(boot >= 0 && data > boot);
        Assert.Equal("active", script[boot + 1]);
        Assert.Contains("format fs=fat32 quick label=\"KODIAK BOOT\"", script);
        Assert.Contains("format fs=ntfs quick label=\"KODIAK ISOS\"", script);
        Assert.Equal(2, script.Count(l => l == "assign"));
        // Both names fit FAT32's 11 capitals, so diskpart keeps them as they are.
        Assert.Equal(MultiBoot.BootLabel, UsbPlans.Label(MultiBoot.BootLabel, "FAT32"));
        Assert.Equal(MultiBoot.IsoLabel, UsbPlans.Label(MultiBoot.IsoLabel, "FAT32"));
    }

    [Fact]
    public void The_menu_finds_the_iso_drive_and_folder_by_the_same_names_the_drive_gets()
    {
        var menu = MultiBoot.Menu();
        Assert.DoesNotContain("\r", menu);
        Assert.Contains($"--label \"{MultiBoot.IsoLabel}\"", menu);
        Assert.Contains($"($isos)/{MultiBoot.IsoFolder}/*.iso", menu);
        Assert.Contains("loopback -d loop", menu); // an ISO left for the menu again would keep the old one (found in a test PC)
        Assert.Contains("loopback.cfg", menu);
        Assert.Contains("iso-scan/filename=", menu);
        Assert.Contains("findiso=", menu);
        Assert.Contains("Bootable USB", menu);
        Assert.Equal(menu.Count(c => c == '{'), menu.Count(c => c == '}'));
        Assert.DoesNotContain("Rufus", menu, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_menu_passes_grubs_own_syntax_check_when_it_is_installed()
    {
        const string check = "/usr/bin/grub-script-check";
        if (!File.Exists(check)) return; // only on machines with GRUB's tools
        var file = Path.Combine(Path.GetTempPath(), $"kodiak-menu-{Guid.NewGuid():N}.cfg");
        File.WriteAllText(file, MultiBoot.Menu());
        try
        {
            using var p = Process.Start(new ProcessStartInfo(check, file) { RedirectStandardError = true, RedirectStandardOutput = true })!;
            var error = p.StandardError.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, error);
        }
        finally { File.Delete(file); }
    }

    [Theory]
    [InlineData("bootx64.efi", "6fe6e1bcbe6cf6baec8e056d40361ca1aa715cc04ddcc2855351de060b84350b")]
    [InlineData("grubx64.efi", "52b8b3503d3efabfac8793f07e1db5d22c51d90ebb5b6319962fab5d02f49956")]
    [InlineData("mmx64.efi", "d2fa8e52fddc99dad94a0009fee23cb2478c28373b777d50b2f784eb4e96f88e")]
    public void The_start_up_files_are_embedded_unchanged(string resource, string sha256)
    {
        using var s = MultiBoot.OpenBootFile(resource);
        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(s)), StringComparer.OrdinalIgnoreCase);
        Assert.Contains(MultiBoot.BootFiles, f => f.Resource == resource);
    }

    [Fact]
    public void Uefi_finds_shim_at_the_removable_drive_path_and_grub_finds_the_menu()
    {
        Assert.Contains(MultiBoot.BootFiles, f => f.Path == @"EFI\BOOT\BOOTX64.EFI" && f.Resource == "bootx64.efi");
        Assert.Contains(MultiBoot.BootFiles, f => f.Path == @"EFI\BOOT\grubx64.efi");
        Assert.Contains(@"EFI\ubuntu\grub.cfg", MultiBoot.MenuPaths); // signed GRUB's own prefix
    }

    [Fact]
    public void Each_iso_gets_a_plain_note_about_starting_from_the_menu()
    {
        Assert.Null(MultiBoot.Note(["casper/vmlinuz", "casper/initrd", ".disk/info"]));
        Assert.Null(MultiBoot.Note(["boot/grub/loopback.cfg", "arch/boot/x86_64/vmlinuz-linux"]));
        Assert.Null(MultiBoot.Note(["live/vmlinuz", "live/initrd.img"]));
        Assert.Contains("Windows installer", MultiBoot.Note(["sources/install.wim", "sources/boot.wim", "boot/bcd", "bootmgr", "setup.exe"]));
        Assert.Contains("may not start", MultiBoot.Note(["readme.txt"]));
    }

    private static WipeDisk Disk(int number, string model, string serial, MediaKind kind, bool removable, params string[] letters) =>
        new(number, model, serial, 15_500_000_000, kind, removable, letters, null);

    [Fact]
    public void Drive_lists_show_the_letter_first_then_the_name_then_what_tells_it_apart()
    {
        var usb = Disk(2, "SanDisk Ultra", "4C530001", MediaKind.FlashDrive, true, "E:\\");
        Assert.Equal("E:  ·  SanDisk Ultra", usb.PickerTitle);
        Assert.Equal("Disk 2  ·  Flash Drive  ·  14.4 GB  ·  Serial 4C530001", usb.PickerDetails);
        var two = Disk(3, "Samsung T7", "", MediaKind.Ssd, true, "F:\\", "G:\\");
        Assert.StartsWith("F:, G:  ·  Samsung T7", two.PickerTitle);
        Assert.DoesNotContain("Serial", two.PickerDetails);
        Assert.Contains("SSD (Removable)", two.PickerDetails);
        var none = Disk(4, "", "0025_3858_9140_0001.", MediaKind.NvmeSsd, false);
        Assert.Equal("No Letter  ·  Unnamed Drive", none.PickerTitle);
        Assert.DoesNotContain("Serial", none.PickerDetails); // Windows' drive ID isn't the label's serial
    }

    [Fact]
    public void Drive_info_lists_letter_type_disk_number_make_model_and_serial()
    {
        var disk = Disk(0, "Samsung SSD 990 PRO 2TB", "S7KHNJ0X123456", MediaKind.NvmeSsd, false, "C:\\");
        var info = new DriveDetailsInfo(disk)
        {
            Manufacturer = "Samsung", BusType = 17, PartitionStyle = 2,
            Partitions = [new DrivePartition(1, 100 << 20, null, "EFI System"), new DrivePartition(3, 1_900_000_000_000, "C:", "Basic Data") { FileSystem = "NTFS", Label = "Windows" }],
        };
        var lines = DriveDetails.QuickLines(info);
        string Value(string name) => lines.First(l => l.Name == name).Value;
        Assert.Equal("C:  Windows  (NTFS)", Value("Drive Letter"));
        Assert.Contains("Disk 0 is usually the drive Windows starts from", Value("Disk Number"));
        Assert.Equal("Samsung", Value("Make"));
        Assert.Equal("Samsung SSD 990 PRO 2TB", Value("Model"));
        Assert.Equal("S7KHNJ0X123456", Value("Serial Number"));
        Assert.StartsWith("NVMe SSD, fixed", Value("What It Is"));
        Assert.Equal("Drive Letter", lines[0].Name); // the letter first, as in the lists
    }

    [Fact]
    public void The_make_comes_from_the_model_name_when_windows_doesnt_share_it()
    {
        Assert.Equal("SanDisk (from the model name)", DriveDetails.MakeFromModel("SanDisk Ultra USB 3.0"));
        Assert.Null(DriveDetails.MakeFromModel("USB Flash Disk"));
        Assert.Null(DriveDetails.MakeFromModel("Generic Mass Storage"));
        Assert.Null(DriveDetails.MakeFromModel(""));
        var info = new DriveDetailsInfo(Disk(5, "Kingston DataTraveler", "", MediaKind.FlashDrive, true, "H:\\"));
        Assert.Equal("Kingston (from the model name)", DriveDetails.QuickLines(info).First(l => l.Name == "Make").Value);
        Assert.Equal("Not Shared", DriveDetails.QuickLines(info).First(l => l.Name == "Serial Number").Value);
    }
}
