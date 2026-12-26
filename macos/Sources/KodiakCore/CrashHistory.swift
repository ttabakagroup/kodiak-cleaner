import Foundation

/// Crash and Wake History (Ted, 2026-12-15; the Windows edition's Core Tools/CrashHistory.cs, Linux core/crash_history.py):
/// kernel panics, sudden shutdowns and program crashes, when the Mac slept and what woke it, and what keeps it awake now.
/// Read from macOS's own records: DiagnosticReports (.panic and .ips files), the unified log's "Previous shutdown cause",
/// `pmset -g log` (sleep and wake with their reasons), `pmset -g assertions` and `pmset -g sched`. Nothing is changed.
/// macOS doesn't let apps turn off a device's wake, so that part of the Windows page is left out.
public enum CrashHistory {
    public static let days = Troubleshooter.days   // one shared Look Back with the Troubleshooter (Ted 2026-12-26)
    public static let crash = "Crash", shutdown = "Sudden Shutdown", program = "Program Crash", sleep = "Sleep", wake = "Wake"

    public struct Event: Equatable, Sendable {
        public var when: Date
        public var what: String
        public var cause: String
        public var whatToTry: String
        public var source: String
    }

    public struct Assertion: Equatable, Sendable {
        public var who: String
        public var keeps: String
        public var why: String
    }

    static let tryText = [
        crash: "Note what was running. If it repeats, update macOS and your apps, and check Drive Health.",
        shutdown: "The power went off or the Mac was forced off. Check the power lead or battery; if it froze, look at what ran just before.",
        program: "Update the app. If it keeps crashing, reset its settings or reinstall it.",
    ]

    static let stamp: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HH:mm:ss Z"
        return f
    }()

    static let fileStamp: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd-HHmmss"
        return f
    }()

    /// A DiagnosticReports file -> a Crash or Program Crash ("Safari-2026-12-14-101010.ips", "Kernel-2026-12-14-101010.panic").
    public static func report(name: String, modified: Date) -> Event? {
        let lower = name.lowercased()
        guard lower.hasSuffix(".ips") || lower.hasSuffix(".panic") || lower.hasSuffix(".crash") else { return nil }
        let base = (name as NSString).deletingPathExtension
        var program = base, when = modified
        if let r = base.range(of: "-[0-9]{4}-[0-9]{2}-[0-9]{2}-[0-9]{6}", options: .regularExpression) {
            program = String(base[..<r.lowerBound])
            when = fileStamp.date(from: String(base[r].dropFirst())) ?? modified
        }
        let kernel = lower.hasSuffix(".panic") || program.lowercased().hasPrefix("kernel") || program == "panic-full"
        if kernel { return Event(when: when, what: crash, cause: "macOS stopped with a kernel panic and restarted.", whatToTry: tryText[crash]!, source: "Diagnostic Reports") }
        if program.hasPrefix("JetsamEvent") || program.hasPrefix("ExcUserFault") || program.hasPrefix("Sleep Wake Failure") { return nil }
        return Event(when: when, what: self.program, cause: "\(program) crashed.", whatToTry: tryText[self.program]!, source: "Diagnostic Reports")
    }

    /// What a "Previous shutdown cause" code means (Intel Macs; Apple silicon rarely logs them). Ted 2026-12-23: tell the
    /// power button, a flat battery, heat and the power adapter apart.
    public static func shutdownWhy(_ cause: Int) -> String {
        switch cause {
        case 3: return "The Mac was forced off, usually by holding the power button."
        case 0: return "The power was cut."
        case -103: return "The battery ran too low and the Mac turned off."
        case -60, -61, -62: return "The Mac froze and was restarted by its watchdog."
        case -3, -71, -74, -86, -95, -100, -101: return "The Mac got too hot and turned itself off."
        case -75, -78, -79, -104: return "A problem with the power adapter or the battery turned the Mac off."
        case -128: return "The power was lost or the battery ran out."
        default: return "The Mac stopped without shutting down (cause \(cause))."
        }
    }

    /// How a sudden shutdown happened, from shutdownWhy's words: button, battery, heat, adapter, froze or "" (power lost).
    public static func shutdownHow(_ why: String) -> String {
        why.contains("power button") ? "button" : why.contains("battery ran too low") ? "battery" : why.contains("too hot") ? "heat"
            : why.contains("power adapter") ? "adapter" : why.contains("froze") ? "froze" : ""
    }

    /// Unified log lines "... Previous shutdown cause: -128" -> Sudden Shutdown events (5 and 3-like normal causes left out).
    public static func parseShutdownCauses(_ text: String) -> [Event] {
        let normal: Set<Int> = [5, 7]   // 3 is a forced shutdown (the power button held), so it's kept
        var events: [Event] = []
        for line in text.split(separator: "\n").map(String.init) {
            guard let r = line.range(of: "Previous shutdown cause: "), let cause = Int(line[r.upperBound...].prefix(while: { $0 == "-" || $0.isNumber })) else { continue }
            guard !normal.contains(cause), let when = logDate(line) else { continue }
            let why = shutdownWhy(cause)
            events.append(Event(when: when, what: shutdown, cause: why, whatToTry: tryText[shutdown]!, source: "macOS Log"))
        }
        return events
    }

    static func logDate(_ line: String) -> Date? {
        // compact style: "2026-12-14 08:00:00.123456-0800 ..."
        let parts = line.split(separator: " ", maxSplits: 2)
        guard parts.count >= 2 else { return nil }
        let time = parts[1].prefix(8)
        let zone = parts[1].suffix(5)
        return stamp.date(from: "\(parts[0]) \(time) \(zone)")
    }

    /// `pmset -g log` -> Sleep and Wake events with the reason pmset gives.
    public static func parsePmset(_ text: String) -> [Event] {
        var events: [Event] = []
        for line in text.split(separator: "\n").map(String.init) where line.count > 26 {
            guard let when = stamp.date(from: String(line.prefix(25))) else { continue }
            let rest = String(line.dropFirst(25)).trimmingCharacters(in: .whitespaces)
            if rest.hasPrefix("Sleep ") {
                let why = rest.range(of: "due to '").map { String(rest[$0.upperBound...].prefix { $0 != "'" }) } ?? ""
                events.append(Event(when: when, what: sleep, cause: why.isEmpty ? "The Mac went to sleep." : "The Mac went to sleep (\(why)).", whatToTry: "", source: "Power Log"))
            } else if rest.hasPrefix("Wake ") && !rest.hasPrefix("Wake Requests") {
                let why = rest.range(of: "due to ").map { String(rest[$0.upperBound...]).trimmingCharacters(in: .whitespaces) } ?? ""
                events.append(Event(when: when, what: wake, cause: why.isEmpty ? "macOS didn't record what woke it." : "Woken by \(friendlyWake(why)).", whatToTry: "", source: "Power Log"))
            }
        }
        return events
    }

    static func friendlyWake(_ why: String) -> String {
        let w = why.split(separator: " ").first.map(String.init) ?? why
        let names = ["EC.LidOpen": "opening the lid", "EC.PowerButton": "the power button", "UserActivity": "you", "HID": "the keyboard or mouse",
                     "XHC": "a USB device", "RTC": "a scheduled wake", "EC.ACAttach": "plugging in the power", "ARPT": "the network (Wake for Network Access)"]
        for (key, name) in names where w.contains(key) { return name }
        return w.trimmingCharacters(in: CharacterSet(charactersIn: "/:"))
    }

    /// `pmset -g assertions` -> what keeps the Mac or the screen awake now (one row per process and kind).
    public static func parseAssertions(_ text: String) -> [Assertion] {
        var found: [Assertion] = []
        for line in text.split(separator: "\n").map({ $0.trimmingCharacters(in: .whitespaces) }) where line.hasPrefix("pid ") {
            guard let open = line.firstIndex(of: "("), let close = line.firstIndex(of: ")") , open < close else { continue }
            let who = String(line[line.index(after: open)..<close])
            let kind = ["PreventUserIdleDisplaySleep", "PreventUserIdleSystemSleep", "PreventSystemSleep", "NoDisplaySleepAssertion", "NoIdleSleepAssertion"].first { line.contains($0) }
            guard let kind else { continue }
            let keeps = kind.contains("Display") ? "Screen On" : "Awake"
            let why = line.range(of: "named: \"").map { String(line[$0.upperBound...].prefix { $0 != "\"" }) } ?? ""
            if !found.contains(where: { $0.who == who && $0.keeps == keeps }) { found.append(Assertion(who: who, keeps: keeps, why: why)) }
        }
        return found
    }

    /// `pmset -g sched` -> scheduled wake or power-on events.
    public static func parseSchedule(_ text: String) -> [String] {
        text.split(separator: "\n").map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { $0.hasPrefix("[") || $0.lowercased().contains("wake") && !$0.hasPrefix("Scheduled") }
            .map { $0.replacingOccurrences(of: "^\\[[0-9]+\\]\\s*", with: "", options: .regularExpression) }
    }

    public static func read(days: Int = 30, now: Date = Date()) -> [Event] {
        let since = now.addingTimeInterval(-Double(days) * 86400)
        var events: [Event] = []
        for folder in [Paths.home + "/Library/Logs/DiagnosticReports", "/Library/Logs/DiagnosticReports"] {
            for name in (try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? [] {
                let modified = ((try? FileManager.default.attributesOfItem(atPath: folder + "/" + name))?[.modificationDate] as? Date) ?? now
                if let e = report(name: name, modified: modified), e.when >= since { events.append(e) }
            }
        }
        let log = Run.program("/usr/bin/log", ["show", "--style", "compact", "--last", "\(days)d", "--predicate",
                                               "eventMessage CONTAINS \"Previous shutdown cause\""], timeout: 120).output
        events += parseShutdownCauses(log).filter { $0.when >= since }
        events += parsePmset(Run.program("/usr/bin/pmset", ["-g", "log"], timeout: 60).output).filter { $0.when >= since }
        return events.sorted { $0.when > $1.when }
    }

    public static func assertions() -> [Assertion] { parseAssertions(Run.program("/usr/bin/pmset", ["-g", "assertions"]).output) }
    public static func wakeTimers() -> [String] { parseSchedule(Run.program("/usr/bin/pmset", ["-g", "sched"]).output) }

    public static func summary(_ events: [Event]) -> String {
        let c = events.filter { $0.what == crash }.count, s = events.filter { $0.what == shutdown }.count
        let p = events.filter { $0.what == program }.count, w = events.filter { $0.what == wake }.count
        if c + s + p == 0 { return w > 0 ? "No crashes or sudden shutdowns. Woke from sleep \(w) time\(w == 1 ? "" : "s")." : "No crashes or sudden shutdowns." }
        var parts: [String] = []
        if c > 0 { parts.append("\(c) kernel panic\(c == 1 ? "" : "s")") }
        if s > 0 { parts.append("\(s) sudden shutdown\(s == 1 ? "" : "s")") }
        if p > 0 { parts.append("\(p) program crash\(p == 1 ? "" : "es")") }
        return "Found " + parts.joined(separator: ", ") + "."
    }
}
