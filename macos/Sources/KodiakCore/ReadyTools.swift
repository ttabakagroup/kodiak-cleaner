import Foundation

/// Ready Tools and Optimized Mode (the Windows edition 0.9.63's ReadyTools, Ted 2026-12-10).
///
/// A few seconds after Kodiak Cleaner starts, the tools a person is likely to open next have their lists read in the
/// background, one at a time, so opening one shows everything at once. Likely = the Open To page, the most used tools
/// (counted on this Mac, older visits counting less) and Favorites. Resting the pointer on a tool in the sidebar gets it
/// ready before the click. A tool nobody has opened for a while (default 30 minutes) that isn't likely lets go of its list.
/// Optimized Mode (Settings > Tools, off) gets every tool ready, keeps it ready, and can read the lists again on a schedule.
/// Same rules, choices and words as Windows and Linux.
public enum ReadyTools {
    public static let smartCount = 6
    public static let defaultFreeAfter = 30
    public static let defaultRefresh = 0
    public static let fade = 0.97

    public struct Choice: Hashable { public let minutes: Int; public let label: String }
    public static let refreshChoices = [Choice(minutes: 0, label: "Only at Start"), Choice(minutes: 15, label: "Every 15 Minutes"),
                                        Choice(minutes: 30, label: "Every 30 Minutes"), Choice(minutes: 60, label: "Every Hour"),
                                        Choice(minutes: 240, label: "Every 4 Hours")]
    public static let freeAfterChoices = [Choice(minutes: 10, label: "After 10 Minutes"), Choice(minutes: 30, label: "After 30 Minutes"),
                                          Choice(minutes: 60, label: "After 1 Hour"), Choice(minutes: 0, label: "Never")]

    public enum Level { case pageOnly, lists, listsWhenOptimized }

    /// Showing these starts work that should only run while someone looks (Resource Watch, Task Manager), a whole scan
    /// (Disk Analyzer), a change (Scheduled Cleaning) or a check online (Program Updates). Check My Mac, Drive Health and
    /// Update History run a full check: ahead only in Optimized Mode.
    static let pageOnly: Set<String> = ["resources", "taskmanager", "disk", "schedule", "programupdates"]
    static let optimizedOnly: Set<String> = ["checkup", "crashwake", "drivehealth", "troubleshoot", "updatehistory"]

    public static func level(of key: String) -> Level {
        let key = key.lowercased()
        if pageOnly.contains(key) { return .pageOnly }
        if optimizedOnly.contains(key) { return .listsWhenOptimized }
        return .lists
    }

    public static func readsLists(_ key: String, optimized: Bool) -> Bool {
        switch level(of: key) {
        case .lists: return true
        case .listsWhenOptimized: return optimized
        case .pageOnly: return false
        }
    }

    public static func normalize(_ minutes: Int, _ choices: [Choice], fallback: Int) -> Int {
        choices.contains { $0.minutes == minutes } ? minutes : fallback
    }

    /// Counts a visit: earlier visits fade, tiny ones are dropped.
    public static func count(_ uses: inout [String: Double], _ key: String) {
        let key = key.trimmingCharacters(in: .whitespaces).lowercased()
        guard !key.isEmpty else { return }
        for (k, v) in uses {
            let faded = v * fade
            uses[k] = faded < 0.05 ? nil : faded
        }
        uses[key] = min((uses[key] ?? 0) + 1, 1000)
    }

    /// The likely tools, most likely first: the Open To page (or the last page used), the most used, then Favorites.
    public static func predict(openTo: String, lastPage: String, uses: [String: Double], favorites: [String],
                               available: [String], count n: Int = smartCount) -> [String] {
        let shown = Set(available.map { $0.lowercased() })
        var out: [String] = []
        func add(_ key: String) {
            let key = key.trimmingCharacters(in: .whitespaces).lowercased()
            if out.count < n && shown.contains(key) && !out.contains(key) { out.append(key) }
        }
        add(openTo == OpenTo.lastPage ? lastPage : openTo)
        for (key, _) in uses.sorted(by: { $0.value != $1.value ? $0.value > $1.value : $0.key < $1.key }) { add(key) }
        for key in favorites { add(key) }
        return out
    }

    public static func plan(optimized: Bool, readyAhead: Bool, likely: [String], available: [String]) -> [String] {
        guard optimized else { return readyAhead ? likely : [] }
        var out = likely
        for key in available.map({ $0.lowercased() }) where !out.contains(key) { out.append(key) }
        return out
    }

    public static func shouldFree(lastUsed: Double, now: Double, freeAfterMinutes: Int, optimized: Bool, isLikely: Bool,
                                  isOpen: Bool, isBusy: Bool) -> Bool {
        !optimized && freeAfterMinutes > 0 && !isLikely && !isOpen && !isBusy && now - lastUsed >= Double(freeAfterMinutes * 60)
    }

    public static func refreshDue(lastRead: Double, now: Double, refreshMinutes: Int, optimized: Bool, isOpen: Bool, isBusy: Bool) -> Bool {
        optimized && refreshMinutes > 0 && !isOpen && !isBusy && now - lastRead >= Double(refreshMinutes * 60)
    }

    public static func summary(_ titles: [String], optimized: Bool, readyAhead: Bool) -> String {
        if titles.isEmpty {
            return optimized || readyAhead ? "Getting tools ready…" : "No tools are kept ready. Each tool reads its list when you open it."
        }
        let names = titles.count <= 6 ? titles : Array(titles.prefix(5)) + ["\(titles.count - 5) more"]
        let joined = names.count == 1 ? names[0] : names.dropLast().joined(separator: ", ") + " and " + names.last!
        return (titles.count == 1 ? "1 tool is ready: " : "\(titles.count) tools are ready: ") + joined + "."
    }
}
