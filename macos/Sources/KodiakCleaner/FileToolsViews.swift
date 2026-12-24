import AppKit
import Combine
import KodiakCore
import SwiftUI

// The file tools (Ted, 2026-12-06, as the Windows and Linux editions): Disk Analyzer, Duplicate Finder, Empty Folders and Large
// Files. Logic in KodiakCore/FileTools.swift. Every scan can be stopped; removals go to the Trash, never a permanent delete.

/// One tool's scan: the folder, whether it's running, the progress line and Stop.
@MainActor
class ToolScan: ObservableObject {
    @Published var folder = Paths.home
    @Published var working = false
    @Published var status = "" { didSet { if status != oldValue { Announcer.say(status) } } }  // read aloud (WCAG 4.1.3)
    @Published var scanned = false
    /// 0 to 100 while a scan that can count runs (the filling Scan Now), else nil (Ted, 2026-12-24).
    @Published var percent: Int?
    /// Set by CloseGuard when a paused scan is resumed; the page's .resumesScan starts its scan once it shows.
    @Published var resumePending = false
    var cancel: ScanCancel?

    /// Runs work off the main thread with a progress line, then done on the main thread (not after Stop).
    func run<T: Sendable>(_ verb: String, _ work: @escaping @Sendable (ScanCancel, @escaping @Sendable (Int, Int) -> Void) -> T,
                          done: @escaping (T) -> Void) {
        let cancel = ScanCancel()
        self.cancel = cancel
        working = true
        percent = nil
        status = "\(verb)…"
        let started = Date()
        Task.detached(priority: .userInitiated) {
            let result = work(cancel) { folders, files in
                Task { @MainActor in
                    guard !cancel.isSet else { return }
                    self.status = "\(verb): \(folders.formatted()) folders, \(files.formatted()) files, \(SystemInfo.friendlyDuration(Date().timeIntervalSince(started)))"
                }
            }
            await MainActor.run {
                self.working = false
                self.cancel = nil
                if cancel.isSet {
                    self.status = "Stopped."
                } else {
                    self.scanned = true
                    self.status = ""
                    done(result)
                }
            }
        }
    }

    func stop() { cancel?.set() }

    func chooseFolder() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = false
        panel.directoryURL = URL(fileURLWithPath: folder)
        panel.prompt = "Choose"
        if panel.runModal() == .OK, let url = panel.url { folder = url.path }
    }
}

@MainActor final class LargeFilesState: ToolScan {
    static let shared = LargeFilesState()
    // Remembered between starts (missing-settings audit, as Windows and Linux): the folder, the size and Show Up To.
    @Published var minimum: Int64 = 100 * FileTools.mb { didSet { AppModel.shared.remember("largefiles.minsize", "\(minimum)") } }
    @Published var limit = 1000 { didSet { AppModel.shared.remember("largefiles.limit", "\(limit)") } }
    @Published var files: [FoundFile] = []
    @Published var ticked: Set<String> = []
    /// Set by Disk Analyzer's Find Large Files Here (as Windows and Linux): the page scans as soon as it shows.
    var scanWhenShown = false
    private var folderWatch: AnyCancellable?

    override init() {
        super.init()
        let settings = AppModel.shared.settings
        minimum = Int64(settings.choice("largefiles.minsize", "\(100 * FileTools.mb)")) ?? 100 * FileTools.mb
        limit = LargeFileLimits.normalize(settings.choice("largefiles.limit", 1000))
        let saved = settings.choice("largefiles.folder", "")
        if !saved.isEmpty && FileManager.default.fileExists(atPath: saved) { folder = saved }
        folderWatch = $folder.dropFirst().sink { AppModel.shared.remember("largefiles.folder", $0) }
    }
}

@MainActor final class EmptyFoldersState: ToolScan {
    static let shared = EmptyFoldersState()
    @Published var folders: [EmptyFolder] = []
    @Published var ticked: Set<String> = []
}

@MainActor final class DuplicatesState: ToolScan {
    static let shared = DuplicatesState()
    // Remembered between starts (missing-settings audit, as Windows and Linux): Advanced's size and hidden files, where Simple
    // looks and its folder, and Advanced's folder. Simple always searches with its own picks (1 MB, no hidden files).
    @Published var minimum: Int64 = FileTools.mb { didSet { AppModel.shared.remember("duplicates.minsize", "\(minimum)") } }
    @Published var skipHidden = true { didSet { AppModel.shared.remember("duplicates.hidden", skipHidden ? "true" : "false") } }
    @Published var groups: [DuplicateGroup] = []
    @Published var ticked: Set<String> = []
    /// Simple (the Windows edition's one-click audit): where to look, then Scan Now; identical files 1 MB and up,
    /// no hidden files, the likely original kept and the rest ticked, always to the Trash.
    @Published var simple = true
    @Published var place = "home" { didSet { AppModel.shared.remember("duplicates.place", place) } }   // "home", "drives" or "folder"
    @Published var simpleFolder = Paths.home { didSet { AppModel.shared.remember("duplicates.simplefolder", simpleFolder) } }
    private var folderWatch: AnyCancellable?

    override init() {
        super.init()
        simple = AppModel.shared.startsSimple("duplicates")
        let settings = AppModel.shared.settings
        minimum = Int64(settings.choice("duplicates.minsize", "\(FileTools.mb)")) ?? FileTools.mb
        skipHidden = settings.choice("duplicates.hidden", true)
        let savedPlace = settings.choice("duplicates.place", "home")
        place = ["home", "drives", "folder"].contains(savedPlace) ? savedPlace : "home"
        let savedSimple = settings.choice("duplicates.simplefolder", "")
        if !savedSimple.isEmpty && FileManager.default.fileExists(atPath: savedSimple) { simpleFolder = savedSimple }
        if place == "folder" && simpleFolder == Paths.home { place = "home" }
        let saved = settings.choice("duplicates.folder", "")
        if !saved.isEmpty && FileManager.default.fileExists(atPath: saved) { folder = saved }
        folderWatch = $folder.dropFirst().sink { AppModel.shared.remember("duplicates.folder", $0) }
    }
}

@MainActor final class DiskState: ToolScan {
    static let shared = DiskState()
    @Published var report: DiskReport?
    @Published var showLargest = false
}

// MARK: Shared parts

/// Folder, Choose Folder…, Scan or Stop, and the progress line.
struct ScanBar: View {
    @ObservedObject var scan: ToolScan
    var verb = "Scan"
    var start: () -> Void
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 12) {
                Image(systemName: "folder").foregroundStyle(theme.muted).accessibilityHidden(true)
                Text(Paths.display(scan.folder)).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    .lineLimit(1).truncationMode(.middle)
                Button("Choose Folder…") { scan.chooseFolder() }.kcButton(.secondary).disabled(scan.working)
                Spacer()
                if scan.working {
                    Button("Stop") { scan.stop() }.kcButton(.danger)
                } else {
                    Button(verb) { start() }.kcButton(.primary).keyboardShortcut(.defaultAction)
                }
            }
            if !scan.status.isEmpty {
                HStack(spacing: 8) {
                    if scan.working { ProgressView().controlSize(.small) }
                    Caption(scan.status)
                }
            }
        }
    }
}

/// A file tool's top card, laid out as the Troubleshooter (Ted, 2026-12-24, as Windows and Linux): the question, the short answer,
/// the folder, the big Scan Now and Stop under it while it runs.
struct BigScanCard<Middle: View, Under: View>: View {
    @ObservedObject var scan: ToolScan
    var question: String
    var intro: String
    var help: String
    var showFolder = true
    var start: () -> Void
    @ViewBuilder var middle: () -> Middle
    @ViewBuilder var under: () -> Under
    @Environment(\.theme) private var theme

    var body: some View {
        ScanCard(question: question, headline: scan.status.isEmpty ? intro : scan.status,
                 button: ScanNowButton(help: help, busy: scan.working, percent: scan.percent) { start() },
                 middle: {
                     if showFolder {
                         HStack(spacing: 12) {
                             Image(systemName: "folder").foregroundStyle(theme.muted).accessibilityHidden(true)
                             Text(Paths.display(scan.folder)).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                                 .lineLimit(1).truncationMode(.middle)
                             Button("Choose Folder…") { scan.chooseFolder() }.kcButton(.secondary).disabled(scan.working)
                         }
                     }
                     middle()
                 },
                 under: {
                     if scan.working {
                         Button("Stop") { scan.stop() }.kcButton(.danger)
                     } else {
                         under()
                     }
                 })
    }
}

/// The bottom row of a list: what's ticked and the buttons.
struct TickFooter<Buttons: View>: View {
    var text: String
    @ViewBuilder var buttons: Buttons
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(spacing: 10) {
            Text(text).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            Spacer()
            buttons
        }
    }
}

/// The list box every tool draws its rows in.
struct ListBox<Content: View>: View {
    @ViewBuilder var content: Content
    @Environment(\.theme) private var theme

    var body: some View {
        ScrollView { LazyVStack(spacing: 0) { content } }
            .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
            .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(theme.line, lineWidth: 1))
            .frame(maxHeight: .infinity)
    }
}

/// A file or folder row with a tick box.
struct TickRow: View {
    var id: String
    var ticked: Bool
    var title: String
    var detail: String
    var trailing: String
    var alternate: Bool
    var toggle: (Bool) -> Void
    /// Move to Trash on the right-click menu (the Windows edition's Move to Recycle Bin); it gets what went.
    var removed: ((Set<String>) -> Void)? = nil
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(spacing: 10) {
            Toggle(title, isOn: Binding(get: { ticked }, set: toggle)).toggleStyle(KCCheckboxStyle()).labelsHidden()
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).lineLimit(1).truncationMode(.middle)
                Text(detail).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).truncationMode(.middle)
            }
            Spacer(minLength: 8)
            Text(trailing).font(theme.body(13)).foregroundStyle(theme.text).monospacedDigit()
            Button { AppModel.shared.reveal(id) } label: { Image(systemName: "magnifyingglass.circle") }
                .buttonStyle(.plain).foregroundStyle(theme.muted).help("Show in Finder").accessibilityLabel("Show \(title) in Finder")
        }
        .padding(.horizontal, 12).padding(.vertical, 7)
        .background(alternate ? theme.rowAlt : Color.clear)
        .contentShape(Rectangle())
        .onTapGesture { toggle(!ticked) }
        // Right-click, as every list in the Windows and Linux editions (Ted, 2026-12-06).
        .contextMenu {
            Button("Show in Finder") { AppModel.shared.reveal(id) }
            Button("Copy Path") { copyPath(id) }
            Button(ticked ? "Untick" : "Tick") { toggle(!ticked) }
            if let removed {
                Divider()
                Button("Move to Trash") { confirmTrash([id], bytes: nil, what: "item", then: removed) }
            }
        }
    }
}

@MainActor
func copyPath(_ path: String) {
    NSPasteboard.general.clearContents()
    NSPasteboard.general.setString(path, forType: .string)
}

func plural(_ count: Int, _ word: String, _ many: String? = nil) -> String {
    "\(count.formatted()) \(count == 1 ? word : many ?? word + "s")"
}

/// Moves paths to the Trash after one question, then reports what didn't move.
@MainActor
func confirmTrash(_ paths: [String], bytes: Int64?, what: String, then: @escaping (Set<String>) -> Void) {
    guard !paths.isEmpty else { AppModel.shared.tell("Nothing Ticked", "Tick at least one item first."); return }
    let size = bytes.map { " (\(formatBytes($0)))" } ?? ""
    AppModel.shared.ask(DialogRequest(title: "Move \(plural(paths.count, what)) to the Trash?",
                                      message: "\(plural(paths.count, what))\(size) go to the Trash. You can put them back from the Trash until you empty it.",
                                      confirm: "Move to Trash", danger: true) {
        Task.detached(priority: .userInitiated) {
            let (_, failed) = FileTools.moveToTrash(paths)
            await MainActor.run {
                let gone = Set(paths).subtracting(failed.keys)
                then(gone)
                if !failed.isEmpty {
                    let lines = failed.sorted { $0.key < $1.key }.prefix(8).map { "\(Paths.display($0.key)): \($0.value)" }
                    AppModel.shared.tell("Some Items Weren't Moved", lines.joined(separator: "\n"))
                }
            }
        }
    })
}

// MARK: Large Files

struct LargeFilesView: View {
    @ObservedObject var state = LargeFilesState.shared
    @StateObject private var drag = TickDrag()
    @Environment(\.theme) private var theme
    static let sizes: [(Int64, String)] = [(50 * FileTools.mb, "50 MB"), (100 * FileTools.mb, "100 MB"), (500 * FileTools.mb, "500 MB"),
                                           (FileTools.gb, "1 GB")]

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Large Files", subtitle: "The biggest files in a folder, largest first. Hidden files and other drives are skipped.")
            BigScanCard(scan: state, question: "What's Taking Up Space?",
                        intro: "Press Scan Now to find the biggest files in this folder. Hidden files and other drives are skipped.",
                        help: "Finds the biggest files in the folder. Changes nothing.", start: { scan() },
                        middle: { EmptyView() }, under: { EmptyView() })
                .onAppear { if state.scanWhenShown && !state.working { state.scanWhenShown = false; scan() } }
            if state.scanned || state.working {
            HStack(spacing: 12) {
                Spacer()
                Button("Select All") { state.ticked = Set(state.files.prefix(state.limit).map(\.path)) }.kcButton(.secondary).disabled(state.files.isEmpty)
                Button("Untick All") { state.ticked = [] }.kcButton(.secondary).disabled(state.ticked.isEmpty)
            }
            ListBox {
                ForEach(Array(state.files.prefix(state.limit).enumerated()), id: \.element.id) { index, file in
                    TickRow(id: file.path, ticked: state.ticked.contains(file.path), title: file.name,
                            detail: "\(Paths.display(file.folder)) · \(Date(timeIntervalSince1970: file.modified).formatted(date: .abbreviated, time: .omitted))",
                            trailing: formatBytes(file.size), alternate: index % 2 == 1, toggle: { on in tick([file.path], on) },
                            removed: { gone in state.files.removeAll { gone.contains($0.path) }; state.ticked.subtract(gone) })
                        .tickDragRow(file.path, drag: drag, isTicked: { state.ticked.contains($0) }, apply: tick)
                }
                if state.files.isEmpty {
                    Caption(state.working ? "Looking for large files…" : state.scanned ? "No files that big here." : "Press Scan Now.").padding(20)
                }
                if state.files.count > state.limit {
                    Caption("Showing the \(state.limit.formatted()) largest of \(state.files.count.formatted()) files.").padding(12)
                }
            }
            .tickDragOutline(drag, theme: theme)
            let bytes = state.files.filter { state.ticked.contains($0.path) }.reduce(Int64(0)) { $0 + $1.size }
            TickFooter(text: "\(plural(state.ticked.count, "file")) ticked (\(formatBytes(bytes)))") {
                Button("Move to Trash") {
                    confirmTrash(Array(state.ticked), bytes: bytes, what: "file") { gone in
                        state.files.removeAll { gone.contains($0.path) }
                        state.ticked.subtract(gone)
                    }
                }
                .kcButton(.danger).disabled(state.ticked.isEmpty || state.working)
            }
            } else {
                Spacer(minLength: 0)
            }
            // Advanced (Ted, 2026-12-24, as Windows and Linux): At Least and Show Up To.
            AdvancedSection {
                HStack(spacing: 12) {
                    Caption("At least:")
                    Segmented(options: LargeFilesView.sizes.map { ("\($0.0)", $0.1) },
                              selection: Binding(get: { "\(state.minimum)" }, set: { state.minimum = Int64($0) ?? state.minimum }))
                    // Show Up To (missing-settings audit, as Windows and Linux): how many of the biggest files the list shows.
                    Caption("Show up to:").padding(.leading, 8)
                    Picker("Show Up To", selection: $state.limit) {
                        ForEach(LargeFileLimits.choices, id: \.self) { Text("\($0.formatted()) Files").tag($0) }
                    }.labelsHidden().fixedSize()
                    Spacer()
                }
            }
        }
        .padding(28)
        .resumesScan(state) { scan() }
    }

    private func tick(_ ids: [String], _ on: Bool) {
        if on { state.ticked.formUnion(ids) } else { state.ticked.subtract(ids) }
    }

    private func scan() {
        let folder = state.folder, minimum = state.minimum
        state.files = []
        state.ticked = []
        state.run("Scanning") { cancel, progress in
            FileTools.findLargeFiles(folder, minSize: minimum, cancel: cancel, progress: progress, fraction: { share in
                Task { @MainActor in if LargeFilesState.shared.working { LargeFilesState.shared.percent = Int(share * 100) } }
            })
        } done: { state.files = $0 }
    }
}

// MARK: Empty Folders

struct EmptyFoldersView: View {
    @ObservedObject var state = EmptyFoldersState.shared
    @StateObject private var drag = TickDrag()
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Empty Folders", subtitle: "Folders with nothing in them. Your own folders, your Library, hidden folders, apps and system folders are never offered.")
            BigScanCard(scan: state, question: "Any Empty Folders?",
                        intro: "Press Scan Now to find folders with nothing in them. Your own folders, your Library, hidden folders, apps and system folders are never offered.",
                        help: "Finds folders with nothing in them. Changes nothing.", start: { scan() },
                        middle: { EmptyView() },
                        under: {
                            // Find and Remove (the Windows edition's one-click audit): search, tick every empty folder, one question.
                            Button { scan(thenRemove: true) } label: { Label("Find and Remove", systemImage: "trash") }
                                .kcButton(.secondary)
                                .help("Searches, ticks every empty folder found and moves them to the Trash after one question.")
                        })
            if state.scanned || state.working {
            HStack(spacing: 12) {
                Spacer()
                Button("Select All") { state.ticked = Set(state.folders.map(\.path)) }.kcButton(.secondary).disabled(state.folders.isEmpty)
                Button("Untick All") { state.ticked = [] }.kcButton(.secondary).disabled(state.ticked.isEmpty)
            }
            ListBox {
                ForEach(Array(state.folders.enumerated()), id: \.element.id) { index, folder in
                    TickRow(id: folder.path, ticked: state.ticked.contains(folder.path), title: (folder.path as NSString).lastPathComponent,
                            detail: Paths.display((folder.path as NSString).deletingLastPathComponent),
                            trailing: folder.nested == 0 ? "" : "+ \(plural(folder.nested, "empty folder"))", alternate: index % 2 == 1) { on in
                        tick([folder.path], on)
                    }
                    .tickDragRow(folder.path, drag: drag, isTicked: { state.ticked.contains($0) }, apply: tick)
                }
                if state.folders.isEmpty {
                    Caption(state.working ? "Looking for empty folders…" : state.scanned ? "No empty folders here." : "Press Scan Now.").padding(20)
                }
            }
            .tickDragOutline(drag, theme: theme)
            TickFooter(text: "\(plural(state.ticked.count, "folder")) ticked") {
                Button("Move to Trash") { remove() }
                .kcButton(.danger).disabled(state.ticked.isEmpty || state.working)
            }
            } else {
                Spacer(minLength: 0)
            }
        }
        .padding(28)
        .resumesScan(state) { scan() }
    }

    private func tick(_ ids: [String], _ on: Bool) {
        if on { state.ticked.formUnion(ids) } else { state.ticked.subtract(ids) }
    }

    private func remove() {
        // Checked again right before: still empty and still allowed.
        let ready = state.ticked.filter { FileTools.canOfferEmpty($0) && FileTools.stillEmpty($0) }
        if ready.count < state.ticked.count {
            AppModel.shared.showNotice("\(plural(state.ticked.count - ready.count, "folder")) changed since the search and stay.")
        }
        confirmTrash(Array(ready).sorted(), bytes: nil, what: "folder") { gone in
            state.folders.removeAll { gone.contains($0.path) }
            state.ticked = []
        }
    }

    private func scan(thenRemove: Bool = false) {
        if let problem = FileTools.emptySearchProblem(state.folder) {
            AppModel.shared.tell("Pick Another Folder", problem)
            return
        }
        let folder = state.folder
        state.folders = []
        state.ticked = []
        state.run("Searching") { cancel, progress in
            FileTools.findEmptyFolders(folder, cancel: cancel, progress: progress)
        } done: { found in
            state.folders = found
            if thenRemove {
                if found.isEmpty { AppModel.shared.tell("No Empty Folders", "Nothing to remove in \(Paths.display(folder)).") }
                else { state.ticked = Set(found.map(\.path)); remove() }
            }
        }
    }
}

// MARK: Duplicate Finder

struct DuplicatesView: View {
    @ObservedObject var state = DuplicatesState.shared
    @ObservedObject private var app = AppModel.shared   // Remove To lives in the settings
    @StateObject private var drag = TickDrag()
    @Environment(\.theme) private var theme
    static let sizes: [(Int64, String)] = [(1, "Any Size"), (FileTools.mb, "1 MB"), (10 * FileTools.mb, "10 MB"),
                                           (100 * FileTools.mb, "100 MB")]

    var body: some View {
        let wasted = state.groups.reduce(Int64(0)) { $0 + $1.wasted }
        VStack(alignment: .leading, spacing: 12) {
            SimpleHeader(title: "Duplicate Finder", subtitle: "Files with exactly the same contents, checked byte for byte. One copy of each always stays.",
                         key: "duplicates", simple: $state.simple)
            // Laid out as the Troubleshooter (Ted, 2026-12-24, as Windows and Linux): where to look sits in the centered card above
            // the big Scan Now; the actions and results show once a search has run.
            BigScanCard(scan: state, question: "Any Duplicate Files?", intro: "Choose where to look, then press Scan Now.",
                        help: "Finds identical files where you chose. Changes nothing until you remove copies.", showFolder: !state.simple,
                        start: { scan() },
                        middle: {
                            if state.simple {
                                simpleWhere
                            } else {
                        HStack(spacing: 8) {
                            Caption("At least:")
                            Segmented(options: DuplicatesView.sizes.map { ("\($0.0)", $0.1) },
                                      selection: Binding(get: { "\(state.minimum)" }, set: { state.minimum = Int64($0) ?? state.minimum }))
                            HStack(spacing: 6) {
                                Toggle("Skip Hidden Files", isOn: $state.skipHidden).toggleStyle(KCCheckboxStyle())
                                Text("Skip Hidden Files").font(theme.body(13)).foregroundStyle(theme.text)
                                    .onTapGesture { state.skipHidden.toggle() }.accessibilityHidden(true)
                            }
                            .padding(.leading, 8)
                        }
                            }
                        }, under: { EmptyView() })
            if state.scanned || state.working {
            HStack(spacing: 12) {
                if !state.groups.isEmpty {
                    Caption("\(plural(state.groups.count, "group")), \(formatBytes(wasted)) in extra copies.")
                }
                Spacer()
                Button(state.simple ? "Tick the Extra Copies Again" : "Keep Original") { state.ticked = Set(FileTools.keepOriginal(state.groups)) }
                    .kcButton(.secondary).disabled(state.groups.isEmpty)
                    .help("Ticks every copy except the likely original in each group: the one without Copy or (1) in its name, outside Downloads, and the oldest.")
                if !state.simple {
                Button("Keep Newest") { state.ticked = Set(FileTools.allButOne(state.groups, keep: "newest")) }
                    .kcButton(.secondary).disabled(state.groups.isEmpty).help("Ticks every copy except the newest in each group.")
                Button("Keep Oldest") { state.ticked = Set(FileTools.allButOne(state.groups, keep: "oldest")) }
                    .kcButton(.secondary).disabled(state.groups.isEmpty).help("Ticks every copy except the oldest in each group.")
                }
                Button("Untick All") { state.ticked = [] }.kcButton(.secondary).disabled(state.ticked.isEmpty)
            }
            ListBox {
                ForEach(state.groups) { group in
                    HStack {
                        Text("\(plural(group.files.count, "copy", "copies")) of \(formatBytes(group.size))")
                            .font(theme.body(13, weight: .bold)).foregroundStyle(theme.text)
                        Spacer()
                        Caption("\(formatBytes(group.wasted)) extra")
                    }
                    .padding(.horizontal, 12).padding(.vertical, 8)
                    .background(theme.surfaceAlt)
                    ForEach(Array(group.files.enumerated()), id: \.element.id) { index, file in
                        TickRow(id: file.path, ticked: state.ticked.contains(file.path), title: file.name,
                                detail: Paths.display(file.folder),
                                trailing: Date(timeIntervalSince1970: file.modified).formatted(date: .abbreviated, time: .shortened),
                                alternate: index % 2 == 1) { on in tick([file.path], on) }
                            .tickDragRow(file.path, drag: drag, isTicked: { state.ticked.contains($0) }, apply: tick)
                    }
                }
                if state.groups.isEmpty {
                    Caption(state.working ? "Comparing files…" : state.scanned ? "No duplicates here."
                            : "Press Scan Now.").padding(20)
                }
            }
            .tickDragOutline(drag, theme: theme)
            if !state.simple { removeToRow }
            TickFooter(text: "\(plural(state.ticked.count, "copy", "copies")) ticked") {
                if !state.simple {
                    Button("Restore…") { restoreMoved() }.kcButton(.secondary)
                        .help("Put copies moved to a folder back where they were")
                }
                Button(state.simple ? "Remove Extra Copies" : toFolder ? "Move to Folder" : "Move to Trash") {
                    let (paths, keptBack) = FileTools.removableDuplicates(state.groups, chosen: state.ticked)
                    if keptBack > 0 {
                        AppModel.shared.showNotice("Every copy of \(plural(keptBack, "file")) was ticked, so the newest copy of each stays.")
                    }
                    let sizes = Dictionary(state.groups.flatMap { g in g.files.map { ($0.path, g.size) } }, uniquingKeysWith: { a, _ in a })
                    if !state.simple && toFolder {
                        moveToFolder(paths)
                        return
                    }
                    confirmTrash(paths, bytes: paths.reduce(Int64(0)) { $0 + (sizes[$1] ?? 0) }, what: "file") { gone in removed(gone) }
                }
                .kcButton(.danger).disabled(state.ticked.isEmpty || state.working)
            }
            } else {
                Spacer(minLength: 0)
            }
        }
        .padding(28)
        .resumesScan(state) { scan() }
    }

    private func tick(_ ids: [String], _ on: Bool) {
        if on { state.ticked.formUnion(ids) } else { state.ticked.subtract(ids) }
    }

    private func removed(_ gone: Set<String>) {
        state.groups = state.groups.compactMap { group in
            var g = group
            g.files.removeAll { gone.contains($0.path) }
            return g.files.count > 1 ? g : nil
        }
        state.ticked.subtract(gone)
    }

    // Remove To (as Windows and Linux): the Trash, or a folder with a report and Restore.
    private var toFolder: Bool { AppModel.shared.settings.duplicateRemoveTo == "folder" }

    private var removeToRow: some View {
        HStack(spacing: 8) {
            Caption("Remove to:")
            Segmented(options: [("trash", "Trash"), ("folder", "A Folder")],
                      selection: Binding(get: { AppModel.shared.settings.duplicateRemoveTo }, set: { value in
                          AppModel.shared.settings.duplicateRemoveTo = value
                          if value == "folder" && AppModel.shared.settings.duplicateMoveFolder.isEmpty { chooseMoveFolder() }
                      }))
            if toFolder {
                let folder = AppModel.shared.settings.duplicateMoveFolder
                Caption(folder.isEmpty ? "No folder chosen yet" : Paths.display(folder)).lineLimit(1).truncationMode(.middle)
                Button("Choose…") { chooseMoveFolder() }.kcButton(.secondary)
            }
            Spacer()
        }
    }

    private func chooseMoveFolder() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.allowsMultipleSelection = false
        panel.prompt = "Choose"
        if panel.runModal() == .OK, let url = panel.url { AppModel.shared.settings.duplicateMoveFolder = url.path }
    }

    private func moveToFolder(_ paths: [String]) {
        let target = AppModel.shared.settings.duplicateMoveFolder
        guard !target.isEmpty, FileManager.default.fileExists(atPath: target) else { chooseMoveFolder(); return }
        let chosen = Set(paths)
        let files = state.groups.flatMap(\.files).filter { chosen.contains($0.path) }
        let kept = DuplicateMover.keptCopies(state.groups, moving: chosen)
        AppModel.shared.ask(DialogRequest(title: "Move \(plural(files.count, "file")) to a Folder?",
                                          message: "They move to a new Duplicates folder in \(Paths.display(target)), with a report of where each was. Restore puts them back.",
                                          confirm: "Move", danger: false) {
            let (batch, failed) = DuplicateMover.move(files, to: target, kept: kept)
            removed(Set(batch.moves.map(\.source)))
            ActivityLog.log("Duplicate Finder", "Moved \(plural(batch.moves.count, "file")) to \(batch.folder)")
            if !failed.isEmpty { AppModel.shared.tell("Some Files Weren't Moved", "\(plural(failed.count, "file")) stayed where they were.") }
        })
    }

    private func restoreMoved() {
        let target = AppModel.shared.settings.duplicateMoveFolder
        guard let batch = DuplicateMover.batches(in: target).first(where: { $0.moves.contains { $0.restored.isEmpty } }) else {
            AppModel.shared.tell("Nothing to Restore", "No copies moved to a folder are waiting to go back.")
            return
        }
        let waiting = batch.moves.filter { $0.restored.isEmpty }.count
        AppModel.shared.ask(DialogRequest(title: "Restore \(plural(waiting, "file"))?",
                                          message: "The copies moved on \(batch.moved) go back where they were.", confirm: "Restore", danger: false) {
            let (count, failed) = DuplicateMover.restore(batch)
            AppModel.shared.showNotice("Put back \(plural(count, "file")).\(failed.isEmpty ? "" : " \(plural(failed.count, "file")) couldn't go back.")")
        })
    }

    /// Simple's Where to Look: My Files, Every Drive or A Folder, then Scan Now.
    private var simpleWhere: some View {
        VStack(alignment: .leading, spacing: 10) {
            ChoiceCard(title: "My Files", caption: "Your home folder, without hidden files.",
                       picked: state.place == "home", pick: { state.place = "home" })
            ChoiceCard(title: "Every Drive", caption: "Your home folder and the drives you've plugged in. System folders are never searched.",
                       picked: state.place == "drives", pick: { state.place = "drives" })
            ChoiceCard(title: "A Folder", caption: "Only the folder you pick, and the folders inside it.",
                       picked: state.place == "folder", pick: {
                           state.place = "folder"
                           if state.simpleFolder == Paths.home { pickFolder() }
                       }) {
                HStack(spacing: 10) {
                    Caption(Paths.display(state.simpleFolder)).lineLimit(1).truncationMode(.middle)
                    Button("Change Folder…") { pickFolder() }.kcButton(.secondary)
                }
            }
            Caption("Scan Now finds files that are exactly the same, 1 MB and bigger, and ticks every copy except the likely original in each set. Then Remove Extra Copies sends the ticked copies to the Trash.")
        }
        .frame(maxWidth: 560)
    }

    private func pickFolder() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = false
        panel.directoryURL = URL(fileURLWithPath: state.simpleFolder)
        panel.prompt = "Choose"
        if panel.runModal() == .OK, let url = panel.url { state.simpleFolder = url.path }
    }

    private func scan() {
        let simple = state.simple
        let roots: [String] = !simple ? [state.folder]
            : state.place == "drives" ? FileTools.everyDriveRoots() : [state.place == "folder" ? state.simpleFolder : Paths.home]
        let minimum = simple ? FileTools.mb : state.minimum, skipHidden = simple ? true : state.skipHidden
        state.groups = []
        state.ticked = []
        state.run("Comparing") { cancel, progress in
            FileTools.findDuplicates(roots: roots, minSize: minimum, skipHidden: skipHidden, cancel: cancel, progress: progress)
        } done: { groups in
            state.groups = groups
            if simple { state.ticked = Set(FileTools.keepOriginal(groups)) }
        }
    }
}

// MARK: Disk Analyzer

struct DiskAnalyzerView: View {
    @ObservedObject var state = DiskState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Disk Analyzer", subtitle: "What takes up the space in a folder. Click a folder to look inside it.")
            ScanBar(scan: state) { scan() }
            if let report = state.report {
                HStack(spacing: 12) {
                    Text("\(formatBytes(report.total)) in \(plural(report.files, "file"))").font(theme.display(18)).foregroundStyle(theme.text)
                    if report.unreadable > 0 { Caption("\(plural(report.unreadable, "folder")) couldn't be read.") }
                    Spacer()
                    if report.root != "/" && !state.working {
                        Button("Up One Folder") {
                            state.folder = (report.root as NSString).deletingLastPathComponent
                            scan()
                        }
                        .kcButton(.secondary)
                    }
                    // Find Large Files Here (as Windows 0.9.37 and Linux, audit 2026-12-24): the biggest files anywhere in this folder.
                    if !state.working {
                        Button("Find Large Files Here") {
                            LargeFilesState.shared.folder = report.root
                            LargeFilesState.shared.scanWhenShown = true
                            AppModel.shared.page = .large
                        }
                        .kcButton(.secondary)
                        .help("Opens Large Files and searches this folder for its biggest files.")
                    }
                    Segmented(options: [("folders", "Folders"), ("largest", "Largest Files")],
                              selection: Binding(get: { state.showLargest ? "largest" : "folders" }, set: { state.showLargest = $0 == "largest" }))
                }
            }
            ListBox {
                if let report = state.report {
                    if state.showLargest {
                        ForEach(Array(report.largest.enumerated()), id: \.element.id) { index, file in
                            row(name: file.name, detail: Paths.display(file.folder), size: file.size, total: report.total,
                                alternate: index % 2 == 1, icon: "doc", path: file.path, open: nil)
                        }
                    } else {
                        ForEach(Array(report.entries.enumerated()), id: \.element.id) { index, entry in
                            row(name: entry.name, detail: plural(entry.files, "file"), size: entry.size, total: report.total,
                                alternate: index % 2 == 1, icon: entry.isFolder ? "folder.fill" : "doc.on.doc", path: entry.path,
                                open: entry.isFolder ? { state.folder = entry.path; scan() } : nil)
                        }
                    }
                } else {
                    Caption(state.working ? "Measuring…" : "Pick a folder, or your whole Mac (/), and press Scan.").padding(20)
                }
            }
        }
        .padding(28)
        .resumesScan(state) { scan() }
    }

    private func row(name: String, detail: String, size: Int64, total: Int64, alternate: Bool, icon: String, path: String,
                     open: (() -> Void)?) -> some View {
        let share = total > 0 ? Double(size) / Double(total) : 0
        return HStack(spacing: 10) {
            Image(systemName: icon).foregroundStyle(theme.accentText).frame(width: 18).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 1) {
                Text(name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).lineLimit(1).truncationMode(.middle)
                Text(detail).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).truncationMode(.middle)
            }
            Spacer(minLength: 8)
            ZStack(alignment: .leading) {
                Capsule().fill(theme.surfaceAlt)
                Capsule().fill(theme.accent).frame(width: max(2, 140 * share))
            }
            .frame(width: 140, height: 8)
            .accessibilityHidden(true)
            Text(FileTools.share(size, of: total)).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 40, alignment: .trailing)
            Text(formatBytes(size)).font(theme.body(13)).foregroundStyle(theme.text).monospacedDigit().frame(width: 80, alignment: .trailing)
            Button { AppModel.shared.reveal(path) } label: { Image(systemName: "magnifyingglass.circle") }
                .buttonStyle(.plain).foregroundStyle(theme.muted).help("Show in Finder").accessibilityLabel("Show \(name) in Finder")
        }
        .padding(.horizontal, 12).padding(.vertical, 7)
        .background(alternate ? theme.rowAlt : Color.clear)
        .contentShape(Rectangle())
        .onTapGesture { if !state.working { open?() } }
        .contextMenu {
            if let open { Button("Look Inside") { if !state.working { open() } } }
            Button("Show in Finder") { AppModel.shared.reveal(path) }
            Button("Copy Path") { copyPath(path) }
            Divider()
            Button("Move to Trash") { confirmTrash([path], bytes: size, what: "item") { _ in scan() } }
        }
        .accessibilityElement(children: .combine)
        .accessibilityHint(open == nil ? "" : "Looks inside this folder")
        .accessibilityAction { if !state.working { open?() } }
    }

    private func scan() {
        let folder = state.folder
        state.run("Measuring") { cancel, progress in
            FileTools.analyzeDisk(folder, cancel: cancel, progress: progress)
        } done: { state.report = $0 }
    }
}
