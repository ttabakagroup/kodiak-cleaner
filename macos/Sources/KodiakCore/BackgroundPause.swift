import Foundation

/// Pause All Background Work (audit 2026-12-24, as Windows Settings > Advanced > Background Work and Linux 0.8.56): one switch
/// that turns off everything Kodiak Cleaner does while it's closed, and keeps each choice so turning it off puts it all back.
/// Paused: every app.kodiakcleaner.* launch agent in ~/Library/LaunchAgents (scheduled cleanings, sign-in, Startup Guard,
/// Drive Health) is unloaded and moved aside into Application Support; back on, they are moved back and loaded again.
public enum BackgroundPause {
    public static let prefix = "app.kodiakcleaner."

    public static var pausedFolder: String { Paths.appSupport + "/Paused Background Work" }

    /// The agents a pause would touch: only Kodiak Cleaner's own.
    public static func ours(_ names: [String]) -> [String] {
        names.filter { $0.hasPrefix(prefix) && $0.hasSuffix(".plist") && !$0.contains("/") }.sorted()
    }

    /// Turns it all off. Returns how many agents were paused.
    @discardableResult
    public static func pause() -> Int {
        let fm = FileManager.default
        try? fm.createDirectory(atPath: pausedFolder, withIntermediateDirectories: true)
        var count = 0
        for name in ours((try? fm.contentsOfDirectory(atPath: Schedules.agentsFolder)) ?? []) {
            let label = String(name.dropLast(6))
            Schedules.launchctl(["bootout", "gui/\(FS.userID)/\(label)"])
            let target = pausedFolder + "/" + name
            try? fm.removeItem(atPath: target)
            if (try? fm.moveItem(atPath: Schedules.agentsFolder + "/" + name, toPath: target)) != nil { count += 1 }
        }
        return count
    }

    /// Puts back what pause() moved aside. Returns how many agents came back.
    @discardableResult
    public static func resume() -> Int {
        let fm = FileManager.default
        var count = 0
        try? fm.createDirectory(atPath: Schedules.agentsFolder, withIntermediateDirectories: true)
        for name in ours((try? fm.contentsOfDirectory(atPath: pausedFolder)) ?? []) {
            let path = Schedules.agentsFolder + "/" + name
            if fm.fileExists(atPath: path) { try? fm.removeItem(atPath: pausedFolder + "/" + name); continue }
            guard (try? fm.moveItem(atPath: pausedFolder + "/" + name, toPath: path)) != nil else { continue }
            Schedules.launchctl(["bootstrap", "gui/\(FS.userID)", path])
            count += 1
        }
        return count
    }
}
