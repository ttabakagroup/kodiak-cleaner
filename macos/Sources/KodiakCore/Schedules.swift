import Foundation

/// Scheduled Cleaning and Clean When You Sign In (Ted, 2026-12-06; the Windows and Linux editions' Scheduled Cleaning).
///
/// Schedules live in Application Support/Kodiak Cleaner/Schedules.json. Each turned-on schedule is a launch agent in
/// ~/Library/LaunchAgents (app.kodiakcleaner.schedule.<id>.plist) that runs `KodiakCleaner --run-schedule <id>` without a window.
/// If Kodiak Cleaner has been moved or deleted, the agent removes itself instead. Clean When You Sign In is a launch agent that
/// runs `KodiakCleaner --clean-now --sign-in` when you log in. Advanced Cleaning items never run unattended.
public struct Schedule: Codable, Identifiable, Equatable, Sendable {
    public var id: String
    public var name: String
    public var items: [String] = []        // Cleaner item ids
    public var days: [String] = []         // weekday short names; empty when dayOfMonth is used
    public var dayOfMonth = 0              // 1-31, Schedules.lastDay, or 0 when days are used
    public var time = "09:00"              // HH:MM, 24-hour
    public var enabled = true
    public var lastRun: Double = 0
    public var lastFreed: Int64 = 0

    public init(id: String = Schedules.newID(), name: String) {
        self.id = id
        self.name = name
    }

    public var monthly: Bool { dayOfMonth != 0 }
}

public enum Schedules {
    public static let weekdays = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"]
    public static let weekdayNames = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"]
    public static let lastDay = -1
    public static let labelPrefix = "app.kodiakcleaner.schedule."
    public static let signInLabel = "app.kodiakcleaner.sign-in"

    public static func newID() -> String {
        String((0..<8).map { _ in "0123456789abcdef".randomElement()! })
    }

    static func valid(id: String) -> Bool {
        (4...16).contains(id.count) && id.allSatisfy { ("a"..."z").contains($0) || ("0"..."9").contains($0) }
    }

    public static func clock(_ time: String) -> (Int, Int)? {
        let parts = time.split(separator: ":")
        guard parts.count == 2, parts[0].count == 2, parts[1].count == 2, let h = Int(parts[0]), let m = Int(parts[1]),
              (0...23).contains(h), (0...59).contains(m) else { return nil }
        return (h, m)
    }

    /// What's wrong before a schedule can be saved, as sentences. Empty when it's fine.
    public static func problems(_ s: Schedule) -> [String] {
        var found: [String] = []
        if s.name.trimmingCharacters(in: .whitespaces).isEmpty { found.append("Give the schedule a name.") }
        if !valid(id: s.id) { found.append("The schedule has an invalid id.") }
        if s.items.isEmpty { found.append("Tick at least one item to clean.") }
        if s.monthly {
            if !(s.dayOfMonth == lastDay || (1...31).contains(s.dayOfMonth)) { found.append("Pick a day of the month.") }
        } else if s.days.isEmpty || s.days.contains(where: { !weekdays.contains($0) }) {
            found.append("Pick at least one day of the week.")
        }
        if clock(s.time) == nil { found.append("Pick a time.") }
        return found
    }

    public static func ordinal(_ n: Int) -> String {
        if (10...20).contains(n % 100) { return "\(n)th" }
        return "\(n)" + ([1: "st", 2: "nd", 3: "rd"][n % 10] ?? "th")
    }

    /// Plain words: "Mon, Wed and Fri at 07:30", "15th of each month at 07:30".
    public static func describe(_ s: Schedule) -> String {
        let when: String
        if s.dayOfMonth == lastDay {
            when = "Last day of each month"
        } else if s.monthly {
            when = "\(ordinal(s.dayOfMonth)) of each month"
        } else {
            let days = weekdays.filter { s.days.contains($0) }
            if days.count == 7 { when = "Every day" }
            else if days == Array(weekdays.prefix(5)) { when = "Weekdays" }
            else if days == Array(weekdays.suffix(2)) { when = "Weekends" }
            else if days.count == 1 { when = "Every \(weekdayNames[weekdays.firstIndex(of: days[0])!])" }
            else { when = days.dropLast().joined(separator: ", ") + " and " + (days.last ?? "") }
        }
        return "\(when) at \(s.time)"
    }

    static func firesOn(_ s: Schedule, _ day: Date, _ calendar: Calendar) -> Bool {
        let parts = calendar.dateComponents([.day, .weekday], from: day)
        if s.dayOfMonth == lastDay {
            return calendar.range(of: .day, in: .month, for: day)?.count == parts.day
        }
        if s.monthly { return parts.day == s.dayOfMonth }
        // Calendar weekday: 1 = Sunday ... 7 = Saturday.
        let index = (parts.weekday! + 5) % 7
        return s.days.contains(weekdays[index])
    }

    /// The next time the schedule fires, or nil when it's off.
    public static func nextRun(_ s: Schedule, now: Date = Date(), calendar: Calendar = .current) -> Date? {
        guard s.enabled, let (h, m) = clock(s.time) else { return nil }
        var day = calendar.startOfDay(for: now)
        for _ in 0..<400 {
            if let moment = calendar.date(bySettingHour: h, minute: m, second: 0, of: day), moment > now, firesOn(s, day, calendar) {
                return moment
            }
            day = calendar.date(byAdding: .day, value: 1, to: day)!
        }
        return nil
    }

    /// True when a launch for the last day of the month (agents start on days 28 to 31) is really the last day.
    public static func isDue(_ s: Schedule, on day: Date = Date(), calendar: Calendar = .current) -> Bool {
        s.dayOfMonth != lastDay || firesOn(s, day, calendar)
    }

    // MARK: Saving

    public static var file: String { Paths.appSupport + "/Schedules.json" }

    public static func load() -> [Schedule] {
        guard let data = FileManager.default.contents(atPath: file),
              let list = try? JSONDecoder().decode([Schedule].self, from: data) else { return [] }
        return list.filter { valid(id: $0.id) }
    }

    public static func save(_ list: [Schedule]) {
        try? FileManager.default.createDirectory(atPath: Paths.appSupport, withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        if let data = try? encoder.encode(list) { FileManager.default.createFile(atPath: file, contents: data) }
    }

    // MARK: Launch agents

    public static var agentsFolder: String { Paths.home + "/Library/LaunchAgents" }
    public static func agentPath(_ label: String) -> String { agentsFolder + "/\(label).plist" }

    static func shellQuote(_ text: String) -> String { "'" + text.replacingOccurrences(of: "'", with: "'\\''") + "'" }

    /// The command a launch agent runs: Kodiak Cleaner with the arguments, or, if the app is gone, remove this agent.
    static func command(_ executable: String, _ arguments: [String], label: String) -> [String] {
        let plist = agentPath(label)
        let run = ([executable] + arguments).map(shellQuote).joined(separator: " ")
        let cleanup = "rm -f \(shellQuote(plist)); /bin/launchctl bootout gui/$(id -u)/\(label)"
        return ["/bin/sh", "-c", "if [ -x \(shellQuote(executable)) ]; then exec \(run); else \(cleanup); fi"]
    }

    /// launchd's StartCalendarInterval entries (Weekday 0 is Sunday). The last day of the month starts on days 28 to 31,
    /// and the run checks isDue.
    public static func calendarIntervals(_ s: Schedule) -> [[String: Int]] {
        guard let (h, m) = clock(s.time) else { return [] }
        if s.dayOfMonth == lastDay { return (28...31).map { ["Day": $0, "Hour": h, "Minute": m] } }
        if s.monthly { return [["Day": s.dayOfMonth, "Hour": h, "Minute": m]] }
        let days = weekdays.enumerated().filter { s.days.contains($0.element) }.map { ($0.offset + 1) % 7 }
        if days.count == 7 { return [["Hour": h, "Minute": m]] }
        return days.sorted().map { ["Weekday": $0, "Hour": h, "Minute": m] }
    }

    public static func agentData(label: String, command: [String], calendar: [[String: Int]]? = nil, atLoad: Bool = false) -> Data? {
        var plist: [String: Any] = ["Label": label, "ProgramArguments": command, "ProcessType": "Background",
                                    "LowPriorityIO": true, "Nice": 10]
        if let calendar { plist["StartCalendarInterval"] = calendar }
        if atLoad { plist["RunAtLoad"] = true }
        return try? PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
    }

    static func launchctl(_ args: [String]) { _ = Run.program(Triggers.launchctl, args, timeout: 20) }

    static func install(_ label: String, _ data: Data) -> String? {
        do {
            try FileManager.default.createDirectory(atPath: agentsFolder, withIntermediateDirectories: true)
            let path = agentPath(label)
            if FileManager.default.contents(atPath: path) == data { return nil }   // already in place
            launchctl(["bootout", "gui/\(FS.userID)/\(label)"])
            try data.write(to: URL(fileURLWithPath: path))
            launchctl(["bootstrap", "gui/\(FS.userID)", path])
            return nil
        } catch {
            return "Couldn't write to ~/Library/LaunchAgents."
        }
    }

    static func uninstall(_ label: String) {
        launchctl(["bootout", "gui/\(FS.userID)/\(label)"])
        try? FileManager.default.removeItem(atPath: agentPath(label))
    }

    /// Makes the launch agents match the saved schedules. Returns a problem to show, or nil.
    @discardableResult
    public static func apply(_ list: [Schedule], executable: String) -> String? {
        var problem: String?
        var wanted = Set<String>()
        for s in list where s.enabled && problems(s).isEmpty {
            let label = labelPrefix + s.id
            wanted.insert(label)
            if let data = agentData(label: label, command: command(executable, ["--run-schedule", s.id], label: label),
                                    calendar: calendarIntervals(s)) {
                problem = install(label, data) ?? problem
            }
        }
        for name in (try? FileManager.default.contentsOfDirectory(atPath: agentsFolder)) ?? [] where name.hasPrefix(labelPrefix) {
            let label = String(name.dropLast(".plist".count))
            if name.hasSuffix(".plist") && !wanted.contains(label) { uninstall(label) }
        }
        return problem
    }

    public static func setCleanAtSignIn(_ on: Bool, executable: String) -> String? {
        if !on { uninstall(signInLabel); return nil }
        guard let data = agentData(label: signInLabel, command: command(executable, ["--clean-now", "--sign-in"], label: signInLabel),
                                   atLoad: true) else { return "Couldn't make the launch agent." }
        return install(signInLabel, data)
    }

    public static var cleanAtSignIn: Bool { FileManager.default.fileExists(atPath: agentPath(signInLabel)) }

    // MARK: Running

    public struct RunResult: Sendable {
        public var cleaned = 0
        public var freed: Int64 = 0
        public var problems = 0
        public var skipped: [String] = []

        public var sentence: String {
            var text = "Cleaned \(cleaned) item\(cleaned == 1 ? "" : "s"), \(Bytes.format(freed)) freed"
            if problems > 0 { text += ", \(problems) item\(problems == 1 ? "" : "s") didn't finish" }
            if !skipped.isEmpty { text += ", skipped \(skipped.count)" }
            return text + "."
        }
    }

    public static func schedulable(_ target: CleanTarget) -> Bool { !target.advanced }

    /// Finds and cleans the chosen items with the person's Cleaning settings, saving Last Cleaned like the Cleaner does.
    public static func runClean(_ ids: [String], settings: inout AppSettings, running: Set<String>?, source: String = "Scheduled Cleaning",
                                say: (String) -> Void = { _ in }) -> RunResult {
        var result = RunResult()
        let available = Dictionary(uniqueKeysWithValues: Cleaner.available().map { ($0.id, $0) })
        var findings: [Finding] = []
        var usable: [CleanTarget] = []
        for id in ids {
            guard let target = available[id], schedulable(target) else {
                result.skipped.append(id)
                say("Skipped \(id): not on this Mac, or Advanced Cleaning")
                continue
            }
            usable.append(target)
        }
        // Plain file items are read up to four at a time, in the list's order (speed review, as Windows 0.9.66).
        Cleaner.findInOrder(usable, keepRecent: settings.keepRecentTempFiles, running: running) { _, target, finding in
            if !finding.skipped.isEmpty {
                result.skipped.append("\(target.group): \(target.name)")
                say("Skipped \(target.group): \(target.name): \(finding.skipped)")
                return
            }
            findings.append(finding)
        }
        if !findings.isEmpty && !BigCleaning.allowUnattended(findings, settings: settings, say: say, notify: { Schedules.notify($0) }) {
            result.problems += 1
            return result
        }
        let results = Cleaner.clean(findings, running: running)
        let now = Date().timeIntervalSince1970
        for finding in findings {
            guard let r = results[finding.target.id] else { continue }
            let name = "\(finding.target.group): \(finding.target.name)"
            if r.message.isEmpty {
                result.cleaned += 1
                result.freed += r.freed
                let before = settings.cleanerHistory[finding.target.id]?.freed ?? 0
                settings.cleanerHistory[finding.target.id] = Cleaner.History(lastCleaned: now, freed: before + r.freed)
                say("\(name): Cleaned" + (r.freed > 0 ? ", \(Bytes.format(r.freed)) freed" : ""))
            } else {
                result.problems += 1
                say("\(name): \(r.message)")
            }
        }
        // Every cleaning is recorded for Cleaning Reports (Windows 0.9.76); only those that freed something count toward usual.
        if !findings.isEmpty {
            BigCleaning.add(findings.map { BigCleaning.Item(group: $0.target.group, name: $0.target.name, bytes: results[$0.target.id]?.freed ?? 0,
                                                            result: results[$0.target.id]?.message ?? "Not cleaned") }, source: source)
        }
        return result
    }

    /// How an unattended cleaning shows a notification (the app sets it; nothing by default).
    nonisolated(unsafe) public static var notify: (String) -> Void = { _ in }

    /// The Cleaner's ticked items without Advanced Cleaning (Clean Now and Clean When You Sign In).
    public static func savedSelection(_ settings: AppSettings) -> [String] {
        let targets = Cleaner.available()
        let chosen = Set(settings.selected ?? Cleaner.catalog().filter(\.enabledByDefault).map(\.id))
        return targets.filter { chosen.contains($0.id) && schedulable($0) }.map(\.id)
    }
}
