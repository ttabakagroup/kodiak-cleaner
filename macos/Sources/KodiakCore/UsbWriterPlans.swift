import Foundation

/// What USB Writer does, as the Windows edition's USB Writer (Views/UsbDrivesTab.xaml, Core UsbPlans.cs) and the Linux
/// edition's usb_writer.py (Ted, 2026-12-06: "look as similar as possible, with the same interaction model"). Simple
/// picks Flash an Image or Bootable USB from the image; Advanced adds Save Drive as Image and Clone Drive.
public enum UsbMode: String, CaseIterable, Sendable {
    case flash, boot, save, clone

    public var name: String {
        switch self {
        case .flash: return "Flash an Image"
        case .boot: return "Bootable USB"
        case .save: return "Save Drive as Image"
        case .clone: return "Clone Drive"
        }
    }

    /// Advanced's Source choices, A to Z as on Windows (Multi-Boot USB and Windows To Go are Windows only).
    public static let advanced: [UsbMode] = [.boot, .clone, .flash, .save]
}

public struct UsbImageInfo: Equatable, Sendable {
    /// "windows", "linux", "other" (an ISO) or "" (a drive image).
    public var kind = ""
    public var hybrid = false
    public var arch = "amd64"
    public var volume = ""
    public var size: Int64 = 0
    public init() {}
}

public struct UsbJob: Codable, Equatable, Sendable {
    public var when: Double
    public var job: String
    public var image: String
    public var drive: String
    public var seconds: Double
    public var result: String
    public var size: Int64

    public init(when: Double, job: String, image: String, drive: String, seconds: Double, result: String, size: Int64 = 0) {
        self.when = when; self.job = job; self.image = image; self.drive = drive; self.seconds = seconds
        self.result = result; self.size = size
    }
}

public struct LinuxDownload: Sendable {
    public var name: String
    public var about: String
    public var page: String
}

extension UsbWriter {
    public static let downloadWindows = "https://www.microsoft.com/software-download/windows11"
    public static let downloadWindowsArm = "https://www.microsoft.com/software-download/windows11arm64"
    public static let fat32FileLimit: Int64 = 4 * 1024 * 1024 * 1024 - 1
    public static let swmPartMB = 3800

    /// Download Linux: the same systems as Windows and Linux, A to Z. Kodiak Cleaner for Mac never goes online itself,
    /// so each opens its project's own download page in your browser.
    public static let linuxDownloads: [LinuxDownload] = [
        LinuxDownload(name: "Arch Linux", about: "For people who like to build their own system; starts as a text installer.", page: "https://archlinux.org/download/"),
        LinuxDownload(name: "Debian", about: "Stable and long lasting, with the GNOME desktop. Live, so you can try it before installing.", page: "https://www.debian.org/CD/live/"),
        LinuxDownload(name: "Fedora Workstation", about: "Up-to-date and polished, with the GNOME desktop.", page: "https://fedoraproject.org/workstation/download"),
        LinuxDownload(name: "Kubuntu (LTS)", about: "Ubuntu with the KDE Plasma desktop, which feels familiar after Windows. Long-term support.", page: "https://kubuntu.org/getkubuntu/"),
        LinuxDownload(name: "Linux Mint", about: "The Cinnamon desktop, laid out like Windows. A popular first Linux.", page: "https://linuxmint.com/download.php"),
        LinuxDownload(name: "openSUSE Tumbleweed", about: "Always the newest programs, tested before each update.", page: "https://get.opensuse.org/tumbleweed/"),
        LinuxDownload(name: "Ubuntu (LTS)", about: "The most used Linux desktop. Long-term support: five years of updates.", page: "https://ubuntu.com/download/desktop"),
        LinuxDownload(name: "Ubuntu (LTS) for Arm", about: "The same Ubuntu for Arm64 PCs, such as Snapdragon laptops. Starts only on Arm PCs.", page: "https://ubuntu.com/download/desktop"),
        LinuxDownload(name: "Xubuntu (LTS)", about: "Ubuntu with the light Xfce desktop, good on older PCs. Long-term support.", page: "https://xubuntu.org/download/"),
        LinuxDownload(name: "Zorin OS", about: "Looks and works like Windows, built on Ubuntu. The free Core edition.", page: "https://zorin.com/os/download/"),
    ]

    // MARK: What the image is

    /// An image whose first sector holds a partition table starts a PC when written as it is (Windows' IsHybridImage).
    public static func isHybrid(_ sector: [UInt8]) -> Bool {
        guard sector.count >= 512, sector[510] == 0x55, sector[511] == 0xAA else { return false }
        return (0..<4).contains { sector[446 + 16 * $0 + 4] != 0 }
    }

    public static func inspect(_ path: String) -> UsbImageInfo {
        var info = UsbImageInfo()
        guard let handle = FileHandle(forReadingAtPath: path) else { return info }
        defer { try? handle.close() }
        info.size = Int64((try? handle.seekToEnd()) ?? 0)
        try? handle.seek(toOffset: 0)
        let first = [UInt8]((try? handle.read(upToCount: 512)) ?? Data())
        try? handle.seek(toOffset: 16 * 2048)
        let pvd = [UInt8]((try? handle.read(upToCount: 2048)) ?? Data())
        info.hybrid = isHybrid(first)
        let name = (path as NSString).lastPathComponent
        if pvd.count >= 72, Array(pvd[1..<6]) == Array("CD001".utf8) {
            info.volume = String(decoding: pvd[40..<72], as: UTF8.self).trimmingCharacters(in: .whitespaces)
            let windowsVolume = info.volume.range(of: #"(X64FRE|A64FRE|X86FRE|^CCCOMA|^CPBA|^CENA|^ESD-ISO|^WIN1[01])"#,
                                                  options: [.regularExpression, .caseInsensitive]) != nil
            let windowsName = name.range(of: #"win(dows)?[ _-]?1[01]"#, options: [.regularExpression, .caseInsensitive]) != nil
            info.kind = windowsVolume || windowsName ? "windows" : info.hybrid ? "linux" : "other"
            if (info.volume + " " + name).range(of: #"A64FRE|arm64|aarch64"#, options: [.regularExpression, .caseInsensitive]) != nil {
                info.arch = "arm64"
            }
        }
        return info
    }

    public static func imageText(_ path: String, _ info: UsbImageInfo) -> String {
        let name = (path as NSString).lastPathComponent, size = DriveHealth.sizeText(info.size)
        let arch = info.arch == "arm64" ? "Arm64" : "x64"
        switch info.kind {
        case "windows": return "\(name), \(size). Windows Setup for \(arch) PCs."
        case "linux": return "\(name), \(size). A Linux live system, for \(arch) PCs."
        case "other": return "\(name), \(size). A disc image. Bootable USB copies its files; Flash an Image writes it as it is."
        default: return "\(name), \(size). A drive image: flash it as it is."
        }
    }

    /// (mode, why) for Simple, as Windows' UsbPlans.Auto, for what a Mac can make.
    public static func plan(_ info: UsbImageInfo) -> (mode: UsbMode, why: String) {
        switch info.kind {
        case "windows":
            return (.boot, "Windows Setup on one FAT32 drive (UEFI), like Microsoft's own media tool makes it. A Windows image over FAT32's 4 GB limit is split into parts Setup reads.")
        case "":
            return (.flash, "A drive image: written as it is, byte for byte, then read back to check it.")
        default:
            if info.hybrid {
                return (.flash, "This ISO is made to be written as it is (it carries its own partition table), so it's flashed byte for byte and read back.")
            }
            return (.boot, "Set up from the ISO's files on FAT32, which UEFI PCs start.")
        }
    }

    /// The drive name: the image's own volume name, else its file name (FAT32: 11 characters, capitals).
    public static func defaultLabel(_ path: String, _ info: UsbImageInfo) -> String {
        let raw = info.volume.isEmpty ? ((path as NSString).lastPathComponent as NSString).deletingPathExtension : info.volume
        let label = DiskFormat(.fat32, gpt: false, label: raw.uppercased().replacingOccurrences(of: ".", with: " ")).safeLabel
        return label.isEmpty ? "USB DRIVE" : label
    }

    public static func labelWarning(_ name: String) -> String {
        let fitted = DiskFormat(.fat32, gpt: false, label: name).safeLabel
        if !name.isEmpty && fitted != name.uppercased().trimmingCharacters(in: .whitespaces) {
            return "FAT32 keeps 11 characters, capitals only: the drive will show \(fitted.isEmpty ? "no name" : fitted)."
        }
        return ""
    }

    // MARK: Drives

    /// External drives and memory cards (every listed disk with Show Non-USB Drives on).
    public static func drives(_ disks: [WipeDisk], showEvery: Bool) -> [WipeDisk] {
        showEvery ? disks : disks.filter { !$0.isInternal }
    }

    public static func driveText(_ disk: WipeDisk?, mode: UsbMode, foundAny: Bool) -> String {
        guard let disk else { return foundAny ? "Pick a drive." : "No USB drive found. Plug one in and click Refresh." }
        let what = mode == .save ? "It's only read, never changed." : "Everything on it will be replaced."
        return "\(disk.kindName), \(DriveHealth.sizeText(disk.size)), \(disk.volumesText). \(what)"
    }

    public static func eraseText(_ disk: WipeDisk?) -> String {
        guard let disk else { return "The drive will be formatted: every partition is removed and everything on it is deleted." }
        return "\(disk.name) (\(DriveHealth.sizeText(disk.size))) will be formatted: every partition is removed and everything on it is deleted."
    }

    public static func startLabel(_ mode: UsbMode) -> String {
        switch mode {
        case .flash: return "Flash"
        case .boot: return "Make Bootable USB"
        case .save: return "Save Drive as Image…"
        case .clone: return "Clone Drive"
        }
    }

    public static func startCaption(_ mode: UsbMode) -> String {
        switch mode {
        case .clone: return "Every sector of the source is copied onto the target, which is erased."
        case .save: return "The drive is only read, never changed. Needs the administrator password."
        default: return "Everything on the drive is replaced. Kodiak Cleaner asks once more before it starts, and needs the administrator password to write a whole drive."
        }
    }

    public static func detailsText(_ disk: WipeDisk) -> String {
        var rows = [("Identifier", disk.id), ("Model", disk.mediaName.isEmpty ? "Not reported" : disk.mediaName),
                    ("Size", DriveHealth.sizeText(disk.size)), ("Type", disk.kindName),
                    ("Connection", disk.bus.isEmpty ? "Not reported" : disk.bus), ("Internal", disk.isInternal ? "Yes" : "No"),
                    ("Volumes", disk.volumesText)]
        if let reason = disk.reason { rows.append(("Can't Be Written", reason)) }
        return rows.map { "\($0.0): \($0.1)" }.joined(separator: "\n")
    }

    // MARK: Windows Setup's answer file (Windows' UsbPlans.Autounattend; same text as Windows and Linux)

    public static let setupChoices: [(key: String, title: String, help: String)] = [
        ("skip_hardware", "Remove the TPM, Secure Boot and Memory Checks", "Lets Windows 11 install on PCs without TPM 2.0, Secure Boot or 4 GB of memory. Microsoft may not update unsupported PCs."),
        ("skip_online", "Don't Require a Microsoft Account", "Setup can finish offline with a local account, without signing in to Microsoft."),
        ("skip_privacy", "Skip the Privacy Questions", "Setup answers them with the most private choices."),
        ("no_encryption", "Don't Turn On BitLocker by Itself", "Windows won't encrypt the drive on its own after setup."),
        ("no_extras", "Leave Out Extras", "No Copilot, suggested apps, new Outlook, Dev Home or OneDrive installer, and Fast Startup off."),
    ]
    public static let simpleChoices: Set<String> = ["skip_online", "skip_hardware"]

    static let extrasCommands: [(String, String)] = [
        (#"reg add HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot /v TurnOffWindowsCopilot /t REG_DWORD /d 1 /f"#, "Turn off Copilot"),
        (#"reg add HKLM\SOFTWARE\Policies\Microsoft\Windows\CloudContent /v DisableWindowsConsumerFeatures /t REG_DWORD /d 1 /f"#, "Don't install suggested apps"),
        (#"cmd /c reg delete HKLM\SOFTWARE\Microsoft\WindowsUpdate\Orchestrator\UScheduler_Oobe\OutlookUpdate /f & exit /b 0"#, "Don't install the new Outlook"),
        (#"cmd /c reg delete HKLM\SOFTWARE\Microsoft\WindowsUpdate\Orchestrator\UScheduler_Oobe\DevHomeUpdate /f & exit /b 0"#, "Don't install Dev Home"),
        (#"cmd /c reg load HKU\KodiakDefault C:\Users\Default\NTUSER.DAT & reg delete HKU\KodiakDefault\Software\Microsoft\Windows\CurrentVersion\Run /v OneDriveSetup /f & reg unload HKU\KodiakDefault & exit /b 0"#, "Don't install OneDrive for new accounts"),
        (#"reg add "HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power" /v HiberbootEnabled /t REG_DWORD /d 0 /f"#, "Turn off Fast Startup"),
    ]

    static func xmlEscape(_ text: String) -> String {
        text.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;")
    }

    public static func safeAccountName(_ name: String) -> String {
        let banned = Set("\\/[]:;|=,+*?<>\"@")
        var clean = String(name.filter { !banned.contains($0) && ($0.asciiValue ?? 32) >= 32 }).trimmingCharacters(in: .whitespaces)
        while clean.hasSuffix(".") { clean.removeLast() }
        return clean.isEmpty ? "User" : String(clean.prefix(20))
    }

    /// Windows Setup's answer file for the ticked choices ("" when none).
    public static func autounattend(_ choices: Set<String>, arch: String = "amd64", account: String = "") -> String {
        if choices.isDisjoint(with: Set(setupChoices.map { $0.key })) && account.isEmpty { return "" }
        let arch = ["arm64", "x86"].contains(arch) ? arch : "amd64"
        func component(_ name: String, _ body: String) -> String {
            "    <component name=\"\(name)\" processorArchitecture=\"\(arch)\" publicKeyToken=\"31bf3856ad364e35\" language=\"neutral\" versionScope=\"nonSxS\" xmlns:wcm=\"http://schemas.microsoft.com/WMIConfig/2002/State\">\n\(body)    </component>\n"
        }
        func run(_ order: Int, _ path: String, _ what: String) -> String {
            "        <RunSynchronousCommand wcm:action=\"add\"><Order>\(order)</Order><Path>\(xmlEscape(path))</Path><Description>\(xmlEscape(what))</Description></RunSynchronousCommand>\n"
        }
        var xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<!-- Made by Kodiak Cleaner: Windows Setup reads it from the drive and skips the steps below. -->\n<unattend xmlns=\"urn:schemas-microsoft-com:unattend\">\n"
        if choices.contains("skip_hardware") {
            let checks = ["BypassTPMCheck", "BypassSecureBootCheck", "BypassRAMCheck"]
            let cmds = checks.enumerated().map { i, check in
                run(i + 1, "reg add HKLM\\SYSTEM\\Setup\\LabConfig /v \(check) /t REG_DWORD /d 1 /f", "Skip the \(check.dropFirst(6).dropLast(5)) check")
            }.joined()
            xml += "  <settings pass=\"windowsPE\">\n" + component("Microsoft-Windows-Setup", "      <RunSynchronous>\n" + cmds + "      </RunSynchronous>\n") + "  </settings>\n"
        }
        var special: [(String, String)] = []
        if choices.contains("skip_online") {
            special.append((#"reg add HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE /v BypassNRO /t REG_DWORD /d 1 /f"#, "Allow setup without a Microsoft account"))
        }
        if choices.contains("no_encryption") {
            special.append((#"reg add HKLM\SYSTEM\CurrentControlSet\Control\BitLocker /v PreventDeviceEncryption /t REG_DWORD /d 1 /f"#, "Don't turn on BitLocker device encryption automatically"))
        }
        if choices.contains("no_extras") { special += extrasCommands }
        if !special.isEmpty {
            let cmds = special.enumerated().map { run($0.offset + 1, $0.element.0, $0.element.1) }.joined()
            xml += "  <settings pass=\"specialize\">\n" + component("Microsoft-Windows-Deployment", "      <RunSynchronous>\n" + cmds + "      </RunSynchronous>\n") + "  </settings>\n"
        }
        if choices.contains("skip_privacy") || !account.isEmpty {
            var shell = "      <OOBE>\n"
            if choices.contains("skip_privacy") { shell += "        <ProtectYourPC>3</ProtectYourPC>\n        <HideEULAPage>true</HideEULAPage>\n" }
            if !account.isEmpty { shell += "        <HideOnlineAccountScreens>true</HideOnlineAccountScreens>\n" }
            shell += "      </OOBE>\n"
            if !account.isEmpty {
                let name = xmlEscape(safeAccountName(account))
                shell += "      <UserAccounts>\n        <LocalAccounts>\n          <LocalAccount wcm:action=\"add\">\n"
                    + "            <Name>\(name)</Name>\n            <DisplayName>\(name)</DisplayName>\n            <Group>Administrators</Group>\n"
                    + "            <Password><Value></Value><PlainText>true</PlainText></Password>\n          </LocalAccount>\n        </LocalAccounts>\n      </UserAccounts>\n"
                    + "      <FirstLogonCommands>\n        <SynchronousCommand wcm:action=\"add\"><Order>1</Order><CommandLine>net user &quot;\(name)&quot; /logonpasswordchg:yes</CommandLine><Description>Ask for a password at first sign-in</Description></SynchronousCommand>\n      </FirstLogonCommands>\n"
            }
            xml += "  <settings pass=\"oobeSystem\">\n" + component("Microsoft-Windows-Shell-Setup", shell) + "  </settings>\n"
        }
        return xml + "</unattend>\n"
    }

    // MARK: Administrator scripts (one password prompt each; markers in the log as script() writes them)

    /// Bootable USB: one FAT32 partition (MBR, or GPT with the EFI partition diskutil adds), the image's files copied onto
    /// it, a Windows image over 4 GB split with wimlib-imagex (Homebrew) and the answer file. STAGE: lines name each step.
    public static func bootScript(image: String, disk: String, label: String, gpt: Bool, unattend: String, verify: Bool,
                                  log: String, stopFile: String) -> String {
        precondition(WipeDisks.isWholeDisk(disk), "Not a whole disk: \(disk)")
        let q = DiskEraser.shellQuote
        let out = ">> \(q(log)) 2>&1"
        let name = DiskFormat(.fat32, gpt: gpt, label: label).safeLabel
        let part = "/dev/\(disk)s\(gpt ? 2 : 1)"
        let stopCheck = "[ -e \(q(stopFile)) ] && { echo STOPPED \(out); cleanup; exit 1; }"
        var lines = [
            "work=$(/usr/bin/mktemp -d /tmp/kodiak-usb.XXXXXX) || exit 1",
            "cleanup() { /sbin/umount \"$work/usb\" >/dev/null 2>&1; /usr/bin/hdiutil detach \"$work/image\" >/dev/null 2>&1; /bin/rm -rf \"$work\"; }",
            "/bin/mkdir \"$work/image\" \"$work/usb\"",
            "echo STAGE:format \(out)",
            "/usr/sbin/diskutil unmountDisk force /dev/\(disk) \(out) || { echo WRITE-EXIT:1 \(out); cleanup; exit 1; }",
            "/usr/sbin/diskutil eraseDisk 'MS-DOS FAT32' \(q(name.isEmpty ? "USB DRIVE" : name)) \(gpt ? "GPT" : "MBR") /dev/\(disk) \(out) || { echo WRITE-EXIT:2 \(out); cleanup; exit 1; }",
            stopCheck,
            "/usr/bin/hdiutil attach -nobrowse -readonly -noverify -mountpoint \"$work/image\" \(q(image)) \(out) || { echo WRITE-EXIT:3 \(out); cleanup; exit 1; }",
            "/usr/sbin/diskutil unmount \(part) \(out)",
            "/sbin/mount -t msdos \(part) \"$work/usb\" \(out) || { echo WRITE-EXIT:4 \(out); cleanup; exit 1; }",
            "echo STAGE:copy \(out)",
            "/usr/bin/rsync -r --exclude=/sources/install.wim \"$work/image/\" \"$work/usb/\" \(out) || { echo WRITE-EXIT:5 \(out); cleanup; exit 1; }",
            stopCheck,
            "wim=\"$work/image/sources/install.wim\"",
            "if [ -f \"$wim\" ]; then",
            "  if [ $(/usr/bin/stat -f %z \"$wim\") -gt \(fat32FileLimit) ]; then",
            "    echo STAGE:split \(out)",
            "    wl=$(for p in /opt/homebrew/bin/wimlib-imagex /usr/local/bin/wimlib-imagex; do [ -x $p ] && echo $p && break; done)",
            "    [ -n \"$wl\" ] || { echo NEEDS-WIMLIB \(out); echo WRITE-EXIT:6 \(out); cleanup; exit 1; }",
            "    \"$wl\" split \"$wim\" \"$work/usb/sources/install.swm\" \(swmPartMB) \(out) || { echo WRITE-EXIT:7 \(out); cleanup; exit 1; }",
            "  else",
            "    /bin/cp \"$wim\" \"$work/usb/sources/install.wim\" \(out) || { echo WRITE-EXIT:5 \(out); cleanup; exit 1; }",
            "  fi",
            "fi",
        ]
        if !unattend.isEmpty {
            lines.append("/usr/bin/printf '%s' \(q(unattend)) > \"$work/usb/autounattend.xml\"")
        }
        lines.append("/bin/sync; echo WRITE-EXIT:0 \(out)")
        if verify {
            lines.append("echo STAGE:verify \(out)")
            lines.append("/usr/bin/diff -rq -x install.wim -x 'install*.swm' -x autounattend.xml \"$work/image\" \"$work/usb\" \(out); echo VERIFY-EXIT:$? \(out)")
        }
        lines.append("cleanup")
        lines.append("/usr/sbin/diskutil eject /dev/\(disk) \(out)")
        lines.append("exit 0")
        return lines.joined(separator: "\n")
    }

    /// dd from one place to another with Stop, then an optional byte compare.
    static func copyScript(from source: String, to target: String, size: Int64, verify: Bool, log: String, stopFile: String,
                           before: [String], after: [String]) -> String {
        let q = DiskEraser.shellQuote
        let out = ">> \(q(log)) 2>&1"
        var lines = before
        lines += [
            "/bin/dd if=\(q(source)) of=\(q(target)) bs=4m status=progress \(out) & pid=$!",
            "while kill -0 $pid 2>/dev/null; do if [ -e \(q(stopFile)) ]; then kill $pid; echo STOPPED \(out); fi; sleep 1; done",
            "wait $pid; code=$?; /bin/sync; echo WRITE-EXIT:$code \(out)",
            "[ -e \(q(stopFile)) ] && exit 1",
            "[ $code -ne 0 ] && exit $code",
        ]
        if verify { lines.append("/usr/bin/cmp -n \(size) \(q(source)) \(q(target)) \(out); echo VERIFY-EXIT:$? \(out)") }
        lines += after
        lines.append("exit 0")
        return lines.joined(separator: "\n")
    }

    /// Save Drive as Image: the drive is only read; the file is then given to you (owner uid:gid).
    public static func saveScript(disk: String, target: String, owner: String, log: String, stopFile: String) -> String {
        precondition(WipeDisks.isWholeDisk(disk), "Not a whole disk: \(disk)")
        let q = DiskEraser.shellQuote
        return copyScript(from: "/dev/r\(disk)", to: target, size: 0, verify: false, log: log, stopFile: stopFile, before: [],
                          after: ["/usr/sbin/chown \(owner) \(q(target))"])
    }

    /// Clone Drive: every sector of source onto target, then compared.
    public static func cloneScript(source: String, target: String, size: Int64, verify: Bool, log: String, stopFile: String) -> String {
        precondition(WipeDisks.isWholeDisk(source) && WipeDisks.isWholeDisk(target) && source != target, "Not two whole disks")
        let out = ">> \(DiskEraser.shellQuote(log)) 2>&1"
        return copyScript(from: "/dev/r\(source)", to: "/dev/r\(target)", size: size, verify: verify, log: log, stopFile: stopFile,
                          before: ["/usr/sbin/diskutil unmountDisk force /dev/\(target) \(out) || { echo WRITE-EXIT:1 \(out); exit 1; }",
                                   "/usr/sbin/diskutil unmountDisk /dev/\(source) \(out)"],
                          after: ["/usr/sbin/diskutil eject /dev/\(target) \(out)"])
    }

    /// Factory Defaults…: one partition as the drive came (Drive Wiper's recommended format).
    public static func factoryScript(disk: WipeDisk, log: String) -> (script: String, format: DiskFormat) {
        precondition(WipeDisks.isWholeDisk(disk.id), "Not a whole disk: \(disk.id)")
        let format = WipeMethods.recommended(kind: disk.kind, size: disk.size, label: "")
        let q = DiskEraser.shellQuote
        let out = ">> \(q(log)) 2>&1"
        let args = DiskEraser.setupArguments(disk: disk.id, format: format).map(q).joined(separator: " ")
        return (["/usr/sbin/diskutil unmountDisk force /dev/\(disk.id) \(out)",
                 "/usr/sbin/diskutil \(args) \(out); echo WRITE-EXIT:$? \(out)"].joined(separator: "\n"), format)
    }

    /// The step a Bootable USB log reached, for the status line.
    public static func stageText(_ log: String) -> String? {
        guard let line = log.split(separator: "\n").last(where: { $0.hasPrefix("STAGE:") }) else { return nil }
        switch line.dropFirst(6) {
        case "format": return "Formatting the drive…"
        case "copy": return "Copying the image's files…"
        case "split": return "Splitting the Windows image into parts FAT32 can hold…"
        case "verify": return "Checking every file against the image…"
        default: return nil
        }
    }

    public static func bootOutcome(_ log: String, _ state: LogState, verify: Bool, adminError: String) -> (ok: Bool, message: String) {
        if log.contains("NEEDS-WIMLIB") {
            return (false, "This Windows image is over FAT32's 4 GB limit and has to be split, which needs wimlib (brew install wimlib). Nothing else was changed after formatting.")
        }
        switch state.writeExit {
        case 2: return (false, "macOS couldn't format the drive.")
        case 3: return (false, "macOS couldn't open the image.")
        case 5: return (false, "Copying the files failed. The drive may be too small, failing or was unplugged.")
        default: break
        }
        if state.writeExit == 0 && verify && state.verifyExit != 0 && state.verifyExit != nil {
            return (false, "Made, but some files didn't read back the same. The drive may be failing.")
        }
        if state.writeExit == 0 { return (true, verify ? "Made and checked. The drive is ready and has been ejected." : "Made. The drive is ready and has been ejected.") }
        return outcome(state, verify: verify, adminCode: 1, adminError: adminError)
    }

    // MARK: History (Windows' JobHistory: kept only on this Mac) and drive names used before

    public static var historyFile: String { Paths.appSupport + "/USB Writer History.json" }
    public static var namesFile: String { Paths.appSupport + "/USB Writer Names.json" }

    public static func history(_ path: String? = nil) -> [UsbJob] {
        guard let data = FileManager.default.contents(atPath: path ?? historyFile),
              let items = try? JSONDecoder().decode([UsbJob].self, from: data) else { return [] }
        return items
    }

    static func saveJSON<T: Encodable>(_ value: T, _ path: String) {
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        if let data = try? JSONEncoder().encode(value) { try? data.write(to: URL(fileURLWithPath: path), options: .atomic) }
    }

    public static func record(_ job: UsbJob, path: String? = nil) {
        saveJSON(Array((history(path) + [job]).suffix(200)), path ?? historyFile)
    }

    public static func removeHistory(_ indexes: Set<Int>, path: String? = nil) {
        saveJSON(history(path).enumerated().filter { !indexes.contains($0.offset) }.map { $0.element }, path ?? historyFile)
    }

    public static func clearHistory(path: String? = nil) { saveJSON([UsbJob](), path ?? historyFile) }

    public static func timeText(_ seconds: Double) -> String {
        let s = Int(seconds)
        return s >= 60 ? "\(s / 60) min \(s % 60) s" : "\(s) s"
    }

    public static func historyCSV(_ items: [UsbJob]) -> String {
        func cell(_ value: String) -> String {
            var text = value
            if let first = text.first, "=+-@".contains(first) { text = "'" + text }
            return "\"" + text.replacingOccurrences(of: "\"", with: "\"\"") + "\""
        }
        let format = DateFormatter()
        format.dateFormat = "yyyy-MM-dd HH:mm"
        var rows = ["Date,Job,Image,Drive,Time,Result"]
        for i in items {
            rows.append([format.string(from: Date(timeIntervalSince1970: i.when)), i.job, i.image, i.drive, timeText(i.seconds), i.result]
                .map(cell).joined(separator: ","))
        }
        return rows.joined(separator: "\n") + "\n"
    }

    public static func usedNames(_ path: String? = nil) -> [String] {
        guard let data = FileManager.default.contents(atPath: path ?? namesFile),
              let items = try? JSONDecoder().decode([String].self, from: data) else { return [] }
        return Array(items.filter { !$0.trimmingCharacters(in: .whitespaces).isEmpty }.prefix(8))
    }

    public static func rememberName(_ name: String, path: String? = nil) {
        let name = name.trimmingCharacters(in: .whitespaces)
        guard !name.isEmpty else { return }
        let items = [name] + usedNames(path).filter { $0.lowercased() != name.lowercased() }
        saveJSON(Array(items.prefix(8)), path ?? namesFile)
    }

    public static func clearNames(path: String? = nil) { saveJSON([String](), path ?? namesFile) }
}
