import AppKit
import KodiakCore
import SwiftUI

/// File Shredder (as Windows 0.9.76 and Linux 0.8.50, Ted 2026-12-15): writes over files and deletes them so they can't be
/// brought back. Files come from Add Files/Add Folder, a drop, or Finder's Shred with Kodiak Cleaner Quick Action (they wait in
/// FileShredder's queue). Nothing is shredded until Shred Files and its question. Logic in KodiakCore/FileShredder.swift.
@MainActor
final class ShredderState: ObservableObject {
    static let shared = ShredderState()
    /// Posted by a second copy started from Finder's Quick Action, so this one picks up the queue.
    static let notice = Notification.Name("app.kodiakcleaner.shred")

    struct Item: Equatable {
        var path: String
        var folder: Bool
        var size: Int64
        var status: String
    }

    @Published var items: [Item] = []
    @Published var selection = Set<String>()
    @Published var working = false
    @Published var fraction = 0.0
    @Published var status = "" { didSet { if status != oldValue { Announcer.say(status) } } }  // read aloud (WCAG 4.1.3)
    @Published var quickAction = FileShredder.quickActionExists()
    private var stop: Flag?

    final class Flag: @unchecked Sendable {
        private let lock = NSLock()
        private var _stopped = false
        private var _done: Int64 = 0
        var stopped: Bool { lock.lock(); defer { lock.unlock() }; return _stopped }
        var done: Int64 { lock.lock(); defer { lock.unlock() }; return _done }
        func set() { lock.lock(); _stopped = true; lock.unlock() }
        func add(_ n: Int) { lock.lock(); _done += Int64(n); lock.unlock() }
    }

    func listen() {
        DistributedNotificationCenter.default().addObserver(forName: Self.notice, object: nil, queue: .main) { _ in
            MainActor.assumeIsolated { ShredderState.shared.takeQueue() }
        }
        takeQueue()
    }

    /// Adds what Finder handed over and opens the page.
    func takeQueue() {
        let paths = FileShredder.takeQueue()
        guard !paths.isEmpty else { return }
        add(paths)
        AppModel.shared.page = .shredder
        NSApp.activate(ignoringOtherApps: true)
    }

    func add(_ paths: [String]) {
        var refused: [String] = []
        for path in paths where !items.contains(where: { $0.path == path }) {
            let why = FileShredder.refusal(path)
            if !why.isEmpty { refused.append("\((path as NSString).lastPathComponent): \(why)"); continue }
            var dir: ObjCBool = false
            guard FileManager.default.fileExists(atPath: path, isDirectory: &dir) else { continue }
            items.append(Item(path: path, folder: dir.boolValue, size: dir.boolValue ? -1 : FileShredder.sizeOf([path]), status: ""))
        }
        sizeFolders()
        status = ""
        if !refused.isEmpty { AppModel.shared.tell("Some Items Can't Be Shredded", refused.prefix(10).joined(separator: "\n")) }
    }

    private func sizeFolders() {
        let folders = items.filter { $0.folder && $0.size < 0 }.map(\.path)
        guard !folders.isEmpty else { return }
        Task.detached(priority: .userInitiated) {
            let sizes = folders.map { ($0, FileShredder.sizeOf(FileShredder.filesIn($0))) }
            await MainActor.run {
                let s = ShredderState.shared
                for (path, size) in sizes { if let i = s.items.firstIndex(where: { $0.path == path }) { s.items[i].size = size } }
            }
        }
    }

    func chooseFiles(folders: Bool) {
        let panel = NSOpenPanel()
        panel.canChooseFiles = !folders
        panel.canChooseDirectories = folders
        panel.allowsMultipleSelection = true
        panel.message = folders ? "Add a Folder to Shred" : "Add Files to Shred"
        if panel.runModal() == .OK { add(panel.urls.map(\.path)) }
    }

    func remove(_ keys: Set<String>) {
        items.removeAll { keys.contains($0.path) }
        selection.subtract(keys)
    }

    func ask() {
        let paths = items.map(\.path)
        guard !paths.isEmpty else { return }
        let files = paths.flatMap(FileShredder.filesIn)
        let size = FileShredder.sizeOf(files)
        AppModel.shared.ask(DialogRequest(title: "Shred These Files?",
                                          message: "\(plural(files.count, "file")) (\(formatBytes(size))) will be written over and deleted. They can't be brought back, not even from the Trash.",
                                          confirm: "Shred", danger: true, caution: FileShredder.flashNote, action: { ShredderState.shared.start(paths) }))
    }

    func start(_ paths: [String]) {
        let flag = Flag()
        stop = flag
        working = true
        fraction = 0
        status = "Shredding…"
        let level = AppModel.shared.settings.shredPasses
        Task.detached(priority: .userInitiated) {
            let plan = paths.map { ($0, FileShredder.filesIn($0)) }
            let total = max(1, plan.reduce(Int64(0)) { $0 + FileShredder.sizeOf($1.1) } * Int64(FileShredder.passes(level).count))
            var results: [FileShredder.Result] = []
            for (path, files) in plan {
                var mine: [FileShredder.Result] = []
                for f in files where !flag.stopped {
                    mine.append(FileShredder.shredFile(f, level: level, written: { n in
                        flag.add(n)
                        let part = min(1, Double(flag.done) / Double(total))
                        Task { @MainActor in ShredderState.shared.fraction = part }
                    }, stopped: { flag.stopped }))
                }
                var isDir: ObjCBool = false
                if FileManager.default.fileExists(atPath: path, isDirectory: &isDir), isDir.boolValue, !flag.stopped { _ = FileShredder.removeFolders(path) }
                results += mine
                let ok = (!mine.isEmpty && mine.allSatisfy(\.done)) || (files.isEmpty && !FileManager.default.fileExists(atPath: path))
                let problem = mine.first { !$0.done }?.problem ?? (flag.stopped ? "Stopped" : "")
                await MainActor.run {
                    let s = ShredderState.shared
                    if ok { s.items.removeAll { $0.path == path }; s.selection.remove(path) }
                    else if let i = s.items.firstIndex(where: { $0.path == path }) { s.items[i].status = problem.isEmpty ? "Not Shredded" : problem }
                }
            }
            let stopped = flag.stopped
            let finished = results
            await MainActor.run {
                let results = finished
                let s = ShredderState.shared
                s.working = false
                s.stop = nil
                s.status = (stopped ? "Stopped. " : "") + FileShredder.summary(results)
                let done = results.filter(\.done)
                ActivityLog.log("File Shredder", "Shredded \(plural(done.count, "file")), \(formatBytes(done.reduce(0) { $0 + $1.size }))")
                ToolReport.save("File Shredder", stopped ? "Shred Files (Stopped)" : "Shred Files",
                                FileShredder.reportLines(level: level, results, stopped: stopped))
                AppModel.shared.showNotice(s.status, kind: results.allSatisfy(\.done) && !stopped ? .good : .warning)
            }
        }
    }

    func cancel() { stop?.set() }

    func setQuickAction(_ on: Bool) {
        do {
            try FileShredder.setQuickAction(on)
            quickAction = on
        } catch {
            quickAction = FileShredder.quickActionExists()
            AppModel.shared.tell("Couldn't Change the Right-Click Menu", error.localizedDescription)
        }
    }
}

struct ShredderView: View {
    @ObservedObject var state = ShredderState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        PageScroll {
            HStack(alignment: .top, spacing: 12) {
                PageHeader(title: "File Shredder", subtitle: "Delete files so they can't be brought back. Drop files or folders here, add them, or right-click them in Finder.")
                Spacer()
                // Same order as Windows (audit 2026-12-15).
                Button("Add Folder…") { state.chooseFiles(folders: true) }.kcButton(.secondary)
                Button("Add Files…") { state.chooseFiles(folders: false) }.kcButton(.secondary)
            }
            // The Windows layout (audit 2026-12-15): one card with what's ready, the SSD note, and Shred Files (the accent
            // button, as Windows; the question before shredding is the danger one) on the right.
            Card {
                HStack(alignment: .center, spacing: 12) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(state.status.isEmpty ? (state.items.isEmpty ? "Nothing added yet." : "\(state.items.count) item\(state.items.count == 1 ? "" : "s") ready to shred.") : state.status)
                            .font(theme.display(17)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                        Caption(FileShredder.flashNote)
                    }
                    Spacer(minLength: 12)
                    OpenReportsButton(tool: "File Shredder", help: "Every shred saves a report here")
                    if state.working { Button("Stop") { state.cancel() }.kcButton(.secondary) }
                    Button("Shred Files") { state.ask() }.kcButton(.primary).disabled(state.items.isEmpty || state.working)
                }
                ProgressView(value: state.fraction).tint(theme.accent).opacity(state.working ? 1 : 0)
            }
            HStack(spacing: 12) {
                Text("Files and Folders to Shred").font(theme.display(17)).foregroundStyle(theme.text)
                Spacer()
                Button("Remove from List") { state.remove(state.selection) }.kcButton(.secondary).disabled(state.selection.isEmpty || state.working)
                Button("Clear List") { state.remove(Set(state.items.map(\.path))) }.kcButton(.secondary).disabled(state.items.isEmpty || state.working)
            }
            KCTable(columns: [("Name", 0), ("Type", 80), ("Size", 90), ("Folder", 240), ("Status", 170)],
                    rows: state.items.map { i in (i.path, [(i.path as NSString).lastPathComponent, i.folder ? "Folder" : "File",
                                                          i.size < 0 ? "…" : formatBytes(i.size), Paths.display((i.path as NSString).deletingLastPathComponent), i.status]) },
                    empty: "Files and folders you add or drop here show in this list. Nothing is shredded until you click Shred Files.",
                    selection: $state.selection,
                    menu: { keys in
                        [("Remove from List", !state.working, { state.remove(Set(keys)) }),
                         ("Show in Finder", true, { NSWorkspace.shared.activateFileViewerSelecting(keys.map { URL(fileURLWithPath: $0) }) })]
                    },
                    emptyTitle: "Nothing to Shred Yet",
                    emptyAction: ("Add Files", { state.chooseFiles(folders: false) }))
                .frame(minHeight: 260, maxHeight: 420)
                .dropDestination(for: URL.self) { urls, _ in
                    state.add(urls.filter(\.isFileURL).map(\.path))
                    return true
                }
            AdvancedSection {
                PickerRow(title: "Passes", help: "1 pass of random data is enough for any modern drive. 3 and 7 passes follow the old DoD 5220.22-M patterns and take longer.") {
                    Segmented(options: FileShredder.levels, selection: $model.settings.shredPasses)
                }
                SwitchRow(title: "Add Shred to the Right-Click Menu",
                          help: "Right-click files or folders in Finder and choose Quick Actions > Shred with Kodiak Cleaner. They open here; nothing is shredded until you click Shred Files.",
                          isOn: Binding(get: { state.quickAction }, set: { state.setQuickAction($0) }))
            }
        }
    }
}
