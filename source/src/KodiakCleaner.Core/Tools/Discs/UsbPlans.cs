using System.Security;
using System.Text;

namespace KodiakCleaner.Core.Tools.Discs;

/// <summary>What a bootable USB drive starts on: older PCs (BIOS, or UEFI with CSM), UEFI, or both.</summary>
public enum TargetSystem { Uefi, Bios, BiosAndUefi }

/// <summary>What a Windows image becomes on the USB drive: Windows Setup, or Windows itself, installed and ready to run from the drive.</summary>
public enum WindowsImageOption { StandardInstall, WindowsToGo }

/// <summary>The choices on the Bootable USB card.</summary>
public sealed record BootableUsbOptions
{
    public bool Gpt { get; init; } = true;
    public TargetSystem Target { get; init; } = TargetSystem.Uefi;
    public string FileSystem { get; init; } = "FAT32";
    /// <summary>Allocation unit in bytes; 0 = the file system's default.</summary>
    public int ClusterSize { get; init; }
    public string Label { get; init; } = "";
    public bool QuickFormat { get; init; } = true;
    /// <summary>0 = no bad-block check; 1 or 2 write-and-read-back passes over the whole drive first.</summary>
    public int BadBlockPasses { get; init; }
    public WindowsImageOption WindowsOption { get; init; } = WindowsImageOption.StandardInstall;
    /// <summary>The edition (image index in install.wim/esd) for Windows To Go.</summary>
    public int ImageIndex { get; init; } = 1;
    /// <summary>Linux live images: room for files that last between starts (MB, 0 = none).</summary>
    public int PersistenceMb { get; init; }
    public WindowsSetupChoices? Setup { get; init; }
    /// <summary>Read every copied file back from the drive and compare it with the image (Check the Drive Afterwards).</summary>
    public bool Verify { get; init; } = true;
    /// <summary>Write autorun.inf with a long drive name and an icon that matches the image (Extended Label and Icon Files).</summary>
    public bool ExtendedLabel { get; init; } = true;
    /// <summary>
    /// Replace the image's start-up files with the 2023-signed ones from this PC's Windows\Boot\EFI_EX (Ted, 2026-11-28), for PCs whose
    /// firmware only trusts Microsoft's 2023 certificate. Older PCs that don't have it can't start the drive.
    /// </summary>
    public bool Use2023BootFiles { get; init; }
    /// <summary>
    /// Windows images with sources\install.esd or a split install.swm set get it made into one install.wim on the drive (Ted, 2026-11-28, default on): every edition
    /// exported with Windows' DISM (maximum compression, integrity checked), so the image can be opened, serviced and changed later.
    /// </summary>
    public bool ConvertEsdToWim { get; init; } = true;
    /// <summary>
    /// Opt-in (Ted, 2026-11-28: "try to speed up the process"): the conversion uses DISM's fast compression, about twice as quick but
    /// a bigger install.wim. Setup reads both the same; the default is maximum, as Microsoft's own install.wim.
    /// </summary>
    public bool FastConvert { get; init; }
    /// <summary>
    /// The editions (image index numbers) to put in the converted install.wim (Ted, 2026-11-28: "convert only the editions we want").
    /// Null or empty = every edition, the default.
    /// </summary>
    public IReadOnlyList<int>? ConvertEditions { get; init; }
    /// <summary>
    /// Opt-in (Ted, 2026-11-28; the default is Microsoft's own start-up files, best compatibility): an NTFS Windows drive's start-up
    /// partition is 1 MB with a small signed boot loader and NTFS driver (Core/UefiNtfs) instead. PCs that don't trust Microsoft's
    /// third-party Secure Boot certificate won't start it.
    /// </summary>
    public bool SmallStartPartition { get; init; }
}

/// <summary>Choices written into Windows Setup's answer file (autounattend.xml) so setup skips those steps.</summary>
public sealed record WindowsSetupChoices
{
    public bool SkipHardwareChecks { get; init; }
    public bool SkipOnlineAccount { get; init; }
    public bool SkipPrivacyQuestions { get; init; }
    /// <summary>Make a local account with this name (empty = don't), with no password, asked to set one at first sign-in.</summary>
    public string LocalAccount { get; init; } = "";
    /// <summary>Use these regional settings (a culture name like en-US; empty = don't).</summary>
    public string Locale { get; init; } = "";
    public string KeyboardLayout { get; init; } = "";
    /// <summary>Stop Windows turning on BitLocker device encryption by itself (Ted, 2026-11-28).</summary>
    public bool NoAutoEncryption { get; init; }
    /// <summary>Leave out extras setup adds on its own: Copilot, the OneDrive and Outlook/Dev Home installers, suggested apps, Fast Startup.</summary>
    public bool LeaveOutExtras { get; init; }
    /// <summary>
    /// Apply Microsoft's boot manager block list (SkuSiPolicy.p7b, KB5042562) to the installed PC's start-up partition. After that the
    /// PC no longer starts older Windows start-up files, older install drives included.
    /// </summary>
    public bool BlockOldBootManagers { get; init; }

    public bool Any => SkipHardwareChecks || SkipOnlineAccount || SkipPrivacyQuestions || LocalAccount.Length > 0 || Locale.Length > 0
        || NoAutoEncryption || LeaveOutExtras || BlockOldBootManagers;
}

/// <summary>
/// The scripts and files behind the USB tools, kept free of Windows calls so they can be tested anywhere: diskpart scripts for a
/// Windows install drive and for Windows To Go, Windows Setup's answer file, and the boot lines for Linux persistence.
/// </summary>
/// <summary>What the Simple view does with an image: write it as it is, or set the drive up from its files with these choices.</summary>
public sealed record AutoPlan(bool Flash, bool Gpt, TargetSystem Target, string FileSystem, string Why);

public static class UsbPlans
{
    /// <summary>
    /// Factory Defaults (Ted, 2026-11-27): how a drive comes out of the box. Flash drives, memory cards and USB drives ship with one
    /// formatted partition (the Drive Wiper's recommended layout: MBR and FAT32 up to 32 GB, else exFAT); internal hard drives and SSDs
    /// ship uninitialized (null), for Windows to set up when it's installed or when Disk Management asks.
    /// </summary>
    public static DiskFormat? FactoryFormat(MediaKind kind, bool removable, bool usb, long size) =>
        kind == MediaKind.FlashDrive || removable || usb ? WipeMethods.Recommended(kind, removable, size, WipeMethods.DefaultLabel(kind, removable)) : null;

    /// <summary>
    /// An image that already holds a partition table in its first sector (a "hybrid" ISO, as most Linux ISOs are, or a raw drive
    /// image) starts a PC when written as it is.
    /// </summary>
    public static bool IsHybridImage(ReadOnlySpan<byte> firstSector) =>
        firstSector.Length >= 512 && firstSector[510] == 0x55 && firstSector[511] == 0xAA
        && (firstSector[446 + 4] != 0 || firstSector[462 + 4] != 0 || firstSector[478 + 4] != 0 || firstSector[494 + 4] != 0);

    /// <summary>
    /// The Simple view's choices (Ted, 2026-11-27), worked out from the image so nobody needs to know the options: Windows Setup gets
    /// GPT for UEFI on NTFS with a FAT32 start-up partition (Ted, 2026-11-28: install.wim/esd stays one file, never split by default;
    /// FAT32 with a split image is still in Advanced for firmware that only starts from one partition); a hybrid ISO or a drive image is written as it
    /// is (what its maker tests); any other ISO is set up as MBR for BIOS and UEFI on FAT32, which starts the widest range of PCs.
    /// </summary>
    /// <param name="kind">"windows", "linux", "other" (an ISO) or "" (not an ISO: a drive image).</param>
    public static AutoPlan Auto(string kind, bool hybrid, long biggestFile = 0, string arch = "amd64") => kind switch
    {
        // Arm64 PCs are UEFI only (Ted, 2026-11-28): GPT, no BIOS start-up code; Windows as for x64 below.
        "linux" or "other" when !hybrid && arch == "arm64" => new(false, true, TargetSystem.Uefi, "FAT32",
            "An Arm64 image: set up from the ISO's files as GPT and FAT32 for UEFI, the only way Arm PCs start."),
        // Windows Setup (Ted, 2026-11-28, "Automatic"): one FAT32 drive when every file fits FAT32's 4 GB limit, as Microsoft's own media
        // tool makes it; else NTFS, so install.wim/esd is never split, with a small hidden FAT32 start-up partition for UEFI.
        "windows" when biggestFile > 0 && biggestFile < Fat32FileLimit => new(false, true, TargetSystem.Uefi, "FAT32",
            "Windows Setup on one FAT32 drive (GPT, UEFI), like Microsoft's own media tool makes it. Every file is under FAT32's 4 GB limit, so nothing is split."),
        "windows" => new(false, true, TargetSystem.Uefi, "NTFS",
            "Windows Setup for UEFI PCs (GPT, NTFS). install.wim or install.esd is over 4 GB, so NTFS keeps it one file. A hidden start-up partition with Microsoft's own start-up files lets every UEFI PC start it, Secure Boot included."),
        _ when kind.Length == 0 => new(true, true, TargetSystem.Uefi, "FAT32", "A drive image: written as it is, byte for byte, then read back to check it."),
        _ when hybrid => new(true, true, TargetSystem.Uefi, "FAT32",
            "This ISO is made to be written as it is (it carries its own partition table), so it's flashed byte for byte and read back."),
        _ => new(false, false, TargetSystem.BiosAndUefi, "FAT32", "Set up from the ISO's files as MBR for BIOS and UEFI on FAT32, which starts the most PCs."),
    };

    /// <summary>
    /// How big install.wim will likely be after converting an install.esd: ESD's solid compression is about a third smaller, so the
    /// estimate is 1.45 times the ESD. Used to pick NTFS when the WIM won't fit FAT32.
    /// </summary>
    public static long EstimatedWimBytes(long esdBytes) => (long)(esdBytes * 1.45);

    /// <summary>
    /// A rough range for converting install.esd (or a split set) to install.wim, in whole minutes rounded to 5: about 3 to 7 minutes a
    /// GB with maximum compression, about half that with fast. Shown before the drive is formatted (Ted, 2026-11-28).
    /// </summary>
    /// <summary>
    /// Each edition's share of the conversion's progress: the first does most of the work (every file is compressed once), and the
    /// editions after it mostly reuse those files, so they share the rest. Counting them equal made the time left read hours too long
    /// (Ted, 2026-11-28: "Two hours left?").
    /// </summary>
    public static (double From, double Width) EditionShare(int index, int count)
    {
        if (count <= 1) return (0, 1);
        const double first = 0.75; // Ted's run, 2026-11-28: edition 1 of 7 took 20 of 26 minutes
        if (index == 0) return (0, first);
        double rest = (1 - first) / (count - 1);
        return (first + rest * (index - 1), rest);
    }

    /// <summary>
    /// A Windows edition in plain words, and whether it's ticked to start with (Ted, 2026-11-28: "select a default edition that most people
    /// will need and provide a brief summary of each"). Ticked: Home, Home Single Language, Pro and Enterprise, so Setup can match the key
    /// a PC came with. Left out: N and KN editions (without media apps, for Europe and Korea) and editions that need a special key.
    /// </summary>
    public static (string About, bool Default) EditionInfo(string name)
    {
        var n = System.Text.RegularExpressions.Regex.Replace(name.Trim(), @"^Windows\s+\d+\s+", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        bool nEdition = System.Text.RegularExpressions.Regex.IsMatch(n, @"(^|\s)(N|KN)(\s|$)");
        bool kEdition = System.Text.RegularExpressions.Regex.IsMatch(n, @"(^|\s)K(\s|$)");
        var basic = System.Text.RegularExpressions.Regex.Replace(n, @"(^|\s)(N|KN|K)(?=\s|$)", "").Trim();
        basic = System.Text.RegularExpressions.Regex.Replace(basic, @"\s+", " ");
        string about = basic.ToLowerInvariant() switch
        {
            "home" => "For most home PCs. Matches the key most laptops and desktops come with.",
            "home single language" => "Home with one display language. Many laptops come with this key; Setup needs it to match.",
            "home china" => "Home for PCs sold in China.",
            "pro" => "Home plus BitLocker, Remote Desktop, Hyper-V and work features. The usual choice for built or bought-for-work PCs.",
            "pro education" => "Pro for schools. Only needed with a school's key.",
            "education" => "For schools, with Enterprise features. Only needed with a school's key.",
            "pro for workstations" => "Pro for high-end workstations (more processors and memory). Needs its own key.",
            "enterprise" => "For businesses with volume licensing. Needs a business key.",
            "enterprise multi-session" or "enterprise for virtual desktops" => "For shared virtual desktops in Azure. Not for a normal PC.",
            "iot enterprise" => "For devices like kiosks and tills. Needs its own key.",
            "se" or "cloud" => "For low-cost school laptops managed by the school.",
            _ => "A Windows edition from this image.",
        };
        if (nEdition) about = "Without media apps (Media Player, Camera and others), sold in Europe and Korea. Most people don't need it. " + about;
        else if (kEdition) about = "The Korean version, with links to other messaging apps. " + about;
        bool def = !nEdition && !kEdition && basic.ToLowerInvariant() is "home" or "home single language" or "pro" or "enterprise";
        return (about, def);
    }

    public static (int Low, int High) ConvertMinutes(long bytes, bool fast)
    {
        double gb = bytes / 1e9;
        double lo = gb * (fast ? 1.5 : 3), hi = gb * (fast ? 3.5 : 7);
        static int Round5(double m) => Math.Max(5, (int)Math.Round(m / 5) * 5);
        int l = Round5(lo), h = Round5(hi);
        return (l, Math.Max(h, l + 5));
    }

    /// <summary>Whether a path is the image's sources/install.esd.</summary>
    public static bool IsInstallEsd(string path) => path.Replace('\\', '/').TrimStart('/').Equals("sources/install.esd", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a path is a piece of a split install image: sources/install.swm, install2.swm, install3.swm…</summary>
    public static bool IsInstallSwm(string path) =>
        System.Text.RegularExpressions.Regex.IsMatch(path.Replace('\\', '/').TrimStart('/'), @"^sources/install\d*\.swm$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>The install image files that become one install.wim (Ted, 2026-11-28: "always converted into a .wim"): an ESD or a split set.</summary>
    public static bool IsConvertedInstall(string path) => IsInstallEsd(path) || IsInstallSwm(path);

    /// <summary>The largest file FAT32 can hold (4 GB less one byte).</summary>
    public const long Fat32FileLimit = 4L * 1024 * 1024 * 1024;

    /// <summary>
    /// Hides the start-up partition once it's written (Ted, 2026-11-28: one drive in Explorer, never a window popping open, "maximum
    /// compatibility"). It stays the last partition, so the main one is partition 1: older Windows shows only a removable drive's first
    /// partition, and Setup finds its files there. Its letter is removed and it's given the EFI system partition type (GPT
    /// c12a7328-…; MBR 0xEF): the type every UEFI firmware looks for, including picky ones that only start from it, and one Windows
    /// never mounts or gives a letter, so it stays hidden when the drive is plugged in again. GPT also gets hidden + no drive letter
    /// (0xC000000000000000) in case the type can't be set.
    /// </summary>
    public static List<string> HideStartScript(string startRoot, bool gpt)
    {
        var lines = new List<string> { "select volume " + startRoot.TrimEnd('\\', ':'), "remove all noerr" };
        if (gpt) lines.AddRange(["gpt attributes=0xC000000000000000", $"set id={EspGuid} override noerr"]);
        else lines.Add("set id=ef override noerr");
        return lines;
    }

    /// <summary>The EFI system partition type on GPT.</summary>
    public const string EspGuid = "c12a7328-f81f-11d2-ba4b-00a0c93ec93b";

    /// <summary>FAT32 partitions diskpart will format top out at 32 GB, so a bigger drive gets a 32 GB partition.</summary>
    public const int Fat32MaxMb = 32 * 1024 - 8;

    /// <summary>
    /// One partition for Windows Setup or a Linux live system: GPT or MBR (active, so BIOS starts it), formatted with the chosen file
    /// system, cluster size and label. The FAT32 partition is capped at 32 GB. An NTFS or exFAT drive for UEFI also gets a FAT32
    /// start-up partition of <paramref name="startMb"/> at the end.
    /// </summary>
    public static List<string> SetupDriveScript(int disk, long diskBytes, BootableUsbOptions o, int startMb = 300)
    {
        var lines = new List<string> { "rescan", $"select disk {disk}", "attributes disk clear readonly noerr", "online disk noerr", "clean" };
        lines.Add(o.Gpt ? "convert gpt" : "convert mbr noerr");
        bool fat32 = o.FileSystem.Equals("FAT32", StringComparison.OrdinalIgnoreCase);
        long diskMb = diskBytes / (1L << 20);
        if (NeedsStartPartition(o))
        {
            // The main partition first (active on MBR, so BIOS starts its bootmgr), then the FAT32 start-up partition UEFI reads.
            lines.Add($"create partition primary size={Math.Max(1, diskMb - startMb - 8)}");
            if (!o.Gpt) lines.Add("active");
            lines.Add(FormatLine(o.FileSystem, o.ClusterSize, Label(o.Label, o.FileSystem), o.QuickFormat));
            lines.Add("assign");
            lines.Add("create partition primary");
            // The small one is too small for FAT32: plain FAT (Ted, 2026-11-28, opt-in).
            lines.Add(FormatLine(UsesSmallStart(o) ? "FAT" : "FAT32", 0, StartLabel, quick: true));
            lines.Add("assign");
            return lines;
        }
        lines.Add(fat32 && diskMb > Fat32MaxMb ? $"create partition primary size={Fat32MaxMb}" : "create partition primary");
        if (!o.Gpt) lines.Add("active");
        lines.Add(FormatLine(o.FileSystem, o.ClusterSize, Label(o.Label, o.FileSystem), o.QuickFormat));
        lines.Add("assign");
        return lines;
    }

    /// <summary>
    /// Windows To Go: a 300 MB FAT32 start-up partition (EFI on GPT; active on MBR) and the rest NTFS for Windows. The two letters
    /// asked for are given so the caller knows where to apply Windows and its start-up files.
    /// </summary>
    public static List<string> WindowsToGoScript(int disk, bool gpt, char bootLetter, char windowsLetter, string label)
    {
        var lines = new List<string> { "rescan", $"select disk {disk}", "attributes disk clear readonly noerr", "online disk noerr", "clean" };
        if (gpt)
        {
            lines.Add("convert gpt");
            lines.Add("create partition efi size=300");
            lines.Add("format fs=fat32 quick label=\"SYSTEM\"");
            lines.Add($"assign letter={bootLetter}");
            lines.Add("create partition msr size=16");
        }
        else
        {
            lines.Add("convert mbr noerr");
            lines.Add("create partition primary size=300");
            lines.Add("format fs=fat32 quick label=\"SYSTEM\"");
            lines.Add("active");
            lines.Add($"assign letter={bootLetter}");
        }
        lines.Add("create partition primary");
        lines.Add(FormatLine("NTFS", 0, Label(label, "NTFS"), quick: true));
        lines.Add($"assign letter={windowsLetter}");
        return lines;
    }

    /// <summary>
    /// A diskpart script cut into one step per partition (Ted, 2026-11-28): <see cref="Partition"/> makes it (the first step also cleans
    /// and converts the disk; later ones start with select disk) and <see cref="Volume"/> holds its format and assign lines, which need
    /// the partition's volume. On some USB drives Windows makes that volume a moment after the partition, so the volume lines run on
    /// their own, after "select partition", and are tried again until the volume is there.
    /// </summary>
    public sealed record DiskpartStep(List<string> Partition, List<string> Volume);

    public static List<DiskpartStep> SplitDiskpart(int disk, IReadOnlyList<string> script)
    {
        var steps = new List<DiskpartStep>();
        var prefix = new List<string>();
        foreach (var line in script)
        {
            if (line.StartsWith("create partition", StringComparison.OrdinalIgnoreCase))
            {
                var part = steps.Count == 0 ? new List<string>(prefix) : new List<string> { $"select disk {disk}" };
                part.Add(line);
                steps.Add(new DiskpartStep(part, []));
            }
            else if (steps.Count == 0) prefix.Add(line);
            else if (IsVolumeLine(line)) steps[^1].Volume.Add(line);
            else steps[^1].Partition.Add(line);
        }
        if (steps.Count == 0) steps.Add(new DiskpartStep(prefix, []));
        return steps;
    }

    private static bool IsVolumeLine(string line) =>
        line.StartsWith("format", StringComparison.OrdinalIgnoreCase) || line.StartsWith("assign", StringComparison.OrdinalIgnoreCase);

    /// <summary>The number of the partition diskpart's "list partition" marks with * (the one just made), or null.</summary>
    public static int? SelectedPartition(string listOutput)
    {
        foreach (var line in listOutput.Split('\n'))
        {
            var m = System.Text.RegularExpressions.Regex.Match(line.Trim(), @"^\*\s*Partition\s+(\d+)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (m.Success) return int.Parse(m.Groups[1].Value);
        }
        return null;
    }

    private static string FormatLine(string fs, int cluster, string label, bool quick) =>
        $"format fs={fs.ToLowerInvariant()}" + (quick ? " quick" : "") + (cluster > 0 ? $" unit={cluster}" : "") + (label.Length > 0 ? $" label=\"{label}\"" : "");

    /// <summary>
    /// The drive's default name (Ted, 2026-11-28): the image's own volume name, as other USB tools keep it (CCCOMA_X64FRE_EN-US_DV9 for
    /// Windows, ARCH_202411, Ubuntu 24.04.1 LTS amd64), fitted to the file system by <see cref="Label"/>. Some Linux images find their
    /// files by that name, so keeping it matters. Only an image without one gets WINSETUP, LIVE USB or USB DRIVE.
    /// </summary>
    public static string DefaultLabel(string? imageLabel, bool windows, bool linux, string fs) =>
        Label(imageLabel ?? "", fs) is { Length: > 0 } own ? own : Label(windows ? "WINSETUP" : linux ? "LIVE USB" : "USB DRIVE", fs);

    /// <summary>The recent drive names list (Ted, 2026-11-28): newest first, no repeats (any case), at most 10.</summary>
    public static List<string> RememberName(IEnumerable<string> names, string name)
    {
        var list = new List<string>();
        if (name.Trim() is { Length: > 0 } n) list.Add(n);
        foreach (var old in names)
            if (old.Trim().Length > 0 && !list.Contains(old.Trim(), StringComparer.OrdinalIgnoreCase)) list.Add(old.Trim());
        return list.Take(10).ToList();
    }

    /// <summary>Reads the saved list ("a|b|c"); drive names never hold a |.</summary>
    public static List<string> ParseRecentNames(string? saved) =>
        RememberName((saved ?? "").Split('|'), "");

    /// <summary>How many characters a drive name can have on this file system: 32 on NTFS, 11 on FAT32 and exFAT.</summary>
    public static int LabelLimit(string fs) => fs.Equals("NTFS", StringComparison.OrdinalIgnoreCase) ? 32 : 11;

    /// <summary>A drive name diskpart takes: ASCII letters, digits, spaces, hyphens and underscores; 11 characters (capitals) on FAT, 32 on NTFS.</summary>
    public static string Label(string wanted, string fs)
    {
        var clean = new string((wanted ?? "").Where(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or ' ' or '-' or '_').ToArray()).Trim();
        bool fat = !fs.Equals("NTFS", StringComparison.OrdinalIgnoreCase);
        if (fat) clean = clean.ToUpperInvariant();
        int max = fat ? 11 : 32;
        return clean.Length > max ? clean[..max].TrimEnd() : clean;
    }

    /// <summary>Cluster sizes offered for each file system (bytes), the first being Windows' default for most drive sizes.</summary>
    /// <summary>
    /// The cluster size Windows' format picks for a partition of this size (Ted, 2026-11-28: shown as "4096 Bytes (Default)" and passed
    /// on explicitly): NTFS 4 KB; exFAT 4 KB up to 256 MB, 32 KB up to 32 GB, else 128 KB; FAT32 4 KB under 8 GB, 8 KB under 16 GB,
    /// 16 KB under 32 GB, else 32 KB. FAT32 partitions are capped at <see cref="Fat32MaxMb"/>. 0 when the size isn't known.
    /// </summary>
    public static int DefaultClusterSize(string fs, long partitionBytes)
    {
        if (partitionBytes <= 0) return 0;
        const long GB = 1L << 30;
        switch (fs.ToUpperInvariant())
        {
            case "NTFS": return 4096;
            case "EXFAT": return partitionBytes <= 256L << 20 ? 4096 : partitionBytes <= 32 * GB ? 32768 : 131072;
            default:
                long b = Math.Min(partitionBytes, (long)Fat32MaxMb << 20);
                return b < 8 * GB ? 4096 : b < 16 * GB ? 8192 : b < 32 * GB ? 16384 : 32768;
        }
    }

    public static IReadOnlyList<int> ClusterSizes(string fs) => fs.ToUpperInvariant() switch
    {
        "NTFS" => [4096, 8192, 16384, 32768, 65536],
        "EXFAT" => [32768, 4096, 16384, 65536, 131072],
        _ => [16384, 4096, 8192, 32768],
    };

    /// <summary>
    /// What can be picked for the drive's file system. FAT32 starts every PC. BIOS-only drives can also be NTFS or exFAT. A Windows
    /// image for UEFI can be NTFS or exFAT too (Ted, 2026-11-27): UEFI firmware only reads FAT32, so the drive then gets a small FAT32
    /// start-up partition (<see cref="NeedsStartPartition"/>). Linux and other images keep FAT32 for UEFI: their start-up loaders read
    /// their files from the partition they start from.
    /// </summary>
    public static IReadOnlyList<string> FileSystemsFor(TargetSystem target, bool linux = false) =>
        target == TargetSystem.Bios || !linux ? ["FAT32", "NTFS", "exFAT"] : ["FAT32"];

    /// <summary>A UEFI (or BIOS and UEFI) drive that isn't FAT32 needs a FAT32 start-up partition beside the main one.</summary>
    public static bool NeedsStartPartition(BootableUsbOptions o) =>
        o.Target != TargetSystem.Bios && !o.FileSystem.Equals("FAT32", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether this drive gets the small 1 MB start-up partition: only asked for, and only for an NTFS main partition.</summary>
    public static bool UsesSmallStart(BootableUsbOptions o) =>
        o.SmallStartPartition && NeedsStartPartition(o) && o.FileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase);

    /// <summary>The small start-up partition's size in MB.</summary>
    public const int SmallStartMb = 1;

    /// <summary>The small start-up partition's files: the embedded resource and where it goes on the partition.</summary>
    public static IReadOnlyList<(string Resource, string Path)> SmallStartFiles =>
    [
        ("bootaa64.efi", "EFI/Boot/bootaa64.efi"), ("bootia32.efi", "EFI/Boot/bootia32.efi"), ("bootx64.efi", "EFI/Boot/bootx64.efi"),
        ("ntfs_aa64.efi", "EFI/Rufus/ntfs_aa64.efi"), ("ntfs_ia32.efi", "EFI/Rufus/ntfs_ia32.efi"), ("ntfs_x64.efi", "EFI/Rufus/ntfs_x64.efi"),
    ];

    /// <summary>One of the small start-up partition's files (embedded in Kodiak Cleaner, unchanged).</summary>
    public static Stream OpenSmallStartFile(string resource) =>
        typeof(UsbPlans).Assembly.GetManifestResourceStream("KodiakCleaner.Core.UefiNtfs." + resource)
        ?? throw new FileNotFoundException("The start-up file " + resource + " is missing from this copy of Kodiak Cleaner.");

    /// <summary>The label of the FAT32 start-up partition.</summary>
    public const string StartLabel = "UEFI START";

    /// <summary>
    /// Files that go on the FAT32 start-up partition of a Windows setup drive: what UEFI starts (efi\) and what Windows' start-up
    /// files load from that same partition (boot\, bootmgr, bootmgr.efi, sources\boot.wim). Setup then finds sources\install.wim on
    /// the main partition.
    /// </summary>
    public static bool IsStartFile(string path)
    {
        var p = path.Replace('\\', '/').TrimStart('/');
        return p.StartsWith("efi/", StringComparison.OrdinalIgnoreCase) || p.StartsWith("boot/", StringComparison.OrdinalIgnoreCase)
            || p.Equals("bootmgr", StringComparison.OrdinalIgnoreCase) || p.Equals("bootmgr.efi", StringComparison.OrdinalIgnoreCase)
            || p.Equals("sources/boot.wim", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The start-up partition's size: its files plus room to spare, at least 300 MB.</summary>
    public static int StartPartitionMb(long startBytes) => (int)Math.Max(300, (startBytes >> 20) + 128);

    /// <summary>
    /// Windows Setup's answer file (autounattend.xml, at the root of the drive) for the chosen setup steps to skip. Setup reads it
    /// on its own; nothing else is changed in the Windows image.
    /// </summary>
    public static string Autounattend(WindowsSetupChoices c, string architecture = "amd64")
    {
        string arch = architecture is "arm64" or "x86" ? architecture : "amd64";
        string Component(string name, string body) =>
            $"    <component name=\"{name}\" processorArchitecture=\"{arch}\" publicKeyToken=\"31bf3856ad364e35\" language=\"neutral\" versionScope=\"nonSxS\" xmlns:wcm=\"http://schemas.microsoft.com/WMIConfig/2002/State\">\n{body}    </component>\n";
        string Run(int order, string path, string description) =>
            $"        <RunSynchronousCommand wcm:action=\"add\"><Order>{order}</Order><Path>{SecurityElement.Escape(path)}</Path><Description>{SecurityElement.Escape(description)}</Description></RunSynchronousCommand>\n";

        var xml = new StringBuilder();
        xml.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
        xml.Append("<!-- Made by Kodiak Cleaner: Windows Setup reads it from the drive and skips the steps below. -->\n");
        xml.Append("<unattend xmlns=\"urn:schemas-microsoft-com:unattend\">\n");

        if (c.SkipHardwareChecks)
        {
            var cmds = new StringBuilder();
            int n = 1;
            foreach (var check in new[] { "BypassTPMCheck", "BypassSecureBootCheck", "BypassRAMCheck" })
                cmds.Append(Run(n++, $"reg add HKLM\\SYSTEM\\Setup\\LabConfig /v {check} /t REG_DWORD /d 1 /f", $"Skip the {check[6..^5]} check"));
            xml.Append("  <settings pass=\"windowsPE\">\n");
            xml.Append(Component("Microsoft-Windows-Setup", "      <RunSynchronous>\n" + cmds + "      </RunSynchronous>\n"));
            xml.Append("  </settings>\n");
        }

        // The specialize pass runs as SYSTEM on the new Windows before the first sign-in: registry changes for the picked choices.
        var special = new List<(string Path, string What)>();
        if (c.SkipOnlineAccount)
            special.Add(("reg add HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\OOBE /v BypassNRO /t REG_DWORD /d 1 /f", "Allow setup without a Microsoft account"));
        if (c.NoAutoEncryption)
            special.Add(("reg add HKLM\\SYSTEM\\CurrentControlSet\\Control\\BitLocker /v PreventDeviceEncryption /t REG_DWORD /d 1 /f", "Don't turn on BitLocker device encryption automatically"));
        if (c.LeaveOutExtras)
            special.AddRange(ExtrasCommands);
        if (c.BlockOldBootManagers)
            special.Add(("cmd /c if exist %SystemRoot%\\System32\\SecureBootUpdates\\SkuSiPolicy.p7b (mountvol S: /s & copy /y %SystemRoot%\\System32\\SecureBootUpdates\\SkuSiPolicy.p7b S:\\EFI\\Microsoft\\Boot\\ & mountvol S: /d)",
                "Apply the boot manager block list (KB5042562)"));
        if (special.Count > 0)
        {
            xml.Append("  <settings pass=\"specialize\">\n");
            xml.Append(Component("Microsoft-Windows-Deployment", "      <RunSynchronous>\n" +
                string.Concat(special.Select((x, i) => Run(i + 1, x.Path, x.What))) + "      </RunSynchronous>\n"));
            xml.Append("  </settings>\n");
        }

        bool oobe = c.SkipPrivacyQuestions || c.LocalAccount.Length > 0 || c.Locale.Length > 0;
        if (oobe)
        {
            xml.Append("  <settings pass=\"oobeSystem\">\n");
            if (c.Locale.Length > 0)
            {
                var locale = SecurityElement.Escape(c.Locale);
                var keyboard = SecurityElement.Escape(c.KeyboardLayout.Length > 0 ? c.KeyboardLayout : c.Locale);
                xml.Append(Component("Microsoft-Windows-International-Core",
                    $"      <InputLocale>{keyboard}</InputLocale>\n      <SystemLocale>{locale}</SystemLocale>\n      <UserLocale>{locale}</UserLocale>\n"));
            }
            var shell = new StringBuilder();
            if (c.SkipPrivacyQuestions || c.LocalAccount.Length > 0)
            {
                shell.Append("      <OOBE>\n");
                if (c.SkipPrivacyQuestions) shell.Append("        <ProtectYourPC>3</ProtectYourPC>\n        <HideEULAPage>true</HideEULAPage>\n");
                if (c.LocalAccount.Length > 0) shell.Append("        <HideOnlineAccountScreens>true</HideOnlineAccountScreens>\n");
                shell.Append("      </OOBE>\n");
            }
            if (c.LocalAccount.Length > 0)
            {
                var name = SecurityElement.Escape(SafeAccountName(c.LocalAccount));
                shell.Append("      <UserAccounts>\n        <LocalAccounts>\n          <LocalAccount wcm:action=\"add\">\n" +
                             $"            <Name>{name}</Name>\n            <DisplayName>{name}</DisplayName>\n            <Group>Administrators</Group>\n" +
                             "            <Password><Value></Value><PlainText>true</PlainText></Password>\n" +
                             "          </LocalAccount>\n        </LocalAccounts>\n      </UserAccounts>\n");
                // No password is stored in the file: Windows asks for one at the first sign-in.
                shell.Append("      <FirstLogonCommands>\n        <SynchronousCommand wcm:action=\"add\"><Order>1</Order>" +
                             $"<CommandLine>net user &quot;{name}&quot; /logonpasswordchg:yes</CommandLine><Description>Ask for a password at first sign-in</Description></SynchronousCommand>\n" +
                             "      </FirstLogonCommands>\n");
            }
            if (shell.Length > 0) xml.Append(Component("Microsoft-Windows-Shell-Setup", shell.ToString()));
            xml.Append("  </settings>\n");
        }
        xml.Append("</unattend>\n");
        return xml.ToString();
    }

    /// <summary>
    /// Leave Out Extras: Copilot off by policy, suggested apps off, the Outlook and Dev Home installers setup queues removed, OneDrive's
    /// installer left out of new accounts, and Fast Startup off. Each ends with "exit /b 0" so a missing entry never stops setup.
    /// </summary>
    public static IReadOnlyList<(string Path, string What)> ExtrasCommands =>
    [
        ("reg add HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsCopilot /v TurnOffWindowsCopilot /t REG_DWORD /d 1 /f", "Turn off Copilot"),
        ("reg add HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent /v DisableWindowsConsumerFeatures /t REG_DWORD /d 1 /f", "Don't install suggested apps"),
        ("cmd /c reg delete HKLM\\SOFTWARE\\Microsoft\\WindowsUpdate\\Orchestrator\\UScheduler_Oobe\\OutlookUpdate /f & exit /b 0", "Don't install the new Outlook"),
        ("cmd /c reg delete HKLM\\SOFTWARE\\Microsoft\\WindowsUpdate\\Orchestrator\\UScheduler_Oobe\\DevHomeUpdate /f & exit /b 0", "Don't install Dev Home"),
        ("cmd /c reg load HKU\\KodiakDefault C:\\Users\\Default\\NTUSER.DAT & reg delete HKU\\KodiakDefault\\Software\\Microsoft\\Windows\\CurrentVersion\\Run /v OneDriveSetup /f & reg unload HKU\\KodiakDefault & exit /b 0", "Don't install OneDrive for new accounts"),
        ("reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power\" /v HiberbootEnabled /t REG_DWORD /d 0 /f", "Turn off Fast Startup"),
    ];

    /// <summary>A Windows account name: no \ / [ ] : ; | = , + * ? &lt; &gt; " @, at most 20 characters.</summary>
    public static string SafeAccountName(string name)
    {
        var clean = new string(name.Where(ch => !"\\/[]:;|=,+*?<>\"@".Contains(ch) && !char.IsControl(ch)).ToArray()).Trim().TrimEnd('.');
        if (clean.Length > 20) clean = clean[..20];
        return clean.Length == 0 ? "User" : clean;
    }

    /// <summary>
    /// Which live system a Linux image is, from its boot files: Ubuntu and its family use casper (persistence file "casper-rw",
    /// boot option "persistent"); Debian live uses live-boot (file "persistence" with persistence.conf, option "persistence").
    /// </summary>
    public static LinuxLive? DetectLinux(IEnumerable<string> paths)
    {
        var set = new HashSet<string>(paths.Select(p => p.Replace('\\', '/').TrimStart('/')), StringComparer.OrdinalIgnoreCase);
        if (set.Any(p => p.StartsWith("casper/", StringComparison.OrdinalIgnoreCase))) return LinuxLive.Casper;
        if (set.Any(p => p.StartsWith("live/", StringComparison.OrdinalIgnoreCase) && p.Contains("vmlinuz", StringComparison.OrdinalIgnoreCase))) return LinuxLive.DebianLive;
        return null;
    }

    public static string PersistenceFileName(LinuxLive kind) => kind == LinuxLive.Casper ? "casper-rw" : "persistence";
    public static string PersistenceBootOption(LinuxLive kind) => kind == LinuxLive.Casper ? "persistent" : "persistence";

    /// <summary>
    /// Adds the persistence boot option to every Linux kernel line of a GRUB or isolinux menu (lines starting "linux", "linuxefi" or
    /// "append"), once. Other lines are left exactly as they were.
    /// </summary>
    public static string AddBootOption(string menu, string option)
    {
        var lines = menu.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var t = lines[i].TrimStart();
            bool kernel = t.StartsWith("linux ", StringComparison.Ordinal) || t.StartsWith("linuxefi ", StringComparison.Ordinal)
                || t.StartsWith("append ", StringComparison.Ordinal) || t.StartsWith("APPEND ", StringComparison.Ordinal);
            if (!kernel) continue;
            var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Contains(option)) continue;
            // Before "---" (options after it are for the installed system), else at the end.
            int dashes = lines[i].IndexOf(" ---", StringComparison.Ordinal);
            lines[i] = dashes >= 0 ? lines[i][..dashes] + " " + option + lines[i][dashes..] : lines[i].TrimEnd() + " " + option;
        }
        return string.Join(menu.Contains("\r\n") ? "\r\n" : "\n", lines);
    }

    /// <summary>The Windows architecture of a setup image, from its UEFI boot file.</summary>
    /// <summary>The processor an image starts on, from its UEFI start-up files: "arm64" (only bootaa64.efi), "x86", else "amd64".</summary>
    public static string ImageArchitecture(IEnumerable<string> paths)
    {
        var set = paths.Select(p => p.Replace('\\', '/').TrimStart('/').ToLowerInvariant()).ToHashSet();
        if (set.Contains("efi/boot/bootaa64.efi") && !set.Contains("efi/boot/bootx64.efi")) return "arm64";
        if (set.Contains("efi/boot/bootia32.efi") && !set.Contains("efi/boot/bootx64.efi")) return "x86";
        return "amd64";
    }

    /// <summary>How an architecture is shown: "64-bit (x64)", "Arm64", "32-bit".</summary>
    public static string ArchitectureName(string arch) => arch switch { "arm64" => "Arm64", "x86" => "32-bit", _ => "64-bit (x64)" };

    public static string WindowsArchitecture(IEnumerable<string> paths)
    {
        var set = paths.Select(p => p.Replace('\\', '/').ToLowerInvariant()).ToHashSet();
        if (set.Contains("efi/boot/bootaa64.efi")) return "arm64";
        if (set.Contains("efi/boot/bootia32.efi") && !set.Contains("efi/boot/bootx64.efi")) return "x86";
        return "amd64";
    }

    /// <summary>
    /// Extended Label and Icon Files (Ted, 2026-11-28): which icon a drive made from this image gets. Windows Setup uses setup.exe's own
    /// icon from the image; Linux images get a plain lettered tile in a color for their family, worked out from the volume name and file
    /// name (no bundled brand logos); anything else a neutral tile.
    /// </summary>
    public static string IconFamily(bool windows, string? volumeName, string isoName)
    {
        if (windows) return "windows";
        var text = ((volumeName ?? "") + " " + isoName).ToLowerInvariant();
        foreach (var (key, words) in Families)
            if (words.Any(w => text.Contains(w, StringComparison.Ordinal))) return key;
        return "other";
    }

    // Order matters: Kubuntu and Xubuntu before Ubuntu.
    private static readonly (string Key, string[] Words)[] Families =
    [
        ("kubuntu", ["kubuntu"]), ("xubuntu", ["xubuntu"]), ("zorin", ["zorin"]), ("mint", ["linuxmint", "linux mint", "linux-mint", "mint-"]),
        ("ubuntu", ["ubuntu"]), ("fedora", ["fedora"]), ("debian", ["debian"]), ("opensuse", ["opensuse", "suse"]), ("arch", ["archlinux", "arch-", "arch_", "arch "]),
        ("linux", ["linux", "live"]),
    ];

    public static IReadOnlyList<string> IconFamilies => ["arch", "debian", "fedora", "kubuntu", "linux", "mint", "opensuse", "other", "ubuntu", "windows", "xubuntu", "zorin"];

    /// <summary>One family's icon (an .ico embedded in Kodiak Cleaner).</summary>
    public static Stream OpenIcon(string family) =>
        typeof(UsbPlans).Assembly.GetManifestResourceStream("KodiakCleaner.Core.UsbIcons." + family + ".ico")
        ?? throw new FileNotFoundException("The drive icon " + family + " is missing from this copy of Kodiak Cleaner.");

    /// <summary>
    /// The long drive name File Explorer shows (autorun.inf's label): "Windows Setup (64-bit)" for Windows, else the image's own volume
    /// name tidied ("Ubuntu 24.04.1 LTS amd64"), else its file name. At most 64 characters.
    /// </summary>
    public static string DriveTitle(bool windows, string? volumeName, string isoName, string architecture = "amd64")
    {
        string title;
        if (windows) title = "Windows Setup (" + (architecture switch { "arm64" => "Arm", "x86" => "32-bit", _ => "64-bit" }) + ")";
        else
        {
            var v = (volumeName ?? "").Replace('_', ' ').Trim();
            title = v.Count(char.IsLetter) >= 3 ? v : Path.GetFileNameWithoutExtension(isoName).Replace('_', ' ').Trim();
        }
        title = new string(title.Where(c => !char.IsControl(c) && c is not ('\r' or '\n' or '"')).ToArray()).Trim();
        if (title.Length == 0) title = "Bootable USB";
        return title.Length > 64 ? title[..64].TrimEnd() : title;
    }

    /// <summary>
    /// The name File Explorer shows for the drive: the drive name the user chose (so autorun.inf never renames the drive),
    /// else the image's long title from <see cref="DriveTitle"/>.
    /// </summary>
    public static string ExplorerLabel(string? driveName, bool windows, string? volumeName, string isoName, string architecture = "amd64")
    {
        var name = new string((driveName ?? "").Where(c => !char.IsControl(c) && c != '"').ToArray()).Trim();
        return name.Length > 0 ? name : DriveTitle(windows, volumeName, isoName, architecture);
    }

    /// <summary>autorun.inf with only a label and an icon (Windows never runs anything from a USB drive's autorun.inf).</summary>
    public static string AutorunInf(string label, string icon) => $"[AutoRun]\r\nlabel={label}\r\nicon={icon}\r\n";

    /// <summary>Windows setup images have sources/install.wim, .esd or split .swm files, and boot/bcd or efi/microsoft/boot/bcd.</summary>
    public static bool IsWindowsSetup(IEnumerable<string> paths)
    {
        var set = paths.Select(p => p.Replace('\\', '/').ToLowerInvariant()).ToHashSet();
        return (set.Contains("sources/install.wim") || set.Contains("sources/install.esd") || set.Contains("sources/install.swm"))
            && (set.Contains("boot/bcd") || set.Contains("efi/microsoft/boot/bcd"));
    }
}

public enum LinuxLive { Casper, DebianLive }
