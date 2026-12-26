import Foundation

/// Every setting, saved as Settings.json in ~/Library/Application Support/Kodiak Cleaner. A missing or unreadable
/// value falls back to its default, so an old or damaged file never stops Kodiak Cleaner from starting.
public struct AppSettings: Codable, Equatable {
    // General
    public var showBetaNotice = true
    public var showWhatsNew = true
    /// Tell Me About New Startup Programs (Ted, 2026-12-20; Windows NotifyNewStartup): a pop-up for launch agents that are new.
    public var notifyNewStartup = true
    /// The menu bar icon (the Windows edition's system tray icon, Ted 2026-12-06): on at first.
    public var showMenuBarIcon = true
    /// Close to the Menu Bar (the Windows edition's Close to System Tray): closing the window keeps Kodiak Cleaner running.
    public var closeToMenuBar = false
    /// Minimize to the Menu Bar (the Windows edition's Minimize to System Tray): the yellow minimize button hides the window
    /// to the menu bar instead of the Dock.
    public var minimizeToMenuBar = false
    /// Start in the Menu Bar When You Log In (Windows 0.9.51's Start in the System Tray When Windows Starts): a login item
    /// that starts with no window, only the menu bar icon.
    public var startInMenuBar = false
    /// Open To (Windows 0.9.56, OpenTo): the page shown at start and when opened again from the menu bar ("last" = Last Page
    /// Used, kept in lastPage), and Show Running Tasks First.
    public var openTo = OpenTo.defaultPage
    public var lastPage = ""
    public var showRunningTasksFirst = true
    public var lastVersionRun = ""
    /// How many times the main window has opened (the support reminder counts these). Reset keeps it.
    public var launchCount = 0
    /// The support reminder at startup. It can be turned off after 10 starts; Supporters never see it.
    public var showDonationPrompt = true
    /// Quitting during a task (Ted 2026-12-16, as Windows 0.9.76): ask Pause and Resume Later | Cancel Task and Close | Keep
    /// Running; with the question off, closeTaskChoice ("pause" or "cancel") is done straight away. Paused tasks are kept for
    /// pausedKeepDays (0 = Until Resumed) and offered at the next start, or resumed straight away.
    public var askBeforeClosingTask = true
    public var closeTaskChoice = ClosePrompt.choicePause
    public var pausedKeepDays = PausedTasks.defaultKeepDays
    public var resumePausedRightAway = false
    /// Settings > Backups > Keep Reports and Logs For (Ted 2026-12-16, as Windows [General] KeepReportsDays): 7, 14, 30, 60
    /// or 90 days for each tool's reports and the Cleaning Reports records (ReportRetention).
    public var keepReportsDays = ReportRetention.defaultDays
    /// Keep Backups For (missing-settings audit, Ted 2026-12-19, as Windows and Linux): 0 = Forever, 30, 90 or 365 days.
    public var keepBackupsDays = BackupRetention.forever
    /// Where They're Kept: the folder backups, logs and reports were moved to ("" = Application Support).
    public var dataFolder = ""
    /// Remember How Lists Are Sorted (Settings > Tools > Lists and Tables) and each list's sort ("taskmanager" = "cpu").
    public var rememberSorts = true
    public var sorts: [String: String] = [:]
    /// Tools' choices kept between starts ("duplicates.minsize" = "1048576").
    public var toolChoices: [String: String] = [:]
    /// The Settings list's Sort By: "default" (General first, as listed) or "a-z" (Ted, 2026-10-23).
    public var settingsSort = "default"
    /// The Settings search (SettingsSearch, Ted 2026-12-09, as the Windows edition's [Settings Search]): each section on or
    /// off, the settings opened from the search (newest first) and how often each setting was changed ("page|title").
    public var searchShowRecent = true
    public var searchShowMostChanged = true
    public var searchShowSimilar = true
    public var searchRecent: [String] = []
    public var searchChanged: [String: Int] = [:]
    // Sidebar (Ted, 2026-12-06, as the Windows and Linux editions): Favorites (nil = the default four), their order A to Z or
    // as moved, the Tools order (nil = A to Z), tools hidden in Settings > Tools, and Group the Tools (headings by job).
    public var favorites: [String]? = nil
    public var favoritesAToZ = false
    public var toolsOrder: [String]? = nil
    public var hiddenTools: [String] = []
    public var groupTools = true
    /// Keep Less-Used Tools Under More Tools (audit 2026-12-24, as Windows [Layout] ShortSidebar / MoreToolsOpen).
    public var shortSidebar = true
    public var moreToolsOpen = false
    /// Snap the Window to Screen Edges (Windows 0.9.69 [Layout] SnapToEdges, Ted 2026-12-11): on at first, with Snap Distance
    /// (points) and Moving to Another Screen under it (WindowSnap).
    public var snapToEdges = true
    public var snapDistance = WindowSnap.defaultDistance
    public var snapHold = SnapHold.firm
    /// Time Guide (Windows 0.9.57.3 [General] ShowTimeGuide, Ted 2026-12-09): the "how long it usually takes" line on tool pages.
    public var showTimeGuide = true
    /// Settings > General > Notifications (Windows 0.9.64): how long notices stay (0 = until closed) and which kinds show.
    public var noticeSeconds = Notices.defaultSeconds
    /// Show Notifications (Ted 2026-12-14, Windows 0.9.75): off, Kodiak Cleaner shows nothing by itself.
    public var noticesOn = true
    /// The kinds of notification turned off one by one (`NoticeTopic` keys), e.g. "updates".
    public var noticesOff: [String] = []
    /// The Notifications pop-up's Advanced section (How Long Notices Stay) was left open.
    public var noticesAdvanced = false
    /// The Good News / Updates and Progress / Warnings switches before 0.8.42: only read once, to keep a kind turned off.
    public var noticeGood = true
    public var noticeInfo = true
    public var noticeWarnings = true
    /// Ted 2026-12-11: Clear Notices When the Window Closes or Minimizes, Keep Warnings Until I Close Them, and the notice bar's
    /// notice kept across restarts while Never Hide Them (0) is chosen (-1 = Until I Restart Kodiak Cleaner).
    public var noticeClearWhenAway = true
    public var noticeKeepWarnings = false
    public var noticeKept = ""
    public var noticeKeptKind = "info"
    public var notices: NoticeChoices {
        NoticeChoices(seconds: noticeSeconds, on: noticesOn, off: Notices.readOff(noticesOff),
                      clearWhenAway: noticeClearWhenAway, keepWarnings: noticeKeepWarnings)
    }
    /// Ready Tools (Windows 0.9.63's [Performance], Ted 2026-12-10): Optimized Mode (every tool ready, off), Ready the Tools
    /// You Use Most (on), Read the Lists Again (minutes, 0 = only at start), Unused Tools Give Back Memory (minutes, 0 =
    /// never) and how often each tool was opened (older visits fade).
    public var optimizedMode = false
    public var readyAhead = true
    public var readyRefreshMinutes = ReadyTools.defaultRefresh
    public var readyFreeAfterMinutes = ReadyTools.defaultFreeAfter
    public var pageUses: [String: Double] = [:]
    /// Low Space Alert: 0 (Off) or warn under 5, 10, 20 or 50 GB free; the drives already warned about.
    public var lowSpaceGB = 10
    /// Open Tools In (ToolViews): "last", "simple" or "advanced", and each tool's last view (true = Simple).
    public var openToolsIn = "last"
    public var toolViews: [String: Bool] = [:]
    /// Tools That Are Due (DueTools): the pop-up (on), running them by themselves (off), each tool's days, and no pop-up before.
    public var dueRemind = true
    public var dueAutoRun = false
    /// Program Updates asks before its first online check (Homebrew, mas and Software Update look versions up online).
    public var programUpdatesAllowed = false
    /// Check for Updates (2026-12-10, as the Windows and Linux editions): off until turned on; at most once a day at start.
    public var checkUpdatesAutomatically = false
    public var lastUpdateCheck: Double = 0
    /// How Often to Check (as Windows): UpdateEvery keys, Daily at first.
    public var updateEvery = "daily"
    public var dueDays: [String: Int] = [:]
    public var dueQuietUntil: Double? = nil
    public var lowSpaceWarned: [String] = []
    // Cleaning
    public var confirmBeforeCleaning = true
    public var skipOpenPrograms = true
    public var keepRecentTempFiles = true
    /// Keep Recent Files For (1, 7 or 30 days) and Keep Recent Trash Files (missing-settings audit).
    public var keepRecentDays = 1
    public var keepRecentTrashFiles = false
    /// Your Own Folders: Also Clean folders (each its own Cleaner item) and Never Clean folders.
    public var alsoClean: [OwnFolder] = []
    public var neverClean: [String] = []
    /// Duplicate Finder's Remove To: "trash" or "folder", and the folder (DuplicateMover), as Windows and Linux.
    public var duplicateRemoveTo = "trash"
    public var duplicateMoveFolder = ""
    /// The ticked Cleaner items; nil until the person changes them (then the defaults apply).
    public var selected: [String]? = nil
    public var sortBy = "default"
    /// Clean Everything's own ticks (nil = the recommended ones).
    public var cleanEverything: [String]? = nil
    /// Network Repair's ticked steps, which Repair the Network runs (nil: the recommended steps).
    public var networkRepairSteps: [String]? = nil
    /// Cookies to Keep: sites whose cookies the Cleaner leaves alone (CookieKeep).
    public var cookiesToKeep: [String] = []
    /// Big Cleaning Safeguard (as the Windows and Linux editions): 0 (Off) or 1-50 GB, and ask, backup or stop.
    public var bigCleaningGB = 5
    public var bigCleaningAction = "ask"
    public var cleanerHistory: [String: Cleaner.History] = [:]
    // Triggers
    public var hideProtected = true
    public var showSystemTriggers = true
    // Appearance
    public var scheme = "honey"
    /// "system", "light", "medium" or "dark". Medium (Windows 0.9.78) is the in-between mode: mid-tone colors, light text.
    public var mode = "system"
    public var accent = ""
    /// Your own colors from the + after the accent swatches (Windows 0.9.78, Ted 2026-12-20): #RRGGBB, at most 8.
    public var customAccents: [String] = []
    public var animations = true
    /// Animation Speed (Ted 2026-12-20, from Kodiak Snap): fast, medium or slow (AnimationSpeed). Follow System Animation
    /// Effects: on, Reduce Motion in System Settings also turns the animations off.
    public var animationSpeed = "medium"
    public var followSystemAnimations = true
    /// Game Mode (Ted 2026-12-20, from Kodiak Snap; rules in GameMode.swift): pop-ups and scheduled runs wait while a game plays.
    public var gameMode = true
    /// Safe Mode (Ted 2026-12-20, as Windows 0.9.78 [Safe Mode] Always / AfterCrashes).
    public var startInSafeMode = false
    public var safeModeAfterCrashes = true
    /// Pause All Background Work (audit 2026-12-24, as Windows [Advanced] PauseBackground; rules in BackgroundPause.swift).
    public var pauseBackground = false
    public var gameModeFullScreen = true
    public var gameModeStores = true
    public var gameModeAlways: [String] = []
    public var gameModeNever: [String] = []
    /// Night Light (Windows 0.9.78, Ted 2026-12-19): a blue-light filter over light, medium or dark. Warmth 1 Gentle, 2 Warm, 3 Warmest;
    /// Only at Night shows it between the two hours (0-23).
    /// Liquid Glass Accent (Ted, 2026-12-20, as Windows 0.9.78): glass buttons, switches, chips and card edges in the accent color.
    public var liquidAccent = false
    public var nightLight = false
    public var nightLightWarmth = 2
    public var nightLightOnlyAtNight = false
    public var nightLightFrom = 21
    public var nightLightTo = 7
    /// Window Style (Windows 0.9.78, Ted 2026-12-19, from Kodiak Snap): solid, gradient, glass, gradient-glass or liquid-glass
    /// (WindowLooks.swift), and the glass styles' backdrop, mica or acrylic.
    public var windowStyle = "solid"
    public var glassBackdrop = "mica"
    /// Text Size, percent of the normal size, 80 to 200 (as the Windows edition).
    public var textSize = 100
    /// Size: compact, medium or large (Windows 0.9.61 [Appearance] Size, Ted 2026-12-10; AppSize.swift).
    public var appSize = "medium"
    /// Strong Danger Warnings (Appearance > Danger Warnings, as the Windows edition's 0.9.42): off until turned on.
    /// On by default since 0.8.23 (Windows 0.9.52); turned on once for older settings (strongDangerDefaultApplied).
    public var strongDangerWarnings = true
    public var strongDangerDefaultApplied = false
    // Drive Health (as the Windows and Linux editions): how often the quick scan runs by itself, and Simple or Advanced.
    public var driveHealthQuick = "weekly"
    public var driveHealthAdvanced = false
    // Crash and Wake History, File Shredder (Windows 0.9.76's [Crash and Wake] and [File Shredder], Ted 2026-12-15).
    public var crashDays = 30
    public var crashShowPrograms = true
    // Troubleshooter (Ted 2026-12-23, as Windows 0.9.80's [Troubleshooter]): what's happening, days read, routine entries, watching since.
    public var troubleshootSymptom = "not_sure"
    public var troubleshootDays = 7
    public var troubleshootRoutine = false
    public var troubleshootWatch: Double = 0
    /// Hide for Now / Never Show Again (Ted, 2026-12-24, as Windows): Troubleshooter.formatDismissed.
    public var troubleshootDismissed = ""
    public var shredPasses = "1"
    /// Move to a New PC (Ted 2026-12-17, as Windows [Move to a New PC] and Linux): carry Kodiak Cleaner's settings and backups,
    /// Save Kits To (empty: ask each time), Kits to Keep, Make a New Kit Automatically (MoveKit.every keys) and its last run.
    public var moveKitKodiak = true
    public var moveKitFolder = ""
    public var moveKitKeep = MoveKit.defaultKeep
    public var moveKitEvery = "off"
    public var moveKitLast = ""
    // Resource Watch (the Windows edition's [Resource Watch]): records only while Kodiak Cleaner is open, off until turned on.
    public var resourceWatch = false
    public var resourceKeepDays = 30
    /// Is This Normal? (Windows 0.9.53): the warning on; levels marked normal ("program:Metric=value"), programs asked today
    /// ("program=YYYY-MM-DD") and programs trusted (never listed).
    public var resourceUnusual = true
    public var resourceNormal: [String] = []
    public var resourceAsked: [String] = []
    public var resourceTrusted: [String] = []
    /// Hidden Activity (Windows 0.9.56): check 2 minutes after start and every 6 hours while recording; the look back for
    /// new services and programs that run on and off (30, 60 or 90 days).
    public var resourceHiddenActivity = true
    public var resourceNewServiceDays = 30
    /// Guard My Choices (Ted 2026-12-20, as Windows 0.9.78; Guards.swift): on, with the guards turned off one by one.
    public var guardMyChoices = true
    public var guardsOff: [String] = []
    /// Kodiak Lock: off until a PIN is set; only the PBKDF2 hash is kept. lockTools nil = the defaults; lockRelock in minutes
    /// (0 Right Away, -1 When Kodiak Cleaner Closes); Touch ID or the Mac's password can unlock too. Use Defaults keeps all of it.
    public var lockOn = false
    public var lockHash = ""
    public var lockTools: [String]? = nil
    public var lockRelock = 5
    public var lockUseTouchID = true
    // Supporter
    public var supporterCode = ""
    public var showBadge = true
    // Developer (development builds only)
    public var preview = "free"
    public var previewName = ""

    public init() {}

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        let d = AppSettings()
        func get<T: Decodable>(_ key: CodingKeys, _ fallback: T) -> T {
            (try? c.decodeIfPresent(T.self, forKey: key)) ?? fallback
        }
        showBetaNotice = get(.showBetaNotice, d.showBetaNotice)
        showWhatsNew = get(.showWhatsNew, d.showWhatsNew)
        notifyNewStartup = get(.notifyNewStartup, d.notifyNewStartup)
        showMenuBarIcon = get(.showMenuBarIcon, d.showMenuBarIcon)
        closeToMenuBar = get(.closeToMenuBar, d.closeToMenuBar)
        minimizeToMenuBar = get(.minimizeToMenuBar, d.minimizeToMenuBar)
        startInMenuBar = get(.startInMenuBar, d.startInMenuBar)
        openTo = get(.openTo, d.openTo)
        lastPage = get(.lastPage, d.lastPage)
        showRunningTasksFirst = get(.showRunningTasksFirst, d.showRunningTasksFirst)
        lastVersionRun = get(.lastVersionRun, d.lastVersionRun)
        launchCount = max(0, get(.launchCount, d.launchCount))
        showDonationPrompt = get(.showDonationPrompt, d.showDonationPrompt)
        askBeforeClosingTask = get(.askBeforeClosingTask, d.askBeforeClosingTask)
        closeTaskChoice = get(.closeTaskChoice, d.closeTaskChoice)
        pausedKeepDays = PausedTasks.normalizeKeep(get(.pausedKeepDays, d.pausedKeepDays))
        resumePausedRightAway = get(.resumePausedRightAway, d.resumePausedRightAway)
        keepReportsDays = ReportRetention.normalize(get(.keepReportsDays, d.keepReportsDays))
        keepBackupsDays = BackupRetention.normalize(get(.keepBackupsDays, d.keepBackupsDays))
        dataFolder = get(.dataFolder, d.dataFolder)
        rememberSorts = get(.rememberSorts, d.rememberSorts)
        sorts = get(.sorts, d.sorts)
        toolChoices = get(.toolChoices, d.toolChoices)
        updateEvery = UpdateEvery.normalize(get(.updateEvery, d.updateEvery))
        keepRecentDays = KeepRecent.normalize(get(.keepRecentDays, d.keepRecentDays))
        keepRecentTrashFiles = get(.keepRecentTrashFiles, d.keepRecentTrashFiles)
        alsoClean = get(.alsoClean, d.alsoClean)
        neverClean = get(.neverClean, d.neverClean)
        duplicateRemoveTo = get(.duplicateRemoveTo, d.duplicateRemoveTo) == "folder" ? "folder" : "trash"
        duplicateMoveFolder = get(.duplicateMoveFolder, d.duplicateMoveFolder)
        settingsSort = get(.settingsSort, d.settingsSort)
        searchShowRecent = get(.searchShowRecent, d.searchShowRecent)
        searchShowMostChanged = get(.searchShowMostChanged, d.searchShowMostChanged)
        searchShowSimilar = get(.searchShowSimilar, d.searchShowSimilar)
        searchRecent = Array(get(.searchRecent, d.searchRecent).prefix(SettingsSearch.recentMax))
        searchChanged = get(.searchChanged, d.searchChanged)
        favorites = (try? c.decodeIfPresent([String].self, forKey: .favorites)) ?? nil
        favoritesAToZ = get(.favoritesAToZ, d.favoritesAToZ)
        toolsOrder = (try? c.decodeIfPresent([String].self, forKey: .toolsOrder)) ?? nil
        hiddenTools = get(.hiddenTools, d.hiddenTools)
        groupTools = get(.groupTools, d.groupTools)
        shortSidebar = get(.shortSidebar, d.shortSidebar)
        moreToolsOpen = get(.moreToolsOpen, d.moreToolsOpen)
        snapToEdges = get(.snapToEdges, d.snapToEdges)
        snapDistance = WindowSnap.normalizeDistance(get(.snapDistance, d.snapDistance))
        snapHold = get(.snapHold, d.snapHold)
        showTimeGuide = get(.showTimeGuide, d.showTimeGuide)
        noticeSeconds = Notices.normalize(get(.noticeSeconds, d.noticeSeconds))
        noticeGood = get(.noticeGood, d.noticeGood)
        noticeInfo = get(.noticeInfo, d.noticeInfo)
        noticeWarnings = get(.noticeWarnings, d.noticeWarnings)
        noticesOn = get(.noticesOn, d.noticesOn)
        noticesAdvanced = get(.noticesAdvanced, d.noticesAdvanced)
        noticesOff = c.contains(.noticesOff) ? get(.noticesOff, d.noticesOff)
            : Notices.saveOff(Notices.fromOldSwitches(good: noticeGood, info: noticeInfo, warnings: noticeWarnings))
        noticeClearWhenAway = get(.noticeClearWhenAway, d.noticeClearWhenAway)
        noticeKeepWarnings = get(.noticeKeepWarnings, d.noticeKeepWarnings)
        noticeKept = get(.noticeKept, d.noticeKept)
        noticeKeptKind = get(.noticeKeptKind, d.noticeKeptKind)
        optimizedMode = get(.optimizedMode, d.optimizedMode)
        readyAhead = get(.readyAhead, d.readyAhead)
        readyRefreshMinutes = ReadyTools.normalize(get(.readyRefreshMinutes, d.readyRefreshMinutes), ReadyTools.refreshChoices, fallback: ReadyTools.defaultRefresh)
        readyFreeAfterMinutes = ReadyTools.normalize(get(.readyFreeAfterMinutes, d.readyFreeAfterMinutes), ReadyTools.freeAfterChoices, fallback: ReadyTools.defaultFreeAfter)
        pageUses = get(.pageUses, d.pageUses).filter { $0.value > 0 && $0.value.isFinite }
        lowSpaceGB = LowSpace.normalize(get(.lowSpaceGB, d.lowSpaceGB))
        lowSpaceWarned = get(.lowSpaceWarned, d.lowSpaceWarned)
        openToolsIn = ToolViews.normalizeOpenIn(get(.openToolsIn, d.openToolsIn))
        toolViews = get(.toolViews, d.toolViews)
        dueRemind = get(.dueRemind, d.dueRemind)
        dueAutoRun = get(.dueAutoRun, d.dueAutoRun)
        programUpdatesAllowed = get(.programUpdatesAllowed, d.programUpdatesAllowed)
        checkUpdatesAutomatically = get(.checkUpdatesAutomatically, d.checkUpdatesAutomatically)
        lastUpdateCheck = get(.lastUpdateCheck, d.lastUpdateCheck)
        dueDays = get(.dueDays, d.dueDays)
        dueQuietUntil = (try? c.decodeIfPresent(Double.self, forKey: .dueQuietUntil)) ?? nil
        cleanEverything = (try? c.decodeIfPresent([String].self, forKey: .cleanEverything)) ?? nil
        networkRepairSteps = (try? c.decodeIfPresent([String].self, forKey: .networkRepairSteps)) ?? nil
        cookiesToKeep = CookieKeep.clean(get(.cookiesToKeep, d.cookiesToKeep))
        bigCleaningGB = BigCleaning.normalizeSize(get(.bigCleaningGB, d.bigCleaningGB))
        bigCleaningAction = BigCleaning.normalizeAction(get(.bigCleaningAction, d.bigCleaningAction))
        textSize = min(200, max(80, get(.textSize, d.textSize)))
        appSize = AppSize.parse(get(.appSize, d.appSize))
        strongDangerWarnings = get(.strongDangerWarnings, d.strongDangerWarnings)
        strongDangerDefaultApplied = get(.strongDangerDefaultApplied, d.strongDangerDefaultApplied)
        // Strong Danger Warnings is on by default since 0.8.23: settings from an older version get it turned on once,
        // and after that the person's choice sticks.
        if !strongDangerDefaultApplied {
            strongDangerWarnings = true
            strongDangerDefaultApplied = true
        }
        resourceWatch = get(.resourceWatch, d.resourceWatch)
        driveHealthQuick = get(.driveHealthQuick, d.driveHealthQuick)
        if !DriveHealthSchedule.choices.map(\.0).contains(driveHealthQuick) { driveHealthQuick = "weekly" }
        driveHealthAdvanced = get(.driveHealthAdvanced, d.driveHealthAdvanced)
        crashDays = CrashHistory.days.contains(get(.crashDays, d.crashDays)) ? get(.crashDays, d.crashDays) : d.crashDays
        crashShowPrograms = get(.crashShowPrograms, d.crashShowPrograms)
        troubleshootSymptom = get(.troubleshootSymptom, d.troubleshootSymptom)
        troubleshootDays = Troubleshooter.days.contains(get(.troubleshootDays, d.troubleshootDays)) ? get(.troubleshootDays, d.troubleshootDays) : d.troubleshootDays
        // One Look Back for both log readers (Ted 2026-12-26): a Crash and Wake choice from before carries over once.
        if (try? c.decodeIfPresent(Int.self, forKey: .troubleshootDays)) == nil, let old = try? c.decodeIfPresent(Int.self, forKey: .crashDays),
           Troubleshooter.days.contains(old) { troubleshootDays = old }
        troubleshootRoutine = get(.troubleshootRoutine, d.troubleshootRoutine)
        troubleshootWatch = get(.troubleshootWatch, d.troubleshootWatch)
        troubleshootDismissed = get(.troubleshootDismissed, d.troubleshootDismissed)
        shredPasses = FileShredder.normalizeLevel(get(.shredPasses, d.shredPasses))
        moveKitKodiak = get(.moveKitKodiak, d.moveKitKodiak)
        moveKitFolder = get(.moveKitFolder, d.moveKitFolder)
        moveKitKeep = min(20, max(1, get(.moveKitKeep, d.moveKitKeep)))
        moveKitEvery = get(.moveKitEvery, d.moveKitEvery)
        if !MoveKit.every.map(\.0).contains(moveKitEvery) { moveKitEvery = "off" }
        moveKitLast = get(.moveKitLast, d.moveKitLast)
        resourceUnusual = get(.resourceUnusual, d.resourceUnusual)
        resourceNormal = get(.resourceNormal, d.resourceNormal)
        resourceAsked = get(.resourceAsked, d.resourceAsked)
        resourceTrusted = get(.resourceTrusted, d.resourceTrusted)
        resourceHiddenActivity = get(.resourceHiddenActivity, d.resourceHiddenActivity)
        resourceNewServiceDays = HiddenActivity.dayChoices.contains(get(.resourceNewServiceDays, d.resourceNewServiceDays)) ? get(.resourceNewServiceDays, d.resourceNewServiceDays) : 30
        resourceKeepDays = ResourceWatch.keepChoices.contains(get(.resourceKeepDays, d.resourceKeepDays)) ? get(.resourceKeepDays, d.resourceKeepDays) : 30
        if !["default", "a-z"].contains(settingsSort) { settingsSort = "default" }
        confirmBeforeCleaning = get(.confirmBeforeCleaning, d.confirmBeforeCleaning)
        skipOpenPrograms = get(.skipOpenPrograms, d.skipOpenPrograms)
        keepRecentTempFiles = get(.keepRecentTempFiles, d.keepRecentTempFiles)
        selected = (try? c.decodeIfPresent([String].self, forKey: .selected)) ?? nil
        sortBy = get(.sortBy, d.sortBy)
        cleanerHistory = get(.cleanerHistory, d.cleanerHistory)
        hideProtected = get(.hideProtected, d.hideProtected)
        showSystemTriggers = get(.showSystemTriggers, d.showSystemTriggers)
        scheme = get(.scheme, d.scheme)
        mode = get(.mode, d.mode)
        accent = get(.accent, d.accent)
        customAccents = CustomAccents.clean(get(.customAccents, d.customAccents))
        animations = get(.animations, d.animations)
        animationSpeed = AnimationSpeed.normalize(get(.animationSpeed, d.animationSpeed))
        followSystemAnimations = get(.followSystemAnimations, d.followSystemAnimations)
        gameMode = get(.gameMode, d.gameMode)
        startInSafeMode = get(.startInSafeMode, d.startInSafeMode)
        safeModeAfterCrashes = get(.safeModeAfterCrashes, d.safeModeAfterCrashes)
        pauseBackground = get(.pauseBackground, d.pauseBackground)
        gameModeFullScreen = get(.gameModeFullScreen, d.gameModeFullScreen)
        gameModeStores = get(.gameModeStores, d.gameModeStores)
        gameModeAlways = GameMode.clean(get(.gameModeAlways, d.gameModeAlways))
        gameModeNever = GameMode.clean(get(.gameModeNever, d.gameModeNever))
        liquidAccent = get(.liquidAccent, d.liquidAccent)
        nightLight = get(.nightLight, d.nightLight)
        nightLightWarmth = min(3, max(1, get(.nightLightWarmth, d.nightLightWarmth)))
        nightLightOnlyAtNight = get(.nightLightOnlyAtNight, d.nightLightOnlyAtNight)
        nightLightFrom = min(23, max(0, get(.nightLightFrom, d.nightLightFrom)))
        nightLightTo = min(23, max(0, get(.nightLightTo, d.nightLightTo)))
        windowStyle = WindowLooks.effective(get(.windowStyle, d.windowStyle), supporter: true)
        glassBackdrop = get(.glassBackdrop, d.glassBackdrop) == "acrylic" ? "acrylic" : "mica"
        guardMyChoices = get(.guardMyChoices, d.guardMyChoices)
        guardsOff = ChoiceGuards.clean(get(.guardsOff, d.guardsOff))
        lockOn = get(.lockOn, d.lockOn)
        lockHash = get(.lockHash, d.lockHash)
        lockTools = (try? c.decodeIfPresent([String].self, forKey: .lockTools)) ?? nil
        lockRelock = KodiakLock.relockChoices.contains { $0.minutes == get(.lockRelock, d.lockRelock) } ? get(.lockRelock, d.lockRelock) : KodiakLock.defaultRelock
        lockUseTouchID = get(.lockUseTouchID, d.lockUseTouchID)
        supporterCode = get(.supporterCode, d.supporterCode)
        showBadge = get(.showBadge, d.showBadge)
        preview = get(.preview, d.preview)
        previewName = get(.previewName, d.previewName)
        if !Themes.schemeOrder.contains(scheme) { scheme = "honey" }
        // Review builds of 0.8.45 called Medium "dusk" and had a Night mode, which is now Night Light over Dark.
        if mode == "dusk" { mode = "medium" }
        if mode == "night" { mode = "dark"; nightLight = true }
        if !["system", "light", "medium", "dark"].contains(mode) { mode = "system" }
    }

    public static func load(from path: String = Paths.settingsFile) -> AppSettings {
        guard let data = FileManager.default.contents(atPath: path),
              let settings = try? JSONDecoder().decode(AppSettings.self, from: data) else { return AppSettings() }
        return settings
    }

    public func save(to path: String = Paths.settingsFile) {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(self) else { return }
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent,
                                                 withIntermediateDirectories: true)
        try? data.write(to: URL(fileURLWithPath: path), options: .atomic)
    }

    // MARK: Settings Backup (as the Windows and Linux editions)

    public static var backupsFolder: String { Paths.backups + "/Settings" }

    /// Copies Settings.json to Backups/Settings with the date in its name. Returns the new file.
    @discardableResult
    public func backUp(folder: String = AppSettings.backupsFolder, now: Date = Date()) throws -> String {
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyy-MM-dd HHmmss"
        let stamp = formatter.string(from: now)
        var target = folder + "/Settings \(stamp).json", number = 1
        while FileManager.default.fileExists(atPath: target) {
            number += 1
            target = folder + "/Settings \(stamp) (\(number)).json"
        }
        save(to: target)
        guard FileManager.default.fileExists(atPath: target) else { throw CocoaError(.fileWriteUnknown) }
        return target
    }

    /// The newest settings backup, or nil.
    public static func newestBackup(folder: String = backupsFolder) -> String? {
        let names = ((try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []).filter { $0.hasPrefix("Settings ") && $0.hasSuffix(".json") }
        let paths = names.map { folder + "/" + $0 }
        return paths.max { (modified($0) ?? .distantPast) < (modified($1) ?? .distantPast) }
    }

    static func modified(_ path: String) -> Date? {
        (try? FileManager.default.attributesOfItem(atPath: path))?[.modificationDate] as? Date
    }

    /// Reset All Settings: everything back to its default, keeping the supporter code and the cleaning history. The
    /// support reminder's start count starts again (Ted, 0.8.2); AppModel turns the reminder off again for Supporters.
    public func reset() -> AppSettings {
        var fresh = AppSettings()
        fresh.supporterCode = supporterCode
        fresh.cleanerHistory = cleanerHistory
        fresh.lastVersionRun = lastVersionRun
        // Where kits go and the automatic kit stay (as Windows): a reset mustn't silently stop the person's direct backup.
        fresh.moveKitFolder = moveKitFolder
        fresh.moveKitEvery = moveKitEvery
        fresh.moveKitLast = moveKitLast
        // Use Defaults never deletes or moves anything: Your Own Folders and where the data folder is stay.
        fresh.alsoClean = alsoClean
        fresh.neverClean = neverClean
        fresh.dataFolder = dataFolder
        // The person's own game lists stay too (as Windows' Reset).
        fresh.gameModeAlways = gameModeAlways
        fresh.gameModeNever = gameModeNever
        // Your own accent colors are kept too (as Windows' Use Defaults).
        fresh.customAccents = customAccents
        // Kodiak Lock stays, so Use Defaults can't be used to get round it.
        fresh.lockOn = lockOn
        fresh.lockHash = lockHash
        fresh.lockTools = lockTools
        fresh.lockRelock = lockRelock
        fresh.lockUseTouchID = lockUseTouchID
        return fresh
    }

    /// Hands the settings the Cleaner and the data folders read to KodiakCore (at start, after each change and in headless runs).
    public func applyToCore() {
        CookieKeep.sites = cookiesToKeep
        OwnFolders.alsoClean = alsoClean
        OwnFolders.neverClean = neverClean
        KeepRecent.days = KeepRecent.normalize(keepRecentDays)
        KeepRecent.keepTrash = keepRecentTrashFiles
        Paths.dataOverride = Paths.usableDataFolder(dataFolder)
    }

    /// A tool's remembered choice, or the fallback.
    public func choice(_ key: String, _ fallback: String) -> String { toolChoices[key] ?? fallback }
    public func choice(_ key: String, _ fallback: Int) -> Int { toolChoices[key].flatMap { Int($0) } ?? fallback }
    public func choice(_ key: String, _ fallback: Bool) -> Bool { toolChoices[key].map { $0 == "true" } ?? fallback }

    /// A list's remembered sort, while Remember How Lists Are Sorted is on.
    public func sort(_ key: String, _ fallback: String) -> String { rememberSorts ? (sorts[key] ?? fallback) : fallback }
}
