import Foundation

/// Tools That Are Due (Ted, 2026-12-06; the Windows edition's DueTools.cs and the Linux edition's due_tools): tools that should
/// run every so often to keep their report or history useful. A pop-up lists the ones that haven't run within their period (on
/// unless turned off), or they simply run by themselves (off unless turned on). Every run here only reads.
///
/// The choices live in AppSettings (dueRemind, dueAutoRun, dueDays, dueQuietUntil). When each tool last finished is kept in
/// Tool Runs.json beside Settings.json, so the Drive Health launch agent can record its scans without touching the settings;
/// Reset All Settings leaves that file alone.
public enum DueTools {
    public struct Tool: Equatable, Sendable {
        public var key: String
        public var name: String
        public var action: String
        public var why: String
        public var defaultDays: Int
    }

    public struct DueNow: Equatable, Sendable {
        public var tool: Tool
        public var lastRun: Date?
        public var days: Int

        public init(tool: Tool, lastRun: Date?, days: Int) {
            self.tool = tool
            self.lastRun = lastRun
            self.days = days
        }
    }

    /// Ted's words for the pop-up (2026-12-06).
    public static let message = "Hey, these tools haven't run. To generate a report or complete successfully, they need to be run now."
    public static let dayChoices = [7, 14, 30, 60, 90]
    public static let newInstallGrace: TimeInterval = 86400
    public static let quietAfterAsking: TimeInterval = 86400

    /// The watched tools this edition has, A to Z (Windows also watches Integrity Check and Registry, which are Windows only).
    public static let all = [
        Tool(key: "checkup", name: "Check My Mac", action: "Check your Mac",
             why: "Looks at free space, the last cleaning, startup programs, the Trash, restarts and the battery.", defaultDays: 14),
        Tool(key: "drivehealth", name: "Drive Health", action: "Scan every drive's health",
             why: "Adds a check to each drive's history, so growing problems and the Failure Forecast stay up to date.", defaultDays: 30),
    ]

    /// One job, one owner (Ted, 2026-12-26): a tool that runs on its own schedule isn't watched here too (Windows DueToolsWatch.OwnSchedules).
    public static func ownSchedule(_ settings: AppSettings) -> Set<String> {
        settings.driveHealthQuick != "off" ? ["drivehealth"] : []
    }

    public static func ownScheduleNote(_ tool: Tool, _ settings: AppSettings) -> String? {
        guard ownSchedule(settings).contains(tool.key) else { return nil }
        let when = DriveHealthSchedule.choices.first { $0.0 == settings.driveHealthQuick }?.1 ?? settings.driveHealthQuick
        return "\(tool.name) runs on its own schedule (Quick Scan \(when.lowercased())), so it isn't watched here. Change it in \(tool.name)."
    }

    public static func normalizeDays(_ days: Int, fallback: Int) -> Int {
        days <= 0 ? 0 : dayChoices.contains(days) ? days : fallback
    }

    public static func days(for tool: Tool, in settings: AppSettings) -> Int {
        settings.dueDays[tool.key].map { normalizeDays($0, fallback: tool.defaultDays) } ?? tool.defaultDays
    }

    // MARK: Run records (Tool Runs.json)

    public struct Runs: Codable, Equatable, Sendable {
        public var trackingSince: Double?
        public var lastRuns: [String: Double] = [:]
        public init() {}
    }

    public static var runsFile: String { Paths.appSupport + "/Tool Runs.json" }

    public static func loadRuns(_ path: String = runsFile) -> Runs {
        guard let data = FileManager.default.contents(atPath: path), let runs = try? JSONDecoder().decode(Runs.self, from: data) else { return Runs() }
        return runs
    }

    static func save(_ runs: Runs, _ path: String) {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(runs) else { return }
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        try? data.write(to: URL(fileURLWithPath: path), options: .atomic)
    }

    /// A tool finished (however it was started): remember when.
    public static func record(_ key: String, at when: Date = Date(), path: String = runsFile) {
        var runs = loadRuns(path)
        runs.lastRuns[key] = when.timeIntervalSince1970
        if runs.trackingSince == nil { runs.trackingSince = when.timeIntervalSince1970 }
        save(runs, path)
        if path == runsFile { UsageReport.count("tools", key, at: when) }   // Tools Run, for a Usage Report the person sends
    }

    public static func startTracking(at when: Date = Date(), path: String = runsFile) {
        var runs = loadRuns(path)
        guard runs.trackingSince == nil else { return }
        runs.trackingSince = when.timeIntervalSince1970
        save(runs, path)
    }

    // MARK: What's due

    /// The watched tools that haven't run within their period, oldest first. A tool that has never run counts only once tracking
    /// is a day old (no pop-up on a new install's first start), unless includeNew (Settings' Check Now).
    public static func find(_ settings: AppSettings, runs: Runs, now: Date = Date(), includeNew: Bool = false) -> [DueNow] {
        let since = runs.trackingSince.map { Date(timeIntervalSince1970: $0) } ?? now
        var due: [DueNow] = []
        let own = ownSchedule(settings)
        for tool in all where !own.contains(tool.key) {
            let days = days(for: tool, in: settings)
            if days <= 0 { continue }
            if let last = runs.lastRuns[tool.key].map({ Date(timeIntervalSince1970: $0) }) {
                if now.timeIntervalSince(last) >= Double(days) * 86400 { due.append(DueNow(tool: tool, lastRun: last, days: days)) }
            } else if includeNew || now.timeIntervalSince(since) >= newInstallGrace {
                due.append(DueNow(tool: tool, lastRun: nil, days: days))
            }
        }
        return due.sorted { ($0.lastRun ?? .distantPast, $0.tool.name) < ($1.lastRun ?? .distantPast, $1.tool.name) }
    }

    /// True when the pop-up may show: it's on, nothing is quieting it, and they don't run by themselves.
    public static func mayAsk(_ settings: AppSettings, now: Date = Date()) -> Bool {
        settings.dueRemind && !settings.dueAutoRun && (settings.dueQuietUntil.map { now.timeIntervalSince1970 >= $0 } ?? true)
    }

    public static func describe(_ last: Date?, now: Date = Date()) -> String {
        guard let last else { return "Not run yet" }
        let days = Int(now.timeIntervalSince(last) / 86400)
        return days <= 0 ? "Last run today" : days == 1 ? "Last run yesterday" : "Last run \(days) days ago"
    }

    public static func periodLabel(_ days: Int) -> String { days <= 0 ? "Don't Watch" : "Every \(days) Days" }

    public static func join(_ names: [String]) -> String {
        names.count <= 1 ? names.joined() : names.dropLast().joined(separator: ", ") + " and " + names.last!
    }

    public static func ranNotice(_ names: [String]) -> String {
        guard !names.isEmpty else { return "" }
        let one = names.count == 1
        return "Ran \(join(names)) because \(one ? "it was" : "they were") due. Open \(one ? "it" : "each one") to see what was found."
    }
}
