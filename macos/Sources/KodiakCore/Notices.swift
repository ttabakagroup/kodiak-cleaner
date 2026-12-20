import Foundation

/// What a notice is about (Windows 0.9.64, Ted 2026-12-10): good news gets a green circle with a white checkmark, never the
/// warning sign, so "You have the latest version" no longer looks like an error. Only real problems get the warning sign.
public enum NoticeKind: String, Codable, Sendable {
    case good, info, warning
}

/// What a notification is about (Ted 2026-12-14, Windows 0.9.75: "show specific notifications ... such as showing Updates
/// notifications or not"). Each has its own switch in Settings > General > Notifications; `Notices.topics` lists them A to Z.
public enum NoticeTopic: String, CaseIterable, Sendable {
    case cleaningSafety = "cleaning-safety", driveSpace = "drive-space", driveHealth = "drive-health", guards, resourceWatch = "resource-watch",
         dueTools = "due-tools", updates
}

/// One kind of notification as the Notifications pop-up lists it.
public struct NoticeTopicInfo: Sendable {
    public let topic: NoticeTopic
    public let label: String
    public let caption: String
    public let badge: NoticeKind
}

/// Settings > General > Notifications: Show Notifications (one touch, Ted 2026-12-14), which kinds show by themselves, and how
/// long a notice stays.
public struct NoticeChoices: Equatable, Sendable {
    public var seconds: Int
    /// Show Notifications: off, Kodiak Cleaner shows nothing by itself; answers to a click still show.
    public var on: Bool
    /// The kinds turned off one by one.
    public var off: Set<NoticeTopic>
    /// Clear Notices When the Window Closes or Minimizes (Ted, 2026-12-11), on by default ("disappears when minimized to the tray").
    public var clearWhenAway: Bool
    /// Keep Warnings Until I Close Them (Ted, 2026-12-11), off by default.
    public var keepWarnings: Bool

    public init(seconds: Int = Notices.defaultSeconds, on: Bool = true, off: Set<NoticeTopic> = [],
                clearWhenAway: Bool = true, keepWarnings: Bool = false) {
        self.seconds = Notices.normalize(seconds)
        self.on = on
        self.off = off
        self.clearWhenAway = clearWhenAway
        self.keepWarnings = keepWarnings
    }

    /// Whether a notification about this topic shows. An answer to something the person just asked for (like Check for Updates
    /// in the menu bar menu) always shows.
    public func shows(_ topic: NoticeTopic, asked: Bool = false) -> Bool {
        asked || (on && !off.contains(topic))
    }

    /// Whether a notification of any kind can show by itself.
    public var showsAny: Bool { on && Notices.topics.contains { !off.contains($0.topic) } }

    public var hidesByItself: Bool { seconds > 0 }

    /// Seconds before a notice of this kind hides by itself; 0 = it stays until it's closed.
    public func secondsFor(_ kind: NoticeKind) -> Int {
        !hidesByItself || (keepWarnings && kind == .warning) ? 0 : seconds
    }

    /// Never Hide Them: the notice still showing when Kodiak Cleaner quits shows again when it next opens.
    public var keepsAcrossRestarts: Bool { seconds == Notices.neverHide }
}

public enum Notices {
    /// Every kind of notification Kodiak Cleaner for Mac shows, A to Z by name (the Windows list without Startup Items to Review
    /// and Still Running in the Tray, which macOS has no notification for: the Keep List review is a pop-up in the window).
    public static let topics: [NoticeTopicInfo] = [
        NoticeTopicInfo(topic: .cleaningSafety, label: "Cleaning Stopped for Safety",
                        caption: "A scheduled cleaning stopped because it was much bigger than usual. Best left on.", badge: .warning),
        NoticeTopicInfo(topic: .driveSpace, label: "Drive Almost Full",
                        caption: "A drive dropped below the free space picked in Warn Me When a Drive Is Almost Full.", badge: .warning),
        NoticeTopicInfo(topic: .driveHealth, label: "Drive Health Problems",
                        caption: "A scheduled Drive Health scan found a drive that needs a look. Best left on.", badge: .warning),
        NoticeTopicInfo(topic: .guards, label: "Guard My Choices",
                        caption: "A guard put back something you chose, or found a change to the hosts file or a browser to look at.", badge: .info),
        NoticeTopicInfo(topic: .resourceWatch, label: "Resource Watch Alerts",
                        caption: "A program is using more than usual, or Hidden Activity found a crypto miner or a hidden process.", badge: .warning),
        NoticeTopicInfo(topic: .dueTools, label: "Tools That Are Due",
                        caption: "Tools that haven't run for a while, and tools that ran by themselves.", badge: .good),
        NoticeTopicInfo(topic: .updates, label: "Updates",
                        caption: "A new version found by the automatic check, and its download. Check for Updates still answers when you click it.", badge: .info),
    ]

    public static func info(_ topic: NoticeTopic) -> NoticeTopicInfo { topics.first { $0.topic == topic }! }

    /// The kinds turned off, as saved (their keys, A to Z by name).
    public static func saveOff(_ off: Set<NoticeTopic>) -> [String] { topics.filter { off.contains($0.topic) }.map(\.topic.rawValue) }

    /// The saved keys read back; unknown keys are skipped.
    public static func readOff(_ saved: [String]) -> Set<NoticeTopic> {
        Set(saved.compactMap { NoticeTopic(rawValue: $0.trimmingCharacters(in: .whitespaces).lowercased()) })
    }

    /// Kinds turned off with the old Good News / Updates and Progress / Warnings switches stay off.
    public static func fromOldSwitches(good: Bool, info: Bool, warnings: Bool) -> Set<NoticeTopic> {
        Set(topics.filter {
            switch $0.badge { case .good: return !good; case .info: return !info; case .warning: return !warnings }
        }.map(\.topic))
    }

    /// Two minutes, Ted's example.
    public static let defaultSeconds = 120

    /// Stays until it's closed or Kodiak Cleaner starts again (Ted, 2026-12-11).
    public static let untilRestart = -1
    /// Stays until it's closed, even after a restart (was Until I Close Them).
    public static let neverHide = 0
    /// Ted, 2026-12-11: "from 10 seconds to an hour".
    public static let shortestSeconds = 10, longestSeconds = 3600

    /// The choices in the Notifications pop-up, shortest first, then the two that never hide by themselves.
    public static let hideChoices: [(seconds: Int, label: String)] = [
        (10, "10 Seconds"), (30, "30 Seconds"), (60, "1 Minute"), (120, "2 Minutes"), (300, "5 Minutes"), (600, "10 Minutes"),
        (900, "15 Minutes"), (1800, "30 Minutes"), (3600, "1 Hour"),
        (untilRestart, "Until I Restart Kodiak Cleaner"), (neverHide, "Never Hide Them"),
    ]

    /// A saved value as one of the choices: 0 and -1 stay, anything else goes to the nearest time, junk to the default.
    public static func normalize(_ seconds: Int) -> Int {
        if seconds == neverHide || seconds == untilRestart { return seconds }
        if seconds < 0 { return defaultSeconds }
        return hideChoices.map(\.seconds).filter { $0 > 0 }
            .min { (abs($0 - seconds), $0) < (abs($1 - seconds), $1) } ?? defaultSeconds
    }

    /// "2 minutes", "30 seconds" or "until you close them", for sentences.
    public static func hideText(_ seconds: Int) -> String {
        let s = normalize(seconds)
        if s == neverHide { return "until you close them, even after a restart" }
        if s == untilRestart { return "until you close them or Kodiak Cleaner restarts" }
        if s < 60 { return "\(s) seconds" }
        if s == 3600 { return "1 hour" }
        return s == 60 ? "1 minute" : "\(s / 60) minutes"
    }

    /// The line under Notifications in Settings: what shows and how long it stays (same words as Windows).
    public static func summary(_ c: NoticeChoices) -> String {
        if !c.on { return "Off: Kodiak Cleaner doesn't show notifications by itself. Answers to something you click still show." }
        let off = topics.filter { c.off.contains($0.topic) }.map(\.label)
        let on = topics.filter { !c.off.contains($0.topic) }.map(\.label)
        let what: String
        if off.isEmpty { what = "Every notification is on" }
        else if on.isEmpty { what = "Only answers to something you click are shown" }
        else if off.count <= 3 { what = "On, except \(join(off))" }
        else { what = "Only \(join(on)) \(on.count == 1 ? "is" : "are") on" }
        let stay = c.hidesByItself ? "they hide by themselves after \(hideText(c.seconds))" : "they stay \(hideText(c.seconds))"
        let kept = c.keepWarnings && c.hidesByItself ? " Warnings stay until you close them." : ""
        let away = c.clearWhenAway ? " They're cleared when the window closes or minimizes." : ""
        return "\(what); \(stay).\(kept)\(away)"
    }

    /// "A", "A and B", "A, B and C".
    static func join(_ items: [String]) -> String {
        items.count == 1 ? items[0] : items.dropLast().joined(separator: ", ") + " and " + items[items.count - 1]
    }
}

/// Counts only while the notice can be seen and nobody is pointing at it.
public struct NoticeCountdown: Sendable {
    public private(set) var shown: Double = 0
    public init() {}
    public mutating func restart() { shown = 0 }
    /// True once the notice has been seen for hideAfter seconds (never when that is 0 or less).
    public mutating func tick(_ seconds: Double, paused: Bool, hideAfter: Int) -> Bool {
        if !paused { shown += seconds }
        return hideAfter > 0 && shown >= Double(hideAfter)
    }
}
