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

    static func panicCauses(_ area: Area) -> [String] {
        if area == .sleep { return ["A driver couldn't handle going to sleep or waking up (often a dock, USB or graphics)", "macOS needs an update"] }
        if area == .hardware { return ["A hardware problem: the memory, the processor or a drive", "Overheating or a failing power adapter"] }
        if area == .drivers { return ["The graphics or a driver for an accessory crashed", "A kernel extension installed or updated recently", "Overheating"] }
        return ["A bug in macOS or a kernel extension", "An accessory or its driver", "A hardware problem, if it keeps happening"]
    }

    /// The events worth showing, newest first (as Windows' Troubleshooter.Events): kernel panics, sudden shutdowns and sleep wake
    /// failures in red; graphics restarts, network drops while awake, program crashes and wakes right after sleeping in yellow.
    /// Routine entries and drops as the Mac slept, woke or started are left out.
    public static func events(_ signs: [Sign]) -> [Event] {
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
            } else {
                found.append(Event(when: when, level: .serious, area: asleep ? .sleep : .hardware, title: "Hard Shutdown",
                                   happened: asleep ? "The Mac went off while it was asleep and didn't wake up properly, so it started from scratch."
                                                    : "The Mac turned off without shutting down properly, then started again. Anything unsaved was lost.",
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
