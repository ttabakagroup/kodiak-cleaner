using System.Reflection;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>How a multi-boot drive is laid out: its data partition's file system and why.</summary>
public sealed record MultiBootPlan(string DataFileSystem, string Why);

/// <summary>
/// Multi-Boot USB (Ted, 2026-11-27: "several ISOs on one drive with a boot menu"). The drive gets two partitions (MBR, which every UEFI
/// PC starts from a USB drive): a small FAT32 "KODIAK BOOT" with the start-up files and the menu, and "KODIAK ISOS" with an ISOs folder.
/// The start-up files are Ubuntu's own signed shim and GRUB 2, unchanged (embedded in this assembly, licences in
/// THIRD-PARTY-NOTICES.txt), so the drive also starts with Secure Boot on. The menu lists whatever .iso files are in the ISOs folder
/// each time it starts, so ISOs can be added or removed later by copying them there in File Explorer. Each one starts from its own
/// loopback.cfg when it has one (the common way Linux ISOs say how to start from a file), else from the known layouts (Ubuntu style,
/// Debian live, Fedora, openSUSE). Windows installers can't start from a file this way and are pointed to Bootable USB.
/// Everything here is text and lists, kept free of Windows calls so it can be tested; `UsbWriter.MakeMultiBoot` does the writing.
/// </summary>
public static class MultiBoot
{
    public const string BootLabel = "KODIAK BOOT";
    public const string IsoLabel = "KODIAK ISOS";
    public const string IsoFolder = "ISOs";
    public const int BootMb = 300;
    private const long FourGb = 4L << 30;

    /// <summary>FAT32 when every ISO is under 4 GB and the partition fits FAT32 (32 GB), since every Linux system can read it while
    /// starting; otherwise NTFS (the boot menu reads it; a few Linux systems can't find their ISO on it while starting).</summary>
    public static MultiBootPlan Plan(IEnumerable<long> isoSizes, long diskBytes)
    {
        var sizes = isoSizes.ToList();
        long dataMb = diskBytes / (1L << 20) - BootMb - 8;
        if (sizes.Any(s => s >= FourGb))
            return new("NTFS", "NTFS, because an ISO is 4 GB or more, which FAT32 can't hold. A few Linux systems can't find their ISO on NTFS while starting.");
        if (dataMb > UsbPlans.Fat32MaxMb)
            return new("NTFS", "NTFS, because the drive is bigger than FAT32's 32 GB. A few Linux systems can't find their ISO on NTFS while starting.");
        return new("FAT32", "FAT32, which every Linux system can read while starting. ISOs of 4 GB or more won't fit on it later.");
    }

    /// <summary>The diskpart script: clean, MBR, the FAT32 start-up partition first (active), then the ISO partition over the rest.</summary>
    public static List<string> Script(int disk, string dataFileSystem) =>
    [
        "rescan", $"select disk {disk}", "attributes disk clear readonly noerr", "online disk noerr", "clean", "convert mbr noerr",
        $"create partition primary size={BootMb}", "active", $"format fs=fat32 quick label=\"{BootLabel}\"", "assign",
        "create partition primary", $"format fs={dataFileSystem.ToLowerInvariant()} quick label=\"{IsoLabel}\"", "assign",
    ];

    /// <summary>The start-up files: where each embedded file goes on the start-up partition.</summary>
    public static readonly IReadOnlyList<(string Resource, string Path)> BootFiles =
    [
        ("bootx64.efi", @"EFI\BOOT\BOOTX64.EFI"),
        ("grubx64.efi", @"EFI\BOOT\grubx64.efi"),
        ("mmx64.efi", @"EFI\BOOT\mmx64.efi"),
    ];

    /// <summary>The menu goes where Ubuntu's GRUB looks for it: its own prefix, then the boot folder, then beside it.</summary>
    public static readonly IReadOnlyList<string> MenuPaths = [@"EFI\ubuntu\grub.cfg", @"boot\grub\grub.cfg", @"EFI\BOOT\grub.cfg"];

    /// <summary>One embedded start-up file.</summary>
    public static Stream OpenBootFile(string resource) =>
        typeof(MultiBoot).Assembly.GetManifestResourceStream("KodiakCleaner.Core.MultiBoot." + resource)
        ?? throw new FileNotFoundException("The multi-boot start-up file " + resource + " is missing from this copy of Kodiak Cleaner.");

    /// <summary>
    /// The boot menu (GRUB script). It finds the "KODIAK ISOS" partition by name and makes an entry for every .iso in its ISOs folder,
    /// A to Z (GRUB lists a folder in name order), then Firmware Settings, Restart and Shut Down.
    /// </summary>
    public static string Menu() => """
        # Kodiak Cleaner multi-boot menu. Every .iso in the ISOs folder of the KODIAK ISOS drive is listed here when the PC starts:
        # copy ISOs into that folder (or delete them) in File Explorer and the menu follows. Nothing else needs changing.
        set timeout=-1
        set default=0
        insmod part_msdos
        insmod part_gpt
        insmod fat
        insmod ntfs
        insmod iso9660
        insmod loopback
        insmod regexp
        insmod all_video
        insmod gfxterm
        set menu_color_normal=white/black
        set menu_color_highlight=black/light-gray
        search --no-floppy --set=isos --label "KODIAK ISOS"
        export isos
        set found=0
        for isofile in ($isos)/ISOs/*.iso ($isos)/ISOs/*.ISO; do
          if [ ! -f "$isofile" ]; then continue; fi
          regexp --set=1:isopath '^\([^)]*\)(/.*)$' "$isofile"
          regexp --set=1:isoname '/([^/]*)\.[iI][sS][oO]$' "$isofile"
          set found=1
          menuentry "$isoname" "$isofile" "$isopath" {
            set isofile="$2"
            set iso_path="$3"
            export iso_path
            probe --set=img_dev_uuid --fs-uuid $isos
            set archiso_img_dev_uuid="$img_dev_uuid"
            export archiso_img_dev_uuid
            # An ISO picked before (and left, back to the menu) still holds the name: let it go first.
            loopback -d loop
            loopback loop "$isofile"
            set root=(loop)
            probe --set=isolabel --label (loop)
            if [ -f (loop)/boot/grub/loopback.cfg ]; then
              configfile (loop)/boot/grub/loopback.cfg
            elif [ -f (loop)/casper/vmlinuz ]; then
              linux (loop)/casper/vmlinuz boot=casper iso-scan/filename="$iso_path" quiet splash ---
              initrd (loop)/casper/initrd
            elif [ -f (loop)/live/vmlinuz ]; then
              linux (loop)/live/vmlinuz boot=live components findiso="$iso_path" quiet splash
              initrd (loop)/live/initrd.img
            elif [ -f (loop)/images/pxeboot/vmlinuz ]; then
              linux (loop)/images/pxeboot/vmlinuz root=live:CDLABEL="$isolabel" rd.live.image iso-scan/filename="$iso_path" quiet
              initrd (loop)/images/pxeboot/initrd.img
            elif [ -f (loop)/boot/x86_64/loader/linux ]; then
              linux (loop)/boot/x86_64/loader/linux root=live:CDLABEL="$isolabel" rd.live.image iso-scan/filename="$iso_path"
              initrd (loop)/boot/x86_64/loader/initrd
            elif [ -f (loop)/sources/boot.wim ]; then
              echo "This is a Windows installer. Windows can't start from a multi-boot drive:"
              echo "make a drive with Bootable USB in Kodiak Cleaner instead."
              sleep 10
            else
              echo "Kodiak Cleaner doesn't know how to start this ISO from a multi-boot drive."
              sleep 10
            fi
          }
        done
        if [ "$found" = "0" ]; then
          menuentry "No ISOs yet: copy .iso files into the ISOs folder of the KODIAK ISOS drive" {
            sleep 5
          }
        fi
        menuentry "UEFI Firmware Settings" {
          fwsetup
        }
        menuentry "Restart" {
          reboot
        }
        menuentry "Shut Down" {
          halt
        }
        """.Replace("\r\n", "\n");

    /// <summary>What Kodiak Cleaner can say about an ISO before it goes on the drive, from its file list (null = nothing to say).</summary>
    public static string? Note(IReadOnlyCollection<string> paths)
    {
        bool Has(string p) => paths.Any(x => x.Equals(p, StringComparison.OrdinalIgnoreCase));
        if (UsbPlans.IsWindowsSetup(paths)) return "A Windows installer: it can't start from a multi-boot drive. Use Bootable USB for it.";
        if (Has("boot/grub/loopback.cfg")) return null;
        if (Has("casper/vmlinuz") || Has("live/vmlinuz") || Has("images/pxeboot/vmlinuz") || Has("boot/x86_64/loader/linux")) return null;
        return "Kodiak Cleaner doesn't recognize how this ISO starts, so it may not start from the menu.";
    }

    /// <summary>The ISO partition's ISOs folder on a drive named KODIAK ISOS, if one is plugged in (for adding ISOs later).</summary>
    public static string? FindIsoFolder()
    {
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.IsReady && d.VolumeLabel.Equals(IsoLabel, StringComparison.OrdinalIgnoreCase))
                    return Path.Combine(d.RootDirectory.FullName, IsoFolder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }
}
