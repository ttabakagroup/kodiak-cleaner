import Foundation

/// Check My PC (Ted, 2026-12-06; the Windows edition's PcCheckup, 0.9.43): a quick, read-only look at the things that most often
/// slow a computer down or put it at risk, each with a button to the page that deals with it. These are the rules; the app reads
/// the numbers. Nothing is changed and nothing leaves the Mac.
public enum CheckLevel: Int, Comparable {
    case good, notice, warning
    public static func < (a: CheckLevel, b: CheckLevel) -> Bool { a.rawValue < b.rawValue }
}

public struct CheckResult: Identifiable, Equatable {
    public var id: String { title }
    public var title: String
    public var detail: String
    public var level: CheckLevel
    public var actionLabel = ""
    public var actionPage = ""
    public init(_ title: String, _ detail: String, _ level: CheckLevel, _ actionLabel: String = "", _ actionPage: String = "") {
        self.title = title; self.detail = detail; self.level = level; self.actionLabel = actionLabel; self.actionPage = actionPage
    }
}

public enum Checkup {
    static let gb: Int64 = 1 << 30

    public static func freeSpace(name: String, free: Int64, total: Int64) -> CheckResult {
        let text = "\(Bytes.format(free)) free of \(Bytes.format(total))."
        if total <= 0 { return CheckResult("Free Space", "\(name) couldn't be read.", .notice) }
        if free < min(10 * gb, total / 10) {
            return CheckResult("Free Space", "\(name) is almost full: \(text) macOS needs room to update and run smoothly.", .warning,
                               "Find What Takes Space", "disk")
        }
        if free < min(25 * gb, total / 5) {
            return CheckResult("Free Space", "\(name) is getting full: \(text)", .notice, "Find What Takes Space", "disk")
        }
        return CheckResult("Free Space", "\(name) has plenty of room: \(text)", .good)
    }

    static func days(from then: Date, to now: Date) -> Int {
        let calendar = Calendar.current
        return calendar.dateComponents([.day], from: calendar.startOfDay(for: then), to: calendar.startOfDay(for: now)).day ?? 0
    }

    public static func lastCleaning(_ last: Date?, now: Date) -> CheckResult {
        guard let last else { return CheckResult("Last Cleaning", "No cleaning yet.", .notice, "Open the Cleaner", "cleaner") }
        let d = days(from: last, to: now)
        let when = d <= 0 ? "today" : d == 1 ? "yesterday" : "\(d) days ago"
        return d > 30 ? CheckResult("Last Cleaning", "Last cleaned \(when).", .notice, "Open the Cleaner", "cleaner")
                      : CheckResult("Last Cleaning", "Last cleaned \(when).", .good)
    }

    public static func startup(_ enabled: Int) -> CheckResult {
        if enabled > 15 {
            return CheckResult("Startup Programs", "\(enabled) programs start when you log in, which slows the start. Turn off the ones you don't need right away.",
                               .warning, "Open Triggers", "triggers")
        }
        if enabled > 8 {
            return CheckResult("Startup Programs", "\(enabled) programs start when you log in. Turning off a few you don't need speeds up the start.",
                               .notice, "Open Triggers", "triggers")
        }
        return CheckResult("Startup Programs", enabled == 1 ? "1 program starts when you log in." : "\(enabled) programs start when you log in.", .good)
    }

    public static func trash(bytes: Int64, items: Int) -> CheckResult {
        if bytes >= gb {
            return CheckResult("Trash", "The Trash holds \(Bytes.format(bytes)) in \(items) item\(items == 1 ? "" : "s").", .notice,
                               "Open the Cleaner", "cleaner")
        }
        return CheckResult("Trash", items == 0 ? "The Trash is empty." : "The Trash holds \(Bytes.format(bytes)).", .good)
    }

    public static func uptime(_ seconds: TimeInterval, updatesWaiting: Bool) -> CheckResult {
        if updatesWaiting {
            return CheckResult("Restart", "macOS has updates waiting that need a restart to install.", .warning)
        }
        let d = Int(seconds / 86400)
        return d >= 7 ? CheckResult("Restart", "This Mac has been on for \(d) days. A restart clears memory and finishes updates.", .notice)
                      : CheckResult("Restart", "Restarted recently.", .good)
    }

    public static func battery(_ percent: Int) -> CheckResult {
        let level: CheckLevel = percent >= 80 ? .good : percent >= 60 ? .notice : .warning
        return CheckResult("Battery", "The battery holds \(percent)% of its original capacity (\(Battery.grade(percent))).", level,
                           level == .good ? "" : "Battery Details", level == .good ? "" : "sysinfo")
    }

    public static func summary(_ results: [CheckResult]) -> String {
        let warn = results.filter { $0.level == .warning }.count, notes = results.filter { $0.level == .notice }.count
        if warn == 0 && notes == 0 { return "Everything looks good." }
        var parts: [String] = []
        if warn > 0 { parts.append(warn == 1 ? "1 thing needs attention" : "\(warn) things need attention") }
        if notes > 0 { parts.append(notes == 1 ? "1 suggestion" : "\(notes) suggestions") }
        return parts.joined(separator: " and ") + "."
    }

    /// Warnings first, then suggestions, then what's fine; each group in the order checked.
    public static func order(_ results: [CheckResult]) -> [CheckResult] {
        results.enumerated().sorted { a, b in a.element.level != b.element.level ? a.element.level > b.element.level : a.offset < b.offset }
            .map(\.element)
    }

    /// (bytes, top-level items) in a Trash folder (links not followed). Needs Full Disk Access on recent macOS; nil without it.
    public static func trashContents(_ folder: String) -> (Int64, Int)? {
        guard let top = try? FileManager.default.contentsOfDirectory(atPath: folder) else { return nil }
        let items = top.filter { $0 != ".DS_Store" }
        var total: Int64 = 0
        if let walker = FileManager.default.enumerator(atPath: folder) {
            for case let name as String in walker {
                if let info = FS.info(folder + "/" + name), info.kind == .file { total += info.size }
            }
        }
        return (total, items.count)
    }

    /// `softwareupdate --list` output: true when an update needs a restart ("Action: restart").
    public static func updatesNeedRestart(_ output: String) -> Bool {
        output.lowercased().contains("action: restart") || output.lowercased().contains("[restart]")
    }
}
