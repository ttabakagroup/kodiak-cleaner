import Foundation

/// What a notice is about (Windows 0.9.64, Ted 2026-12-10): good news gets a green circle with a white checkmark, never the
/// warning sign, so "You have the latest version" no longer looks like an error. Only real problems get the warning sign.
public enum NoticeKind: String, Codable, Sendable {
    case good, info, warning
}

/// Settings > General > Notifications (a pop-up, not a switch): which kinds show by themselves and how long a notice stays.
public struct NoticeChoices: Equatable, Sendable {
    public var seconds: Int
    public var good: Bool
    public var info: Bool
    public var warnings: Bool
    /// Clear Notices When the Window Closes or Minimizes (Ted, 2026-12-11), on by default ("disappears when minimized to the tray").
    public var clearWhenAway: Bool
    /// Keep Warnings Until I Close Them (Ted, 2026-12-11), off by default.
    public var keepWarnings: Bool

    public init(seconds: Int = Notices.defaultSeconds, good: Bool = true, info: Bool = true, warnings: Bool = true,
                clearWhenAway: Bool = true, keepWarnings: Bool = false) {
        self.seconds = Notices.normalize(seconds)
        self.good = good
        self.info = info
        self.warnings = warnings
        self.clearWhenAway = clearWhenAway
        self.keepWarnings = keepWarnings
    }

    /// An answer to something the person just asked for (like Check for Updates in the menu bar menu) always shows.
    public func shows(_ kind: NoticeKind, asked: Bool = false) -> Bool {
        if asked { return true }
        switch kind {
        case .good: return good
        case .info: return info
        case .warning: return warnings
        }
    }

    public var hidesByItself: Bool { seconds > 0 }

    /// Seconds before a notice of this kind hides by itself; 0 = it stays until it's closed.
    public func secondsFor(_ kind: NoticeKind) -> Int {
        !hidesByItself || (keepWarnings && kind == .warning) ? 0 : seconds
    }

    /// Never Hide Them: the notice still showing when Kodiak Cleaner quits shows again when it next opens.
    public var keepsAcrossRestarts: Bool { seconds == Notices.neverHide }
}

public enum Notices {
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

    /// The line under Notifications in Settings: what shows and how long it stays.
    public static func summary(_ c: NoticeChoices) -> String {
        let kinds = [("good news", c.good), ("updates and progress", c.info), ("warnings", c.warnings)].filter(\.1).map(\.0)
        let what: String
        switch kinds.count {
        case 0: what = "Only answers to something you asked for are shown"
        case 3: what = "Good news, updates and progress, and warnings are shown"
        case 1: what = "Only \(kinds[0]) \(kinds[0] == "warnings" ? "are" : "is") shown"
        default: what = kinds[0].prefix(1).uppercased() + kinds[0].dropFirst() + " and \(kinds[1]) are shown"
        }
        let stay = c.hidesByItself ? "they hide by themselves after \(hideText(c.seconds))" : "they stay \(hideText(c.seconds))"
        let kept = c.keepWarnings && c.hidesByItself && c.warnings ? " Warnings stay until you close them." : ""
        let away = c.clearWhenAway ? " They're cleared when the window closes or minimizes." : ""
        return "\(what); \(stay).\(kept)\(away)"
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
