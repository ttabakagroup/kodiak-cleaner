import KodiakCore
import SwiftUI

/// One job still running, for the Running Tasks window (Windows 0.9.56, Ted 2026-12-09).
struct RunningTask: Identifiable {
    let page: Page
    let title: String
    let fraction: Double?   // 0 to 1, nil when there's no telling
    var id: String { page.rawValue + "|" + title }
    /// What it's doing and how long that usually takes (TaskGuide, Windows 0.9.57.3).
    var rule: TaskGuide.Rule? { TaskGuide.rule(for: title) }
}

/// Which long jobs are running now, read from each page's state, and when each one was first seen (for its elapsed time).
@MainActor
enum RunningTasks {
    private static var firstSeen: [String: Date] = [:]

    static func current() -> [RunningTask] {
        let model = AppModel.shared
        var tasks: [RunningTask] = []
        if let working = model.working {
            let text = working.trimmingCharacters(in: .whitespaces).replacingOccurrences(of: "…", with: "")
            tasks.append(RunningTask(page: .cleaner, title: text.hasPrefix("Analyzing") ? "Analyzing" : text.hasPrefix("Backing") ? "Backing Up the Files First" : "Cleaning", fraction: nil))
        }
        if model.checkupRunning { tasks.append(RunningTask(page: .checkup, title: "Checking Your Mac", fraction: nil)) }
        if DiskState.shared.working { tasks.append(RunningTask(page: .disk, title: "Scanning Folders", fraction: nil)) }
        if DuplicatesState.shared.working { tasks.append(RunningTask(page: .duplicates, title: "Looking for Duplicates", fraction: nil)) }
        if EmptyFoldersState.shared.working { tasks.append(RunningTask(page: .empty, title: "Looking for Empty Folders", fraction: nil)) }
        if LargeFilesState.shared.working { tasks.append(RunningTask(page: .large, title: "Looking for Large Files", fraction: nil)) }
        if TroubleshooterState.shared.reading { tasks.append(RunningTask(page: .troubleshoot, title: "Reading macOS's Logs", fraction: nil)) }
        if CrashWakeState.shared.reading { tasks.append(RunningTask(page: .crashwake, title: "Reading Crash and Wake History", fraction: nil)) }
        if MovePcState.shared.making { tasks.append(RunningTask(page: .movepc, title: "Making the Move Kit", fraction: nil)) }
        if MovePcState.shared.adding { tasks.append(RunningTask(page: .movepc, title: "Adding Wi-Fi Networks", fraction: nil)) }
        if MovePcState.shared.restoring { tasks.append(RunningTask(page: .movepc, title: "Restoring from the Kit", fraction: nil)) }
        if NetworkRepairState.shared.testing { tasks.append(RunningTask(page: .network, title: "Testing the Network", fraction: nil)) }
        if NetworkRepairState.shared.repairing { tasks.append(RunningTask(page: .network, title: "Repairing the Network", fraction: nil)) }
        if ShredderState.shared.working { tasks.append(RunningTask(page: .shredder, title: "Shredding Files", fraction: ShredderState.shared.fraction)) }
        if HashState.shared.working { tasks.append(RunningTask(page: .hash, title: "Working Out Hashes", fraction: nil)) }
        // A Deep Scan has its own title (as Windows and Linux), so it can be paused on quit and timed on its own.
        if let deep = DriveHealthState.shared.deepProgress, DriveHealthState.shared.deepFolder != nil {
            tasks.append(RunningTask(page: .drivehealth, title: "Deep Scan", fraction: deep.total > 0 ? min(1, Double(deep.read) / Double(deep.total)) : nil))
        } else if DriveHealthState.shared.busy && !DriveHealthState.shared.speedRunning {
            tasks.append(RunningTask(page: .drivehealth, title: "Checking Drives", fraction: nil))
        }
        if DriveHealthState.shared.speedRunning { tasks.append(RunningTask(page: .drivehealth, title: "Testing Drive Speed", fraction: DriveHealthState.shared.speedFraction)) }
        // One task per check, so each is explained and timed on its own (Windows 0.9.57.3).
        let checks = ["apps": "Checking Apps", "protection": "Checking System Protection", "filesystem": "Checking the Startup Disk",
                      "history": "Checking Drive Error History", "health": "Checking Drive Health"]
        for card in IntegrityCheckState.shared.busy.sorted() {
            tasks.append(RunningTask(page: .integrity, title: checks[card] ?? "Checking", fraction: nil))
        }
        if !ArchivesState.shared.busy.isEmpty { tasks.append(RunningTask(page: .archives, title: "Working on the Archive", fraction: nil)) }
        if WiperModel.shared.busy {
            tasks.append(RunningTask(page: .wiper, title: "Wiping", fraction: WiperModel.shared.percent.map { min(1, max(0, $0 / 100)) }))
        }
        if HiddenActivityWatch.shared.checking { tasks.append(RunningTask(page: .resources, title: "Checking Hidden Activity", fraction: nil)) }
        if UsbWriterState.shared.busy { tasks.append(RunningTask(page: .usbwriter, title: "Writing the USB Drive", fraction: UsbWriterState.shared.fraction)) }
        let now = Date()
        let ids = Set(tasks.map(\.id))
        firstSeen = firstSeen.filter { ids.contains($0.key) }
        for id in ids where firstSeen[id] == nil { firstSeen[id] = now }
        return tasks
    }

    static func started(_ task: RunningTask) -> Date { firstSeen[task.id] ?? Date() }

    // --- Timing (Time Guide, Windows 0.9.57.3, Ted 2026-12-09) ----------------------------------------------------------
    // Each running job is looked at once a second; when one ends, its time goes to Logs/Step Times.csv and the page's Time
    // Guide line says how it compared with this Mac's average (nothing to compare on a first run).

    private static var watched: [String: (task: RunningTask, started: Date, before: StepTimes.Summary?)] = [:]
    /// page -> (title, comparison, when): the Time Guide line's "Last run" (cleared when that page starts a job again).
    static var lastResults: [Page: (title: String, compare: String, when: Date)] = [:]
    private static var watchTimer: Timer?

    static func startWatching() {
        guard watchTimer == nil else { return }
        watchTimer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { _ in
            Task { @MainActor in RunningTasks.poll() }
        }
    }

    static func poll(now: Date = Date()) {
        let tasks = current()
        let ids = Set(tasks.map(\.id))
        for task in tasks where watched[task.id] == nil {
            lastResults[task.page] = nil
            watched[task.id] = (task, now, task.rule.flatMap { StepTimes.shared.summary($0.key) })
        }
        for (id, entry) in watched where !ids.contains(id) {
            watched[id] = nil
            guard let rule = entry.task.rule else { continue }
            let took = now.timeIntervalSince(entry.started)
            guard took >= 1 else { continue }
            StepTimes.shared.add(rule.key, seconds: took)
            lastResults[entry.task.page] = (entry.task.title, StepTimes.compare(took, entry.before), now)
        }
    }
}

struct RunningTasksView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        TimelineView(.periodic(from: .now, by: 1)) { context in
            let tasks = RunningTasks.current()
            VStack(alignment: .leading, spacing: 14) {
                HStack(alignment: .top, spacing: 12) {
                    Image(systemName: "list.bullet.rectangle").font(.system(size: 22)).foregroundStyle(theme.accentText)
                    VStack(alignment: .leading, spacing: 4) {
                        Text(OpenTo.heading(running: tasks.count)).font(theme.display(22)).foregroundStyle(theme.text)
                        Text(OpenTo.intro(running: tasks.count, openToTitle: model.openToTitle)).font(theme.body(13)).foregroundStyle(theme.muted)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
                Card(title: "Running Now") {
                    if tasks.isEmpty {
                        VStack(alignment: .leading, spacing: 4) {
                            Text("Nothing Is Running").font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text)
                            Caption("Scans, cleanings and other jobs show here with their progress while they run.")
                        }
                    } else {
                        ForEach(tasks) { task in row(task, now: context.date) }
                    }
                }
                Spacer(minLength: 0)
                HStack(spacing: 12) {
                    Button("Change What Opens") { model.sheet = nil; model.settingsPage = .general; model.page = .settings }.kcButton(.secondary)
                    Spacer()
                    Button("Close") { model.sheet = nil }.kcButton(.primary).keyboardShortcut(.defaultAction)
                }
            }
            .padding(24)
            .frame(width: 640, height: 600)
            .background(theme.bg)
        }
    }

    private func row(_ task: RunningTask, now: Date) -> some View {
        HStack(alignment: .center, spacing: 12) {
            Image(systemName: task.page.icon).font(.system(size: 16)).foregroundStyle(theme.accentText).frame(width: 22)
            VStack(alignment: .leading, spacing: 4) {
                Text(task.title).font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text)
                Caption(task.page.title)
                if let rule = task.rule {
                    Text(rule.explain).font(theme.body(12)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true)
                    Caption(TaskGuide.timesText(rule))
                }
                HStack(spacing: 8) {
                    if let fraction = task.fraction {
                        ProgressView(value: fraction).tint(theme.accent)
                        Text("\(Int(fraction * 100))%").font(theme.body(12, weight: .semibold)).foregroundStyle(theme.accentText)
                    } else {
                        ProgressView().progressViewStyle(.linear).tint(theme.accent)
                    }
                }
                Caption(OpenTo.elapsed(now.timeIntervalSince(RunningTasks.started(task))))
            }
            Button("Open") { model.sheet = nil; model.page = task.page }.kcButton(.secondary)
                .accessibilityLabel("Open \(task.page.title)")
        }
        .padding(.vertical, 4)
    }
}
