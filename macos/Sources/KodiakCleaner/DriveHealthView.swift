import AppKit
import KodiakCore
import SwiftUI
import UserNotifications

/// Drive Health (as the Windows and Linux editions, Ted 2026-12-06): Scan Now, Deep Scan, Simple and Advanced
/// views and quick scans by themselves. Logic in KodiakCore/DriveHealth.swift and DriveHealthCommand.swift.
@MainActor
final class DriveHealthState: ObservableObject {
    static let shared = DriveHealthState()
    typealias Checked = (DriveHealth.Snapshot, [DriveHealth.Snapshot])
    @Published var checked: [Checked] = []
    @Published var selected: String?
    @Published var busy = false
    @Published var status = "" { didSet { if status != oldValue { Announcer.say(status) } } }  // read aloud (WCAG 4.1.3)
    @Published var deepDisk = ""
    @Published var deepProgress: DriveHealth.SurfaceResult?
    @Published var compareWith = ""
    /// Speed Test (audit 2026-12-16, as Windows and Linux): the newest result per drive key, and the running test's progress.
    @Published var speedResults: [String: String] = [:]
    @Published var speedRunning = false
    @Published var speedFraction: Double?
    var loaded = false
    private(set) var deepFolder: String?
    /// The drive the running Deep Scan reads, for Pause and Resume Later.
    private var deepDrive: DriveHealth.Snapshot?
    private var timer: Timer?

    var drives: [DriveHealth.Snapshot] { checked.map(\.0).sorted { $0.outlook != $1.outlook ? $0.outlook > $1.outlook : $0.name < $1.name } }
    var current: Checked? { checked.first { $0.0.key == selected } ?? checked.first }
    var scannable: [DriveHealth.Snapshot] {
        checked.map(\.0).filter { DriveHealthCommand.disk($0.device) != nil }.sorted { $0.name < $1.name }
    }

    func appear() {
        guard !loaded else { return }
        loaded = true
        let last = DriveHealth.lastChecks()
        if !last.isEmpty {
            checked = last
            status = "Last checked \(DriveHealth.shown(last.map(\.0.when).max() ?? "")). Press Scan Now to check again."
        } else {
            // Opening a tool doesn't scan; only its button does (Ted, 2026-12-23 22:43Z, as Windows).
            status = "Press Scan Now to check every drive."
        }
    }

    func scan() {
        guard !busy else { return }
        busy = true
        status = "Reading each drive's health…"
        Task.detached(priority: .userInitiated) {
            let found = DriveHealth.check(DriveHealth.read())
            await MainActor.run { DriveHealthState.shared.scanned(found) }
        }
    }

    private func scanned(_ found: [Checked]) {
        busy = false
        if !found.isEmpty { DueTools.record("drivehealth") }
        var merged = checked.filter { old in !found.contains { $0.0.key == old.0.key } }
        merged += found
        checked = merged
        if deepDisk.isEmpty || !scannable.contains(where: { $0.device == "/dev/" + deepDisk }) {
            deepDisk = DriveHealthCommand.disk(scannable.first?.device) ?? ""
        }
        let notice = DriveHealth.notice(found)
        status = found.isEmpty ? "No drives shared anything." : notice ?? "Every drive that shared its health looks fine."
        if DriveHealth.smartctl == nil {
            status += " Install smartctl (brew install smartmontools) for every value, self-tests and the failure forecast."
        }
    }

    // MARK: Deep Scan

    func askDeep() {
        guard let s = scannable.first(where: { $0.device == "/dev/" + deepDisk }) else {
            AppModel.shared.tell("Scan First", "Press Scan Now first, then choose the drive to scan deeply.")
            return
        }
        AppModel.shared.ask(DialogRequest(
            title: "Deep Scan This Drive?",
            message: "Kodiak Cleaner reads every sector of \(s.name) (\(s.device), \(s.size > 0 ? DriveHealth.sizeText(s.size) : "size unknown")) to find places that can't be read. Nothing is written. macOS asks for an administrator password first. It can take an hour or more on a big drive; you can keep working, and Stop ends it at any time.",
            confirm: "Start Deep Scan") { DriveHealthState.shared.startDeep(s) })
    }

    private func startDeep(_ s: DriveHealth.Snapshot) {
        guard let disk = DriveHealthCommand.disk(s.device), let exe = Bundle.main.executablePath else { return }
        var template = Array((NSTemporaryDirectory() + "kodiak-drive-health-XXXXXX").utf8CString)
        guard let made = mkdtemp(&template) else { return }
        let folder = String(cString: made)
        deepFolder = folder
        deepDrive = s
        busy = true
        deepProgress = DriveHealth.SurfaceResult()
        status = "Deep Scan of \(s.name): waiting for the administrator password…"
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { _ in
            Task { @MainActor in DriveHealthState.shared.poll(s) }
        }
        let script = DiskEraser.appleScript([exe, "--drive-surface", disk, folder].map(DiskEraser.shellQuote).joined(separator: " "))
        Task.detached(priority: .userInitiated) {
            let r = Run.program("/usr/bin/osascript", ["-e", script], timeout: 7 * 86400)
            await MainActor.run { DriveHealthState.shared.deepEnded(s, code: r.code, error: r.error) }
        }
    }

    private func poll(_ s: DriveHealth.Snapshot) {
        guard let folder = deepFolder, let p = DriveSurface.readProgress(folder) else { return }
        deepProgress = p
        let percent = p.total > 0 ? Int(Double(p.read) / Double(p.total) * 100) : 0
        status = "Deep Scan of \(s.name): \(percent)% (\(DriveHealth.sizeText(p.read)) of \(DriveHealth.sizeText(p.total))), "
            + "\(p.unreadable.count) unreadable, \(p.slow.count) slow."
    }

    /// Pause and Resume Later (Ted 2026-12-16, as Windows and Linux): the drive, so the next start can scan it again. A Deep
    /// Scan starts over (it runs as root behind the password prompt, which has to be asked again anyway).
    func saveForLater() -> PausedTask? {
        guard let s = deepDrive, let disk = DriveHealthCommand.disk(s.device) else { return nil }
        let p = deepProgress
        let progress = p.map { $0.total > 0 ? "\(Int(Double($0.read) / Double($0.total) * 100))% read" : "" } ?? ""
        return PausedTask(page: "drivehealth", title: "Deep Scan", picksUp: false, progress: progress,
                          data: ["disk": disk, "name": s.name])
    }

    /// Opens the drive list and asks for the Deep Scan of the saved drive again (macOS asks for the password then).
    func resume(_ task: PausedTask) {
        guard !busy, let disk = task.get("disk") else { return }
        func ask(_ tries: Int) {
            if let s = scannable.first(where: { DriveHealthCommand.disk($0.device) == disk }) {
                deepDisk = disk
                startDeep(s)
            } else if tries < 60 {
                if !loaded { appear() }
                DispatchQueue.main.asyncAfter(deadline: .now() + 1) { ask(tries + 1) }
            } else {
                status = "The drive \(task.get("name") ?? disk) wasn't found, so its Deep Scan didn't start again."
            }
        }
        ask(0)
    }

    func stopDeep() {
        guard let folder = deepFolder else { return }
        FileManager.default.createFile(atPath: folder + "/stop", contents: Data())
        status = "Stopping the Deep Scan…"
    }

    private func deepEnded(_ s: DriveHealth.Snapshot, code: Int32, error: String) {
        timer?.invalidate()
        timer = nil
        busy = false
        let result = deepFolder.flatMap(DriveSurface.readProgress)
        if let folder = deepFolder { try? FileManager.default.removeItem(atPath: folder) }
        deepFolder = nil
        deepDrive = nil
        deepProgress = nil
        guard let result, result.done || result.stopped else {
            status = code != 0 && error.contains("-128") ? "Deep Scan cancelled." : "The Deep Scan couldn't run. " + error
            return
        }
        var fresh = checked.first { $0.0.key == s.key }?.0 ?? s
        fresh.prev = nil
        fresh.hash = nil
        DriveHealth.applySurface(&fresh, result)
        let found = DriveHealth.check([fresh])
        scanned(found)
        selected = s.key
        status = "Deep Scan of \(s.name): \(fresh.surface)."
    }

    // MARK: Self-tests, reports

    func selfTest(_ kind: String, _ s: DriveHealth.Snapshot) {
        guard let disk = DriveHealthCommand.disk(s.device) else { return }
        Task.detached {
            let (ok, message) = DriveHealthCommand.selfTest(kind, disk: disk)
            await MainActor.run {
                AppModel.shared.tell(ok ? "Self-Test" : "Self-Test Didn't Start",
                                     message + (ok && kind != "stop" ? " Press Scan Now later to see the result." : ""))
            }
        }
    }

    // MARK: Speed Test

    func speedTest(_ s: DriveHealth.Snapshot) {
        guard !busy else { return }
        busy = true
        speedRunning = true
        speedFraction = 0
        DriveHealthState.stopFlag = false
        status = "Finding a place on \(s.name) for the test file…"
        let key = s.key, name = s.name, device = s.device
        Task.detached(priority: .userInitiated) {
            func finish(_ text: String) async {
                await MainActor.run {
                    let st = DriveHealthState.shared
                    st.busy = false; st.speedRunning = false; st.speedFraction = nil
                    st.speedResults[key] = text
                    st.status = text
                }
            }
            guard let folder = DriveSpeed.place(for: device) else {
                await finish("This drive has no volume you can write to, so there's nowhere to put the test file."); return
            }
            let free = (try? URL(fileURLWithPath: folder).resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey]))?
                .volumeAvailableCapacityForImportantUsage ?? 0
            let size = DriveSpeed.size(forFree: free)
            guard size > 0 else { await finish("The drive is too full to test: the test needs at least 256 MB free."); return }
            await MainActor.run { DriveHealthState.shared.status = "Testing the speed of \(name) with a \(DriveHealth.sizeText(size)) file. It's deleted afterwards." }
            do {
                let r = try DriveSpeed.run(folder: folder, size: size, progress: { phase, f in
                    Task { @MainActor in
                        DriveHealthState.shared.speedFraction = f
                        DriveHealthState.shared.status = "Speed Test: \(phase) (\(Int(min(1, f) * 100))%)"
                    }
                }, stop: { DriveHealthState.stopFlag })
                let text = DriveSpeed.verdict(r) + " Small random reads: \(DriveSpeed.rate(r.random))."
                ActivityLog.log("Drive Health", "Speed Test of \(name): read \(DriveSpeed.rate(r.read)), write \(DriveSpeed.rate(r.write)), random \(DriveSpeed.rate(r.random))")
                _ = ToolReport.save("Drive Health", "Speed Test", DriveSpeed.reportLines(drive: "\(name) (\(device))", folder: folder, r))
                await finish(text)
            } catch is DriveSpeed.Stopped {
                await finish("Speed Test stopped.")
            } catch {
                await finish("The Speed Test couldn't run: \(error.localizedDescription)")
            }
        }
    }

    nonisolated(unsafe) static var stopFlag = false

    func stopSpeed() { DriveHealthState.stopFlag = true }

    /// Right-click on a drive (as the Windows edition 0.9.43): its report, its log, self-tests and the Deep Scan.
    func driveMenu(_ key: String) -> [(String, Bool, () -> Void)] {
        guard let pair = checked.first(where: { $0.0.key == key }) else { return [] }
        let s = pair.0
        let log = DriveHealth.logFile(s)
        let idle = !busy && !s.device.isEmpty
        let disk = DriveHealthCommand.disk(s.device)
        return [
            ("Save Report", true, { self.saveReport(pair) }),
            ("Open Drive Log", FileManager.default.fileExists(atPath: log), { NSWorkspace.shared.open(URL(fileURLWithPath: log)) }),
            ("Short Test", idle && DriveHealth.smartctl != nil, { self.selfTest("short", s) }),
            ("Extended Test", idle && DriveHealth.smartctl != nil, { self.selfTest("long", s) }),
            ("Deep Scan (Surface Test)", idle && disk != nil && scannable.contains { $0.key == s.key }, {
                if let disk { self.deepDisk = disk }
                self.askDeep()
            }),
            ("Speed Test", idle, { self.speedTest(s) }),
        ]
    }

    func saveReport(_ pair: Checked) {
        if let path = DriveHealth.saveReport(pair.0, history: pair.1) {
            NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)])
        } else {
            AppModel.shared.tell("Couldn't Save the Report", "The Reports folder couldn't be written.")
        }
    }

    static func open(_ folder: String) {
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        NSWorkspace.shared.open(URL(fileURLWithPath: folder))
    }
}

/// `--drive-health`, `--drive-self-test=` and `--drive-health-deep` from Terminal and the quick-scan launch agent;
/// `--drive-surface` is the root half of a Deep Scan.
enum DriveHealthHeadless {
    static func run(_ args: [String]) -> Int32 {
        if args.contains("--drive-surface") { return DriveHealthCommand.surface(args) }
        let silent = args.contains("--silent")
        func say(_ text: String) { if !silent { print(text) } }
        if let flag = args.first(where: { $0.hasPrefix("--drive-self-test") }) {
            let kind = flag.split(separator: "=", maxSplits: 1).dropFirst().first.map(String.init) ?? "short"
            guard let disk = DriveHealthCommand.disk(DriveHealthCommand.value(args, after: flag)) else {
                print("Name a whole disk, such as disk0 (diskutil list shows them)."); return 1
            }
            let (ok, message) = DriveHealthCommand.selfTest(kind, disk: disk)
            print(message)
            return ok ? 0 : 1
        }
        if args.contains("--drive-health-deep") {
            guard let disk = DriveHealthCommand.disk(DriveHealthCommand.value(args, after: "--drive-health-deep")),
                  let exe = Bundle.main.executablePath else { print("Name a whole disk, such as disk4."); return 1 }
            var template = Array((NSTemporaryDirectory() + "kodiak-drive-health-XXXXXX").utf8CString)
            guard let made = mkdtemp(&template) else { return 1 }
            let folder = String(cString: made)
            defer { try? FileManager.default.removeItem(atPath: folder) }
            say("Reading every sector of \(disk); nothing is written. macOS asks for an administrator password.")
            let script = DiskEraser.appleScript([exe, "--drive-surface", disk, folder].map(DiskEraser.shellQuote).joined(separator: " "))
            Run.program("/usr/bin/osascript", ["-e", script], timeout: 7 * 86400)
            guard let result = DriveSurface.readProgress(folder), result.done else { print("The Deep Scan couldn't run."); return 1 }
            guard var s = DriveHealth.read(only: disk).first else { print("\(disk) didn't share anything."); return 1 }
            DriveHealth.applySurface(&s, result)
            let checked = DriveHealth.check([s])
            DriveHealthCommand.lines(checked).forEach(say)
            return DriveHealthCommand.exitCode(checked)
        }
        let only = DriveHealthCommand.disk(DriveHealthCommand.value(args, after: "--drive-health"))
        let checked = DriveHealth.check(DriveHealth.read(only: only))
        if checked.isEmpty { say("No drive shared anything."); return 1 }
        DueTools.record("drivehealth")
        if args.contains("--report") { for pair in checked { if let p = DriveHealth.saveReport(pair.0, history: pair.1) { say("Report: " + p) } } }
        if args.contains("--json") { print(DriveHealthCommand.json(checked)) } else { DriveHealthCommand.lines(checked).forEach(say) }
        if args.contains("--notify"), let notice = DriveHealth.notice(checked), DriveHealth.worst(checked) >= .watch {
            notify(notice)
        }
        return DriveHealthCommand.exitCode(checked)
    }

    /// A notification from the quick-scan launch agent when a drive needs attention.
    static func notify(_ text: String, title: String = "Drive Health", topic: NoticeTopic = .driveHealth) {
        guard Bundle.main.bundleIdentifier != nil, AppSettings.load().notices.shows(topic) else { return }
        let done = DispatchSemaphore(value: 0)
        let center = UNUserNotificationCenter.current()
        center.requestAuthorization(options: [.alert]) { granted, _ in
            guard granted else { done.signal(); return }
            let content = UNMutableNotificationContent()
            content.title = title
            content.body = text
            center.add(UNNotificationRequest(identifier: "drive-health-\(UUID().uuidString)", content: content, trigger: nil)) { _ in done.signal() }
        }
        _ = done.wait(timeout: .now() + 10)
    }
}

struct DriveHealthView: View {
    @ObservedObject var state = DriveHealthState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        PageScroll {
            HStack(alignment: .top) {
                PageHeader(title: "Drive Health", subtitle: "How healthy each drive is, in plain words, with what to do about it. Nothing is ever written to your drives.")
                Spacer()
                VStack(alignment: .trailing, spacing: 4) {
                    Segmented(options: [("simple", "Simple"), ("advanced", "Advanced")],
                              selection: Binding(get: { model.settings.driveHealthAdvanced ? "advanced" : "simple" },
                                                 set: { model.settings.driveHealthAdvanced = $0 == "advanced" }))
                    Caption(ToolViews.hint("drivehealth", last: ["drivehealth": !model.settings.driveHealthAdvanced]))
                }
            }
            // Laid out as the Troubleshooter (Ted, 2026-12-24, as Windows and Linux): the question, the short answer and the big Scan
            // Now, centered, with Deep Scan under it. In both views.
            ScanCard(question: "How Healthy Are Your Drives?",
                     headline: state.status.isEmpty ? "Press Scan Now to check every drive." : state.status,
                     button: ScanNowButton(help: "A quick look at every drive's own health report. Takes seconds and needs no password.",
                                           busy: state.busy, percent: state.deepProgress.flatMap { p -> Int? in p.total > 0 ? Int(100 * p.read / p.total) : nil }) { state.scan() },
                     under: {
                         HStack(spacing: 12) {
                             Button("Deep Scan") { state.askDeep() }.kcButton(.secondary).disabled(state.busy || state.scannable.isEmpty)
                             Picker("Drive for the Deep Scan", selection: $state.deepDisk) {
                                 if state.scannable.isEmpty { Text("Scan First").tag("") }
                                 ForEach(state.scannable) { s in Text("\(s.name) (\(s.device))").tag(DriveHealthCommand.disk(s.device) ?? "") }
                             }
                             .labelsHidden().frame(maxWidth: 300).disabled(state.busy)
                             if state.deepProgress != nil { Button("Stop") { state.stopDeep() }.kcButton(.danger) }
                         }
                         if let p = state.deepProgress, p.total > 0 {
                             ProgressView(value: Double(p.read), total: Double(p.total)).tint(theme.accent).frame(width: 360)
                         }
                     })
            if model.settings.driveHealthAdvanced { advanced } else { simple }
        }
        .onAppear { state.appear() }
    }

    // MARK: Simple

    @ViewBuilder var simple: some View {
        ForEach(state.drives) { s in
            let history = state.checked.first { $0.0.key == s.key }?.1 ?? []
            Card {
                HStack(spacing: 8) {
                    Image(systemName: s.kind == DriveHealth.hdd ? "internaldrive" : "memorychip").foregroundStyle(theme.text)
                    Text(s.name).font(theme.display(18)).foregroundStyle(theme.text)
                    Spacer()
                    OutlookChip(outlook: s.outlook)
                }
                Caption(infoLine(s))
                Text(s.outlook.summary).font(theme.body(13)).foregroundStyle(theme.text)
                ForEach(s.reasons, id: \.self) { r in
                    Text("•  " + r).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                }
                if let last = history.last, DriveHealth.errors(s) > DriveHealth.errors(last) {
                    WarnBox(text: DriveHealth.changeSummary(last, s), icon: "xmark.octagon.fill")
                }
                if !s.estimate.isEmpty { Caption(s.estimate) }
                HStack(spacing: 12) {
                    Button("Details") { state.selected = s.key; model.settings.driveHealthAdvanced = true }.kcButton(.secondary)
                    Button("Save Report") { state.saveReport((s, history)) }.kcButton(.secondary)
                    Button("Open Reports") { DriveHealthState.open(DriveHealth.reportsFolder) }.kcButton(.secondary).help("Reports and each drive's history are kept here")
                    Spacer()
                    Caption("Checked " + DriveHealth.shown(s.when))
                }
            }
        }
        if state.checked.isEmpty && !state.busy { Caption("Press Scan Now to check every drive.") }
        Card(title: "Scans by Themselves", subtitle: "A quick scan reads each drive's health with no password and logs it. You only hear about it when a drive needs attention.") {
            HStack {
                Text("Quick Scan").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Spacer()
                Segmented(options: DriveHealthSchedule.choices,
                          selection: Binding(get: { model.settings.driveHealthQuick }, set: { choice in
                              model.settings.driveHealthQuick = choice
                              if let problem = DriveHealthSchedule.apply(choice, executable: Bundle.main.executablePath ?? "") {
                                  model.tell("Couldn't Set Up the Quick Scan", problem)
                              }
                          }))
            }
            Caption("Deep Scans read every sector and need the administrator password each time, so macOS can't run them by themselves. Run one from here or with KodiakCleaner --drive-health-deep diskN.")
        }
    }

    func infoLine(_ s: DriveHealth.Snapshot) -> String {
        var parts = [s.kind, s.bus, s.size > 0 ? DriveHealth.sizeText(s.size) : "", s.device].filter { !$0.isEmpty }
        if let t = s.temperature { parts.append("\(t) °C") }
        if let w = s.wear { parts.append("\(w)% of rated life used") }
        return parts.joined(separator: " · ")
    }

    // MARK: Advanced

    @ViewBuilder var advanced: some View {
        HStack(spacing: 10) {
            Button("Open Logs Folder") { DriveHealthState.open(DriveHealth.logsFolder) }.kcButton(.secondary)
            Spacer()
        }
        HealthTable(columns: [("Drive", 0), ("Device", 110), ("Type", 100), ("Size", 80), ("Recommendation", 150), ("Temperature", 95), ("Wear", 60), ("Powered On", 150)],
              rows: state.drives.map { s in
                  (s.key, [s.name, s.device, s.kind, s.size > 0 ? DriveHealth.sizeText(s.size) : "", s.outlook.name,
                           s.temperature.map { "\($0) °C" } ?? "", s.wear.map { "\($0)%" } ?? "", s.powerOnHours.map(DriveHealth.hoursText) ?? ""])
              }, empty: "Press Scan Now to list the drives.", selected: state.current?.0.key, pick: { state.selected = $0 },
              menu: { key in state.driveMenu(key) })
        if let pair = state.current { detail(pair.0, pair.1) }
    }

    @ViewBuilder func detail(_ s: DriveHealth.Snapshot, _ history: [DriveHealth.Snapshot]) -> some View {
        Card(title: "Recommendation: " + s.outlook.name) {
            ForEach((s.reasons.isEmpty ? [s.outlook.summary] : s.reasons), id: \.self) { r in
                Text((s.reasons.isEmpty ? "" : "•  ") + r).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            }
            if !s.estimate.isEmpty { Caption(s.estimate) }
            HStack(spacing: 12) {
                Button("Save Report") { state.saveReport((s, history)) }.kcButton(.secondary)
                Button("Open Reports") { DriveHealthState.open(DriveHealth.reportsFolder) }.kcButton(.secondary).help("Reports and each drive's history are kept here")
                Spacer()
                Caption("Log: " + DriveHealth.chainText(DriveHealth.logFile(s)))
            }
        }
        let earlier = history.filter { $0.time < s.time }.reversed().map { $0 }
        if !earlier.isEmpty {
            let before = earlier.first { $0.when == state.compareWith } ?? earlier[0]
            Card(title: "Changes Since the Last Check") {
                Picker("Compare With", selection: Binding(get: { before.when }, set: { state.compareWith = $0 })) {
                    ForEach(earlier, id: \.when) { h in Text(DriveHealth.shown(h.when)).tag(h.when) }
                }.frame(maxWidth: 320)
                Text(DriveHealth.changeSummary(before, s)).font(theme.body(13)).foregroundStyle(theme.text)
                HealthTable(columns: [("Value", 0), ("Before", 110), ("Now", 110), ("Change", 90)],
                      rows: DriveHealth.compare(before, s).map { c in (c.name, [c.name, c.before, c.after, c.change]) },
                      empty: "Nothing changed.", selected: nil) { _ in }
            }
        }
        let f = DriveHealth.forecast(s, history: history)
        Card(title: "Failure Forecast: " + f.name) {
            Text(f.text).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            ForEach(f.lines, id: \.self) { Text("•  " + $0).font(theme.body(13)).foregroundStyle(theme.text) }
        }
        Card(title: "Details") {
            let rows = DriveHealth.details(s).filter { !$0.1.isEmpty }
            LazyVGrid(columns: [GridItem(.fixed(190), alignment: .leading), GridItem(.flexible(), alignment: .leading),
                                GridItem(.fixed(190), alignment: .leading), GridItem(.flexible(), alignment: .leading)], spacing: 6) {
                ForEach(rows, id: \.0) { row in
                    Text(row.0).font(theme.body(12)).foregroundStyle(theme.muted)
                    Text(row.1).font(theme.body(12, weight: .semibold)).foregroundStyle(theme.text).textSelection(.enabled)
                }
            }
        }
        Card(title: "Bad Blocks", subtitle: "Places the drive's own error and self-test logs, or the Deep Scan, say couldn't be read.") {
            HealthTable(columns: [("Where", 0), ("What", 140), ("Found By", 150), ("When (Powered-On)", 160)],
                  rows: (s.badBlocks ?? []).enumerated().map { i, b in
                      ("\(i)", ["Sector \(DriveHealth.n(b.lba)) (at \(DriveHealth.sizeText(Int64(b.lba) * 512)))", b.what, b.source, b.hour.map(DriveHealth.hoursText) ?? ""])
                  }, empty: "No bad blocks found.", selected: nil) { _ in }
        }
        Card(title: "Speed Test", subtitle: "Writes one test file into the drive's free space, reads it back and times small random reads, then deletes it. Takes under a minute and needs no password.") {
            HStack(spacing: 12) {
                Button("Run Speed Test") { state.speedTest(s) }.kcButton(.secondary).disabled(state.busy || s.device.isEmpty)
                if state.speedRunning { Button("Stop") { state.stopSpeed() }.kcButton(.secondary) }
                Spacer()
            }
            if let text = state.speedResults[s.key] {
                Text(text).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            }
        }
        Card(title: "Self-Tests", subtitle: "The drive tests itself while you keep working. Short takes about 2 minutes, Extended an hour or more. Needs smartctl.") {
            HStack(spacing: 12) {
                Button("Short Test") { state.selfTest("short", s) }.kcButton(.secondary)
                Button("Extended Test") { state.selfTest("long", s) }.kcButton(.secondary)
                Button("Stop Self-Test") { state.selfTest("stop", s) }.kcButton(.secondary)
                Spacer()
                Caption("Last result: " + (s.selfTest.isEmpty ? "Not run or not shared" : s.selfTest))
            }
            .disabled(DriveHealth.smartctl == nil || DriveHealthCommand.disk(s.device) == nil)
            if !s.selfTests.isEmpty {
                HealthTable(columns: [("Test", 0), ("Result", 260), ("Powered-On Hours", 150)],
                      rows: s.selfTests.enumerated().map { i, t in ("\(i)", [t.test, t.result, t.hours.map(DriveHealth.n) ?? ""]) },
                      empty: "No self-tests logged.", selected: nil) { _ in }
            }
        }
        if !s.attributes.isEmpty {
            Card(title: "Self-Monitoring Values") {
                HealthTable(columns: [("Value", 0), ("Current", 80), ("Worst", 70), ("Threshold", 90), ("Raw", 110), ("Status", 140)],
                      rows: s.attributes.map { a in ("\(a.id)", ["\(a.id) \(a.name)", "\(a.current)", "\(a.worst)", "\(a.threshold)", DriveHealth.n(a.value), a.status.name]) },
                      empty: "The drive shared no values.", selected: nil) { _ in }
            }
        }
        Card(title: "History", subtitle: "Every check of this drive, newest first.") {
            HealthTable(columns: [("When", 0), ("Recommendation", 160), ("Temperature", 100), ("Wear", 70), ("Errors", 80), ("Deep Scan", 180)],
                  rows: ([s] + earlier).map { h in
                      (h.when, [DriveHealth.shown(h.when), h.outlook.name, h.temperature.map { "\($0) °C" } ?? "", h.wear.map { "\($0)%" } ?? "",
                                DriveHealth.n(DriveHealth.errors(h)), h.surface])
                  }, empty: "No checks logged yet.", selected: nil) { _ in }
        }
    }

    /// A plain table: the first column (width 0) takes the room left. Rows can be picked when `selected` is given.
    struct HealthTable: View {
        var columns: [(String, CGFloat)]
        var rows: [(String, [String])]
        var empty: String
        var selected: String?
        var pick: (String) -> Void
        /// Right-click items for a row: (label, enabled, action).
        var menu: ((String) -> [(String, Bool, () -> Void)])? = nil
        @Environment(\.theme) private var theme

        var body: some View {
            VStack(spacing: 0) {
                HStack(spacing: 0) { ForEach(columns.indices, id: \.self) { i in cell(columns[i].0, i, header: true) } }
                    .padding(.horizontal, 10).padding(.vertical, 7).background(theme.rowAlt)
                ForEach(Array(rows.enumerated()), id: \.offset) { index, row in
                    HStack(spacing: 0) { ForEach(row.1.indices, id: \.self) { i in cell(row.1[i], i, header: false) } }
                        .padding(.horizontal, 10).padding(.vertical, 6)
                        .background(row.0 == selected ? theme.accentTint : index % 2 == 1 ? theme.rowAlt : Color.clear)
                        .contentShape(Rectangle())
                        .onTapGesture { pick(row.0) }
                        .contextMenu {
                            if let items = menu?(row.0) {
                                ForEach(items.indices, id: \.self) { i in
                                    Button(items[i].0) { items[i].2() }.disabled(!items[i].1)
                                }
                            }
                        }
                        .accessibilityElement(children: .combine)
                        .accessibilityAddTraits(row.0 == selected ? .isSelected : [])
                        .accessibilityAction { pick(row.0) }
                }
                if rows.isEmpty { Caption(empty).padding(14).frame(maxWidth: .infinity, alignment: .leading) }
            }
            .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
            .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(theme.line, lineWidth: 1))
            .clipShape(RoundedRectangle(cornerRadius: theme.radiusCard))
        }

        @ViewBuilder func cell(_ text: String, _ i: Int, header: Bool) -> some View {
            let t = Text(text).font(theme.body(12, weight: header ? .semibold : .regular))
                .foregroundStyle(header ? theme.muted : theme.text).lineLimit(1)
            if columns[i].1 == 0 { t.frame(maxWidth: .infinity, alignment: .leading) } else { t.frame(width: columns[i].1, alignment: .leading) }
        }
    }
}

/// The recommendation as a chip: always words, with the color only as a second cue.
struct OutlookChip: View {
    var outlook: DriveHealth.Outlook
    @Environment(\.theme) private var theme

    var body: some View {
        let (fg, bg): (Color, Color) = switch outlook {
        case .good: (theme.chipText, theme.chipBg)
        case .watch: (theme.warnText, theme.warnBg)
        case .soon, .now: (theme.dangerFg, theme.dangerBg)
        case .unknown: (theme.muted, theme.chipBg)
        }
        Text(outlook.name).font(theme.body(11, weight: .semibold)).foregroundStyle(fg)
            .padding(.horizontal, 9).padding(.vertical, 3).background(Capsule().fill(bg))
    }
}
