import AppKit
import KodiakCore
import SwiftUI

enum Page: String, CaseIterable {
    case home, archives, boottimer, crashwake, shredder, movepc, network, extensions, checkup, drivehealth, fonts, hosts, integrity, privacyswitches, programupdates, rightclick, usbwriter, virtualdrives, rename, resources, taskmanager, troubleshoot, updatehistory, cleaner, schedule, programs, startup, triggers, wiper, disk, duplicates, empty, hash, large, sysinfo, settings, about

    /// The sidebar's pages (everything but Getting Started and the footer), A to Z by name in each heading.
    static let tools: [Page] = [.archives, .boottimer, .extensions, .checkup, .crashwake, .rename, .resources, .taskmanager, .troubleshoot, .updatehistory, .cleaner, .schedule, .programs, .disk, .drivehealth, .duplicates, .empty, .shredder, .fonts, .hash, .hosts, .integrity, .large, .movepc, .network, .privacyswitches, .programupdates, .rightclick, .usbwriter, .virtualdrives, .startup, .triggers, .wiper]

    var title: String {
        switch self {
        case .home: return "Getting Started"
        case .checkup: return "Check My Mac"
        case .boottimer: return "Boot Timer"
        case .crashwake: return "Crash and Wake History"
        case .troubleshoot: return "Troubleshooter"
        case .shredder: return "File Shredder"
        case .movepc: return "Move to a New PC"
        case .network: return "Network Repair"
        case .drivehealth: return "Drive Health"
        case .fonts: return "Fonts"
        case .hosts: return "Hosts File"
        case .privacyswitches: return "Privacy Switches"
        case .rightclick: return "Right-Click Menu Cleanup"
        case .programupdates: return "Apps and Updates"
        case .virtualdrives: return "Virtual Drives"
        case .archives: return "Archives and Discs"
        case .usbwriter: return "USB Writer"
        case .integrity: return "Integrity Check"
        case .rename: return "Mass Rename"
        case .taskmanager: return "Running Programs"
        case .updatehistory: return "Update History"
        case .resources: return "Resource Watch"
        case .extensions: return "Browser Extensions"
        case .cleaner: return "Cleaner"
        case .schedule: return "Scheduled Cleaning"
        case .startup: return "Startup"
        case .triggers: return "Triggers"
        case .wiper: return "Drive Wiper"
        case .disk: return "Disk Analyzer"
        case .duplicates: return "Duplicate Finder"
        case .empty: return "Empty Folders"
        case .large: return "Large Files"
        case .hash: return "Hash Checker"
        case .programs: return "Programs"
        case .sysinfo: return "System Information"
        case .settings: return "Settings"
        case .about: return "About"
        }
    }

    var icon: String {
        switch self {
        case .home: return "house"
        case .checkup: return "checkmark.seal"
        case .boottimer: return "stopwatch"
        case .crashwake: return "exclamationmark.triangle"
        case .troubleshoot: return "stethoscope.circle"
        case .shredder: return "scissors"
        case .movepc: return "shippingbox"
        case .network: return "wifi.exclamationmark"
        case .drivehealth: return "stethoscope"
        case .fonts: return "textformat"
        case .hosts: return "network"
        case .privacyswitches: return "hand.raised"
        case .rightclick: return "contextualmenu.and.cursorarrow"
        case .programupdates: return "arrow.down.app"
        case .virtualdrives: return "opticaldisc"
        case .archives: return "archivebox"
        case .usbwriter: return "externaldrive.badge.plus"
        case .integrity: return "checkmark.shield"
        case .rename: return "pencil.and.list.clipboard"
        case .taskmanager: return "list.bullet.rectangle"
        case .updatehistory: return "clock.arrow.circlepath"
        case .resources: return "gauge.with.dots.needle.67percent"
        case .extensions: return "puzzlepiece.extension"
        case .cleaner: return "sparkles"
        case .schedule: return "alarm"
        case .startup: return "power.circle"
        case .triggers: return "bolt.horizontal.circle"
        case .wiper: return "externaldrive.badge.xmark"
        case .disk: return "chart.pie"
        case .duplicates: return "doc.on.doc"
        case .empty: return "folder.badge.minus"
        case .large: return "arrow.up.doc"
        case .hash: return "number.square"
        case .programs: return "square.grid.2x2"
        case .sysinfo: return "desktopcomputer"
        case .settings: return "gearshape"
        case .about: return "info.circle"
        }
    }
}

enum SettingsPage: String, CaseIterable {
    case general, cleaning, triggers, tools, updates, advanced, appearance, supporter, feedback, application, guards, undo, changelog, privacy, terms, developer
}

/// A themed pop-up. Risky choices use the danger style, and Cancel stays the default.
struct DialogRequest: Identifiable {
    let id = UUID()
    var title: String
    var message: String
    var confirm: String = "OK"
    var cancel: String? = "Cancel"
    var danger = false
    /// The delete prompt (Windows 0.9.52's Dialogs.Delete): on for every danger question unless set false (End Task,
    /// ticking an item). It shows a red X, and `caution` plus the standard line in a red-bordered box.
    var delete: Bool? = nil
    var caution: String? = nil
    var action: (() -> Void)? = nil
    var isDelete: Bool { delete ?? danger }
    /// A second way to go on (Big Cleaning Safeguard's Clean Without a Backup), shown in the danger style unless otherPlain
    /// (See What's New on the update pop-up).
    var other: String? = nil
    var otherPlain = false
    var otherAction: (() -> Void)? = nil
}

enum SheetKind: Identifiable, Equatable {
    case beta, whatsNew(previous: String), changelog, notifications, triggersHistory, donation, typedCheck(TypedCheck), report(String), errorOffer(title: String, message: String, ids: [String]), errorReports, errorReport(text: String, summary: String), cleanEverything, dueTools, keepList, keepReview, newStartup, usbHistory, unusualUse, runningTasks, serviceOptions, cleaningReports, kodiakLock(LockRequest), addColor, safeMode
    var id: String {
        switch self {
        case .dueTools: return "due-tools"
        case .notifications: return "notifications"
        case .unusualUse: return "unusual-use"
        case .runningTasks: return "running-tasks"
        case .serviceOptions: return "service-options"
        case .keepList: return "keep-list"
        case .cleaningReports: return "cleaning-reports"
        case .keepReview: return "keep-review"
        case .newStartup: return "new-startup"
        case .usbHistory: return "usb-history"
        case .beta: return "beta"
        case .donation: return "donation"
        case .cleanEverything: return "clean-everything"
        case .whatsNew(let previous): return "whatsnew-\(previous)"
        case .changelog: return "changelog"
        case .triggersHistory: return "history"
        case .typedCheck(let check): return "check-\(check.id)"
        case .report(let kind): return "report-\(kind)"
        case .kodiakLock(let request): return "lock-\(request.id)"
        case .errorOffer(_, _, let ids): return "error-offer-\(ids.joined(separator: ","))"
        case .errorReports: return "error-reports"
        case .addColor: return "add-color"
        case .safeMode: return "safe-mode"
        case .errorReport(_, let summary): return "error-report-\(summary)"
        }
    }
}

/// Everything the pages share. Settings save on every change and apply at once in every open window.
@MainActor
final class AppModel: ObservableObject {
    static let shared = AppModel()

    @Published var settings: AppSettings {
        didSet {
            // A Supporter (a code just entered, or the Developer page's preview) never gets the support reminder.
            if settings.showDonationPrompt && plan.isSupporter { settings.showDonationPrompt = false }
            if settings.selected != oldValue.selected { selectedCache = nil }
            if settings.cookiesToKeep != oldValue.cookiesToKeep || settings.alsoClean != oldValue.alsoClean
                || settings.neverClean != oldValue.neverClean || settings.keepRecentDays != oldValue.keepRecentDays
                || settings.keepRecentTrashFiles != oldValue.keepRecentTrashFiles || settings.dataFolder != oldValue.dataFolder {
                settings.applyToCore()
            }
            // Your Own Folders: the Cleaner's list follows Also Clean at once, and a folder just added is ticked.
            if settings.alsoClean != oldValue.alsoClean {
                let before = Set(targets.map(\.id))
                targets = Cleaner.available()
                let added = targets.map(\.id).filter { $0.hasPrefix(OwnFolders.idPrefix) && !before.contains($0) }
                if !added.isEmpty, let chosen = settings.selected { settings.selected = Array(Set(chosen).union(added)).sorted() }
            }
            if settings.keepBackupsDays != oldValue.keepBackupsDays { AppModel.keepBackups(settings.keepBackupsDays) }
            if settings.keepReportsDays != oldValue.keepReportsDays { AppModel.keepReports(settings.keepReportsDays) }
            if settings.showMenuBarIcon != oldValue.showMenuBarIcon { MenuBarIcon.shared.update(settings.showMenuBarIcon) }
            // As on Windows: turning on Close to the Menu Bar also starts Kodiak Cleaner in the menu bar at login.
            if settings.closeToMenuBar && !oldValue.closeToMenuBar && !settings.startInMenuBar { settings.startInMenuBar = true }
            if settings.minimizeToMenuBar && !oldValue.minimizeToMenuBar && !settings.startInMenuBar { settings.startInMenuBar = true }
            if settings.startInMenuBar != oldValue.startInMenuBar { LoginItem.set(settings.startInMenuBar) }
            if settings.optimizedMode != oldValue.optimizedMode || settings.readyAhead != oldValue.readyAhead {
                ReadyToolsRunner.shared.settingsChanged()
            }
            // Safe Mode (Ted 2026-12-20): the paused settings' real values are what's saved.
            if settings != oldValue { SafeMode.saveable(settings).save() }
        }
    }
    @Published var page: Page = .home {
        // Last Page Used (Open To): remembers the page while that's the choice.
        didSet {
            // Kodiak Lock (Ted 2026-12-20, as Windows 0.9.78): a locked tool asks for the PIN first; the page you're on stays until then.
            if page != oldValue && !lockPassing && LockGate.needsPin(page.rawValue) {
                let wanted = page
                page = oldValue
                LockGate.open(wanted.rawValue) { [weak self] in
                    guard let self else { return }
                    self.lockPassing = true
                    self.page = wanted
                    self.lockPassing = false
                }
                return
            }
            if page != oldValue { LockGate.left(oldValue.rawValue) }
            if settings.openTo == OpenTo.lastPage && Page.tools.contains(page) && settings.lastPage != page.rawValue { settings.lastPage = page.rawValue }
            if page != oldValue && !AppModel.isAutomatedRun { UsageReport.count("pages", page.rawValue) }   // Usage Report counts (only sent by the person)
            if page != oldValue {
                let title = page.title
                ErrorLog.step("Opened \(title)")   // Steps Before It in an error report (memory only)
                ErrorLog.currentTool = { title }
            }
            ReadyToolsRunner.shared.visited(page)   // Ready Tools counts the visit (Windows 0.9.63)
        }
    }
    /// True while a page opens after its Kodiak Lock PIN was typed.
    private var lockPassing = false
    /// Search Settings: the card or switch to scroll to and mark for a moment.
    @Published var settingsFocus: String?
    /// The words Search Settings looked for: the page shows only what matches until Show All or another page (Windows 0.9.55).
    @Published var settingsFilter: String? {
        didSet { if settingsFilter != oldValue { settingsUnfiltered = false } }
    }
    /// Show All: the open page shows every setting again while the words stay in the search box (as Windows and Linux).
    @Published var settingsUnfiltered = false
    /// Opens the main window again after it was closed to the menu bar (set by RootView).
    var openMainWindow: (() -> Void)?
    @Published var settingsPage: SettingsPage = .general
    @Published var dialog: DialogRequest?
    @Published var sheet: SheetKind?
    @Published var systemAccent: String? = Theme.systemAccentHex()
    /// The support banner at the top of the page, on every 10th start until Dismiss.
    @Published var showDonationBanner = false
    /// Fixes the look for screenshots (nil follows Light or Dark).
    @Published var forcedDark: Bool?
    /// Night Light's warmth showing now (0 when off); the minute timer in startup() updates it when Only at Night switches.
    @Published var nightLightShown = 0
    private var nightLightTimer: Timer?
    private var updateTimer: Timer?

    /// Night Light (Windows 0.9.78): its warmth when it shows now, always or only between its hours; 0 when off.
    var nightLightLevel: Int {
        Themes.nightLightOn(enabled: settings.nightLight, onlyAtNight: settings.nightLightOnlyAtNight, from: settings.nightLightFrom,
                            to: settings.nightLightTo, hour: Calendar.current.component(.hour, from: Date())) ? settings.nightLightWarmth : 0
    }

    func refreshNightLight() {
        if nightLightShown != nightLightLevel { nightLightShown = nightLightLevel }
    }

    // Cleaner
    @Published var targets: [CleanTarget] = []
    @Published var findings: [String: Finding] = [:]
    @Published var results: [String: Cleaner.Result] = [:]
    @Published var working: String?
    @Published var showAdvanced = false
    @Published var cleanerSearch = ""
    /// Goes up each time Find (Cmd+F) is picked; the page on screen moves to its search box.
    @Published var findRequest = 0
    @Published var summary = ""
    /// A short line at the bottom of the window (a tool hidden, a drive almost full); goes away after 8 seconds.
    @Published var notice: String? { didSet { keepNotice(); if notice != oldValue { Announcer.say(notice ?? "") } } }
    @Published var noticeKind: NoticeKind = .info
    /// Goes up with each notice, so a new one starts its hide time again.
    @Published var noticeID = 0
    /// The Find a Tool box in the sidebar (Cmd+K focuses it).
    @Published var toolSearch = ""
    @Published var findToolRequest = 0
    var lowSpaceTimer: Timer?
    // Tools That Are Due: what the pop-up lists, the hourly look, and Check My Mac running.
    @Published var dueList: [DueTools.DueNow] = []
    var dueTimer: Timer?
    @Published var checkupRunning = false
    /// Check My Mac's last results (kept while the app is open).
    @Published var checkupResults: [CheckResult] = []
    /// Your Results So Far (audit 2026-12-24): (title, detail) lines under Check My Mac's results.
    @Published var checkupGains: [YourResults.Line] = []
    @Published var checkupAt: Date?

    // Triggers
    @Published var triggers: [Trigger] = []
    @Published var triggerSelection: Set<String> = []
    @Published var triggerFilter = "all"
    @Published var triggerSearch = ""
    @Published var triggersLoaded = false
    /// Entries a Stop It Coming Back block covers (their Stopped Coming Back chip).
    @Published var blockedTriggerKeys: Set<String> = []
    @Published var history: [Triggers.HistoryEntry] = []

    init() {
        var loaded = AppSettings.load()
        SafeModeApp.begin(&loaded)   // Safe Mode (Ted 2026-12-20, as Windows 0.9.78): the risky settings paused for this start
        settings = loaded
        settings.applyToCore()
        AppModel.keepReports(settings.keepReportsDays)
        AppModel.keepBackups(settings.keepBackupsDays)
        targets = Cleaner.available()
        NotificationCenter.default.addObserver(forName: NSColor.systemColorsDidChangeNotification, object: nil, queue: .main) { _ in
            Task { @MainActor in AppModel.shared.systemAccent = Theme.systemAccentHex() }
        }
    }

    /// Keep Reports and Logs For (Ted 2026-12-16, as Windows): sets the days kept and deletes older reports and cleaning
    /// records off the main thread (at start and when the setting changes).
    static func keepReports(_ days: Int) {
        let days = ReportRetention.normalize(days)
        ReportRetention.days = days
        Task.detached(priority: .utility) {
            let gone = ReportRetention.pruneAll(days: days)
            if gone > 0 { ActivityLog.log("Settings", "Deleted \(gone) report(s) and cleaning record(s) older than \(days) days.") }
        }
    }

    /// Keep Backups For (missing-settings audit, as Windows and Linux): older backups go at start and when the setting changes;
    /// the newest of each kind always stays.
    static func keepBackups(_ days: Int) {
        let days = BackupRetention.normalize(days)
        guard days != BackupRetention.forever else { return }
        let folder = Paths.backups
        Task.detached(priority: .utility) {
            let gone = BackupRetention.prune(folder, days: days)
            if gone > 0 { ActivityLog.log("Backups", "Deleted \(gone) backup file(s) older than \(BackupRetention.label(days).lowercased()) (Keep Backups For). The newest in each folder was kept.") }
        }
    }

    /// Remembers a tool's choice between starts (missing-settings audit).
    func remember(_ key: String, _ value: String) {
        if settings.toolChoices[key] != value { settings.toolChoices[key] = value }
    }

    /// Remember How Lists Are Sorted: saves a list's sort while the setting is on.
    func rememberSort(_ key: String, _ value: String) {
        if settings.rememberSorts && settings.sorts[key] != value { settings.sorts[key] = value }
    }

    var plan: Supporter.Plan { Supporter.Plan(settings: settings) }
    /// The scheme in use: Classic, Glacier and Lagoon fall back to Honey without a supporter code.
    var scheme: String { plan.scheme(settings.scheme) }

    func theme(dark: Bool) -> Theme {
        // Settings > Appearance > Size (Windows 0.9.61): Compact's smaller scale and Large's growth with the window on top of Text Size.
        let size = AppSize.parse(settings.appSize)
        let shownDark = forcedDark ?? dark
        // Medium (Windows 0.9.78): the in-between mode, picked outright; the app's appearance is Dark then.
        let medium = forcedDark == nil && settings.mode == "medium"
        return Theme(scheme: scheme, dark: shownDark, accent: settings.accent, systemAccent: systemAccent,
                     scale: CGFloat(settings.textSize) / 100 * CGFloat(AppSize.scale(size)) * CGFloat(size == "large" ? largeExtra : 1),
                     pagePadding: CGFloat(AppSize.pagePadding(size)), medium: medium, nightLight: nightLightLevel,
                     windowStyle: WindowLooks.effective(settings.windowStyle, supporter: plan.isSupporter,
                                                        glassAvailable: !NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency),
                     glassBackdrop: settings.glassBackdrop, liquidAccent: settings.liquidAccent)
    }

    func applyAppearance() {
        switch settings.mode {
        case "light": NSApp.appearance = NSAppearance(named: .aqua)
        case "dark", "medium": NSApp.appearance = NSAppearance(named: .darkAqua)
        default: NSApp.appearance = nil
        }
    }

    func showSettings(_ page: SettingsPage) {
        settingsPage = page
        self.page = .settings
    }

    func ask(_ request: DialogRequest) { dialog = request }

    /// Check for Updates (2026-12-10, as Windows and Linux): About, Settings > Updates and once a day at start when Check for
    /// Updates Automatically is on. quiet (the start-up check) says nothing unless a new version is found.
    /// The line under Check for Updates on About and Settings > Updates. Like every notice (Ted, 2026-12-11: "any Check for updates
    /// notification dismisses after two minutes") it goes back to its usual words after the Notifications time once nothing is
    /// running, counted from when it appears, also in the menu bar; Clear Notices When the Window Closes or Minimizes clears it too.
    @Published var updateStatus = "" { didSet { if updateStatus != oldValue { followStatus() } } }
    @Published var checkingForUpdates = false
    var updateStatusKind: NoticeKind = .info
    private var statusTask: Task<Void, Never>?

    private func followStatus() {
        statusTask?.cancel()
        guard !updateStatus.isEmpty else { return }
        statusTask = Task { @MainActor [weak self] in
            var countdown = NoticeCountdown()
            while !Task.isCancelled {
                try? await Task.sleep(for: .seconds(1))
                guard let self, !Task.isCancelled else { return }
                let busy = self.checkingForUpdates || self.updateDownloading
                if countdown.tick(1, paused: busy, hideAfter: self.settings.notices.secondsFor(self.updateStatusKind)) {
                    self.updateStatusKind = .info
                    self.updateStatus = ""
                    return
                }
            }
        }
    }

    /// Goes up when the window is minimized or hidden to the menu bar with Clear Notices When the Window Closes or Minimizes on
    /// (Ted, 2026-12-11); every notice that may go then goes, as if Dismiss had been clicked.
    @Published var noticesAway = 0

    func windowWentAway() {
        guard settings.notices.clearWhenAway else { return }
        noticesAway += 1
        if !checkingForUpdates && !updateDownloading { updateStatusKind = .info; updateStatus = "" }
    }

    /// What the update banner is, for Keep Warnings Until I Close Them: a failure or a check that couldn't be done is a warning.
    var updateNoticeKind: NoticeKind {
        switch updateStage {
        case .checked: return updateResultKind
        case .failed: return .warning
        default: return .info
        }
    }

    /// Never Hide Them (Ted, 2026-12-11: notices kept across restarts): the notice bar's notice is saved, so it shows again the next
    /// time Kodiak Cleaner opens until it's dismissed. With any other choice nothing is kept.
    private func keepNotice() {
        let text = settings.notices.keepsAcrossRestarts ? (notice ?? "") : ""
        let kind = text.isEmpty ? "info" : noticeKind.rawValue
        if settings.noticeKept == text && settings.noticeKeptKind == kind { return }
        settings.noticeKept = text
        settings.noticeKeptKind = kind
    }

    /// At start: the notice that was showing when Kodiak Cleaner quit, when Never Hide Them is chosen.
    func restoreKeptNotice() {
        if settings.notices.keepsAcrossRestarts, !settings.noticeKept.isEmpty {
            noticeKind = NoticeKind(rawValue: settings.noticeKeptKind) ?? .info
            notice = settings.noticeKept
            noticeID += 1
        } else {
            keepNotice()
        }
    }

    // The update banner (Windows 0.9.61, Ted 2026-12-10): what the update is doing in full words, a thin progress bar along
    // its top, then Open the Update beside Dismiss. Every Check for Updates button follows it and animates while it downloads.
    @Published var updateStage: UpdateBanner.Stage = .none
    @Published var updateText = ""
    @Published var updateProgress = 0.0
    @Published var updateTotal: Int64 = 0
    @Published var updateDismissed = false
    /// How the last check's answer went (the badge in the banner while the stage is .checked).
    @Published var updateResultKind: NoticeKind = .good
    var updateInfo: UpdateCheck.Info?
    var readyDMG: URL?

    var updateBusy: Bool { [.checking, .downloading, .verifying].contains(updateStage) }
    /// Not on About or Settings > Updates, where the Check for Updates button does the work and shows it (Windows 0.9.62,
    /// Ted 2026-12-10: "the button should handle all the work").
    var showUpdateBanner: Bool {
        UpdateBanner.shows(updateStage, dismissed: updateDismissed, onUpdatePage: page == .about || (page == .settings && settingsPage == .updates))
    }
    var updateDownloading: Bool { updateStage == .downloading || updateStage == .verifying }

    func setUpdateStage(_ stage: UpdateBanner.Stage, _ text: String) {
        if stage != updateStage && [.ready, .failed, .available, .checking, .checked].contains(stage) { updateDismissed = false }
        updateStage = stage
        updateText = text
    }

    /// A check that found nothing keeps its answer in the banner (Windows 0.9.65, Ted 2026-12-11).
    func updateChecked(_ text: String, _ kind: NoticeKind) {
        guard updateStage == .checking else { return }
        updateResultKind = kind
        setUpdateStage(.checked, text)
    }

    var updateButtonText: String {
        switch updateStage {
        case .checking: return "Checking…"
        case .downloading, .verifying: return updateTotal > 0 ? "Downloading \(Int((updateProgress * 100).rounded()))%" : "Downloading…"
        case .ready: return canSelfUpdate ? "Restart to Update" : "Open the Update"
        default: return "Check for Updates"
        }
    }

    /// The Check for Updates button: checks, or opens the update once it's downloaded.
    func updateButtonTapped() {
        if updateStage == .ready { openUpdate() } else if !updateBusy { checkForUpdates() }
    }

    /// Check for Updates in the menu bar menu (Windows 0.9.62, Ted 2026-12-10): checks, downloads with the banner showing
    /// its progress, then opens the update to drag to Applications. Said in the window when it's open, otherwise as a notification.
    func checkForUpdatesFromMenuBar() {
        switch TrayUpdate.step(updateStage) {
        case .openUpdate: openUpdate(); return
        case .wait: return
        case .checkAndInstall: break
        }
        guard !checkingForUpdates else { return }
        checkingForUpdates = true
        setUpdateStage(.checking, UpdateBanner.checking(AppInfo.name))
        Task { @MainActor in
            defer {
                checkingForUpdates = false
                if updateStage == .checking { setUpdateStage(.none, "") }
            }
            do {
                let found = try await UpdateCheck.check()
                settings.lastUpdateCheck = Date().timeIntervalSince1970
                guard let info = found else {
                    updateChecked("You have the latest version (\(AppInfo.versionName)).", .good)
                    tellFromMenuBar("You have the latest version (\(AppInfo.versionName)).", kind: .good)
                    return
                }
                let name = AppInfo.versionName(info.version, channel: AppInfo.channel)
                guard installsUpdatesInApp else {
                    // A Supporter perk (Ted 2026-12-25): a free copy says it's out and opens the download page.
                    updateInfo = info
                    setUpdateStage(.available, UpdatePerk.freeAvailable("\(name) is available. You have \(AppInfo.versionName).", app: AppInfo.name))
                    tellFromMenuBar(UpdatePerk.freeAvailable("\(name) is available.", app: AppInfo.name))
                    return
                }
                tellFromMenuBar(TrayUpdate.downloading(AppInfo.name, name))
                installUpdate(info, then: { self.openUpdate() })
            } catch {
                ActivityLog.log("Updates", "Couldn't check for updates: \(error.localizedDescription)")
                updateChecked(error.localizedDescription, .warning)
                tellFromMenuBar(error.localizedDescription, kind: .warning)
            }
        }
    }

    /// Menu bar Check for Updates answers in a pop-up of its own under the menu bar (Windows 0.9.64, Ted 2026-12-10: "a pop-up
    /// appears with the green check mark"), so it shows even with notifications off. Answers to a click always show.
    private func tellFromMenuBar(_ text: String, kind: NoticeKind = .info) {
        MenuBarAnswer.show(kind, text)
    }

    func checkForUpdates(quiet: Bool = false) {
        guard !checkingForUpdates, !updateDownloading else { return }
        checkingForUpdates = true
        if !quiet {
            updateStatus = "Checking…"
            if updateStage != .ready { setUpdateStage(.checking, UpdateBanner.checking(AppInfo.name)) }
        }
        Task { @MainActor in
            defer {
                checkingForUpdates = false
                if updateStage == .checking { setUpdateStage(.none, "") }
            }
            do {
                let found = try await UpdateCheck.check()
                settings.lastUpdateCheck = Date().timeIntervalSince1970
                guard let info = found else {
                    if !quiet {
                        updateStatusKind = .good
                        updateStatus = "You have the latest version (\(AppInfo.versionName))."
                        updateChecked(updateStatus, .good)
                    }
                    return
                }
                let name = AppInfo.versionName(info.version, channel: AppInfo.channel)
                updateStatus = "\(name) is available."
                updateInfo = info
                // The automatic check (quiet) follows the Updates notification switch (Ted 2026-12-14); Settings > Updates and About
                // still show the update.
                if !quiet || settings.notices.shows(.updates) {
                    let found = "\(name) is available. You have \(AppInfo.versionName)."
                    setUpdateStage(.available, installsUpdatesInApp ? UpdateBanner.available(found, app: AppInfo.name)
                                                                   : UpdatePerk.freeAvailable(found, app: AppInfo.name))
                }
                if !quiet { offerUpdate(info) }
            } catch {
                ActivityLog.log("Updates", "Couldn't check for updates: \(error.localizedDescription)")
                if !quiet {
                    updateStatusKind = .warning
                    updateStatus = error.localizedDescription
                    updateChecked(updateStatus, .warning)
                }
            }
        }
    }

    func offerUpdate(_ info: UpdateCheck.Info) {
        let name = AppInfo.versionName(info.version, channel: AppInfo.channel)
        guard installsUpdatesInApp else {
            ask(DialogRequest(title: "\(name) Is Available", message: UpdatePerk.freeOffer(AppInfo.name, have: AppInfo.versionName),
                              confirm: "Open Download Page", cancel: "Not Now",
                              action: { NSWorkspace.shared.open(UpdateCheck.changesURL) },
                              other: "See What's New", otherPlain: true, otherAction: { NSWorkspace.shared.open(UpdateCheck.changesURL) }))
            return
        }
        // Install Update does it all: downloads, checks, closes, replaces this copy and opens the new one (Windows 0.9.76, Ted
        // 2026-12-15: "close out the application automatically and update it silently"). A copy that can't replace itself
        // (on a disk image, translocated or in a folder it can't write) keeps Download and Open.
        let quiet = canSelfUpdate
        ask(DialogRequest(title: "\(name) Is Available",
                          message: quiet
                            ? "You have \(AppInfo.versionName). Install Update downloads the new version, checks it, then closes Kodiak Cleaner, updates it and opens it again."
                            : "You have \(AppInfo.versionName). Download and Open saves the new version to your Downloads folder, checks it and opens it; drag Kodiak Cleaner to Applications to replace this copy.",
                          confirm: quiet ? "Install Update" : "Download and Open", cancel: "Not Now",
                          action: { if quiet { self.installUpdate(info, then: { self.openUpdate() }) } else { self.installUpdate(info) } },
                          other: "See What's New", otherPlain: true, otherAction: { NSWorkspace.shared.open(UpdateCheck.changesURL) }))
    }

    /// Downloads the update with its progress in the banner and on the Check for Updates buttons (Windows 0.9.61).
    func installUpdate(_ info: UpdateCheck.Info, then: (() -> Void)? = nil) {
        guard !updateDownloading else { return }
        guard installsUpdatesInApp else { NSWorkspace.shared.open(UpdateCheck.changesURL); return }
        let name = AppInfo.versionName(info.version, channel: AppInfo.channel)
        updateInfo = info
        updateProgress = 0
        updateTotal = 0
        updateDismissed = false
        setUpdateStage(.downloading, UpdateBanner.downloading(AppInfo.name, name, done: 0, total: 0))
        updateStatus = updateText
        Task { @MainActor in
            do {
                let dmg = try await UpdateCheck.downloadDMG(info, onBytes: { done, total in
                    Task { @MainActor in
                        guard self.updateStage == .downloading else { return }
                        self.updateTotal = total
                        self.updateProgress = total > 0 ? min(1, Double(done) / Double(total)) : 0
                        self.updateText = UpdateBanner.downloading(AppInfo.name, name, done: done, total: total)
                        self.updateStatus = self.updateText
                    }
                }, onCheck: {
                    Task { @MainActor in
                        self.updateProgress = 1
                        self.setUpdateStage(.verifying, UpdateBanner.verifying(AppInfo.name, name))
                    }
                })
                readyDMG = dmg
                updateProgress = 1
                setUpdateStage(.ready, UpdateBanner.ready(AppInfo.name, name, selfInstall: canSelfUpdate))
                updateStatus = "\(dmg.lastPathComponent) is in your Downloads folder."
                then?()
            } catch {
                ActivityLog.log("Updates", "Couldn't download the update: \(error.localizedDescription)")
                updateProgress = 0
                setUpdateStage(.failed, UpdateBanner.failed(AppInfo.name, name, why: error.localizedDescription))
                updateStatusKind = .warning
                updateStatus = error.localizedDescription
            }
        }
    }

    /// Updates inside the app are a Supporter perk (Ted 2026-12-25, as Windows): checking stays free, downloading and installing
    /// needs a Supporter code. Without one, Install Update, Download Update and the menu bar open the download page.
    var installsUpdatesInApp: Bool { UpdatePerk.installsInApp(isSupporter: plan.isSupporter) }

    /// Whether this copy can replace itself (SelfUpdate.canReplace): Restart to Update instead of Open the Update.
    var canSelfUpdate: Bool {
        let bundle = Bundle.main.bundlePath
        let fm = FileManager.default
        return SelfUpdate.canReplace(bundlePath: bundle,
                                     folderWritable: fm.isWritableFile(atPath: (bundle as NSString).deletingLastPathComponent),
                                     bundleWritable: fm.isWritableFile(atPath: bundle))
    }

    /// Restart to Update / Open the Update (banner, buttons, menu bar): when this copy can replace itself, a script waits for it
    /// to quit, swaps in the new Kodiak Cleaner from the checked DMG and opens it, with no window to drag in (Windows 0.9.76).
    /// Otherwise the downloaded DMG opens so the new copy can be dragged to Applications.
    func openUpdate() {
        guard let dmg = readyDMG else { return }
        guard canSelfUpdate else { NSWorkspace.shared.open(dmg); return }
        let script = FileManager.default.temporaryDirectory.appendingPathComponent("kodiak-update-\(UUID().uuidString).sh")
        do {
            try SelfUpdate.script.write(to: script, atomically: true, encoding: .utf8)
            let run = Process()
            run.executableURL = URL(fileURLWithPath: "/bin/sh")
            run.arguments = [script.path, String(ProcessInfo.processInfo.processIdentifier), dmg.path, Bundle.main.bundlePath]
            try run.run()
        } catch {
            ActivityLog.log("Updates", "Couldn't start the update: \(error.localizedDescription)")
            NSWorkspace.shared.open(dmg)
            return
        }
        ActivityLog.log("Updates", "Closing to install \(dmg.lastPathComponent).")
        NSApp.terminate(nil)
    }

    /// The X on the Time Guide line (Windows 0.9.61): turns Settings > Tools > Time Guide off and says where it went.
    func hideTimeGuide() {
        settings.showTimeGuide = false
        showNotice("The Time Guide is hidden. Turn it back on in Settings > Tools > Time Guide.")
    }

    /// Settings > Appearance > Size > Large: the extra scale from the window's size (Windows 0.9.61).
    @Published var largeExtra = 1.0
    func followWindowSize(_ size: CGSize) {
        let extra = AppSize.largeScale(width: Double(size.width), height: Double(size.height))
        if abs(extra - largeExtra) > 0.001 { largeExtra = extra }
    }

    /// Report a Problem (Windows 0.9.60): copies the problem report and opens the contact form on Bug Report.
    @discardableResult
    func reportProblem() -> String {
        let text = ProblemReport.report()
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
        if let link = Feedback.link(kind: "bug") { NSWorkspace.shared.open(link) }
        ActivityLog.log("Feedback", "Report a Problem: report copied; the contact form opened.")
        return "Your problem report is copied. In the form that just opened, click the message box, press Command-V, add what happened and press Send Message."
    }

    /// Search Settings (Find a Tool's link when no tool matches, as Windows 0.9.52): opens the page with the first card
    /// or switch that holds every word and scrolls to it. Returns false when nothing matched.
    @discardableResult
    func searchSettings(_ words: String) -> Bool {
        let results = settingsResults(words)
        guard let hit = (results.matches + results.similar + results.recent + results.mostChanged).first,
              let page = SettingsPage(rawValue: hit.page) else {
            settingsFilter = nil
            showSettings(.general)
            showNotice("Nothing in Settings matches \u{201C}\(words)\u{201D}.")
            return false
        }
        showSettings(page)
        settingsFilter = words
        settingsFocus = hit.title
        return true
    }

    /// The Settings search's sections for these words (Ted, 2026-12-09, as the Windows edition): Recent, Most Changed, Exact
    /// Matches and Similar Settings, each section on or off in Settings > General > Settings Search.
    func settingsResults(_ words: String) -> SettingsSearch.Results {
        SettingsSearch.find(words, entries: SettingsIndex.searchEntries, recent: settings.searchRecent,
                            changed: settings.searchChanged, showRecent: settings.searchShowRecent,
                            showMostChanged: settings.searchShowMostChanged, showSimilar: settings.searchShowSimilar)
    }

    /// A result clicked: its page opens, the setting is marked, and it goes first in Recent.
    func openSettingResult(_ entry: SettingsSearch.Entry) {
        settings.searchRecent = SettingsSearch.addRecent(settings.searchRecent, entry.key)
        if let page = SettingsPage(rawValue: entry.page) { settingsPage = page }
        settingsUnfiltered = false
        settingsFocus = entry.title
    }

    /// A setting changed by hand (a switch or choice on a Settings page), for Most Changed.
    func noteSettingChanged(_ title: String) {
        settings.searchChanged = SettingsSearch.noteChanged(settings.searchChanged, settingsPage.rawValue + "|" + title)
    }

    // MARK: Simple and Advanced (ToolViews; Settings > Tools > Open Tools In)

    func startsSimple(_ key: String) -> Bool {
        ToolViews.startsSimple(key, openIn: settings.openToolsIn, last: settings.toolViews)
    }

    /// Keeps the view the person switched to, for Open Tools In: Last Used.
    func rememberView(_ key: String, simple: Bool) {
        if settings.toolViews[key] != simple { settings.toolViews[key] = simple }
    }

    func tell(_ title: String, _ message: String) {
        dialog = DialogRequest(title: title, message: message, confirm: "OK", cancel: nil)
    }

    // MARK: Open To and Running Tasks (Windows 0.9.56, Ted 2026-12-09)

    var openToKey: String { OpenTo.normalize(settings.openTo, pages: Page.tools.map(\.rawValue)) }

    /// "the Cleaner", a tool's name, or "the page you were on" (Last Page Used).
    var openToTitle: String {
        if openToKey == OpenTo.lastPage { return "the page you were on" }
        let title = Page(rawValue: openToKey)?.title ?? "Cleaner"
        return title == "Cleaner" ? "the Cleaner" : title
    }

    /// The Open To page, or the Cleaner when it's a hidden tool or Last Page Used has nothing yet.
    func startPage() -> Page {
        let choice = OpenTo.decide(openToKey, lastUsed: settings.lastPage, running: 0, showRunningFirst: false)
        if let key = choice.page, let found = Page(rawValue: key), Page.tools.contains(found), !settings.hiddenTools.contains(key),
           !LockGate.needsPin(key) { return found }   // a locked tool waits until you open it
        return .cleaner
    }

    /// Opened again from the menu bar: goes to the Open To page and shows Running Tasks while work runs.
    func returned() {
        let running = RunningTasks.current().count
        let choice = OpenTo.decide(openToKey, lastUsed: settings.lastPage, running: running, showRunningFirst: settings.showRunningTasksFirst)
        let target = startPage()
        if page != target { page = target }
        if choice.showRunning && sheet == nil { sheet = .runningTasks }
    }

    // MARK: Startup

    /// `--screenshots` opens the window too, but isn't a start the person made: it isn't counted and shows no reminder.
    static var isAutomatedRun: Bool {
        CommandLine.arguments.contains("--screenshots") || CommandLine.arguments.contains("--self-test")
    }

    /// The Beta Software notice (Dev and Beta builds), then What's New after an update, then the support reminder
    /// (never stacked on another pop-up, and shown from the first start). Every 10th start also shows the support banner.
    func startup() {
        applyAppearance()
        guard !startedUp else { return }
        startedUp = true
        nightLightShown = nightLightLevel
        nightLightTimer = Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { [weak self] _ in
            DispatchQueue.main.async { self?.refreshNightLight() }
        }
        // Open Tools In: Drive Health keeps its own last view (driveHealthAdvanced); Simple or Advanced overrides it.
        if settings.openToolsIn != "last" { settings.driveHealthAdvanced = settings.openToolsIn == "advanced" }
        if !AppModel.isAutomatedRun {
            // The login item can be removed in System Settings; the switch follows what's really there.
            if settings.startInMenuBar && !LoginItem.isOn { settings.startInMenuBar = false }
            startLowSpaceChecks()
            if settings.resourceWatch { ResourceRecorder.shared.start() }
            startDueWatch()
            SafeModeApp.settleLater()   // a minute in, this start counts as one that got going
            ErrorReports.install(self)   // error reports: crashes since last time are offered once (Ted 2026-12-20, as Windows 0.9.78)
            NewStartupState.shared.start()   // New Startup Programs: a minute after start, then every 10 minutes (Ted 2026-12-20)
            UnusualUseWatch.shared.start()
            HiddenActivityWatch.shared.start()
            ChoiceGuardWatch.shared.start()   // Guard My Choices: a minute after start, then every 10 minutes (Windows 0.9.78)
            RunningTasks.startWatching()   // times each job for the Time Guide (Windows 0.9.57.3)
            ReadyToolsRunner.shared.start()   // gets the likely tools' lists ready (Windows 0.9.63)
            // Once per version: tries the newer tools' reading parts and saves the results (Windows 0.9.76 First Run Check).
            DispatchQueue.main.asyncAfter(deadline: .now() + FirstRunCheck.delaySeconds) { FirstRunCheck.runIfNew(AppInfo.version) }
            if UpdateEvery.isDue(enabled: settings.checkUpdatesAutomatically, every: settings.updateEvery,
                                 lastCheck: settings.lastUpdateCheck, atStart: true) {
                DispatchQueue.main.asyncAfter(deadline: .now() + 30) { self.checkForUpdates(quiet: true) }
            }
            // How Often to Check (Every Hour and the rest): looks again while Kodiak Cleaner stays open.
            updateTimer = Timer.scheduledTimer(withTimeInterval: 15 * 60, repeats: true) { [weak self] _ in
                DispatchQueue.main.async {
                    guard let self else { return }
                    if UpdateEvery.isDue(enabled: self.settings.checkUpdatesAutomatically, every: self.settings.updateEvery,
                                         lastCheck: self.settings.lastUpdateCheck, atStart: false) {
                        self.checkForUpdates(quiet: true)
                    }
                }
            }
            let quick = settings.driveHealthQuick, kitEvery = settings.moveKitEvery, kitFolder = settings.moveKitFolder
            DispatchQueue.global(qos: .utility).async {   // keep the quick-scan and automatic-kit launch agents in step with the settings
                DriveHealthSchedule.apply(quick, executable: Bundle.main.executablePath ?? "")
                MoveKit.applyAutomatic(kitEvery, folder: kitFolder, executable: Bundle.main.executablePath ?? "")
            }
        }
        let previous = settings.lastVersionRun
        // The very first start opens Getting Started; after that, the Open To page (Windows 0.9.56).
        if !previous.isEmpty && !AppModel.isAutomatedRun { page = startPage() }
        settings.lastVersionRun = AppInfo.version
        let counted = !AppModel.isAutomatedRun
        let isSupporter = plan.isSupporter
        if counted {
            settings.countLaunch()
            UsageReport.countDay()
            settings.applyDonationRules(isSupporter: isSupporter)
            showDonationBanner = Donation.shouldShowBanner(launchCount: settings.launchCount, isSupporter: isSupporter)
        }
        let ask = counted && Donation.shouldPrompt(showDonationPrompt: settings.showDonationPrompt, isSupporter: isSupporter)
        if AppInfo.channel != "stable" && settings.showBetaNotice {
            sheet = .beta
            pendingWhatsNew = previous
            // The support pop-up waits until the Beta Software notice closes, as on Windows (never stacked).
            pendingDonation = ask
        } else if showWhatsNewIfUpdated(previous) {
            // ...and until What's New closes (0.8.4; it used to be skipped on that start).
            pendingDonation = ask
        } else if ask {
            // Paused tasks are offered first; the support pop-up waits for that answer (as Windows 0.9.76).
            if CloseGuard.hasPaused() { pendingDonation = true } else { sheet = .donation }
        }
        if counted {
            // Tasks paused at the last quit (Ted 2026-12-16): Resume, Not Now or Forget Them once nothing else shows.
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) {
                CloseGuard.offer { if self.sheet == nil && self.pendingDonation { self.whatsNewClosed() } }
            }
        }
    }

    private var startedUp = false
    private var pendingWhatsNew: String?
    private var pendingDonation = false

    var canOptOutOfDonation: Bool {
        Donation.canOptOut(launchCount: settings.launchCount, isSupporter: plan.isSupporter)
    }

    /// However the support pop-up closes: Don't Show This Again at Startup turns the reminder off once that's allowed.
    func donationPromptClosed(dontShowAgain: Bool) {
        guard dontShowAgain else { return }
        let isSupporter = plan.isSupporter
        settings.setDonationPrompt(false, isSupporter: isSupporter)
    }

    func betaNoticeClosed() {
        sheet = nil
        let previous = pendingWhatsNew ?? ""
        let donation = pendingDonation
        pendingWhatsNew = nil
        pendingDonation = false
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) {
            // What's New first; the support pop-up after it closes.
            if self.showWhatsNewIfUpdated(previous) { self.pendingDonation = donation } else if donation { self.sheet = .donation }
        }
    }

    func whatsNewClosed() {
        guard pendingDonation else { return }
        pendingDonation = false
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) {
            if self.sheet == nil { self.sheet = .donation }
        }
    }

    /// Returns true when What's New opened.
    @discardableResult
    private func showWhatsNewIfUpdated(_ previous: String) -> Bool {
        if !previous.isEmpty && settings.showWhatsNew && AppInfo.isNewer(AppInfo.version, than: previous) {
            sheet = .whatsNew(previous: previous)
            return true
        }
        return false
    }

    // MARK: Cleaner

    /// Built once per change, not for every row each time the list is drawn (Ted, 2026-10-24: ticking never re-reads
    /// the whole list; Select All and Select None change it in one step).
    private var selectedCache: Set<String>?

    var selected: Set<String> {
        if let selectedCache { return selectedCache }
        let set = Set(settings.selected ?? Cleaner.catalog().filter(\.enabledByDefault).map(\.id))
        selectedCache = set
        return set
    }

    func setSelected(_ id: String, _ on: Bool) {
        var set = selected
        if on { set.insert(id) } else { set.remove(id) }
        settings.selected = set.sorted()
    }

    func tick(_ target: CleanTarget, _ on: Bool) {
        if on && !target.warning.isEmpty {
            ask(DialogRequest(title: "\(target.name)?", message: target.warning, confirm: "Tick It", danger: true, delete: false) {
                self.setSelected(target.id, true)
            })
        } else {
            setSelected(target.id, on)
        }
    }

    var visibleTargets: [CleanTarget] {
        let query = cleanerSearch.trimmingCharacters(in: .whitespaces).lowercased()
        let shown = targets.filter { (showAdvanced || !$0.advanced) &&
            (query.isEmpty || "\($0.group) \($0.name) \($0.description)".lowercased().contains(query)) }
        return Cleaner.ordered(shown, mode: settings.sortBy, selected: sortSnapshot ?? selected,
                               history: settings.cleanerHistory, sizes: findings.mapValues(\.size))
    }

    /// Default sorts ticked items first, but only when the list opens, on Reset and when Default is picked, so rows
    /// don't jump while you tick.
    @Published var sortSnapshot: Set<String>?

    func resortTicked() { sortSnapshot = selected }

    /// Ticks or unticks several rows in one step (a drag over the tick boxes). Like Select All, items with a caution
    /// are never ticked this way: they ask first, one at a time.
    func paint(_ ids: [String], _ on: Bool) {
        var set = selected
        for id in ids {
            guard let target = targets.first(where: { $0.id == id }) else { continue }
            if on && !target.warning.isEmpty { continue }
            if on { set.insert(id) } else { set.remove(id) }
        }
        if set != selected { settings.selected = set.sorted() }
    }

    func selectAll(_ on: Bool) {
        var set = selected
        for target in visibleTargets {
            if on && !target.warning.isEmpty { continue }
            if on { set.insert(target.id) } else { set.remove(target.id) }
        }
        settings.selected = set.sorted()
    }

    func resetToDefault() {
        ask(DialogRequest(title: "Reset to Default?", message: "Ticks the basic items Kodiak Cleaner starts with and unticks the rest.",
                          confirm: "Reset") {
            self.settings.selected = Cleaner.catalog().filter(\.enabledByDefault).map(\.id).sorted()
            self.resortTicked()
        })
    }

    func toggleAdvanced() {
        if showAdvanced {
            showAdvanced = false
            // Advanced items never stay ticked while hidden.
            settings.selected = selected.filter { id in !targets.contains { $0.id == id && $0.advanced } }.sorted()
            return
        }
        ask(DialogRequest(title: "Show Advanced Cleaning?",
                          message: "These items free more space but can sign you out, slow apps down once or remove things you may want later. Nothing is ticked for you; read each description before you tick it.",
                          confirm: "Show Them", danger: true, delete: false) {
            self.showAdvanced = true
        })
    }

    static func runningPrograms() -> Set<String> {
        var names = Set<String>()
        for app in NSWorkspace.shared.runningApplications {
            if let id = app.bundleIdentifier { names.insert(id.lowercased()) }
            if let name = app.localizedName { names.insert(name.lowercased()) }
            if let exe = app.executableURL?.lastPathComponent { names.insert(exe.lowercased()) }
        }
        return names
    }

    func chosenTargets() -> [CleanTarget] {
        let set = selected
        return targets.filter { set.contains($0.id) && (showAdvanced || !$0.advanced) }
    }

    func analyze(then: (() -> Void)? = nil) {
        let chosen = chosenTargets()
        if chosen.isEmpty { tell("Nothing Ticked", "Tick at least one item first."); return }
        analyzeTargets(chosen, then: then)
    }

    func analyzeTargets(_ chosen: [CleanTarget], then: (() -> Void)? = nil) {
        working = "Analyzing…"
        results = [:]
        let keepRecent = settings.keepRecentTempFiles
        let running = settings.skipOpenPrograms ? AppModel.runningPrograms() : nil
        Task.detached(priority: .userInitiated) {
            var found: [String: Finding] = [:]
            if let first = chosen.first {
                await MainActor.run { AppModel.shared.working = "Analyzing \(first.group): \(first.name)…" }
            }
            // Plain file items are read up to four at a time, in the list's order (speed review, as Windows 0.9.66).
            Cleaner.findInOrder(chosen, keepRecent: keepRecent, running: running) { index, target, finding in
                found[target.id] = finding
                let next = index + 1 < chosen.count ? chosen[index + 1] : nil
                if let next {
                    DispatchQueue.main.async { AppModel.shared.working = "Analyzing \(next.group): \(next.name)…" }
                }
            }
            await MainActor.run {
                let model = AppModel.shared
                model.findings = found
                model.working = nil
                let total = found.values.reduce(Int64(0)) { $0 + $1.size }
                let files = found.values.reduce(0) { $0 + $1.count }
                model.summary = "Found \(formatBytes(total)) in \(files) file\(files == 1 ? "" : "s")."
                then?()
            }
        }
    }

    func cleanClicked() {
        let chosen = chosenTargets()
        if chosen.isEmpty { tell("Nothing Ticked", "Tick at least one item first."); return }
        let go = {
            if self.bigCleaningStops(chosen) { return }
            if self.settings.confirmBeforeCleaning {
                let ready = chosen.compactMap { self.findings[$0.id] }.filter { $0.skipped.isEmpty }
                let total = ready.reduce(Int64(0)) { $0 + $1.size }
                let files = ready.reduce(0) { $0 + $1.count }
                self.ask(DialogRequest(title: "Clean Now?",
                                       message: "Kodiak Cleaner will remove \(files) file\(files == 1 ? "" : "s") (\(formatBytes(total))) from \(ready.count) item\(ready.count == 1 ? "" : "s"). Files it removes can't be brought back.",
                                       confirm: "Clean", danger: true) { self.cleanTargets(chosen) })
            } else {
                self.cleanTargets(chosen)
            }
        }
        if chosen.allSatisfy({ findings[$0.id] != nil }) { go() } else { analyze(then: go) }
    }

    /// Big Cleaning Safeguard (Settings > Cleaning, as the Windows and Linux editions): true when it took over (asked,
    /// backed up, or stopped) and the normal question shouldn't show.
    func bigCleaningStops(_ chosen: [CleanTarget]) -> Bool {
        let ready = chosen.compactMap { findings[$0.id] }.filter { $0.skipped.isEmpty }
        guard let reason = BigCleaning.why(ready.reduce(0) { $0 + $1.size }, settings: settings) else { return false }
        let top = BigCleaning.biggest(ready)
        switch BigCleaning.normalizeAction(settings.bigCleaningAction) {
        case "stop":
            summary = "Nothing was cleaned: this cleaning is big (\(reason))."
            tell("This Cleaning Is Too Big", "Nothing was cleaned: this cleaning is big (\(reason)).\n\nThe biggest items:\n\(top)\n\nUntick some items, or change Settings > Cleaning > Big Cleaning Safeguard.")
        case "backup":
            backUpThenClean(chosen, ready)
        default:
            ask(DialogRequest(title: "This Is a Big Cleaning",
                              message: "This cleaning would remove \(reason).\n\nThe biggest items:\n\(top)\n\nBack Up and Clean saves every file in one ZIP in Backups/Big Cleanings first (kept 7 days).",
                              confirm: "Back Up and Clean", action: { self.backUpThenClean(chosen, ready) },
                              other: "Clean Without a Backup", otherAction: { self.cleanTargets(chosen) }))
        }
        return true
    }

    func backUpThenClean(_ chosen: [CleanTarget], _ ready: [Finding]) {
        working = "Backing up the files first…"
        Task.detached(priority: .userInitiated) {
            do {
                let line = try BigCleaning.backUp(ready)
                await MainActor.run { AppModel.shared.cleanTargets(chosen, note: line) }
            } catch {
                await MainActor.run {
                    AppModel.shared.working = nil
                    AppModel.shared.tell("Couldn't Back Up the Files", "Nothing was cleaned. \(error)")
                }
            }
        }
    }

    func cleanTargets(_ chosen: [CleanTarget], note: String = "") {
        let findings = chosen.compactMap { self.findings[$0.id] }
        // Programs may have been opened since Analyze: check again right before cleaning.
        let running = settings.skipOpenPrograms ? AppModel.runningPrograms() : nil
        working = "Cleaning…"
        Task.detached(priority: .userInitiated) {
            let results = Cleaner.clean(findings, running: running) { target in
                Task { @MainActor in AppModel.shared.working = "Cleaning \(target.group): \(target.name)…" }
            }
            await MainActor.run {
                let model = AppModel.shared
                model.results = results
                model.working = nil
                let now = Date().timeIntervalSince1970
                for (id, result) in results where result.message.isEmpty {
                    let before = model.settings.cleanerHistory[id]?.freed ?? 0
                    model.settings.cleanerHistory[id] = Cleaner.History(lastCleaned: now, freed: before + result.freed)
                }
                let freed = results.values.reduce(Int64(0)) { $0 + $1.freed }
                model.summary = "Freed \(formatBytes(freed))."
                let usual = freed > 0 ? BigCleaning.usual(BigCleaning.load()) : nil
                BigCleaning.add(findings.map { BigCleaning.Item(group: $0.target.group, name: $0.target.name, bytes: results[$0.target.id]?.freed ?? 0,
                                                                result: results[$0.target.id]?.message ?? "Not cleaned") }, source: "Cleaner Page")
                if freed > 0 { model.summary = BigCleaning.sentence(freed, usual) }
                if !note.isEmpty { model.summary += " " + note }
                model.findings = [:]
            }
        }
    }

    // MARK: Triggers

    func loadTriggers() {
        working = "Reading Triggers…"
        let includeSystem = settings.showSystemTriggers
        let includeApple = !settings.hideProtected
        Task.detached(priority: .userInitiated) {
            // Anything stopped from coming back that put itself back is turned off again first (no password prompt here).
            let notice = StartupGuard.enforce(signIn: false, askAdmin: false)
            let items = Triggers.list(includeSystem: includeSystem, includeApple: includeApple)
            let history = Triggers.history()
            let blocked = StartupGuard.blockedKeys(items, StartupGuard.Blocks.load())
            await MainActor.run {
                let model = AppModel.shared
                if let notice { model.showNotice(notice) }
                model.blockedTriggerKeys = blocked
                model.triggers = items
                model.history = history
                model.triggerSelection = model.triggerSelection.filter { id in items.contains { $0.id == id } }
                model.triggersLoaded = true
                model.working = nil
            }
        }
    }

    var visibleTriggers: [Trigger] {
        let query = triggerSearch.trimmingCharacters(in: .whitespaces).lowercased()
        return triggers.filter { item in
            if settings.hideProtected && item.isProtected && !item.needsLook { return false }
            if !settings.showSystemTriggers && item.isSystem { return false }
            switch triggerFilter {
            case "look": if !item.needsLook { return false }
            case "off": if item.enabled != false { return false }
            default: break
            }
            return query.isEmpty || "\(item.name) \(item.label) \(item.program)".lowercased().contains(query)
        }
    }

    func changeTriggers(_ items: [Trigger], _ action: Triggers.Action) {
        let items = items.filter { action == .removed ? $0.canRemove : $0.canToggle && !$0.isProtected }
        if items.isEmpty {
            tell("Nothing to Change", action == .removed ? "Only your own launch agents and cron jobs can be removed."
                                                         : "None of the ticked entries can be turned on or off here.")
            return
        }
        let verb = action == .turnedOff ? "Turn Off" : (action == .turnedOn ? "Turn On" : "Remove")
        let names = items.prefix(5).map(\.name).joined(separator: ", ") + (items.count > 5 ? " and \(items.count - 5) more" : "")
        var message = "\(names).\n\nA backup copy goes into Triggers History first, so you can put it back."
        if items.contains(where: \.needsAdmin) { message += " Launch daemons ask for your administrator password once." }
        ask(DialogRequest(title: "\(verb) \(items.count) Entr\(items.count == 1 ? "y" : "ies")?", message: message,
                          confirm: verb, danger: action == .removed) {
            self.working = "Saving backups and making changes…"
            Task.detached(priority: .userInitiated) {
                let errors = Triggers.change(items, to: action)
                await MainActor.run {
                    let model = AppModel.shared
                    model.working = nil
                    model.triggerSelection = []
                    if !errors.isEmpty {
                        let lines = items.filter { errors[$0.id] != nil }.map { "\($0.name): \(errors[$0.id]!)" }
                        model.tell("Some Changes Didn't Happen", lines.joined(separator: "\n"))
                    }
                    model.loadTriggers()
                }
            }
        })
    }

    func restore(_ entry: Triggers.HistoryEntry) {
        Task.detached(priority: .userInitiated) {
            let error = Triggers.restore(entry)
            await MainActor.run {
                let model = AppModel.shared
                if let error { model.tell("Couldn't Restore", error) }
                model.loadTriggers()
            }
        }
    }

    // MARK: Files

    func reveal(_ path: String) {
        if FileManager.default.fileExists(atPath: path) {
            NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)])
        }
    }

    func openFolder(_ path: String) {
        try? FileManager.default.createDirectory(atPath: path, withIntermediateDirectories: true)
        NSWorkspace.shared.open(URL(fileURLWithPath: path))
    }

    static let fullDiskAccessURL = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_AllFiles")
    static let softwareUpdateURL = URL(string: "x-apple.systempreferences:com.apple.Software-Update-Settings.extension")
    static let loginItemsURL = URL(string: "x-apple.systempreferences:com.apple.LoginItems-Settings.extension")

    /// macOS only lets Kodiak Cleaner into Safari, Mail and the Trash with Full Disk Access.
    var hasFullDiskAccess: Bool { !FS.isDenied(Paths.home + "/Library/Safari") }
}
