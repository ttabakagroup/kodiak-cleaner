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

    public bool Any => SkipHardwareChecks || SkipOnlineAccount || SkipPrivacyQuestions || LocalAccount.Length > 0 || Locale.Length > 0;
}

/// <summary>
/// The scripts and files behind the USB tools, kept free of Windows calls so they can be tested anywhere: diskpart scripts for a
/// Windows install drive and for Windows To Go, Windows Setup's answer file, and the boot lines for Linux persistence.
/// </summary>
public static class UsbPlans
{
    /// <summary>FAT32 partitions diskpart will format top out at 32 GB, so a bigger drive gets a 32 GB partition.</summary>
    public const int Fat32MaxMb = 32 * 1024 - 8;

    /// <summary>
    /// One partition for Windows Setup or a Linux live system: GPT or MBR (active, so BIOS starts it), formatted with the chosen file
    /// system, cluster size and label. The FAT32 partition is capped at 32 GB.
    /// </summary>
    public static List<string> SetupDriveScript(int disk, long diskBytes, BootableUsbOptions o)
    {
        var lines = new List<string> { "rescan", $"select disk {disk}", "attributes disk clear readonly noerr", "online disk noerr", "clean" };
        lines.Add(o.Gpt ? "convert gpt" : "convert mbr noerr");
        bool fat32 = o.FileSystem.Equals("FAT32", StringComparison.OrdinalIgnoreCase);
        lines.Add(fat32 && diskBytes / (1L << 20) > Fat32MaxMb ? $"create partition primary size={Fat32MaxMb}" : "create partition primary");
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

    private static string FormatLine(string fs, int cluster, string label, bool quick) =>
        $"format fs={fs.ToLowerInvariant()}" + (quick ? " quick" : "") + (cluster > 0 ? $" unit={cluster}" : "") + (label.Length > 0 ? $" label=\"{label}\"" : "");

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
    public static IReadOnlyList<int> ClusterSizes(string fs) => fs.ToUpperInvariant() switch
    {
        "NTFS" => [4096, 8192, 16384, 32768, 65536],
        "EXFAT" => [32768, 4096, 16384, 65536, 131072],
        _ => [16384, 4096, 8192, 32768],
    };

    /// <summary>
    /// What can be picked for the drive's file system: UEFI starts only from FAT32 (every PC) on its own, so a UEFI drive is FAT32
    /// (a bigger install.wim is split); BIOS-only drives can also be NTFS or exFAT.
    /// </summary>
    public static IReadOnlyList<string> FileSystemsFor(TargetSystem target) =>
        target == TargetSystem.Bios ? ["FAT32", "NTFS", "exFAT"] : ["FAT32"];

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

        if (c.SkipOnlineAccount)
        {
            xml.Append("  <settings pass=\"specialize\">\n");
            xml.Append(Component("Microsoft-Windows-Deployment", "      <RunSynchronous>\n" +
                Run(1, "reg add HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\OOBE /v BypassNRO /t REG_DWORD /d 1 /f", "Allow setup without a Microsoft account") +
                "      </RunSynchronous>\n"));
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
    public static string WindowsArchitecture(IEnumerable<string> paths)
    {
        var set = paths.Select(p => p.Replace('\\', '/').ToLowerInvariant()).ToHashSet();
        if (set.Contains("efi/boot/bootaa64.efi")) return "arm64";
        if (set.Contains("efi/boot/bootia32.efi") && !set.Contains("efi/boot/bootx64.efi")) return "x86";
        return "amd64";
    }

    /// <summary>Windows setup images have sources/install.wim, .esd or split .swm files, and boot/bcd or efi/microsoft/boot/bcd.</summary>
    public static bool IsWindowsSetup(IEnumerable<string> paths)
    {
        var set = paths.Select(p => p.Replace('\\', '/').ToLowerInvariant()).ToHashSet();
        return (set.Contains("sources/install.wim") || set.Contains("sources/install.esd") || set.Contains("sources/install.swm"))
            && (set.Contains("boot/bcd") || set.Contains("efi/microsoft/boot/bcd"));
    }
}

public enum LinuxLive { Casper, DebianLive }
