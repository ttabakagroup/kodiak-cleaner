import Foundation

/// Drive Health on a schedule and from Terminal (the Windows edition's /drivehealth and the Linux edition's
/// --drive-health, Ted 2026-12-06).
///
///   KodiakCleaner --drive-health [diskN] [--report] [--json] [--notify] [--silent]
///   KodiakCleaner --drive-self-test=short|long|stop diskN     (needs smartctl)
///   KodiakCleaner --drive-health-deep diskN                   (reads every sector; asks for the administrator password)
///
/// Exit status (as on Windows and Linux): 5 when a drive should be replaced soon or now, 1 when the scan couldn't run, else 0.
/// Quick scans run by themselves from a launch agent (app.kodiakcleaner.drive-health), every week unless changed, with no
/// password. macOS has no way to start a root job on a schedule without installing a daemon, so scheduled deep scans
/// aren't offered on Mac.
public enum DriveHealthSchedule {
    public static let label = "app.kodiakcleaner.drive-health"
    public static let choices = [("off", "Off"), ("daily", "Every Day"), ("weekly", "Every Week"), ("monthly", "Every Month")]
    public static let flags = ["--drive-health", "--drive-health-deep", "--drive-surface"]

    public static func wants(_ arguments: [String]) -> Bool {
        arguments.contains { flags.contains($0) || $0.hasPrefix("--drive-self-test") }
    }

    /// launchd's StartCalendarInterval for a choice (12:30, Sunday for weekly, the 1st for monthly), or nil for Off.
    public static func calendar(_ choice: String) -> [[String: Int]]? {
        switch choice {
        case "daily": return [["Hour": 12, "Minute": 30]]
        case "weekly": return [["Weekday": 0, "Hour": 12, "Minute": 30]]
        case "monthly": return [["Day": 1, "Hour": 12, "Minute": 30]]
        default: return nil
        }
    }

    public static func agent(_ choice: String, executable: String) -> Data? {
        guard let calendar = calendar(choice) else { return nil }
        return Schedules.agentData(label: label, command: Schedules.command(executable, ["--drive-health", "--scheduled", "--notify", "--silent"], label: label),
                                   calendar: calendar)
    }

    /// Makes the launch agent match the setting. Returns a problem to show, or nil.
    @discardableResult
    public static func apply(_ choice: String, executable: String) -> String? {
        guard let data = agent(choice, executable: executable) else { Schedules.uninstall(label); return nil }
        return Schedules.install(label, data)
    }
}

public enum DriveHealthCommand {
    public static func value(_ args: [String], after flag: String) -> String? {
        guard let i = args.firstIndex(of: flag), i + 1 < args.count, !args[i + 1].hasPrefix("--") else { return nil }
        return args[i + 1]
    }

    public static func disk(_ text: String?) -> String? {
        guard var name = text else { return nil }
        if name.hasPrefix("/dev/r") { name = String(name.dropFirst(6)) } else if name.hasPrefix("/dev/") { name = String(name.dropFirst(5)) }
        return DriveHealth.validDisk(name) ? name : nil
    }

    public static func exitCode(_ checked: [(DriveHealth.Snapshot, [DriveHealth.Snapshot])]) -> Int32 {
        DriveHealth.worst(checked) >= .soon ? 5 : 0
    }

    public static func lines(_ checked: [(DriveHealth.Snapshot, [DriveHealth.Snapshot])]) -> [String] {
        var out: [String] = []
        for (s, history) in checked {
            out.append("\(s.name) (\(s.device)): \(s.outlook.name)")
            out += (s.reasons.isEmpty ? [s.outlook.summary] : s.reasons).map { "  - " + $0 }
            if let last = history.last { out.append("  " + DriveHealth.changeSummary(last, s)) }
        }
        return out
    }

    public static func json(_ checked: [(DriveHealth.Snapshot, [DriveHealth.Snapshot])]) -> String {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        return (try? encoder.encode(checked.map(\.0))).map { String(decoding: $0, as: UTF8.self) } ?? "[]"
    }

    /// The smartctl arguments for a self-test ("short", "long" or "stop").
    public static func selfTestArguments(_ kind: String, disk: String) -> [String]? {
        guard DriveHealth.validDisk(disk) else { return nil }
        switch kind {
        case "short": return ["-t", "short", "/dev/" + disk]
        case "long": return ["-t", "long", "/dev/" + disk]
        case "stop": return ["-X", "/dev/" + disk]
        default: return nil
        }
    }

    /// Asks a drive to test itself through smartctl. (ok, message)
    public static func selfTest(_ kind: String, disk: String) -> (Bool, String) {
        guard let tool = DriveHealth.smartctl else {
            return (false, "Self-tests need smartctl. Install it with Homebrew: brew install smartmontools")
        }
        guard let args = selfTestArguments(kind, disk: disk) else { return (false, "Not a whole disk or not a known test.") }
        let r = Run.program(tool, args, timeout: 60)
        let text = (r.output + r.error).split(separator: "\n").map(String.init).last { !$0.trimmingCharacters(in: .whitespaces).isEmpty } ?? ""
        return (r.code & 0b11 == 0, kind == "stop" ? "Self-test stopped." : r.code & 0b11 == 0 ? "Self-test started. " + text : "The drive didn't start a self-test. " + text)
    }

    /// The disk's size from diskutil (0 when unknown).
    public static func size(_ disk: String) -> Int64 {
        let r = Run.program("/usr/sbin/diskutil", ["info", "-plist", disk], timeout: 30)
        guard let data = r.output.data(using: .utf8),
              let p = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any] else { return 0 }
        return Int64(DriveHealth.int(p["TotalSize"]) ?? DriveHealth.int(p["Size"]) ?? 0)
    }

    /// `--drive-surface diskN FOLDER`, run as root by the administrator prompt: checks both, then scans and writes progress.
    public static func surface(_ args: [String]) -> Int32 {
        guard let i = args.firstIndex(of: "--drive-surface"), i + 2 < args.count, let disk = disk(args[i + 1]),
              DriveHealth.wholeDisks().contains(disk), DriveSurface.validFolder(args[i + 2]) else { return 2 }
        let folder = Paths.real(args[i + 2])
        let total = size(disk)
        guard total > 0 else { return 2 }
        let result = DriveSurface.scan(path: "/dev/r" + disk, size: total, stop: { FileManager.default.fileExists(atPath: folder + "/stop") },
                                       emit: { DriveSurface.save($0, to: folder) })
        return result.problem.isEmpty ? 0 : 1
    }
}
