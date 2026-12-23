import AppKit
import KodiakCore
import SwiftUI

/// `KodiakCleaner --screenshots <folder>` draws every page in every color scheme, light and dark, to PNG files, so the
/// look can be checked on a Mac without anyone clicking through it. Development builds only use it for testing.
@MainActor
enum Screenshots {
    static let size = NSSize(width: 1180, height: 760)

    static func run(to folder: String) async {
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let model = AppModel.shared
        let saved = model.settings
        model.sheet = nil
        model.dialog = nil
        model.settings.preview = "supporter"   // Classic, Glacier and Lagoon, through the Developer page's plan preview
        model.settings.previewName = "Jane Doe"
        model.settings.selected = nil
        model.resortTicked()
        // Real findings for the Cleaner screenshots, and the Triggers list.
        let running = AppModel.runningPrograms()
        for target in model.targets where model.selected.contains(target.id) {
            model.findings[target.id] = Cleaner.find(target, keepRecent: true, running: running)
        }
        let found = model.findings.values.reduce(Int64(0)) { $0 + $1.size }
        model.summary = "Found \(formatBytes(found)) in \(model.findings.values.reduce(0) { $0 + $1.count }) files."
        model.triggers = Triggers.list(includeSystem: true, includeApple: false)
        model.triggersLoaded = true
        // Drive Wiper: this Mac's own volumes for Free Space Only, and a sample external drive list for Entire Drive
        // (nothing is erased; the sample drives aren't real).
        let wiper = WiperModel.shared
        wiper.show(volumes: WipeDisks.volumes(), disks: Screenshots.sampleDisks, problem: nil)
        wiper.loaded = true
        // The file tools, run on the build's own folder (small and the same every time).
        let here = FileManager.default.currentDirectoryPath
        LargeFilesState.shared.folder = here
        LargeFilesState.shared.files = FileTools.findLargeFiles(here, minSize: 100_000)
        LargeFilesState.shared.ticked = Set(LargeFilesState.shared.files.prefix(2).map(\.path))
        DuplicatesState.shared.folder = here
        DuplicatesState.shared.groups = FileTools.findDuplicates(here, minSize: 1)
        DuplicatesState.shared.ticked = Set(FileTools.keepOriginal(DuplicatesState.shared.groups))
        EmptyFoldersState.shared.folder = here
        EmptyFoldersState.shared.folders = FileTools.findEmptyFolders(here)
        DiskState.shared.folder = here
        DiskState.shared.report = FileTools.analyzeDisk(here)
        let hashState = HashState.shared
        for name in ["version.json", "README.md", "CHANGELOG.md"] {
            let path = here + "/" + name
            if let hashes = HashChecker.compute(path) {
                hashState.rows.append(HashState.Row(path: path, size: hashes.size, hashes: hashes))
            }
        }
        if let first = hashState.rows.first?.hashes {
            hashState.expectedText = "\(first.hashes["sha256"] ?? "")  version.json\n\(String(repeating: "0", count: 64))  README.md"
            hashState.listFolder = here
        }
        // Mass Rename: a few sample pictures in a throwaway folder, previewed (never renamed).
        let trip = NSTemporaryDirectory() + "Kodiak Trip"
        try? FileManager.default.createDirectory(atPath: trip, withIntermediateDirectories: true)
        for name in ["IMG_0412.JPG", "IMG_0413.JPG", "IMG_0414.JPG", "img 0415 (copy).jpg", "DSC_9001.JPG"] {
            FileManager.default.createFile(atPath: trip + "/" + name, contents: Data(name.utf8))
        }
        let rename = MassRenameState.shared
        let sample = MassRename.collect(trip, deep: false, patterns: [])
        rename.folder = trip
        rename.existing = sample.existing
        rename.files = sample.files
        rename.status = "5 files loaded. Untick any to leave them as they are."
        var rules = MassRename.Rules()
        rules.pattern = "Lake Trip {num:3}"
        rules.extensionRule = "lower"
        rename.rules = rules
        TaskManagerState.shared.list = Processes.snapshot()
        TaskManagerState.shared.memory = Processes.memoryTotals()
        TaskManagerState.shared.mineOnly = false
        TaskManagerState.shared.paused = true   // the capture holds still
        // Resource Watch: ten sample hours, written to the build machine's own history folder (screenshots only run in CI).
        let hourNow = Int(Date().timeIntervalSince1970 / 3600)
        var watchRows: [ResourceWatch.Row] = []
        let watchSample: [(String, String, Double, Double, Int64)] = [
            ("/Applications/Safari.app", "Safari", 420, 62, 2_400_000_000), ("/System/Library/CoreServices/WindowServer", "WindowServer", 190, 35, 610_000_000),
            ("/Applications/Xcode.app", "Xcode", 150, 48, 1_300_000_000), ("/Applications/Music.app", "Music", 60, 22, 240_000_000),
            ("/usr/libexec/mds", "mds", 30, 15, 90_000_000)]
        for back in 0..<10 {
            for (path, name, cpu, peak, memory) in watchSample {
                watchRows.append(.init(hour: hourNow - back, program: path, name: name, cpuSeconds: cpu, cpuPeak: peak, memoryPeak: memory, samples: 700))
            }
            watchRows.append(.init(hour: hourNow - back, program: ResourceWatch.total, name: "All Programs", cpuSeconds: 900, cpuPeak: 71, memoryPeak: 6_100_000_000, samples: 700))
        }
        ResourceWatch.writeRows(watchRows)
        ResourceWatchState.shared.found = ResourceWatch.summarize(86400)
        ResourceWatchState.shared.loaded = true
        UpdateHistoryState.shared.entries = UpdateHistory.read()
        UpdateHistoryState.shared.loaded = true
        FontsState.shared.fonts = Fonts.sorted(Fonts.scan(includeSystem: true).prefix(60).map(FontsState.named))
        FontsState.shared.loaded = true
        HostsFileState.shared.text = "127.0.0.1\tlocalhost\n255.255.255.255\tbroadcasthost\n::1\tlocalhost\n\n# Blocked\n0.0.0.0 ads.example.com tracker.example.com # ad servers\n0.0.0.0 telemetry.example.net\n# 0.0.0.0 news.example.org # off for now\n192.168.1.20\tnas.local # file server\n"
        HostsFileState.shared.entries = HostsFile.parse(HostsFileState.shared.text)
        HostsFileState.shared.loaded = true
        ProgramsState.shared.apps = Programs.scan()
        ProgramsState.shared.loaded = true
        for app in ProgramsState.shared.apps.prefix(12) { ProgramsState.shared.sizes[app.path] = Programs.size(app.path) }
        model.checkupResults = AppModel.checkup(history: model.settings.cleanerHistory)
        DriveHealthState.shared.checked = sampleDriveHealth()
        DriveHealthState.shared.loaded = true
        DriveHealthState.shared.status = "Sample: a hard drive whose replaced sectors keep growing, and this Mac's own drives."
        model.checkupAt = Date()

        // Service Options (Windows 0.9.54): a sample launch agent, running, with Disabled picked. First, so the
        // 4-minute screenshot limit on CI never cuts it off.
        let options = ServiceOptionsState.shared
        options.items = [Triggers.sampleAgent(kind: .globalAgent, label: "com.example.updater", name: "Example Updater",
                                              path: "/Library/LaunchAgents/com.example.updater.plist")]
        options.states = [options.items[0].id: .running(pid: 812)]
        options.wanted = false
        await capture(ServiceOptionsView(), dark: false, to: "\(folder)/service-options.png", model: model, fit: true)
        options.items = []
        options.wanted = nil
        let pages: [(String, Page, SettingsPage?)] = [
            // Audit 2026-12-16 pages first, before the screenshot time limit.
            ("startup", .startup, nil), ("shredder", .shredder, nil), ("drivehealth", .drivehealth, nil), ("programupdates", .programupdates, nil),
            // Settings tidy (0.8.28): its pages next.
            ("settings-general", .settings, .general), ("settings-cleaning", .settings, .cleaning),
            ("settings-tools", .settings, .tools), ("settings-application", .settings, .application),
            ("home", .home, nil), ("checkup", .checkup, nil), ("boottimer", .boottimer, nil), ("crashwake", .crashwake, nil), ("troubleshoot", .troubleshoot, nil), ("shredder", .shredder, nil), ("movepc", .movepc, nil), ("network", .network, nil), ("settings-undo", .settings, .undo), ("sysinfo", .sysinfo, nil),
            ("disk", .disk, nil), ("drivehealth", .drivehealth, nil), ("duplicates", .duplicates, nil), ("empty", .empty, nil), ("fonts", .fonts, nil), ("hash", .hash, nil), ("hosts", .hosts, nil), ("integrity", .integrity, nil), ("privacyswitches", .privacyswitches, nil), ("rightclick", .rightclick, nil), ("programupdates", .programupdates, nil), ("virtualdrives", .virtualdrives, nil), ("usbwriter", .usbwriter, nil), ("archives", .archives, nil), ("programs", .programs, nil), ("large", .large, nil), ("cleaner", .cleaner, nil), ("schedule", .schedule, nil), ("extensions", .extensions, nil), ("rename", .rename, nil), ("taskmanager", .taskmanager, nil), ("resources", .resources, nil), ("updatehistory", .updatehistory, nil), ("triggers", .triggers, nil), ("wiper", .wiper, nil), ("about", .about, nil),
            ("settings-appearance", .settings, .appearance),
            ("settings-supporter", .settings, .supporter), ("settings-feedback", .settings, .feedback),
            ("settings-changelog", .settings, .changelog), ("settings-developer", .settings, .developer),
        ]
        for scheme in Themes.schemeOrder {
            model.settings.scheme = scheme
            for dark in [false, true] {
                let suffix = "\(scheme)-\(dark ? "dark" : "light")"
                for (name, page, settingsPage) in pages {
                    if scheme != "honey" && !["cleaner", "settings-appearance", "triggers"].contains(name) { continue }
                    model.page = page
                    if let settingsPage { model.settingsPage = settingsPage }
                    await capture(MainLayout(), dark: dark, to: "\(folder)/\(name)-\(suffix).png", model: model)
                }
                await capture(BetaNoticeView(), dark: dark, to: "\(folder)/beta-notice-\(suffix).png", model: model, fit: true)
                await capture(DonationView(), dark: dark, to: "\(folder)/donation-\(suffix).png", model: model, fit: true)
                await capture(DialogView(request: DialogRequest(title: "Clean Now?", message: "Kodiak Cleaner will remove 1,204 files (812 MB) from 9 items. Files it removes can't be brought back.", confirm: "Clean", danger: true)),
                              dark: dark, to: "\(folder)/dialog-\(suffix).png", model: model, fit: true)
            }
        }
        // Drive Wiper's Entire Drive mode, with a flash drive ticked and its recommended format, then the format changed.
        model.settings.scheme = "honey"
        model.page = .wiper
        wiper.mode = "entire"
        wiper.paint(["disk4"], true)
        // One click (Windows 0.9.42 one-click audit): Simple's Erase a Drive to Give Away, then Advanced for the rest.
        wiper.simple = true
        await capture(MainLayout(), dark: false, to: "\(folder)/wiper-entire-simple.png", model: model, tall: true)
        wiper.simple = false
        for dark in [false, true] {
            await capture(MainLayout(), dark: dark, to: "\(folder)/wiper-entire-honey-\(dark ? "dark" : "light").png", model: model, tall: true)
        }
        wiper.fileSystem = .apfs
        wiper.gpt = true
        await capture(MainLayout(), dark: false, to: "\(folder)/wiper-entire-changed.png", model: model, tall: true)
        wiper.leaveUninitialized = true
        await capture(MainLayout(), dark: false, to: "\(folder)/wiper-entire-uninitialized.png", model: model, tall: true)
        await capture(TypedCheckView(check: TypedCheck(title: "Check 2 of 3: Confirm the Drive", message: "1 of 1 drives\n\nSanDisk Ultra (disk4)\n30.8 GB, Flash Drive, STICK\nSecure wipe: DoD 3 Passes\n\nAll data on this drive will be deleted and can't be recovered. Type its disk identifier (disk4) to confirm this is the right drive:", expected: "disk4", confirm: "Confirm") {}),
                      dark: false, to: "\(folder)/wiper-check.png", model: model, fit: true)
        wiper.leaveUninitialized = false
        wiper.selectAll(false)
        wiper.mode = "free"
        wiper.simple = true
        // Task Manager tiles and Is This Normal? (Windows 0.9.53): Processor on, then a sample pop-up.
        let tasks = TaskManagerState.shared
        tasks.refresh()
        try? await Task.sleep(nanoseconds: 2_500_000_000)
        tasks.refresh()
        try? await Task.sleep(nanoseconds: 1_500_000_000)
        model.page = .taskmanager
        tasks.tile = "cpu"
        await capture(MainLayout(), dark: false, to: "\(folder)/taskmanager-processor.png", model: model)
        tasks.tile = "memory"
        await capture(MainLayout(), dark: false, to: "\(folder)/taskmanager-memory.png", model: model)
        tasks.tile = nil
        let gb = 1_073_741_824.0
        UnusualUseWatch.shared.found = [
            ResourceTrends.Trend(program: "/Library/Application Support/Vendor/gpu-helper", name: "gpu-helper",
                                 changes: [.init(metric: .writes, recent: 30 * gb, usual: 200 * 1_048_576)]),
            ResourceTrends.Trend(program: "/Applications/Indexer.app", name: "Indexer",
                                 changes: [.init(metric: .cpu, recent: 56, usual: 55, steady: true)]),
            ResourceTrends.Trend(program: "/Applications/Photo Studio.app", name: "Photo Studio",
                                 changes: [.init(metric: .memory, recent: 5 * gb, usual: 2 * gb)], isNew: true),
        ]
        await capture(UnusualUseView(), dark: false, to: "\(folder)/is-this-normal.png", model: model, fit: true)
        UnusualUseWatch.shared.found = []
        // Archives editor (as Windows): a sample ZIP made with bsdtar, the Edit group open and one row picked.
        let sampleFolder = NSTemporaryDirectory() + "kc-archive-sample"
        try? FileManager.default.removeItem(atPath: sampleFolder)
        for (rel, size) in [("Photos/Beach.jpg", 240_000), ("Photos/Mountains.jpg", 310_000), ("Photos/2025/Party.png", 120_000),
                            ("Documents/Budget.numbers", 42_000), ("Documents/Letter.pages", 18_000), ("Documents/Notes/Ideas.txt", 3_000),
                            ("Music/Theme.m4a", 900_000), ("README.txt", 2_400), ("setup.sh", 5_100), ("logo.svg", 7_800)] {
            let path = sampleFolder + "/in/" + rel
            try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
            FileManager.default.createFile(atPath: path, contents: Data(String(repeating: rel, count: size / rel.count + 1).utf8.prefix(size)))
        }
        Run.program(Archives.bsdtar, ["--format", "zip", "-cf", sampleFolder + "/Project Backup.zip", "-C", sampleFolder + "/in", "Documents", "Music", "Photos", "README.txt", "logo.svg", "setup.sh"])
        let archives = ArchivesState.shared
        model.page = .archives
        await capture(MainLayout(), dark: false, to: "\(folder)/archives-empty.png", model: model)
        if let session = try? ArchiveSession(open: sampleFolder + "/Project Backup.zip") {
            archives.session = session
            archives.openGroup = "edit"
            archives.selection = ["README.txt"]
            archives.changed()
            await capture(MainLayout(), dark: false, to: "\(folder)/archives-editor.png", model: model)
            archives.go("Photos")
            await capture(MainLayout(), dark: true, to: "\(folder)/archives-folder-dark.png", model: model)
            archives.session = nil
            archives.openGroup = "file"
        }
        // Integrity Check cards (as Windows), with sample results.
        let integrity = IntegrityCheckState.shared
        integrity.found = [IntegrityCheck.Finding(name: "Zed", kind: "App", status: .problem, detail: "A sealed resource is missing or invalid.", path: "/Applications/Zed.app"),
                           IntegrityCheck.Finding(name: "Safari", kind: "App", status: .ok, detail: "Matches its developer's signature.", path: "/Applications/Safari.app")]
        integrity.errors = [IntegrityCheck.DiskError(device: "disk4s1", meaning: "A read or write failed. Once is often a loose cable; again and again means the drive is failing.", times: 14, lastSeen: "2026-12-05 22:41")]
        var ssd = DriveHealth.Snapshot(device: "/dev/disk0")
        ssd.model = "APPLE SSD AP1024Z"; ssd.kind = "NVMe SSD"; ssd.size = 1_000_555_581_440; ssd.outlook = .good
        integrity.drives = [ssd]
        integrity.results = ["apps": (.problems, "1 app no longer matches its developer's signature.", "Last checked 2026-12-06 21:30."),
                             "history": (.problems, "14 errors on 1 device in the last 30 days.", "Last checked 2026-12-06 21:30."),
                             "filesystem": (.noProblems, "The startup disk's file system is sound.", "Last checked 2026-12-06 21:30."),
                             "health": (.noProblems, "1 drive checked; none needs replacing.", "Last checked 2026-12-06 21:30."),
                             "protection": (.noProblems, "System Integrity Protection and the Sealed System Volume are on.", "Last checked 2026-12-06 21:30.")]
        integrity.status = "Problems found in Apps, Drive Error History. Report saved."
        model.page = .integrity
        await capture(MainLayout(), dark: false, to: "\(folder)/integrity-cards.png", model: model, tall: true)
        // Tools That Are Due: the pop-up with both tools due.
        model.dueList = [DueTools.DueNow(tool: DueTools.all[0], lastRun: nil, days: 14),
                         DueTools.DueNow(tool: DueTools.all[1], lastRun: Date().addingTimeInterval(-47 * 86400), days: 30)]
        await capture(DueToolsView(), dark: false, to: "\(folder)/tools-due.png", model: model, fit: true)
        // Keep List and its review, with keepSample launch agents.
        let keepState = KeepListState.shared
        let keepSample = [("com.example.chathelper", "Chat Helper", true), ("com.example.cloudsync", "Cloud Sync", true),
                      ("com.example.printerhelper", "Printer Helper", false), ("com.example.updater", "Updater", true)]
            .map { KeepList.Candidate(kind: "userAgent", key: $0.0, name: $0.1, program: "/Applications/\($0.1).app", on: $0.2, isSystem: false) }
        keepState.sample = keepSample
        var keep = KeepList()
        keep.keep(keepSample[1], true, now: Date())
        keep.noteTurnedOff(keepSample[2], why: KeepList.whyNotKept, now: Date().addingTimeInterval(-8 * 86400))
        keep.noteTurnedOff(keepSample[0], why: KeepList.whyNotKept, now: Date().addingTimeInterval(-3 * 86400))
        keep.observe([keepSample[0]], now: Date())
        keepState.keep = keep
        keepState.loaded = true
        await capture(KeepListView(), dark: false, to: "\(folder)/keep-list.png", model: model, fit: true)
        keepState.review = keep.toReview(now: Date())
        await capture(KeepReviewView(), dark: false, to: "\(folder)/keep-review.png", model: model, fit: true)
        keepState.sample = nil
        keepState.keep = KeepList.load()
        model.page = .duplicates
        DuplicatesState.shared.simple = false
        await capture(MainLayout(), dark: false, to: "\(folder)/duplicates-advanced.png", model: model)
        DuplicatesState.shared.simple = true
        model.page = .rename
        MassRenameState.shared.usePreset("tidy")
        await capture(MainLayout(), dark: false, to: "\(folder)/rename-simple-tidy.png", model: model)
        MassRenameState.shared.simple = false
        await capture(MainLayout(), dark: false, to: "\(folder)/rename-advanced.png", model: model)
        MassRenameState.shared.simple = true
        MassRenameState.shared.usePreset("number")
        // Drive Health's Advanced view with the sample hard drive picked.
        model.page = .drivehealth
        model.settings.driveHealthAdvanced = true
        DriveHealthState.shared.selected = DriveHealthState.shared.drives.first?.key
        await capture(MainLayout(), dark: false, to: "\(folder)/drivehealth-advanced.png", model: model, tall: true)
        model.settings.driveHealthAdvanced = false
        // Parity with Windows 0.9.42 (2026-12-06): Find a Tool, a hidden tool's notice, no headings, Text Size 150%, Clean Everything.
        model.settings.scheme = "honey"
        model.page = .cleaner
        model.toolSearch = "erase"
        await capture(MainLayout(), dark: false, to: "\(folder)/find-a-tool.png", model: model)
        model.toolSearch = ""
        model.settings.strongDangerWarnings = true
        model.showAdvanced = true
        model.page = .cleaner
        await capture(MainLayout(), dark: false, to: "\(folder)/strong-danger-cleaner.png", model: model)
        model.page = .settings
        model.settingsPage = .appearance
        await capture(MainLayout(), dark: false, to: "\(folder)/strong-danger-setting.png", model: model, tall: true)
        model.settings.strongDangerWarnings = false
        model.showAdvanced = false
        model.page = .cleaner
        model.settings.hiddenTools = ["fonts"]
        model.notice = "Fonts is hidden from the sidebar. Turn it back on in Settings > Tools."
        await capture(MainLayout(), dark: false, to: "\(folder)/hidden-tool.png", model: model)
        model.notice = LowSpace.message(name: "Macintosh HD", free: 8_200_000_000, total: 494_380_000_000)
        model.settings.hiddenTools = []
        model.settings.groupTools = false
        await capture(MainLayout(), dark: true, to: "\(folder)/low-space-ungrouped.png", model: model)
        model.notice = nil
        model.settings.groupTools = true
        model.settings.textSize = 150
        model.page = .settings
        model.settingsPage = .appearance
        await capture(MainLayout(), dark: false, to: "\(folder)/text-size-150.png", model: model)
        model.settingsPage = .general
        await capture(MainLayout(), dark: false, to: "\(folder)/settings-general-150.png", model: model)
        model.settings.textSize = 100
        await capture(CleanEverythingView(), dark: false, to: "\(folder)/clean-everything.png", model: model, fit: true)
        await capture(CleanEverythingView(), dark: true, to: "\(folder)/clean-everything-dark.png", model: model, fit: true)
        // Accent colors on Honey light.
        model.settings.scheme = "honey"
        model.page = .settings
        model.settingsPage = .appearance
        for accent in ["Teal", "Purple", Themes.systemAccent] {
            model.settings.accent = accent
            await capture(MainLayout(), dark: false, to: "\(folder)/accent-\(accent.lowercased()).png", model: model)
        }
        // A Free copy: Classic, Glacier and Lagoon locked.
        model.settings.accent = ""
        model.settings.preview = "free"
        await capture(MainLayout(), dark: false, to: "\(folder)/settings-appearance-free.png", model: model)
        // The support banner (every 10th start) and the pop-up as a Free copy sees it before 10 starts.
        model.page = .home
        model.showDonationBanner = true
        await capture(MainLayout(), dark: false, to: "\(folder)/donation-banner.png", model: model)
        model.showDonationBanner = false
        model.settings.launchCount = 3
        await capture(DonationView(), dark: false, to: "\(folder)/donation-free.png", model: model, fit: true)
        model.settings = saved
    }

    /// Sample external drives for the Entire Drive screenshots, beside a refused internal disk.
    static let sampleDisks: [WipeDisk] = [
        WipeDisk(id: "disk0", mediaName: "APPLE SSD AP0512Z", size: 500_277_790_720, kind: .ssd, isInternal: true, isRemovable: false,
                 bus: "Apple Fabric", reason: "macOS starts from this disk."),
        WipeDisk(id: "disk4", mediaName: "SanDisk Ultra", size: 30_765_219_840, kind: .flashDrive, isInternal: false, isRemovable: true,
                 bus: "USB", volumes: ["STICK"]),
        WipeDisk(id: "disk6", mediaName: "Samsung T7", size: 1_000_204_886_016, kind: .ssd, isInternal: false, isRemovable: true,
                 bus: "USB", volumes: ["Backup"]),
        WipeDisk(id: "disk7", mediaName: "WD Elements", size: 4_000_787_030_016, kind: .hardDrive, isInternal: false, isRemovable: true,
                 bus: "USB", volumes: ["Archive"]),
    ]

    static func capture<V: View>(_ view: V, dark: Bool, to path: String, model: AppModel, fit: Bool = false, tall: Bool = false) async {
        model.forcedDark = dark
        let root = Themed { view }
            .environmentObject(model)
            .environment(\.colorScheme, dark ? .dark : .light)
        let height = tall ? 1500 : size.height
        let hosting = NSHostingView(rootView: AnyView(fit ? AnyView(root.fixedSize()) : AnyView(root.frame(width: size.width, height: height))))
        hosting.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
        let frame = NSRect(origin: .zero, size: fit ? hosting.fittingSize : NSSize(width: size.width, height: height))
        hosting.frame = frame
        let window = NSWindow(contentRect: frame, styleMask: [.borderless], backing: .buffered, defer: false)
        window.appearance = hosting.appearance
        window.contentView = hosting
        window.setFrameOrigin(NSPoint(x: 40, y: 40))
        window.orderFrontRegardless()
        hosting.layoutSubtreeIfNeeded()
        try? await Task.sleep(nanoseconds: 600_000_000)
        hosting.layoutSubtreeIfNeeded()
        hosting.display()
        if let rep = hosting.bitmapImageRepForCachingDisplay(in: hosting.bounds) {
            hosting.cacheDisplay(in: hosting.bounds, to: rep)
            if let data = rep.representation(using: .png, properties: [:]) {
                try? data.write(to: URL(fileURLWithPath: path))
                print("Saved \(path)")
            }
        }
        window.orderOut(nil)
        model.forcedDark = nil
    }

    /// A sample hard drive with 10 checks over 36 days (replaced sectors growing), logged in a throwaway folder, plus
    /// whatever this Mac's own drives share.
    static func sampleDriveHealth() -> [(DriveHealth.Snapshot, [DriveHealth.Snapshot])] {
        let root = NSTemporaryDirectory() + "kodiak-shots-drive-health"
        try? FileManager.default.removeItem(atPath: root)
        var last: [(DriveHealth.Snapshot, [DriveHealth.Snapshot])] = []
        for day in stride(from: 0, to: 40, by: 4) {
            let data: [String: Any] = [
                "device": ["name": "/dev/disk4", "protocol": "ATA"], "model_name": "WDC WD40EFRX", "serial_number": "WD-SAMPLE",
                "firmware_version": "82.00A82", "user_capacity": ["bytes": 4000787030016], "rotation_rate": 5400,
                "smart_status": ["passed": true], "power_on_time": ["hours": 49000 + day * 8], "power_cycle_count": 120,
                "temperature": ["current": 38],
                "ata_smart_attributes": ["table": [
                    ["id": 5, "value": 200, "worst": 200, "thresh": 140, "flags": ["prefailure": true], "raw": ["value": 2 + day / 2]],
                    ["id": 9, "value": 30, "worst": 30, "thresh": 0, "flags": ["prefailure": false], "raw": ["value": 49000 + day * 8]],
                    ["id": 197, "value": 200, "worst": 200, "thresh": 0, "flags": ["prefailure": false], "raw": ["value": 2]],
                    ["id": 199, "value": 200, "worst": 200, "thresh": 0, "flags": ["prefailure": false], "raw": ["value": 0]],
                ]],
                "ata_smart_self_test_log": ["standard": ["table": [
                    ["type": ["string": "Extended offline"], "status": ["value": 121, "passed": false], "lifetime_hours": 49000, "lba": 12345]]]],
            ]
            last = DriveHealth.check([DriveHealth.fromSmartctl(data)], root: root, when: Date().addingTimeInterval(Double(day - 40) * 86400))
        }
        return last + DriveHealth.check(DriveHealth.read(), root: root)
    }
}
