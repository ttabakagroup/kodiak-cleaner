import Foundation

/// What Happened (Ted, 2026-12-23, as the Windows edition 0.9.80's Core Tools/TroubleshooterEvents.cs): each thing that happened,
/// with a red (serious) or yellow (warning) mark, when, what it means in plain words and its likely causes. Simple shows that;
/// Advanced adds what to try and the log entries behind it. Kernel panics stand in for Windows' blue screens.
extension Troubleshooter {
    public enum Level: String, Sendable { case serious, warning }

    public struct Event: Equatable, Sendable, Identifiable {
        public var when: Date
        public var level: Level
        public var area: Area
        public var title: String
        public var happened: String
        public var causes: [String]
        public var toTry: [String]
        public var entries: [Sign]
        public var id: String { "\(when.timeIntervalSince1970)-\(title)" }
        public var whenText: String { when.formatted(date: .abbreviated, time: .shortened) }
        public var levelText: String { level == .serious ? "Serious" : "Warning" }
        public var isSerious: Bool { level == .serious }
        public var areaText: String { Troubleshooter.areaName(area) }
        public var causesText: String { causes.map { "• " + $0 }.joined(separator: "\n") }
        public var toTryText: String { toTry.map { "• " + $0 }.joined(separator: "\n") }
        public var detailsText: String { entries.map(Troubleshooter.entryLine).joined(separator: "\n") }
    }

    /// "Dec 22, 2026 at 3:04 PM  Power Log: Woke Up. Asleep for 2 minutes".
    public static func entryLine(_ s: Sign) -> String {
        "\(s.whenText)  \(s.source): \(s.what)." + (s.detail.isEmpty ? "" : " \(s.detail)")
    }

    /// Entries close together (within `seconds` of the one before) make one group; oldest first.
    static func groups(_ signs: [Sign], _ seconds: TimeInterval) -> [[Sign]] {
        var found: [[Sign]] = []
        for s in signs.sorted(by: { $0.when < $1.when }) {
            if let last = found.last?.last, s.when.timeIntervalSince(last.when) <= seconds { found[found.count - 1].append(s) } else { found.append([s]) }
        }
        return found
    }

    static let stopCauses = ["The power went out or the power cable came loose",
                             "The power button was held down because the Mac froze",
                             "Overheating: the Mac turns itself off to protect itself",
                             "A failing power adapter or battery"]
    static let sleepStopCauses = ["A driver or accessory that can't handle sleep (often a dock, USB device or old extension)",
                                  "macOS needs an update",
                                  "A problem with the Mac's own power controller (an SMC or NVRAM reset can help on Intel Macs)"]

    /// The event for a sudden stop whose cause is known (Ted 2026-12-23, Power and Sleep); nil for a plain Hard Shutdown.
    static func stopEvent(_ how: String) -> (String, String, [String], [String])? {
        switch how {
        case "button": return ("Turned Off With the Power Button", "The power button was held down to turn the Mac off, usually because it had frozen. Anything unsaved was lost.",
                               ["The Mac froze: often the graphics, overheating or a program that hung", "The screen stayed black after waking from sleep"],
                               ["If it froze first, note what was running and look for a graphics restart or kernel panic just before.", "Update macOS and your apps."])
        case "battery": return ("Battery Ran Out", "The Mac was running on battery and turned off without shutting down, most likely because the battery ran out.",
                                ["The battery ran flat", "An old battery dropping out with charge still showing", "The charger or its cable not charging"],
                                ["Charge it sooner, and check the battery's health in System Settings > Battery."])
        case "heat": return ("Turned Off Because It Got Too Hot", "The Mac got too hot and turned itself off to protect itself.",
                             ["Blocked vents or dust inside", "A soft surface such as a bed or a lap", "A heavy app or game running for a long time"],
                             ["Keep the vents clear and use it on a hard surface.", "Check Activity Monitor for an app using a lot of the processor."])
        case "adapter": return ("Power Adapter or Battery Problem", "The Mac turned off because of a problem with its power adapter or battery.",
                                ["A faulty or third-party power adapter", "A worn cable or MagSafe connector", "A failing battery"],
                                ["Try another outlet and Apple's own adapter.", "Check the battery's health in System Settings > Battery."])
        case "froze": return ("Froze and Restarted", "The Mac stopped responding and its watchdog restarted it.",
                              ["A program or driver that hung", "The graphics", "A failing drive"],
                              ["Update macOS and your apps.", "Check the drive in Drive Health."])
        default: return nil
        }
    }

    static func panicCauses(_ area: Area) -> [String] {
        if area == .sleep { return ["A driver couldn't handle going to sleep or waking up (often a dock, USB or graphics)", "macOS needs an update"] }
        if area == .hardware { return ["A hardware problem: the memory, the processor or a drive", "Overheating or a failing power adapter"] }
        if area == .drivers { return ["The graphics or a driver for an accessory crashed", "A kernel extension installed or updated recently", "Overheating"] }
        return ["A bug in macOS or a kernel extension", "An accessory or its driver", "A hardware problem, if it keeps happening"]
    }

    /// The events worth showing, newest first (as Windows' Troubleshooter.Events): kernel panics, sudden shutdowns and sleep wake
    /// failures in red; graphics restarts, network drops while awake, program crashes and wakes right after sleeping in yellow.
    /// Routine entries and drops as the Mac slept, woke or started are left out.
    public static func events(_ signs: [Sign], _ sleep: SleepAnswer? = nil) -> [Event] {
        let ordered = signs.sorted { $0.when < $1.when }
        var found: [Event] = []

        func asleepBefore(_ when: Date) -> Bool {
            guard let t = ordered.last(where: { $0.when < when.addingTimeInterval(-120) && [.slept, .woke, .started].contains($0.kind) }) else { return false }
            return t.kind == .slept && when.timeIntervalSince(t.when) < 3 * 86400
        }

        for g in groups(ordered.filter { $0.kind == .kernelPanic || $0.kind == .unexpected || $0.kind == .sleepWakeFailure }, 600) {
            let when = g[0].when
            let asleep = asleepBefore(when) || g.contains { $0.kind == .sleepWakeFailure }
            if let panic = g.first(where: { $0.kind == .kernelPanic }) {
                var causes = panicCauses(panic.area)
                if asleep && panic.area != .sleep { causes.insert("It happened while the Mac was asleep: often a driver or accessory that can't handle sleep", at: 0) }
                let froze = panic.detail.contains("froze")
                found.append(Event(when: when, level: .serious, area: panic.area, title: "Kernel Panic",
                                   happened: (froze ? "macOS froze and had to restart the Mac" : "macOS hit a serious error and had to restart the Mac")
                                       + (panic.reason == "graphics" ? " (in the graphics)." : "."),
                                   causes: causes,
                                   toTry: ["Update macOS (System Settings > General > Software Update).", "Unplug accessories and docks; if it stops, add them back one at a time.",
                                           "Crash and Wake History shows each kernel panic with its report."], entries: g))
            } else if g.contains(where: { $0.kind == .sleepWakeFailure }) {
                found.append(Event(when: when, level: .serious, area: .sleep, title: "Didn't Wake From Sleep",
                                   happened: "The Mac went to sleep but didn't wake properly, so it had to restart.",
                                   causes: sleepStopCauses, toTry: sleepTips("crashed"), entries: g))
            } else if let e = stopEvent(stopHow(g, ordered)) {
                found.append(Event(when: when, level: .serious, area: .sleep, title: e.0, happened: e.1, causes: e.2, toTry: e.3, entries: g))
            } else {
                found.append(Event(when: when, level: .serious, area: .sleep, title: "Hard Shutdown",
                                   happened: asleep ? "The Mac went off while it was asleep and didn't wake up properly, so it started from scratch."
                                                    : "The Mac lost power or turned off without shutting down properly, then started again. Anything unsaved was lost.",
                                   causes: asleep ? sleepStopCauses : stopCauses,
                                   toTry: asleep ? sleepTips("crashed") : ["Check the power adapter, cable and outlet.", "Keep the vents clear and check that it isn't running hot.",
                                                                          "If it froze first, note what was running and look for a graphics restart just before."], entries: g))
            }
        }

        for g in groups(ordered.filter { $0.kind == .hardwareError }, 600) {
            found.append(Event(when: g[0].when, level: .serious, area: .hardware, title: "Hardware Error",
                               happened: "A part of the Mac reported an error it couldn't fix. This often comes right before a restart.",
                               causes: ["The memory, the processor or a drive", "Overheating"],
                               toTry: ["Run Apple Diagnostics: restart and hold D (Intel) or the power button (Apple silicon)."], entries: g))
        }

        for g in groups(ordered.filter { $0.kind == .graphicsReset }, 600) {
            found.append(Event(when: g[0].when, level: .warning, area: .drivers, title: "Graphics Driver Reset",
                               happened: "The graphics stopped responding and macOS restarted them" + (g.count > 1 ? " (\(times(g.count)))" : "")
                                   + ". The screen may have gone black or flickered for a moment.",
                               causes: ["A bug in macOS's graphics or an app pushing the graphics hard", "The Mac running too hot", "An external display, dock or adapter"],
                               toTry: ["Update macOS.", "Unplug external displays and docks and see whether it stops."], entries: g))
        }

        let transitions = ordered.filter { [.slept, .woke, .started, .unexpected].contains($0.kind) }
        func routine(_ d: Sign) -> Bool { nearTransition(d.when, transitions) || d.reason == "sleep" }
        for g in groups(ordered.filter { $0.kind == .netDown }, 60) where !g.contains(where: routine) {
            let wifi = g.contains { $0.reason == "wifi" }
            found.append(Event(when: g[0].when, level: .warning, area: .network, title: wifi ? "Wi-Fi Dropped" : "Network Dropped",
                               happened: "The Mac lost its \(wifi ? "Wi-Fi" : "network") connection while it was in use. \(g[0].detail.trimmingCharacters(in: CharacterSet(charactersIn: "."))).",
                               causes: wifi ? ["A weak Wi-Fi signal or interference", "The router restarted or dropped the connection", "A VPN or network extension"]
                                            : ["A loose or damaged network cable or adapter", "The router or switch restarted", "A dock or USB network adapter"],
                               toTry: ["If other devices drop at the same time, it's the router or the internet provider.", "Run Network Repair's Test the Network next time it happens."], entries: g))
        }

        var byApp: [String: [Sign]] = [:]
        for s in ordered where s.kind == .programCrash { byApp[s.reason.lowercased(), default: []].append(s) }
        for (_, items) in byApp {
            for g in groups(items, 600) {
                let app = g[0].reason.isEmpty ? "A program" : g[0].reason
                found.append(Event(when: g[0].when, level: .warning, area: .programs, title: "Program Crashed",
                                   happened: "\(app) closed unexpectedly" + (g.count > 1 ? " (\(times(g.count)))." : "."),
                                   causes: ["A bug in the program", "A damaged install or settings of the program", "An add-on or plug-in it loads"],
                                   toTry: ["Update or reinstall \(app)."], entries: g))
            }
        }

        for s in ordered where s.kind == .slept && s.reason == "sleep:battery" {
            found.append(Event(when: s.when, level: .warning, area: .sleep, title: "Battery Ran Low",
                               happened: "The battery got so low that the Mac went to sleep by itself to save your work.",
                               causes: ["The charger wasn't plugged in", "An old battery that runs down fast", "Something using a lot of power"],
                               toTry: ["Charge it sooner, and check the battery's health in System Settings > Battery."], entries: [s]))
        }

        if let sleep = sleep, sleep.problem, sleep.kind == "never" || sleep.kind == "when_asked" {
            found.append(Event(when: Date(), level: .warning, area: .sleep, title: "Doesn't Sleep by Itself", happened: sleep.verdict,
                               causes: ["Something keeps it awake: media playing, a download, a game launcher, file sharing or a remote session",
                                        "A device or program asking to stay awake", "The sleep timer is longer than the time it's left alone"],
                               toTry: sleepTips(""), entries: []))
        }

        for w in ordered where w.kind == .woke && (w.asleep ?? 9999) < 300 {
            found.append(Event(when: w.when, level: .warning, area: .sleep, title: "Woke Right Away",
                               happened: "The Mac went to sleep but woke up again after \(duration(w.asleep ?? 0))" + (w.reason.isEmpty ? "." : ", woken by \(w.reason)."),
                               causes: ["Wake for Network Access", "A mouse, keyboard or USB device", "A wake timer or a program asking to stay awake"],
                               toTry: sleepTips("wakes_right_away"), entries: [w]))
        }

        return Array(found.sorted { $0.when > $1.when }.prefix(300))
    }

    /// "2 serious events and 5 warnings in the last 7 days." for the top of What Happened.
    public static func eventsSummary(_ events: [Event], span: String) -> String {
        if events.isEmpty { return "Nothing serious happened in \(span)." }
        let red = events.filter(\.isSerious).count, yellow = events.count - red
        var parts: [String] = []
        if red > 0 { parts.append(count(red, "serious event")) }
        if yellow > 0 { parts.append(count(yellow, "warning")) }
        return parts.joined(separator: " and ") + " in \(span)."
    }
}

// MARK: - Dismissed (Ted, 2026-12-24, as Windows TroubleshooterDismiss)

/// Hide for Now hides a likely cause until its area logs something new (for a program, that program), or an event until the same
/// kind happens again; Never Show Again hides it for good. Saved in Settings.troubleshootDismissed (formatDismissed).
extension Troubleshooter {
    public struct Dismissal: Equatable, Sendable, Identifiable {
        public var isEvent: Bool
        public var key: String
        public var name: String
        public var always: Bool
        public var when: Date
        public init(isEvent: Bool, key: String, name: String, always: Bool, when: Date) {
            self.isEvent = isEvent; self.key = key; self.name = name; self.always = always; self.when = when
        }
        public var id: String { (isEvent ? "e|" : "f|") + key }
        public var kindText: String { isEvent ? "Event" : "Likely Cause" }
        public var howText: String { always ? "Never Show Again" : "Hidden Until It Happens Again" }
    }

    public static func eventKey(_ e: Event) -> String { "\(e.title)|\(e.area.rawValue)" }

    public static func hideFinding(_ f: Finding, always: Bool, now: Date = Date()) -> Dismissal {
        Dismissal(isEvent: false, key: f.dismissKey, name: "\(f.areaText): \(f.headline)", always: always, when: now)
    }

    public static func hideEvent(_ e: Event, always: Bool) -> Dismissal {
        Dismissal(isEvent: true, key: eventKey(e), name: e.title, always: always, when: e.when)
    }

    public static func isDismissed(_ f: Finding, signs: [Sign], _ all: [Dismissal]) -> Bool {
        let key = f.dismissKey
        for d in all where !d.isEvent && d.key == key {
            if d.always { return true }
            let program = key.hasPrefix("programs:") ? String(key.dropFirst("programs:".count)) : ""
            let newer = signs.contains { $0.when > d.when && !$0.routine && $0.area == f.area
                && (program.isEmpty || $0.reason.caseInsensitiveCompare(program) == .orderedSame) }
            if !newer { return true }
        }
        return false
    }

    public static func isDismissed(_ e: Event, _ all: [Dismissal]) -> Bool {
        let key = eventKey(e)
        return all.contains { $0.isEvent && $0.key == key && ($0.always || e.when <= $0.when) }
    }

    /// The result without dismissed causes, its headline worked out again from what's left.
    public static func withoutDismissed(_ r: Result, _ all: [Dismissal], now: Date = Date()) -> Result {
        if all.isEmpty { return r }
        let left = r.findings.filter { !isDismissed($0, signs: r.signs, all) }
        if left.count == r.findings.count { return r }
        let days = max(1, Int((now.timeIntervalSince(r.since) / 86400).rounded()))
        var shown = r
        shown.findings = left
        shown.headline = headlineFor(left, days: days)
        return shown
    }

    public static func addDismissal(_ all: [Dismissal], _ d: Dismissal) -> [Dismissal] {
        all.filter { $0.isEvent != d.isEvent || $0.key != d.key } + [d]
    }

    private static let fieldSafe: CharacterSet = {
        var set = CharacterSet.alphanumerics
        set.insert(charactersIn: "-._~")
        return set
    }()

    public static func formatDismissed(_ all: [Dismissal]) -> String {
        all.map { d in
            [d.isEvent ? "e" : "f", d.key.addingPercentEncoding(withAllowedCharacters: fieldSafe) ?? "",
             d.name.addingPercentEncoding(withAllowedCharacters: fieldSafe) ?? "", d.always ? "1" : "0",
             String(Int(d.when.timeIntervalSince1970))].joined(separator: "|")
        }.joined(separator: ";")
    }

    public static func parseDismissed(_ text: String) -> [Dismissal] {
        text.split(separator: ";").compactMap { entry in
            let p = entry.split(separator: "|", omittingEmptySubsequences: false).map(String.init)
            guard p.count == 5, p[0] == "e" || p[0] == "f", p[3] == "0" || p[3] == "1", let seconds = Int(p[4]),
                  let key = p[1].removingPercentEncoding, let name = p[2].removingPercentEncoding else { return nil }
            return Dismissal(isEvent: p[0] == "e", key: key, name: name, always: p[3] == "1", when: Date(timeIntervalSince1970: Double(seconds)))
        }
    }
}
