import AppKit
import ServiceManagement
import KodiakCore
import SwiftUI

@main
enum Launcher {
    static func main() {
        let arguments = CommandLine.arguments
        // Where They're Kept, Your Own Folders and Keep Recent apply to every run, with or without a window.
        if !arguments.contains("--self-test") { AppSettings.load().applyToCore() }
        if arguments.contains("--self-test") {
            exit(SelfTest.run() ? 0 : 1)
        }
        if DriveHealthSchedule.wants(arguments) {
            // Game Mode: a scheduled scan waits while a game plays (up to 4 hours, then it's skipped).
            guard GameModeWatch.waitWhilePlaying("The scheduled Drive Health scan", settings: AppSettings.load()) else { exit(0) }
            exit(DriveHealthHeadless.run(arguments))
        }
        if ToolCommand.wants(arguments) {
            exit(ToolCommand.run(arguments))
        }
        if StartupGuardHeadless.wants(arguments) {
            exit(StartupGuardHeadless.run())
        }
        if Headless.wants(arguments) {
            if arguments.contains("--run-schedule"),
               !GameModeWatch.waitWhilePlaying("The scheduled cleaning", settings: AppSettings.load()) { exit(0) }
            exit(Headless.run(arguments))
        }
        // Finder's Shred with Kodiak Cleaner (Windows 0.9.76's --shred=): the files go on the File Shredder's list, never
        // shredded without the page's own question. A copy that's already open picks them up; else this one opens on the page.
        let shred = FileShredder.parseArgs(arguments)
        if !shred.isEmpty {
            FileShredder.queue(shred)
            let me = ProcessInfo.processInfo.processIdentifier
            let others = NSRunningApplication.runningApplications(withBundleIdentifier: Bundle.main.bundleIdentifier ?? "")
                .filter { $0.processIdentifier != me }
            if let other = others.first {
                DistributedNotificationCenter.default().postNotificationName(ShredderState.notice, object: nil, userInfo: nil, deliverImmediately: true)
                other.activate()
                exit(0)
            }
        }
        KodiakCleanerApp.main()
    }
}

struct KodiakCleanerApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var delegate
    @StateObject private var model = AppModel.shared

    init() { Theme.registerFonts() }

    var body: some Scene {
        Window(AppInfo.shortName, id: "main") {
            RootView().environmentObject(model)
        }
        .defaultSize(width: 1180, height: 760)
        .commands {
            CommandGroup(replacing: .appInfo) {
                Button("About Kodiak Cleaner") { model.page = .about }
            }
            CommandGroup(replacing: .appSettings) {
                Button("Settings…") { model.page = .settings }.keyboardShortcut(",")
            }
            CommandGroup(replacing: .newItem) {}
            // Cmd+F jumps to the page's search box (Ted, 2026-10-23, as Ctrl+F in the Windows edition).
            CommandGroup(after: .pasteboard) {
                Button("Find") { model.findRequest += 1 }.keyboardShortcut("f")
                // Cmd+K: Find a Tool in the sidebar (Ctrl+K in the Windows edition).
                Button("Find a Tool") { model.findToolRequest += 1 }.keyboardShortcut("k")
            }
            CommandGroup(replacing: .help) {
                Button("Getting Started") { model.page = .home }
                Button("Changelog") { model.showSettings(.changelog) }
                Button("Contact and Feedback") { model.showSettings(.feedback) }
            }
        }
    }
}

/// The menu bar icon (the Windows edition's tray icon, Ted 2026-12-06): an AppKit status item, made after launch and
/// never in --screenshots or --self-test runs. General > Menu Bar > Always Show the Menu Bar Icon turns it off.
@MainActor
final class MenuBarIcon: NSObject, NSMenuDelegate {
    static let shared = MenuBarIcon()
    private var item: NSStatusItem?

    func update(_ on: Bool) {
        if on && item == nil && !CommandLine.arguments.contains("--screenshots") {
            let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
            if let path = Resources.path("logo.png"), let image = NSImage(contentsOfFile: path) {
                image.size = NSSize(width: 18, height: 18)
                item.button?.image = image
            } else {
                item.button?.title = "KC"
            }
            item.button?.toolTip = AppInfo.trayTip()
            item.button?.setAccessibilityLabel(AppInfo.shortName)
            let menu = NSMenu()
            // The Windows tray menu's order: Open, Show Running Tasks, a line, Run Cleaner Now, a line, Exit (Quit on a Mac).
            menu.addItem(entry("Open Kodiak Cleaner", #selector(open)))
            menu.addItem(entry("Show Running Tasks", #selector(showRunningTasks)))
            menu.addItem(.separator())
            menu.addItem(entry("Run Cleaner Now", #selector(runCleaner)))
            menu.addItem(.separator())
            // One click checks, downloads and opens the update (Windows 0.9.62); the label follows the update banner.
            let update = entry(TrayUpdate.label(.none, progress: 0), #selector(checkForUpdates))
            updateItem = update
            menu.addItem(update)
            menu.addItem(.separator())
            menu.addItem(entry("Quit Kodiak Cleaner", #selector(quit)))
            menu.delegate = self
            item.menu = menu
            self.item = item
        } else if !on, let item {
            NSStatusBar.system.removeStatusItem(item)
            self.item = nil
        }
    }

    private func entry(_ title: String, _ action: Selector) -> NSMenuItem {
        let menuItem = NSMenuItem(title: title, action: action, keyEquivalent: "")
        menuItem.target = self
        return menuItem
    }

    @objc func open() {
        // Opened again while hidden in the menu bar: the Open To page, with Running Tasks while work runs (Windows 0.9.56).
        let returning = !NSApp.windows.contains { $0.canBecomeMain && $0.isVisible }
        NSApp.setActivationPolicy(.regular)
        NSApp.activate(ignoringOtherApps: true)
        if let window = NSApp.windows.first(where: { $0.canBecomeMain }) {
            window.makeKeyAndOrderFront(nil)
        } else {
            // Closed to the menu bar: open the main window again.
            AppModel.shared.openMainWindow?()
        }
        update(AppModel.shared.settings.showMenuBarIcon)
        if returning { AppModel.shared.returned() }
    }

    private var updateItem: NSMenuItem?

    func menuWillOpen(_ menu: NSMenu) {
        let model = AppModel.shared
        updateItem?.title = TrayUpdate.label(model.updateStage, progress: model.updateProgress, selfInstall: model.canSelfUpdate)
        updateItem?.isEnabled = TrayUpdate.step(model.updateStage) != .wait
    }

    /// Check for Updates in the menu: checks, downloads (the banner shows its progress) and opens the update when it's ready.
    @objc func checkForUpdates() {
        AppModel.shared.checkForUpdatesFromMenuBar()
    }

    @objc func showRunningTasks() {
        open()
        if AppModel.shared.sheet == nil { AppModel.shared.sheet = .runningTasks }
    }

    /// Waits in the menu bar with no window and no Dock icon (Start in the Menu Bar, Close to the Menu Bar).
    func hideToMenuBar() {
        AppModel.shared.windowWentAway()   // Clear Notices When the Window Closes or Minimizes (Ted, 2026-12-11)
        update(true)
        NSApp.windows.filter { $0.canBecomeMain }.forEach { $0.orderOut(nil) }
        NSApp.setActivationPolicy(.accessory)
    }

    /// Cleans the ticked items without a window, as Clean Now does (the same lock keeps two cleanings apart).
    @objc private func runCleaner() {
        guard let executable = Bundle.main.executablePath else { return }
        let process = Process()
        process.executableURL = URL(fileURLWithPath: executable)
        process.arguments = ["--clean-now"]
        try? process.run()
        AppModel.shared.showNotice("Cleaning with your ticks in the background.")
    }

    @objc private func quit() { NSApp.terminate(nil) }
}

/// Start in the Menu Bar When You Log In: Kodiak Cleaner as a login item (System Settings > General > Login Items).
enum LoginItem {
    @MainActor static func set(_ on: Bool) {
        if Motion.still { return }
        do {
            if on {
                if SMAppService.mainApp.status != .enabled { try SMAppService.mainApp.register() }
            } else if SMAppService.mainApp.status == .enabled {
                try SMAppService.mainApp.unregister()
            }
        } catch {
            AppModel.shared.showNotice("Couldn't change the login item: \(error.localizedDescription). You can add Kodiak Cleaner in System Settings > General > Login Items.")
        }
    }

    static var isOn: Bool {
        let status = SMAppService.mainApp.status
        return status == .enabled || status == .requiresApproval
    }

    /// True when macOS opened Kodiak Cleaner as a login item, or within two minutes of starting up.
    static func launchedAtLogin(_ notification: Notification) -> Bool {
        if let event = NSAppleEventManager.shared().currentAppleEvent, event.eventID == kAEOpenApplication,
           event.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem {
            return true
        }
        return ProcessInfo.processInfo.systemUptime < 120
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    /// The loading screen in the accent color (Windows 0.9.75), up before the main window is made; RootView takes it down.
    func applicationWillFinishLaunching(_ notification: Notification) {
        MainActor.assumeIsolated {
            if AppModel.shared.settings.startInMenuBar && LoginItem.launchedAtLogin(notification) { return }
            LoadingSplash.shared.show()
        }
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        let arguments = CommandLine.arguments
        MainActor.assumeIsolated {
            MenuBarIcon.shared.update(AppModel.shared.settings.showMenuBarIcon)
            AppModel.shared.restoreKeptNotice()   // Never Hide Them keeps the notice across restarts (Ted, 2026-12-11)
            WindowSnapper.shared.start()
            ShredderState.shared.listen()
            // Minimize to the Menu Bar: put the window back from the Dock and hide it to the menu bar instead.
            NotificationCenter.default.addObserver(forName: NSWindow.didMiniaturizeNotification, object: nil, queue: .main) { note in
                MainActor.assumeIsolated {
                    AppModel.shared.windowWentAway()   // Clear Notices When the Window Closes or Minimizes (Ted, 2026-12-11)
                    guard AppModel.shared.settings.minimizeToMenuBar, !Motion.still,
                          let window = note.object as? NSWindow else { return }
                    window.deminiaturize(nil)
                    MenuBarIcon.shared.hideToMenuBar()
                }
            }
            if AppModel.shared.settings.startInMenuBar && LoginItem.launchedAtLogin(notification) && !Motion.still {
                // Started at login: wait in the menu bar (after SwiftUI has put its window up).
                DispatchQueue.main.async { MenuBarIcon.shared.hideToMenuBar() }
            }
        }
        if let index = arguments.firstIndex(of: "--screenshots"), index + 1 < arguments.count {
            let folder = arguments[index + 1]
            Task { @MainActor in
                await Screenshots.run(to: folder)
                NSApp.terminate(nil)
            }
        }
    }

    /// Close to the Menu Bar keeps Kodiak Cleaner running in the menu bar when its window is closed.
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        MainActor.assumeIsolated {
            guard AppModel.shared.settings.closeToMenuBar, !Motion.still else { return true }
            MenuBarIcon.shared.hideToMenuBar()
            return false
        }
    }

    /// Quitting during a task asks Pause and Resume Later, Cancel Task and Close or Keep Running first (CloseGuard, Ted
    /// 2026-12-16). A free space wipe stops and removes its filler files before Kodiak Cleaner quits; a whole drive must be
    /// stopped first.
    func applicationWillTerminate(_ notification: Notification) {
        MainActor.assumeIsolated { SafeModeApp.willTerminate() }   // Safe Mode's marker: a normal quit, then any restart asked for
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard MainActor.assumeIsolated({ CloseGuard.mayQuit() }) else { return .terminateCancel }
        let quit = MainActor.assumeIsolated { WiperModel.shared.shouldQuit() }
        if quit { MainActor.assumeIsolated { ResourceRecorder.shared.stop() } }
        return quit ? .terminateNow : .terminateCancel
    }
}

/// `KodiakCleaner --self-test` checks the parts that need a real Mac without changing anything, for the build.
enum SelfTest {
    static func run() -> Bool {
        var ok = true
        func check(_ name: String, _ passed: Bool, _ detail: String = "") {
            print("\(passed ? "PASS" : "FAIL")  \(name)\(detail.isEmpty ? "" : ": \(detail)")")
            if !passed { ok = false }
        }
        print("\(AppInfo.name) \(AppInfo.versionName) on \(AppInfo.osDescription) (\(AppInfo.processorDescription))")
        check("Version from the app's Info.plist", AppInfo.build.packaged || CommandLine.arguments.contains("--source"),
              AppInfo.versionName)
        for name in ["logo.png", "CHANGELOG.md", "PRIVACY.md", "terms-of-use.md", "Fonts/Fredoka-Regular.ttf", "Fonts/Fredoka-SemiBold.ttf", "Fonts/Fredoka-OFL.txt"] {
            check("Bundled \(name)", Resources.path(name) != nil)
        }
        // build.sh ships Ted's key in place of the test key once it exists, so either one counts.
        let key = Resources.path("keys/supporter-public.pem") != nil ? "keys/supporter-public.pem" : "keys/supporter-test-public.pem"
        check("Bundled \(key)", Resources.path(key) != nil)
        check("Changelog has this version", Changelog.parse().first?.version == AppInfo.version, Changelog.parse().first?.heading ?? "none")
        let available = Cleaner.available()
        check("Cleaner catalog", !available.isEmpty, "\(available.count) of \(Cleaner.catalog().count) items on this Mac")
        var total: Int64 = 0
        for target in available {
            let finding = Cleaner.find(target, keepRecent: true, running: [])
            total += finding.size
            let state = finding.skipped.isEmpty ? (finding.unknownSize ? finding.note : "\(finding.count) files, \(finding.size) bytes") : finding.skipped
            print("      \(target.group) / \(target.name): \(state)")
        }
        check("Analyze every item", true, "\(total) bytes found")
        let triggers = Triggers.list(includeSystem: true, includeApple: true)
        let counts = Dictionary(grouping: triggers, by: \.kind).map { "\(Triggers.groupNames[$0.key]!): \($0.value.count)" }.sorted()
        check("Triggers list", triggers.contains { $0.kind == .appleDaemon }, counts.joined(separator: ", "))
        for item in triggers where item.needsLook {
            print("      Worth a look: \(item.name): \(item.notes.map(\.text).joined(separator: "; "))")
        }
        check("launchctl print-disabled", !Run.program(Triggers.launchctl, ["print-disabled", "gui/\(FS.userID)"]).output.isEmpty)
        check("Full Disk Access check runs", true, FS.isDenied(Paths.home + "/Library/Safari") ? "not allowed" : "allowed")
        // Drive Wiper: reads the disks and prints diskutil's own usage lines for the commands it uses (no disk is named,
        // so nothing is erased).
        let (disks, problem) = WipeDisks.list(protectedPaths: WipeDisks.defaultProtectedPaths(appPath: Bundle.main.bundlePath))
        check("Drive Wiper lists the disks", problem == nil && !disks.isEmpty, problem ?? "\(disks.count) disks")
        for disk in disks {
            print("      \(disk.name): \(disk.kindName), \(disk.size) bytes, \(disk.isInternal ? "internal" : "external"), bus \(disk.bus), volumes \(disk.volumesText): \(disk.reason ?? "can be erased")")
        }
        check("Drive Wiper refuses the startup disk", !disks.isEmpty && disks.contains { $0.reason == "macOS starts from this disk." })
        let volumes = WipeDisks.volumes()
        check("Drive Wiper lists volumes for free space", volumes.contains { $0.isStartup },
              volumes.map { volume in "\(volume.name) (\(volume.typeName), SSD \(volume.solidState.map { $0 ? "yes" : "no" } ?? "unknown"), \(volume.wipeable) bytes)" }.joined(separator: ", "))
        for verb in ["zeroDisk", "randomDisk", "eraseDisk"] {
            let usage = Run.program(WipeDisks.diskutilPath, [verb])
            print("      diskutil \(verb): " + (usage.output + usage.error).split(separator: "\n").prefix(6).joined(separator: " | "))
        }
        let filesystems = Run.program(WipeDisks.diskutilPath, ["listFilesystems"]).output
        print("      diskutil listFilesystems: " + filesystems.split(separator: "\n").joined(separator: " | "))
        check("diskutil knows the file systems", ["APFS", "HFS+", "ExFAT", "FAT32", "Free Space"].allSatisfy { filesystems.contains($0) })
        Theme.registerFonts()
        check("Fredoka fonts", NSFont(name: "Fredoka-Regular", size: 12) != nil && NSFont(name: "Fredoka-SemiBold", size: 12) != nil)
        return ok
    }
}
