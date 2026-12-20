import AppKit
import CoreGraphics
import KodiakCore

/// Game Mode on the Mac (Ted, 2026-12-20, as Windows' GameModeWatch; rules in KodiakCore GameMode). `playing` looks at the app
/// in front when asked; `hold` keeps a pop-up or notice back while a game plays and shows it once the game ends.
@MainActor
enum GameModeWatch {
    private static var held: [(key: String, show: () -> Void)] = []
    private static var timer: Timer?

    static var playing: String? {
        let s = AppModel.shared.settings
        return current(on: s.gameMode, fullScreen: s.gameModeFullScreen, stores: s.gameModeStores,
                       always: s.gameModeAlways, never: s.gameModeNever)
    }

    nonisolated static func current(on: Bool, fullScreen: Bool, stores: Bool, always: [String], never: [String]) -> String? {
        guard on else { return nil }
        return GameMode.gameFor(look(), on: on, fullScreen: fullScreen, gameStores: stores, always: always, never: never)
    }

    /// True when held: `show` runs once the game ends (the same key waiting twice is kept once).
    @discardableResult
    static func hold(_ key: String, _ show: @escaping () -> Void) -> Bool {
        guard let game = playing else { return false }
        let had = held.contains { $0.key == key }
        held.removeAll { $0.key == key }
        held.append((key, show))
        if !had { ActivityLog.log("Game Mode", "Waiting while \(game) plays: \(key).") }
        if timer == nil {
            timer = Timer.scheduledTimer(withTimeInterval: GameMode.lookEvery, repeats: true) { _ in
                Task { @MainActor in GameModeWatch.lookAgain() }
            }
        }
        return true
    }

    private static func lookAgain() {
        guard playing == nil else { return }
        timer?.invalidate()
        timer = nil
        let due = held
        held.removeAll()
        ActivityLog.log("Game Mode", "The game ended. " + GameMode.heldText(due.count))
        for item in due { item.show() }
    }

    /// For a run launchd started (a scheduled cleaning or Drive Health scan): waits while a game plays. True to go ahead.
    nonisolated static func waitWhilePlaying(_ what: String, settings s: AppSettings) -> Bool {
        let look = { current(on: s.gameMode, fullScreen: s.gameModeFullScreen, stores: s.gameModeStores,
                             always: s.gameModeAlways, never: s.gameModeNever) }
        guard let game = look() else { return true }
        ActivityLog.log("Game Mode", "\(what) is waiting while \(game) plays.")
        let until = Date().addingTimeInterval(GameMode.longestWait)
        while Date() < until {
            Thread.sleep(forTimeInterval: GameMode.lookEvery)
            if look() == nil { ActivityLog.log("Game Mode", "\(what) goes ahead: the game ended."); return true }
        }
        ActivityLog.log("Game Mode", "\(what) was skipped: a game was still playing after 4 hours.")
        return false
    }

    /// The app in front, and whether one of its normal windows covers a whole screen (full screen or a borderless game).
    nonisolated static func look() -> GameMode.Look {
        guard let app = NSWorkspace.shared.frontmostApplication else { return GameMode.Look(path: nil, coversScreen: false) }
        let id = app.bundleIdentifier ?? ""
        let desktop = id == "com.apple.finder" || id == "com.apple.dock" || app.processIdentifier == ProcessInfo.processInfo.processIdentifier
        let category = (app.bundleURL.flatMap { Bundle(url: $0) }?.object(forInfoDictionaryKey: "LSApplicationCategoryType") as? String) ?? ""
        let gameApp = category.hasSuffix("-games") || category == "public.app-category.games"
        var covers = false
        if let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] {
            let screens = NSScreen.screens.map { $0.frame.size }
            for info in list where (info[kCGWindowOwnerPID as String] as? pid_t) == app.processIdentifier
                && (info[kCGWindowLayer as String] as? Int ?? 1) == 0 {
                if let b = info[kCGWindowBounds as String] as? [String: Double],
                   let w = b["Width"], let h = b["Height"],
                   screens.contains(where: { w >= $0.width && h >= $0.height }) { covers = true; break }
            }
        }
        return GameMode.Look(path: app.bundleURL?.path ?? app.executableURL?.path, coversScreen: covers, isDesktop: desktop, isGameApp: gameApp)
    }
}
