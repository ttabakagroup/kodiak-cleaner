import KodiakCore
import SwiftUI

/// One job still running, for the Running Tasks window (Windows 0.9.56, Ted 2026-12-09).
struct RunningTask: Identifiable {
    let page: Page
    let title: String
    let fraction: Double?   // 0 to 1, nil when there's no telling
    var id: String { page.rawValue }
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
        if model.checkupRunning { tasks.append(RunningTask(page: .checkup, title: "Checking", fraction: nil)) }
        if DiskState.shared.working { tasks.append(RunningTask(page: .disk, title: "Scanning Folders", fraction: nil)) }
        if DuplicatesState.shared.working { tasks.append(RunningTask(page: .duplicates, title: "Looking for Duplicates", fraction: nil)) }
        if EmptyFoldersState.shared.working { tasks.append(RunningTask(page: .empty, title: "Looking for Empty Folders", fraction: nil)) }
        if LargeFilesState.shared.working { tasks.append(RunningTask(page: .large, title: "Looking for Large Files", fraction: nil)) }
        if HashState.shared.working { tasks.append(RunningTask(page: .hash, title: "Working Out Hashes", fraction: nil)) }
        if DriveHealthState.shared.busy { tasks.append(RunningTask(page: .drivehealth, title: "Checking Drives", fraction: nil)) }
        if !IntegrityCheckState.shared.busy.isEmpty { tasks.append(RunningTask(page: .integrity, title: "Checking", fraction: nil)) }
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
                HStack {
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
