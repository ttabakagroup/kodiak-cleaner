import Foundation

/// Everything on a Timer (one job, one owner, Ted 2026-12-26, as Windows App/ViewModels/TimedJobs.cs): one read-only list in
/// Settings > Advanced > Background Work of everything that runs by itself, each with where it's changed. Each tool keeps its own
/// timer; this list only shows them, A to Z.
public enum TimedJobs {
    public struct Row: Equatable, Sendable {
        public var name: String
        public var on: Bool
        public var state: String
        /// The page key that owns the timer ("settings" for the update check).
        public var page: String
        public var openLabel: String { page == "settings" ? "Open Settings" : "Open \(owner)" }
        public var owner: String
    }

    public static func read(_ s: AppSettings, schedules: [Schedule], guarded: Int) -> [Row] {
        func row(_ name: String, _ on: Bool, _ when: String, _ page: String, _ owner: String) -> Row {
            Row(name: name, on: on, state: on ? "On · " + when : "Off", page: page, owner: owner)
        }
        let quick = DriveHealthSchedule.choices.first { $0.0 == s.driveHealthQuick }?.1 ?? s.driveHealthQuick
        let enabled = schedules.filter(\.enabled).count
        let rows = [
            row("Drive Health Scans", s.driveHealthQuick != "off", "Quick Scan " + quick.lowercased(), "drivehealth", "Drive Health"),
            row("Hidden Activity Check", s.resourceWatch && s.resourceHiddenActivity, "while Resource Watch runs", "resources", "Resource Watch"),
            row("Kodiak Cleaner Update Check", s.checkUpdatesAutomatically, (UpdateEvery.choices.first { $0.0 == UpdateEvery.normalize(s.updateEvery) }?.1 ?? "Daily").lowercased(), "settings", "Settings"),
            row("Scheduled Cleanings", enabled > 0, enabled == 1 ? "1 schedule" : "\(enabled) schedules", "schedule", "Scheduled Cleaning"),
            row("Startup Guard", guarded > 0, guarded == 1 ? "keeps 1 program off" : "keeps \(guarded) programs off", "triggers", "Choose What Starts"),
            row("Tools That Are Due", s.dueRemind, s.dueAutoRun ? "runs them by itself" : "reminds you", "settings", "Settings"),
        ]
        return rows.sorted { $0.name < $1.name }
    }
}
