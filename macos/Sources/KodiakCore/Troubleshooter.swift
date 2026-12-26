import Foundation

/// Troubleshooter (Ted, 2026-12-23, as the Windows edition 0.9.80's Core Tools/Troubleshooter.cs and Linux core/troubleshooter.py):
/// one button reads macOS's own records and says whether the trouble is sleep and power, the network, a driver or the hardware,
/// with the entries behind it, and whether the Mac really goes to sleep by itself. Read from `pmset -g log` (each sleep with why,
/// each wake, dark wakes), `pmset -g custom` (sleep and display timers), `pmset -g assertions` (what keeps it awake now),
/// DiagnosticReports (kernel panics, graphics restarts, Sleep Wake Failure reports, app crashes), the unified log's previous
/// shutdown causes and its network link lines. Reading changes nothing. The logs alone can't always settle it, and the headline
/// says so then. A Mac has no drivers to update one by one, so the Drivers area covers graphics restarts and panics in a
/// kernel extension.
public enum Troubleshooter {
    public static let days = [1, 7, 30, 90]   // shared with Crash and Wake History (one job, one owner, Ted 2026-12-26)
    public static let symptoms = [("not_sure", "All"), ("wont_sleep", "Power and Sleep"), ("network", "Network Drops"), ("crashes", "Crashes or Restarts")]

    public enum Area: String, Sendable { case sleep, network, drivers, hardware, system, programs }
    public enum Kind: String, Sendable {
        case slept, woke, darkWake, started, unexpected, kernelPanic, graphicsReset, sleepWakeFailure, hardwareError, netDown, netUp, programCrash
    }

    public static func areaName(_ a: Area) -> String {
        switch a {
        case .sleep: return "Sleep and Power"
        case .network: return "Network"
        case .drivers: return "Drivers"
        case .hardware: return "Hardware"
        case .system: return "macOS Files"
        case .programs: return "Programs"
        }
    }

    public struct Sign: Equatable, Sendable {
        public var when: Date
        public var kind: Kind
        public var area: Area
        public var what: String
        public var detail: String
        public var source: String
        public var reason = ""
        public var asleep: TimeInterval? = nil
        public init(when: Date, kind: Kind, area: Area, what: String, detail: String, source: String, reason: String = "", asleep: TimeInterval? = nil) {
            self.when = when; self.kind = kind; self.area = area; self.what = what; self.detail = detail; self.source = source
            self.reason = reason; self.asleep = asleep
        }
        public var areaText: String { Troubleshooter.areaName(area) }
        public var whenText: String { when.formatted(date: .abbreviated, time: .shortened) }
        /// Sleeping, waking, starting and connecting: normal, hidden from the timeline unless asked for.
        public var routine: Bool { [.slept, .woke, .darkWake, .started, .netUp].contains(kind) }
    }

    public struct Finding: Equatable, Sendable {
        public var area: Area
        public var score: Int
        public var headline: String
        public var evidence: [String] = []
        public var toTry: [String] = []
        public var toolKey = ""
        public var toolName = ""
        /// What a dismissal remembers it by: "" = the area; "programs:name" for one program.
        public var key = ""
        public var areaText: String { Troubleshooter.areaName(area) }
        public var dismissKey: String { key.isEmpty ? area.rawValue : key }
    }

    public struct SleepSettings: Equatable, Sendable {
        /// Seconds idle before sleeping; 0 = never; nil = unknown.
        public var sleepAC: Int? = nil
        public var sleepBattery: Int? = nil
        public var displayAC: Int? = nil
        public var hasBattery = false
        public var powerNap = false
        public init(sleepAC: Int? = nil, sleepBattery: Int? = nil, displayAC: Int? = nil, hasBattery: Bool = false, powerNap: Bool = false) {
            self.sleepAC = sleepAC; self.sleepBattery = sleepBattery; self.displayAC = displayAC; self.hasBattery = hasBattery; self.powerNap = powerNap
        }
    }

    public struct SleepAnswer: Equatable, Sendable {
        public var kind: String   // sleeps, when_asked, never, wakes_right_away, crashed, turned_off
        public var verdict: String
        public var facts: [String]
        public var problem: Bool
    }

    public struct Result: Equatable, Sendable {
        public var since: Date
        public var headline: String
        public var findings: [Finding]
        public var sleep: SleepAnswer
        public var signs: [Sign]
    }

    static func times(_ n: Int) -> String { n == 1 ? "once" : n == 2 ? "twice" : "\(n) times" }
    static func count(_ n: Int, _ one: String, _ many: String? = nil) -> String { "\(n) \(n == 1 ? one : many ?? one + "s")" }

    public static func duration(_ seconds: TimeInterval) -> String {
        let s = max(0, Int(seconds))
        if s < 90 { return count(s, "second") }
        if s < 3570 { return count(Int((Double(s) / 60).rounded()), "minute") }
        if s < 172_800 { return count(Int((Double(s) / 3600).rounded()), "hour") }
        return count(Int((Double(s) / 86400).rounded()), "day")
    }

    public static func timerText(_ seconds: Int?) -> String {
        guard let seconds else { return "unknown" }
        return seconds == 0 ? "Never" : duration(TimeInterval(seconds))
    }

    // MARK: Reading

    static let sleepReasons = ["idle": "Left idle (the sleep timer)", "lid": "Lid closed", "button": "Power button",
                               "battery": "Battery low", "asked": "Asked by an app or the Apple menu", "": "macOS didn't record why"]

    /// `pmset -g log` -> sleeps (with why), wakes (with how long it slept and what woke it) and dark wakes, oldest first.
    public static func parsePmset(_ text: String) -> [Sign] {
        var signs: [Sign] = []
        for line in text.split(separator: "\n").map(String.init) where line.count > 26 {
            guard let when = CrashHistory.stamp.date(from: String(line.prefix(25))) else { continue }
            let rest = String(line.dropFirst(25)).trimmingCharacters(in: .whitespaces)
            if rest.hasPrefix("Sleep ") {
                let why = rest.range(of: "due to '").map { String(rest[$0.upperBound...].prefix { $0 != "'" }) } ?? ""
                if why.hasPrefix("Maintenance") { continue }   // back to sleep after a dark wake
                let reason = why.hasPrefix("Idle") ? "idle" : why.hasPrefix("Clamshell") ? "lid" : why.hasPrefix("Power Button") ? "button"
                    : why.hasPrefix("Low Power") ? "battery" : why.hasPrefix("Software") ? "asked" : ""
                signs.append(Sign(when: when, kind: .slept, area: .sleep, what: "Went to Sleep", detail: sleepReasons[reason] ?? why, source: "Power Log",
                                  reason: reason.isEmpty ? "" : "sleep:" + reason))
            } else if rest.hasPrefix("DarkWake") {
                signs.append(Sign(when: when, kind: .darkWake, area: .sleep, what: "Woke Briefly", detail: "A dark wake (Power Nap or maintenance, screen off)", source: "Power Log"))
            } else if rest.hasPrefix("Wake ") && !rest.hasPrefix("Wake Requests") {
                let why = rest.range(of: "due to ").map { String(rest[$0.upperBound...]).trimmingCharacters(in: .whitespaces) } ?? ""
                let by = why.isEmpty ? "" : CrashHistory.friendlyWake(why)
                var sign = Sign(when: when, kind: .woke, area: .sleep, what: "Woke Up", detail: by.isEmpty ? "" : "Woken by \(by)", source: "Power Log", reason: by)
                if let before = signs.last(where: { $0.kind == .slept || $0.kind == .woke }), before.kind == .slept {
                    sign.asleep = when.timeIntervalSince(before.when)
                    sign.detail = "Asleep for \(duration(sign.asleep!))" + (by.isEmpty ? "" : ", woken by \(by)")
                }
                signs.append(sign)
            }
        }
        return signs
    }

    /// `pmset -g custom` -> the sleep and display timers ("sleep 10" in minutes, 0 = never) for AC Power and Battery Power.
    public static func parseCustom(_ text: String) -> SleepSettings {
        var s = SleepSettings()
        var section = ""
        for raw in text.split(separator: "\n").map({ $0.trimmingCharacters(in: .whitespaces) }) {
            if raw.hasPrefix("AC Power") { section = "ac"; continue }
            if raw.hasPrefix("Battery Power") { section = "battery"; s.hasBattery = true; continue }
            let parts = raw.split(separator: " ", omittingEmptySubsequences: true)
            guard parts.count >= 2, let minutes = Int(parts[1]) else { continue }
            let key = section + ":" + String(parts[0])
            if key == "ac:sleep" { s.sleepAC = minutes * 60 }
            if key == "battery:sleep" { s.sleepBattery = minutes * 60 }
            if key == "ac:displaysleep" { s.displayAC = minutes * 60 }
            if key == "ac:powernap" { s.powerNap = minutes == 1 }
        }
        return s
    }

    /// A DiagnosticReports file -> a Sign: kernel panic (graphics or not), graphics restart, Sleep Wake Failure or app crash.
    public static func report(name: String, modified: Date, head: String = "") -> Sign? {
        let lower = name.lowercased()
        guard lower.hasSuffix(".ips") || lower.hasSuffix(".panic") || lower.hasSuffix(".crash") || lower.hasSuffix(".gpuRestart".lowercased()) else { return nil }
        let when = CrashHistory.report(name: name.replacingOccurrences(of: ".gpuRestart", with: ".ips"), modified: modified)?.when ?? modified
        if lower.contains("gpurestart") || lower.hasPrefix("gpu") {
            return Sign(when: when, kind: .graphicsReset, area: .drivers, what: "Graphics Restart", detail: "The graphics stopped responding and macOS restarted them", source: "Diagnostic Reports")
        }
        if lower.hasPrefix("sleep wake failure") {
            return Sign(when: when, kind: .sleepWakeFailure, area: .sleep, what: "Sleep Wake Failure", detail: "The Mac didn't wake properly from sleep and had to restart", source: "Diagnostic Reports")
        }
        guard let e = CrashHistory.report(name: name, modified: modified) else { return nil }
        if e.what == CrashHistory.crash {
            let graphics = head.range(of: "AMDRadeon|AppleIntelFramebuffer|AGX|GPU|IOGraphics|NVDA", options: .regularExpression) != nil
            let watchdog = head.contains("watchdog")
            return Sign(when: e.when, kind: .kernelPanic, area: graphics ? .drivers : .system, what: "Kernel Panic",
                        detail: graphics ? "macOS stopped with a kernel panic in the graphics" : watchdog ? "macOS froze and its watchdog restarted it" : "macOS stopped with a kernel panic and restarted",
                        source: e.source, reason: graphics ? "graphics" : "")
        }
        let app = e.cause.replacingOccurrences(of: " crashed.", with: "")
        return Sign(when: e.when, kind: .programCrash, area: .programs, what: "Program Crash", detail: "\(app) crashed", source: e.source, reason: app)
    }

    /// Unified log lines about the Wi-Fi or a network link going down or up.
    public static func parseNetwork(_ text: String) -> [Sign] {
        var signs: [Sign] = []
        for line in text.split(separator: "\n").map(String.init) {
            guard let when = CrashHistory.logDate(line) else { continue }
            let lower = line.lowercased()
            let iface = line.range(of: "\\ben[0-9]+\\b", options: .regularExpression).map { String(line[$0]) } ?? "en0"
            if lower.contains("link down") || lower.contains("linkdown") || lower.contains("disassoc") || lower.contains("deauth") {
                let sleepy = lower.contains("sleep")
                let why = sleepy ? "macOS was going to sleep" : lower.contains("deauth") ? "the router dropped the connection"
                    : lower.contains("disassoc") ? "the Wi-Fi connection dropped" : "the link went down"
                signs.append(Sign(when: when, kind: .netDown, area: .network, what: "Network Dropped", detail: "Network \(iface): \(why)", source: "macOS Log", reason: sleepy ? "sleep" : "wifi"))
            } else if lower.contains("link up") || lower.contains("linkup") {
                signs.append(Sign(when: when, kind: .netUp, area: .network, what: "Network Connected", detail: "Network \(iface): the link came up", source: "macOS Log"))
            }
        }
        // Several lines for one moment count once.
        var kept: [Sign] = []
        for s in signs.sorted(by: { $0.when < $1.when }) where !(kept.last.map { $0.kind == s.kind && s.when.timeIntervalSince($0.when) < 20 } ?? false) { kept.append(s) }
        return kept
    }

    /// Everything since `since`, oldest first.
    public static func read(since: Date, now: Date = Date()) -> [Sign] {
        var signs = parsePmset(Run.program("/usr/bin/pmset", ["-g", "log"], timeout: 60).output).filter { $0.when >= since }
        for folder in [Paths.home + "/Library/Logs/DiagnosticReports", "/Library/Logs/DiagnosticReports"] {
            for name in (try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? [] {
                let path = folder + "/" + name
                let modified = ((try? FileManager.default.attributesOfItem(atPath: path))?[.modificationDate] as? Date) ?? now
                guard modified >= since else { continue }
                let head = name.lowercased().hasSuffix(".panic") || name.hasPrefix("Kernel") || name.hasPrefix("panic")
                    ? (FileHandle(forReadingAtPath: path).map { h -> String in defer { try? h.close() }; return String(decoding: h.readData(ofLength: 8000), as: UTF8.self) } ?? "") : ""
                if let s = report(name: name, modified: modified, head: head), s.when >= since { signs.append(s) }
            }
        }
        let days = max(1, Int(ceil(now.timeIntervalSince(since) / 86400)))
        let shutdowns = Run.program("/usr/bin/log", ["show", "--style", "compact", "--last", "\(days)d", "--predicate",
                                                     "eventMessage CONTAINS \"Previous shutdown cause\""], timeout: 120).output
        for e in CrashHistory.parseShutdownCauses(shutdowns) where e.when >= since {
            signs.append(Sign(when: e.when, kind: .unexpected, area: .sleep, what: "Unexpected Shutdown", detail: e.cause.trimmingCharacters(in: CharacterSet(charactersIn: ".")), source: e.source,
                              reason: CrashHistory.shutdownHow(e.cause)))
        }
        let net = Run.program("/usr/bin/log", ["show", "--style", "compact", "--last", "\(days)d", "--predicate",
                                               "(process == \"kernel\" OR process == \"airportd\" OR process == \"wifid\") AND (eventMessage CONTAINS[c] \"link down\" OR eventMessage CONTAINS[c] \"link up\" OR eventMessage CONTAINS[c] \"deauth\" OR eventMessage CONTAINS[c] \"disassoc\")"],
                              timeout: 180).output
        signs += parseNetwork(net).filter { $0.when >= since }
        return signs.sorted { $0.when < $1.when }
    }

    public static func sleepSettings() -> SleepSettings { parseCustom(Run.program("/usr/bin/pmset", ["-g", "custom"]).output) }

    // MARK: Working it out

    /// A drop is "while awake" unless it came within 2 minutes before a sleep, or 3 minutes after a wake or start.
    public static func nearTransition(_ when: Date, _ transitions: [Sign]) -> Bool {
        transitions.contains { t in
            t.kind == .slept ? when >= t.when.addingTimeInterval(-120) && when <= t.when.addingTimeInterval(30)
                : when >= t.when.addingTimeInterval(-30) && when <= t.when.addingTimeInterval(180)
        }
    }

    static func span(_ days: Int) -> String { days == 1 ? "the last day" : "the last \(days) days" }

    public static func sleepCheck(_ signs: [Sign], _ settings: SleepSettings, _ awake: [CrashHistory.Assertion], days: Int) -> SleepAnswer {
        let ordered = signs.sorted { $0.when < $1.when }
        let sleeps = ordered.filter { $0.kind == .slept }
        let idle = sleeps.filter { $0.reason == "sleep:idle" }
        let wakes = ordered.filter { $0.kind == .woke }
        let quick = wakes.filter { ($0.asleep ?? 9999) < 300 }
        let failures = ordered.filter { $0.kind == .sleepWakeFailure }
        let crashed = ordered.filter { $0.kind == .unexpected || $0.kind == .kernelPanic }.filter { c in
            let before = ordered.last { $0.when < c.when && [.slept, .woke, .started].contains($0.kind) }
            return before?.kind == .slept && c.when.timeIntervalSince(before!.when) < 3 * 86400
        }
        var facts: [String] = []
        let s = span(days)
        if settings.sleepAC != nil || settings.sleepBattery != nil {
            facts.append("Sleeps after: \(timerText(settings.sleepAC)) plugged in" + (settings.hasBattery ? ", \(timerText(settings.sleepBattery)) on battery" : ""))
        }
        if let d = settings.displayAC { facts.append("Display turns off after: \(timerText(d))") }
        if settings.powerNap { facts.append("Power Nap is on: the Mac wakes briefly with the screen off to check mail and back up") }
        if !sleeps.isEmpty {
            facts.append("Went to sleep \(times(sleeps.count)) in \(s)" + (idle.isEmpty ? "" : ", \(times(idle.count)) by itself after being left alone"))
            facts.append("Last went to sleep: \(sleeps.last!.whenText) (\(sleeps.last!.detail))")
        }
        if let w = wakes.last { facts.append("Last woke: \(w.whenText)" + (w.detail.isEmpty ? "" : ", " + w.detail.prefix(1).lowercased() + w.detail.dropFirst())) }
        let keeping = awake.filter { $0.keeps == "Awake" }
        facts.append(keeping.isEmpty ? "Keeping it awake now: nothing (only things keeping the screen on, if any)"
                     : "Keeping it awake now: " + keeping.prefix(4).map { $0.who + ($0.why.isEmpty ? "" : " (\($0.why))") }.joined(separator: "; "))
        if let d = settings.displayAC, let sl = settings.sleepAC, d > 0, sl > 0, d < sl {
            facts.append("A dark screen isn't sleep: the display turns off first, and the Mac sleeps only after the longer timer.")
        }
        var keepingText: String {
            guard let k = keeping.first else { return "" }
            var t = " Right now \(k.who) is keeping it awake" + (k.why.isEmpty ? "" : " (\(k.why.trimmingCharacters(in: CharacterSet(charactersIn: "."))))") + "."
            if "\(k.who) \(k.why)".range(of: "audio|playing|media|video|coreaudiod", options: [.regularExpression, .caseInsensitive]) != nil {
                t += " That's usually a browser tab, video, game or call app playing sound, even silently: close it and sleep works again."
            }
            return t
        }
        if !crashed.isEmpty || !failures.isEmpty {
            let n = max(crashed.count, failures.count)
            return SleepAnswer(kind: "crashed", verdict: "It went to sleep but didn't wake properly \(times(n)): it had to restart instead. That's usually an accessory, a kernel extension or a macOS bug that a macOS update fixes.", facts: facts, problem: true)
        }
        if quick.count >= 2 || (quick.count == 1 && sleeps.count <= 2) {
            let top = Dictionary(grouping: quick, by: { $0.reason }).max { $0.value.count < $1.value.count }?.key ?? ""
            return SleepAnswer(kind: "wakes_right_away", verdict: "It goes to sleep but wakes again within minutes (\(times(quick.count))), most often woken by \(top.isEmpty ? "something macOS didn't name" : top).", facts: facts, problem: true)
        }
        if let last = idle.last {
            let after = wakes.first { $0.when > last.when }
            return SleepAnswer(kind: "sleeps", verdict: "Yes. It went to sleep by itself \(times(idle.count)) in \(s). Last time: \(last.whenText)" + (after?.asleep.map { ", asleep for \(duration($0))." } ?? "."), facts: facts, problem: false)
        }
        if settings.sleepAC == 0 {
            return SleepAnswer(kind: "turned_off", verdict: "No: sleep is set to Never when plugged in, so it won't go to sleep by itself. Change it in System Settings > Energy (or Battery > Options).", facts: facts, problem: false)
        }
        if !sleeps.isEmpty {
            return SleepAnswer(kind: "when_asked", verdict: "It sleeps when asked (\(times(sleeps.count))) but never went to sleep by itself in \(s)" + (settings.sleepAC.map { $0 > 0 ? ", even with the \(timerText($0)) timer." : "." } ?? ".") + keepingText, facts: facts, problem: true)
        }
        return SleepAnswer(kind: "never", verdict: "It hasn't gone to sleep at all in \(s)." + keepingText, facts: facts, problem: (settings.sleepAC ?? 0) > 0)
    }

    static func sleepTips(_ kind: String) -> [String] {
        switch kind {
        case "crashed": return ["Update macOS (System Settings > General > Software Update).", "Unplug accessories and docks, then test sleep again; remove old kernel extensions or drivers for them."]
        case "wakes_right_away": return ["Turn off Wake for Network Access in System Settings > Energy (or Battery > Options).", "Check the wake timers in Crash and Wake History > Advanced, and unplug a mouse or USB device that wakes it."]
        case "turned_off": return ["Set a sleep time in System Settings > Energy (or Lock Screen > Turn display off)."]
        default: return ["Something that keeps running stops sleep: media playing, a download, a game launcher, file sharing or a remote session. Close them and test again.",
                         "To test: press Watch from Now in Advanced, leave the Mac alone for longer than its sleep time, then come back and press Scan Now."]
        }
    }

    /// How a sudden stop happened (as Windows' StopHow): "sleep" (asleep), the shutdown cause's button, battery, heat, adapter or
    /// froze, "battery" when the Mac slept for low power in the 6 hours before, or "" (lost power).
    /// Simple's short answer (Ted, 2026-12-23 23:02Z: "simplify it"), as Windows: "Most likely: Sleep and Power." and the first
    /// sentence after it; Advanced shows the whole answer.
    public static func shortHeadline(_ headline: String) -> String {
        var parts: [String] = []
        var current = ""
        let chars = Array(headline.trimmingCharacters(in: .whitespaces))
        for (i, c) in chars.enumerated() {
            current.append(c)
            if ".!?".contains(c), i + 2 < chars.count, chars[i + 1] == " ", chars[i + 2].isUppercase {
                parts.append(current); current = ""
            }
        }
        if !current.isEmpty { parts.append(current) }
        let keep = parts.count > 1 && parts[0].hasPrefix("Most likely:") ? 2 : 1
        return parts.prefix(keep).map { $0.trimmingCharacters(in: .whitespaces) }.joined(separator: " ")
    }

    public static func stopHow(_ stop: [Sign], _ all: [Sign]) -> String {
        guard let first = stop.map({ $0.when }).min() else { return "" }
        let before = all.filter { $0.when < first.addingTimeInterval(-120) }.sorted { $0.when < $1.when }
        if let how = stop.map({ $0.reason }).first(where: { !$0.isEmpty }) { return how }
        if let last = before.last(where: { [.slept, .woke, .started].contains($0.kind) }), last.kind == .slept,
           first.timeIntervalSince(last.when) < 3 * 86400 { return last.reason == "sleep:battery" ? "battery" : "sleep" }
        if stop.contains(where: { $0.kind == .sleepWakeFailure }) { return "sleep" }
        return ""
    }

    public static func analyze(_ all: [Sign], _ settings: SleepSettings, _ awake: [CrashHistory.Assertion], since: Date, symptom: String = "not_sure", now: Date = Date()) -> Result {
        let signs = all.filter { $0.when >= since }.sorted { $0.when > $1.when }
        let days = max(1, Int((now.timeIntervalSince(since) / 86400).rounded()))
        var findings: [Finding] = []
        let sleep = sleepCheck(signs, settings, awake, days: days)
        let transitions = signs.filter { [.slept, .woke, .started, .unexpected].contains($0.kind) }

        if sleep.problem {
            let ev = signs.filter { $0.kind == .woke && ($0.asleep ?? 9999) < 300 }.prefix(3).map { "\($0.whenText): \($0.detail)" }
                + signs.filter { $0.kind == .sleepWakeFailure }.prefix(2).map { "\($0.whenText): \($0.detail)" }
            let score = ["crashed": 40, "wakes_right_away": 25, "when_asked": 15][sleep.kind] ?? 12
            findings.append(Finding(area: .sleep, score: score, headline: sleep.verdict, evidence: Array(ev), toTry: sleepTips(sleep.kind), toolKey: "crashwake", toolName: "Crash and Wake History"))
        }

        // Power (Ted, 2026-12-23: "find if the computer turned off because of a power issue"): sudden stops sorted by how they
        // happened and a battery that ran low, with the sleep finding when there is one (as Windows).
        let panicTimes = signs.filter { $0.kind == .kernelPanic }.map { $0.when }
        let stops = groups(signs.filter { $0.kind == .unexpected }, 600)
            .filter { g in !g.contains { s in panicTimes.contains { abs(s.when.timeIntervalSince($0)) <= 600 } } }
        let low = signs.filter { $0.kind == .slept && $0.reason == "sleep:battery" }
        if !stops.isEmpty || !low.isEmpty {
            let hows = stops.map { stopHow($0, signs) }
            func n(_ how: String) -> Int { hows.filter { $0 == how }.count }
            let parts: [(String, Int, String, String)] = [   // how, count, evidence words, headline words
                ("", n(""), "Lost power or turned off without shutting down", "lost power"),
                ("button", n("button"), "Turned off by holding the power button", "power button held"),
                ("battery", n("battery"), "Turned off on battery, likely when it ran out", "on battery"),
                ("heat", n("heat"), "Turned itself off because it got too hot", "too hot"),
                ("adapter", n("adapter"), "Turned off by a power adapter or battery problem", "power adapter or battery"),
                ("froze", n("froze"), "Froze and was restarted", "froze"),
                ("sleep", n("sleep"), "Went off while asleep or going to sleep", "while asleep")]
            var ev = parts.filter { $0.1 > 0 }.map { "\($0.2): \(times($0.1))" }
            if let l = low.first { ev.append("Went to sleep because the battery was low: \(times(low.count)) (newest \(l.whenText))") }
            if let newest = stops.flatMap({ $0 }).max(by: { $0.when < $1.when }) { ev.append("Newest sudden stop: \(newest.whenText)") }
            let kinds = parts.filter { $0.1 > 0 }
            let total = stops.count
            let headline = total == 0 ? "The battery ran low \(times(low.count))."
                : kinds.count > 1 ? "The Mac turned off without shutting down \(times(total)): " + kinds.map { "\($0.3) \(times($0.1))" }.joined(separator: ", ") + "."
                : n("button") > 0 ? "The Mac was turned off with the power button \(times(total)): it likely froze first."
                : n("battery") > 0 ? "The Mac turned off on battery \(times(total)): the battery likely ran out."
                : n("heat") > 0 ? "The Mac got too hot and turned itself off \(times(total))."
                : n("sleep") > 0 ? "The Mac went off while asleep \(times(total))."
                : "The Mac lost power or turned off without shutting down \(times(total))."
            var tips: [String] = []
            if n("") + n("adapter") > 0 { tips.append("Check the power adapter, its cable and the outlet or power strip.") }
            if n("") + n("heat") + n("button") > 0 { tips.append("Keep the vents clear and check that it isn't running hot.") }
            if n("button") + n("froze") > 0 { tips.append("If it froze first, note what was running and look for a graphics restart or kernel panic just before (What Happened).") }
            if n("battery") + n("adapter") > 0 || !low.isEmpty { tips.append("Charge it sooner, and check the battery's health in System Settings > Battery.") }
            if n("sleep") > 0 { let had = tips; tips += sleepTips("crashed").filter { !had.contains($0) } }
            let score = (total >= 2 ? total * 8 : total * 4) + n("button") * 2 + low.count * 3
            if let at = findings.firstIndex(where: { $0.area == .sleep }) {
                findings[at].score += score
                if total > 0 { findings[at].headline = headline + " " + findings[at].headline }
                findings[at].evidence += ev
                let have = findings[at].toTry
                findings[at].toTry += tips.filter { !have.contains($0) }
            } else {
                findings.append(Finding(area: .sleep, score: score, headline: headline, evidence: ev, toTry: tips, toolKey: "crashwake", toolName: "Crash and Wake History"))
            }
        }

        // Network
        let drops = signs.filter { $0.kind == .netDown }
        func routine(_ d: Sign) -> Bool { nearTransition(d.when, transitions) || d.reason == "sleep" }
        var awakeDrops: [[Sign]] = []
        for d in drops.filter({ !routine($0) }) {
            if let last = awakeDrops.last?.last, last.when.timeIntervalSince(d.when) <= 60 { awakeDrops[awakeDrops.count - 1].append(d) } else { awakeDrops.append([d]) }
        }
        let nearSleep = drops.filter(routine).count
        if !awakeDrops.isEmpty {
            var ev = awakeDrops.prefix(4).map { "\($0[0].whenText): \($0[0].detail)" }
            if nearSleep > 0 { ev.append("\(count(nearSleep, "more drop")) came right as the Mac slept, woke or started. That's normal.") }
            findings.append(Finding(area: .network, score: awakeDrops.count * 10, headline: "The network dropped \(times(awakeDrops.count)) while the Mac was awake.", evidence: ev,
                                    toTry: ["Check the signal: move closer to the router, or restart the router. If other devices drop at the same times, it's the router or the internet provider.",
                                            "Forget the network and join it again (System Settings > Wi-Fi > Details).",
                                            "Run Network Repair: it tests the connection and renews the network settings."],
                                    toolKey: "network", toolName: "Network Repair"))
        } else if !drops.isEmpty {
            findings.append(Finding(area: .network, score: 0, headline: "No network drops while the Mac was awake (\(count(nearSleep, "drop")) only as it slept, woke or started, which is normal).", toolKey: "network", toolName: "Network Repair"))
        }

        // Drivers (graphics)
        let gfx = signs.filter { $0.kind == .graphicsReset }
        let gfxPanic = signs.filter { $0.kind == .kernelPanic && $0.area == .drivers }
        let drv = gfx.count * 12 + gfxPanic.count * 30
        if drv > 0 {
            var ev: [String] = []
            if !gfx.isEmpty { ev.append("The graphics stopped responding \(times(gfx.count)) (newest \(gfx[0].whenText))") }
            ev += gfxPanic.prefix(3).map { "\($0.whenText): \($0.detail)" }
            findings.append(Finding(area: .drivers, score: drv, headline: gfx.isEmpty ? "The graphics are involved in the kernel panics." : "The graphics keep failing: they stopped responding \(times(gfx.count)).",
                                    evidence: ev, toTry: ["Update macOS: it carries the Mac's graphics drivers.", "Unplug external displays, docks and adapters, then see if it stops.", "Check the Mac isn't overheating: clear its vents and keep it on a hard surface."],
                                    toolKey: "programupdates", toolName: "Apps and Updates"))
        }

        // macOS files (panics not in the graphics)
        let panics = signs.filter { $0.kind == .kernelPanic && $0.area == .system }
        if !panics.isEmpty {
            findings.append(Finding(area: .system, score: panics.count * 30, headline: "macOS stopped with a kernel panic \(times(panics.count)).",
                                    evidence: panics.prefix(3).map { "\($0.whenText): \($0.detail)" },
                                    toTry: ["Update macOS and remove old kernel extensions or drivers you no longer use.", "Run Integrity Check, and check Drive Health too: a failing drive can damage files."],
                                    toolKey: "integrity", toolName: "Integrity Check"))
        }

        // Programs
        let programs = Dictionary(grouping: signs.filter { $0.kind == .programCrash }, by: { $0.reason }).sorted { $0.value.count > $1.value.count }
        if let worst = programs.first, worst.value.count >= 3 {
            findings.append(Finding(area: .programs, score: min(15, worst.value.count * 2), headline: "\(worst.key) crashed \(times(worst.value.count)).",
                                    evidence: programs.prefix(3).map { "\($0.key): \(times($0.value.count)), newest \($0.value[0].whenText)" },
                                    toTry: ["Update or reinstall \(worst.key)."], toolKey: "programs", toolName: "Programs", key: "programs:" + worst.key))
        }

        let focus: Area? = symptom == "wont_sleep" ? .sleep : symptom == "network" ? .network : nil
        func first(_ f: Finding) -> Int { focus == f.area || (symptom == "crashes" && f.area != .network && f.area != .sleep) ? 1 : 0 }
        var ranked = findings.sorted { (first($0), $0.score) > (first($1), $1.score) }
        if focus == .network && !ranked.contains(where: { $0.area == .network && $0.score > 0 }) {
            ranked.insert(Finding(area: .network, score: 0, headline: "macOS logged no network drops while the Mac was awake. If the internet still cuts out, the connection is staying up and the trouble is past the Mac: the router or the internet provider.",
                                  toTry: ["Run Network Repair's Test the Network while it's happening: it shows which step fails (adapter, router, names or the internet)."], toolKey: "network", toolName: "Network Repair"), at: 0)
        }
        if focus == .sleep && !ranked.contains(where: { $0.area == .sleep }) {
            ranked.insert(Finding(area: .sleep, score: 0, headline: sleep.verdict, toTry: sleepTips(sleep.kind), toolKey: "crashwake", toolName: "Crash and Wake History"), at: 0)
        }
        return Result(since: since, headline: headlineFor(ranked, days: days), findings: ranked, sleep: sleep, signs: signs)
    }

    /// The page's headline for these ranked causes over `days` days (also after dismissals).
    public static func headlineFor(_ ranked: [Finding], days: Int) -> String {
        let likely = ranked.filter { $0.score >= 10 }
        let headline: String
        if let top = likely.first {
            headline = "Most likely: \(top.areaText). \(top.headline)" + (likely.count > 1 ? " Other causes are listed below." : "")
        } else if ranked.contains(where: { $0.score > 0 }) {
            headline = "Nothing stands out strongly in \(span(days)). The logs show only small things, listed below; if the problem keeps happening, use Watch from Now and check again right after it does."
        } else {
            headline = "Nothing stands out. macOS logged no crashes, network drops while awake, or graphics and hardware errors in \(span(days))."
        }
        return headline
    }

    /// The Scan Now ring's percentage after `done` of `total` reads: up to 95 while reading (the last 5 is working out the
    /// answer), never past it, 0 for nothing done (Windows Troubleshooter.ScanPercent).
    public static func scanPercent(_ done: Int, _ total: Int) -> Int {
        total <= 0 || done <= 0 ? 0 : min(95, Int((95.0 * Double(done) / Double(total)).rounded()))
    }

    /// The whole Scan Now: read, then work it out. `step(percent)` follows it, for the ring around the button.
    public static func run(since: Date, symptom: String = "not_sure", step: @Sendable (Int) -> Void = { _ in }) -> Result {
        let signs = read(since: since)
        step(scanPercent(1, 3))
        let settings = sleepSettings()
        step(scanPercent(2, 3))
        let awake = CrashHistory.assertions()
        step(scanPercent(3, 3))
        let result = analyze(signs, settings, awake, since: since, symptom: symptom)
        step(100)
        return result
    }

    /// The saved report: headline, sleep answer, each finding with its evidence and what to try, then the timeline.
    public static func reportLines(_ r: Result, routine: Bool = false) -> [String] {
        var lines = [r.headline, "", "What Happened"]
        let found = events(r.signs, r.sleep)
        for e in found {
            lines.append("  [\(e.levelText)] \(e.whenText)  \(e.title). \(e.happened)")
            lines += e.causes.map { "    Likely: " + $0 } + e.toTry.map { "    Try: " + $0 } + e.entries.map { "    Log: " + entryLine($0) }
        }
        if found.isEmpty { lines.append("  Nothing serious.") }
        lines += ["", "Does It Really Sleep?", "  " + r.sleep.verdict] + r.sleep.facts.map { "  " + $0 }
        lines += ["", "Likely Causes"]
        if r.findings.isEmpty { lines.append("  None.") }
        for f in r.findings {
            lines.append("  \(f.areaText): \(f.headline)")
            lines += f.evidence.map { "    - " + $0 } + f.toTry.map { "    Try: " + $0 }
        }
        lines += ["", "Timeline (newest first)"]
        let shown = r.signs.filter { routine || !$0.routine }
        lines += shown.isEmpty ? ["  Nothing."] : shown.map { "  \($0.whenText)  \($0.areaText)  \($0.what). \($0.detail)" }
        return lines
    }
}
