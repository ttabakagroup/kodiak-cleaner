import Foundation

/// Safe Mode (Ted, 2026-12-20, as Windows 0.9.78's Core SafeMode and Linux 0.8.52's core/safe_mode.py): "a safe mode option that
/// disables specific settings that may have caused the crash ... also include a 'Start in Safe Mode' toggle".
///
/// A start in Safe Mode pauses `items` (effects and what runs in the background) for that run only: the app works with the safe
/// values, and every save writes the real ones back (`saveable`), so nothing is lost. A paused setting the person changes in Safe Mode
/// is released. Keep It Off saves the safe value. Settings changed since Kodiak Cleaner last closed normally (Settings That Worked.json)
/// are marked as the likely cause and listed first. Last Run.json marks a window start open, settled after a minute, and closed on a
/// normal quit; two starts in a row that closed before they settled start in Safe Mode by themselves.
public enum SafeMode {
    public static let args = ["--safe-mode", "--safemode"]
    public static let crashesBeforeAutomatic = 2
    public static let settleSeconds: Double = 60
    public static let folderName = "Safe Mode"
    public static let stateFileName = "Last Run.json"
    public static let workedFileName = "Settings That Worked.json"

    public enum Reason: String, Codable, Sendable { case none, asked, alwaysOn, crashedWhileStarting }

    /// One setting Safe Mode can pause, read and written as text ("1"/"0" for switches).
    public struct Item {
        public let id: String
        public let name: String
        public let place: String
        public let safe: String
        let read: (AppSettings) -> String
        let write: (inout AppSettings, String) -> Void
    }

    private static func flag(_ id: String, _ name: String, _ place: String, _ path: WritableKeyPath<AppSettings, Bool>) -> Item {
        Item(id: id, name: name, place: place, safe: "0", read: { $0[keyPath: path] ? "1" : "0" }, write: { $0[keyPath: path] = $1 == "1" })
    }

    /// Never a macOS registration (login item, Finder extension), so Safe Mode never changes anything outside Kodiak Cleaner.
    nonisolated(unsafe) public static let items: [Item] = [
        Item(id: "windowStyle", name: "Window Style", place: "Settings > Appearance", safe: "solid",
             read: { $0.windowStyle }, write: { $0.windowStyle = $1 }),
        flag("animations", "Animations", "Settings > Appearance", \.animations),
        flag("liquidAccent", "Liquid Glass Accent", "Settings > Appearance", \.liquidAccent),
        flag("nightLight", "Night Light", "Settings > Appearance", \.nightLight),
        Item(id: "textSize", name: "Text Size", place: "Settings > Appearance", safe: "100",
             read: { String($0.textSize) }, write: { $0.textSize = Int($1) ?? 100 }),
        flag("snapToEdges", "Snap the Window to Screen Edges", "Settings > General > Window", \.snapToEdges),
        flag("readyAhead", "Ready the Tools You Use Most", "Settings > Tools", \.readyAhead),
        flag("gameMode", "Game Mode", "Settings > General", \.gameMode),
        flag("guardMyChoices", "Guard My Choices", "Settings > Guards and Lock", \.guardMyChoices),
        flag("notifyNewStartup", "Tell Me About New Startup Programs", "Settings > General > Pop-Ups and Alerts", \.notifyNewStartup),
        flag("resourceWatch", "Watch Resource Use", "Resource Watch", \.resourceWatch),
        flag("resourceHiddenActivity", "Check Automatically (Hidden Activity)", "Resource Watch", \.resourceHiddenActivity),
    ]

    public final class Paused: Identifiable {
        public let item: Item
        public let real: String
        public let changedRecently: Bool
        public var keepOff = false
        public var released = false
        public var id: String { item.id }
        init(item: Item, real: String, changedRecently: Bool) {
            self.item = item
            self.real = real
            self.changedRecently = changedRecently
        }
    }

    nonisolated(unsafe) public private(set) static var reason: Reason = .none
    nonisolated(unsafe) public private(set) static var paused: [Paused] = []
    public static var active: Bool { reason != .none }
    public static var stillPaused: [Paused] { paused.filter { !$0.released } }

    public static func begin(_ why: Reason, _ list: [Paused]) { reason = why; paused = list }
    public static func end() { reason = .none; paused = [] }

    /// Sets each item's safe value in `settings` and returns what was paused, likely causes first.
    public static func pause(_ settings: inout AppSettings, worked: AppSettings?) -> [Paused] {
        var found: [Paused] = []
        for item in items {
            let real = item.read(settings)
            if real == item.safe { continue }
            let changed = worked.map { item.read($0) != real } ?? false
            found.append(Paused(item: item, real: real, changedRecently: changed))
            item.write(&settings, item.safe)
        }
        return found.filter(\.changedRecently) + found.filter { !$0.changedRecently }
    }

    /// What to save in Safe Mode: the real values back, unless Keep It Off or the person changed it (then it's released).
    public static func saveable(_ settings: AppSettings) -> AppSettings {
        guard active else { return settings }
        var out = settings
        for p in paused where !p.released && !p.keepOff {
            if p.item.read(settings) == p.item.safe { p.item.write(&out, p.real) } else { p.released = true }
        }
        return out
    }

    // MARK: The last run

    public struct RunState: Codable, Equatable, Sendable {
        public var open = false
        public var settled = false
        public var startCrashesInARow = 0
        public var nextStartSafe = false
        public var startedUtc = ""
        public init() {}
    }

    /// (reason, last run closed unexpectedly, the state to save now), as Windows SafeMode.Decide.
    public static func decide(_ last: RunState, now: Date, startInSafeMode: Bool, asked: Bool, automaticAfterCrashes: Bool)
        -> (Reason, Bool, RunState) {
        let unclean = last.open
        let crashes = unclean && !last.settled ? last.startCrashesInARow + 1 : 0
        let why: Reason = asked || last.nextStartSafe ? .asked
            : startInSafeMode ? .alwaysOn
            : automaticAfterCrashes && crashes >= crashesBeforeAutomatic ? .crashedWhileStarting : .none
        var state = RunState()
        state.open = true
        state.startCrashesInARow = crashes
        state.startedUtc = ISO8601DateFormatter().string(from: now)
        return (why, unclean, state)
    }

    // MARK: Words

    public static func bannerText(_ why: Reason, paused count: Int, likely: Int) -> String {
        let because: String
        switch why {
        case .alwaysOn: because = "Always Use Safe Start is on"
        case .crashedWhileStarting: because = "Kodiak Cleaner closed unexpectedly while starting, \(crashesBeforeAutomatic) times in a row"
        default: because = "you asked for it"
        }
        let what: String
        if count == 0 {
            what = "Nothing needed pausing: your effects and background features were already off."
        } else {
            what = "\(count == 1 ? "1 setting is" : "\(count) settings are") paused for now"
                + (likely > 0 ? ", \(likely) of \(count == 1 ? "it" : "them") changed just before the problem." : ". Nothing is lost.")
        }
        return "Safe Start, because \(because). \(what)"
    }

    public static func valueText(_ v: String) -> String {
        switch v {
        case "1": return "On"
        case "0": return "Off"
        default:
            if let n = Int(v) { return "\(n)%" }
            if let style = WindowLooks.styles.first(where: { $0.key == v }) { return style.name }
            return v.prefix(1).uppercased() + v.dropFirst()
        }
    }

    public static func detail(_ p: Paused) -> String {
        "\(p.item.place). Yours: \(valueText(p.real)). For now: \(valueText(p.item.safe))."
            + (p.changedRecently ? " Changed since Kodiak Cleaner last closed normally, so it may be the cause." : "")
    }
}

/// The marker files in Application Support/Safe Mode.
public final class SafeModeRun {
    public let folder: String
    public private(set) var state = SafeMode.RunState()
    public private(set) var started = false
    public private(set) var lastUnclean = false
    public private(set) var lastCrashedWhileStarting = false

    public init(folder: String = Paths.appSupport + "/" + SafeMode.folderName) { self.folder = folder }

    var statePath: String { folder + "/" + SafeMode.stateFileName }
    public var workedPath: String { folder + "/" + SafeMode.workedFileName }

    public func begin(startInSafeMode: Bool, asked: Bool, automaticAfterCrashes: Bool, now: Date = Date()) -> SafeMode.Reason {
        let last = FileManager.default.contents(atPath: statePath).flatMap { try? JSONDecoder().decode(SafeMode.RunState.self, from: $0) }
            ?? SafeMode.RunState()
        let (why, unclean, now) = SafeMode.decide(last, now: now, startInSafeMode: startInSafeMode, asked: asked,
                                                  automaticAfterCrashes: automaticAfterCrashes)
        lastUnclean = unclean
        lastCrashedWhileStarting = unclean && !last.settled
        state = now
        save()
        started = true
        return why
    }

    public func worked() -> AppSettings? {
        guard FileManager.default.fileExists(atPath: workedPath) else { return nil }
        return AppSettings.load(from: workedPath)
    }

    public func settle() {
        guard started, state.open else { return }
        state.settled = true
        state.startCrashesInARow = 0
        save()
    }

    public func askNextStart(_ safe: Bool) {
        state.nextStartSafe = safe
        save()
    }

    /// A normal quit: not counted as a crash; outside Safe Mode today's settings become the ones that worked.
    public func cleanExit(settingsFile: String = Paths.settingsFile) {
        guard started else { return }
        state.open = false
        save()
        guard !SafeMode.active else { return }
        try? FileManager.default.removeItem(atPath: workedPath)
        try? FileManager.default.copyItem(atPath: settingsFile, toPath: workedPath)
    }

    func save() {
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        guard let data = try? JSONEncoder().encode(state) else { return }
        try? data.write(to: URL(fileURLWithPath: statePath), options: .atomic)
    }
}
