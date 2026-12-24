import AppKit
import KodiakCore
import SwiftUI
import UserNotifications

// The features shared with the Windows edition 0.9.42-0.9.43 and the Linux edition (Ted, 2026-12-06): tool headings, Find a
// Tool, hiding tools, Low Space Alert, Clean Everything, Check My Mac and Undo Center.

extension AppModel {
    // MARK: Sidebar

    var toolTitles: [String: String] {
        Dictionary(uniqueKeysWithValues: Page.tools.map { ($0.rawValue, $0.title) })
    }

    var hiddenTools: Set<String> { Set(settings.hiddenTools) }

    var favoriteKeys: [String] {
        let known = Set(Page.tools.map(\.rawValue)).subtracting(hiddenTools)
        return SidebarOrder.arrange(SidebarOrder.normalize(settings.favorites, known: known), titles: toolTitles,
                                    aToZ: settings.favoritesAToZ)
    }

    /// The Tools list (pages not in Favorites and not hidden), in the order moved or A to Z.
    var toolKeys: [String] {
        let shown = Page.tools.map(\.rawValue).filter { !hiddenTools.contains($0) }
        return SidebarOrder.arrangeTools(shown, favorites: favoriteKeys, order: settings.toolsOrder, titles: toolTitles)
    }

    func isFavorite(_ page: Page) -> Bool { favoriteKeys.contains(page.rawValue) }

    func setFavorite(_ page: Page, _ on: Bool) {
        var list = favoriteKeys
        if on, !list.contains(page.rawValue) { list.append(page.rawValue) }
        if !on { list.removeAll { $0 == page.rawValue } }
        settings.favorites = list
    }

    func setToolHidden(_ page: Page, _ hide: Bool, notify: Bool = true) {
        var set = hiddenTools
        if hide { set.insert(page.rawValue) } else { set.remove(page.rawValue) }
        settings.hiddenTools = set.sorted()
        if hide {
            if self.page == page { self.page = .home }
            if notify { showNotice("\(page.title) is hidden from the sidebar. Turn it back on in Settings > Tools.") }
        }
    }

    /// The notice bar at the top of the page (Windows 0.9.64): good news with a green checkmark, warnings with the warning sign.
    /// It hides by itself after Settings > General > Notifications' time. asked is true for answers to a click, which always
    /// show; notices that come by themselves follow the kinds chosen there.
    /// topic is the kind of notification a notice that came by itself belongs to (Ted 2026-12-14); answers to a click have none.
    func showNotice(_ text: String, kind: NoticeKind = .info, asked: Bool = true, topic: NoticeTopic? = nil) {
        if !asked, let topic, !settings.notices.shows(topic) {
            ActivityLog.log("Notifications", "Not shown (\(Notices.info(topic).label) turned off): \(text)")
            return
        }
        // Game Mode: a notice the person didn't ask for waits until the game ends.
        if !asked, GameModeWatch.hold("notice: \(text)", { [weak self] in self?.showNotice(text, kind: kind, asked: true) }) { return }
        notice = text
        noticeKind = kind
        noticeID += 1
    }

    // MARK: Low Space Alert

    func startLowSpaceChecks() {
        DispatchQueue.main.asyncAfter(deadline: .now() + 5) { AppModel.shared.checkSpace() }
        lowSpaceTimer = Timer.scheduledTimer(withTimeInterval: 600, repeats: true) { _ in
            Task { @MainActor in AppModel.shared.checkSpace() }
        }
        if Bundle.main.bundleIdentifier != nil {
            UNUserNotificationCenter.current().delegate = NotificationOpener.shared
        }
    }

    /// Warns once for each volume that gets low, and again only after it had room once more.
    func checkSpace() {
        let limit = settings.lowSpaceGB
        guard limit > 0 else { return }
        let volumes = SystemInfo.volumes()
        let (warn, warned) = LowSpace.check(volumes.map { ($0.name, $0.total, $0.free) }, warned: Set(settings.lowSpaceWarned),
                                            limitGB: limit)
        if warned.sorted() != settings.lowSpaceWarned { settings.lowSpaceWarned = warned.sorted() }
        for volume in warn {
            let text = LowSpace.message(name: volume.name, free: volume.free, total: volume.total)
            showNotice(text, kind: .warning, asked: false, topic: .driveSpace)
            postNotification("Drive Almost Full", text, kind: .warning, topic: .driveSpace)
        }
    }

    func postNotification(_ title: String, _ body: String, kind: NoticeKind = .info, topic: NoticeTopic, asked: Bool = false) {
        guard Bundle.main.bundleIdentifier != nil, settings.notices.shows(topic, asked: asked) else { return }
        if !asked, GameModeWatch.hold("notification: \(title)", { [weak self] in
            self?.postNotification(title, body, kind: kind, topic: topic, asked: true)
        }) { return }
        let center = UNUserNotificationCenter.current()
        center.requestAuthorization(options: [.alert, .sound]) { granted, _ in
            guard granted else { return }
            let content = UNMutableNotificationContent()
            content.title = title
            content.body = body
            let id = "low-space-\(UUID().uuidString)"
            center.add(UNNotificationRequest(identifier: id, content: content, trigger: nil))
            Task { @MainActor in SystemNotices.takeDownLater(id, kind: kind) }
        }
    }

    // MARK: Clean Everything

    /// Cleans the given items right away (Clean Everything): analyzes them, then asks once and cleans.
    func cleanEverything(_ ids: [String]) {
        let chosen = targets.filter { ids.contains($0.id) }
        if chosen.isEmpty { tell("Nothing Ticked", "Tick at least one item first."); return }
        page = .cleaner
        analyzeTargets(chosen) {
            if self.bigCleaningStops(chosen) { return }
            let ready = chosen.compactMap { self.findings[$0.id] }.filter { $0.skipped.isEmpty }
            let total = ready.reduce(Int64(0)) { $0 + $1.size }
            let files = ready.reduce(0) { $0 + $1.count }
            self.ask(DialogRequest(title: "Clean Everything Now?",
                                   message: "Kodiak Cleaner will remove \(files) file\(files == 1 ? "" : "s") (\(formatBytes(total))) from \(ready.count) item\(ready.count == 1 ? "" : "s"). Files it removes can't be brought back.",
                                   confirm: "Clean Everything", danger: true) { self.cleanTargets(chosen) })
        }
    }

    // MARK: Check My Mac

    /// Fix What It Can (the Windows edition's one-click audit): empties the Trash and runs the Cleaner with the person's own
    /// ticks, only where the checks suggest it, after one question.
    func fixWhatItCan(_ fixes: [ToolViews.Fix]) {
        guard !fixes.isEmpty else { return }
        ask(DialogRequest(title: "Fix What It Can?",
                          message: "Kodiak Cleaner will:\n" + ToolViews.fixesText(fixes) + "\n\nFree space, startup programs, restarts and the battery need your choice, so they keep their buttons.",
                          confirm: "Fix What It Can", danger: false) {
            ToolReport.save("Check My Mac", "Fix What It Can", Checkup.reportLines(self.checkupResults, done: [ToolViews.fixesText(fixes).replacingOccurrences(of: "\n", with: "; ")]))
            var chosen = fixes.contains(.clean) ? self.chosenTargets() : []
            if fixes.contains(.emptyTrash), let trash = self.targets.first(where: { $0.id == "macos.trash" }),
               !chosen.contains(where: { $0.id == trash.id }) {
                chosen.append(trash)
            }
            guard !chosen.isEmpty else { self.tell("Nothing Ticked", "Tick at least one item on the Cleaner first."); return }
            self.checkupResults = []
            self.page = .cleaner
            self.analyzeTargets(chosen) {
                if self.bigCleaningStops(chosen) { return }
                self.cleanTargets(chosen)
            }
        })
    }

    /// Reads everything Check My Mac looks at. Slow parts (Trash, software updates) run off the main thread.
    /// How many programs start at login (Check My Mac's Startup Programs line, and Your Results So Far).
    nonisolated static func startupCount() -> Int {
        Triggers.list(includeSystem: true, includeApple: false).filter { [.userAgent, .globalAgent].contains($0.kind) && $0.enabled == true }.count
    }

    nonisolated static func checkup(history: [String: Cleaner.History]) -> [CheckResult] {
        var results: [CheckResult] = []
        if let startup = SystemInfo.volumes().first {
            results.append(Checkup.freeSpace(name: startup.name, free: startup.free, total: startup.total))
        }
        let last = history.values.map(\.lastCleaned).max().map { Date(timeIntervalSince1970: $0) }
        results.append(Checkup.lastCleaning(last, now: Date()))
        results.append(Checkup.startup(startupCount()))
        if let (bytes, items) = Checkup.trashContents(Paths.home + "/.Trash") {
            results.append(Checkup.trash(bytes: bytes, items: items))
        }
        let updates = Run.program("/usr/sbin/softwareupdate", ["--list", "--no-scan"], timeout: 20)
        results.append(Checkup.uptime(ProcessInfo.processInfo.systemUptime,
                                      updatesWaiting: Checkup.updatesNeedRestart(updates.output + updates.error)))
        if let health = Battery.read()?.health { results.append(Checkup.battery(health)) }
        return Checkup.order(results)
    }
}

/// Clicking a Low Space Alert notification opens the Cleaner; an Is This Normal? one opens its pop-up.
final class NotificationOpener: NSObject, UNUserNotificationCenterDelegate {
    static let shared = NotificationOpener()

    func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse,
                                withCompletionHandler completionHandler: @escaping () -> Void) {
        let unusual = response.notification.request.identifier.hasPrefix("unusual-use")
        Task { @MainActor in
            if unusual {
                MenuBarIcon.shared.open()       // also brings the window back from the menu bar
                UnusualUseWatch.shared.ask()
            } else {
                NSApp.activate(ignoringOtherApps: true)
                AppModel.shared.page = .cleaner
            }
        }
        completionHandler()
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification,
                                withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void) {
        completionHandler([.banner])
    }
}
