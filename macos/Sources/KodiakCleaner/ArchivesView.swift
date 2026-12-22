import AppKit
import KodiakCore
import SwiftUI
import UniformTypeIdentifiers

/// Archives (as the Windows edition's Archives and Discs and the Linux edition): an archive editor with the same toolbar
/// groups (File, Edit, Extract, Tools, one open at a time), an address bar, a folders tree beside the files, a right-click
/// menu and a status bar that measures against a disc. Logic in KodiakCore/ArchiveEditor.swift; nothing changes until Save.
@MainActor
final class ArchivesState: ObservableObject {
    static let shared = ArchivesState()
    @Published var session: ArchiveSession?
    @Published var folder = ""
    @Published var selection = Set<String>()
    @Published var openGroup: String? = "file"
    @Published var busy = ""
    @Published var disc = 1
    @Published var revision = 0
    @Published var naming: Naming?

    struct Naming: Identifiable {
        let id = UUID()
        var title: String
        var text: String
        var done: (String) -> Void
    }

    /// The open file's path (Virtual Drives' Browse Image and USB Writer's Use Image Open in Archives read it).
    var archive: String { session?.path ?? "" }

    func changed() { revision += 1 }

    private func fail(_ title: String, _ error: Error) {
        AppModel.shared.tell(title, (error as? ArchiveError)?.message ?? error.localizedDescription)
    }

    /// Runs slow work off the main thread with a busy line, then `done` on the main thread.
    func work<T: Sendable>(_ text: String, _ job: @escaping @Sendable () throws -> T, failTitle: String, done: @escaping (T) -> Void) {
        guard busy.isEmpty else { return }
        busy = text
        Task.detached(priority: .userInitiated) {
            let result = Result { try job() }
            await MainActor.run {
                let state = ArchivesState.shared
                state.busy = ""
                switch result {
                case .success(let value): done(value)
                case .failure(let error): state.fail(failTitle, error)
                }
                state.changed()
            }
        }
    }

    /// Asks before throwing away changes that weren't saved.
    func askUnsaved(_ then: @escaping () -> Void) {
        guard let session, session.dirty else { then(); return }
        AppModel.shared.ask(DialogRequest(title: "Discard the Changes?", message: "\(session.title) has changes that aren't saved. They'll be lost.",
                                          confirm: "Discard Changes", danger: true, action: then))
    }

    // MARK: File

    func choose() {
        askUnsaved {
            let panel = NSOpenPanel()
            panel.canChooseDirectories = false
            panel.prompt = "Open"
            if panel.runModal() == .OK, let url = panel.url { self.openNow(url.path) }
        }
    }

    func open(_ path: String) { askUnsaved { self.openNow(path) } }

    private func openNow(_ path: String) {
        guard ArchiveEditor.formatOf(path) != nil else {
            AppModel.shared.tell("That Isn't an Archive", "Kodiak Cleaner opens \(ArchiveEditor.opens).")
            return
        }
        work("Opening \((path as NSString).lastPathComponent)…", { try ArchiveSession(open: path) }, failTitle: "It Couldn't Be Opened") { session in
            self.session?.close()
            self.session = session
            self.folder = ""
            self.selection = []
        }
    }

    func new(_ format: String) {
        askUnsaved {
            self.session?.close()
            self.session = ArchiveSession(new: format)
            self.folder = ""
            self.selection = []
            self.changed()
        }
    }

    func close() {
        askUnsaved {
            self.session?.close()
            self.session = nil
            self.folder = ""
            self.selection = []
            self.changed()
        }
    }

    func save() {
        guard let session else { return }
        if session.path.isEmpty || !ArchiveEditor.writable.contains(session.format) { saveAs(session.format == "other" ? "zip" : session.format); return }
        work("Saving \(session.title)…", { try session.save() }, failTitle: "It Wasn't Saved") { count in
            AppModel.shared.showNotice("Saved \(plural(count, "file")) in \(session.title).")
        }
    }

    func saveAs(_ format: String) {
        guard let session else { return }
        let panel = NSSavePanel()
        panel.nameFieldStringValue = ArchiveEditor.saveAsName(session, format)
        if !session.path.isEmpty { panel.directoryURL = URL(fileURLWithPath: (session.path as NSString).deletingLastPathComponent) }
        panel.prompt = "Save"
        guard panel.runModal() == .OK, var target = panel.url?.path else { return }
        if !target.lowercased().hasSuffix(ArchiveEditor.ending(format)) { target += ArchiveEditor.ending(format) }
        let wasOpen = session.path
        work("Saving \((target as NSString).lastPathComponent)…", { try session.save(to: target, as: format) }, failTitle: "It Wasn't Saved") { count in
            AppModel.shared.showNotice("Saved \(plural(count, "file")) as \((target as NSString).lastPathComponent).")
            if !wasOpen.isEmpty && wasOpen != target { self.openNow(target) }
        }
    }

    // MARK: Edit

    func addFiles(folders: Bool) {
        guard let session else { return }
        let panel = NSOpenPanel()
        panel.allowsMultipleSelection = true
        panel.canChooseDirectories = folders
        panel.canChooseFiles = !folders
        panel.prompt = "Add"
        guard panel.runModal() == .OK else { return }
        let count = session.add(panel.urls.map(\.path), to: folder)
        AppModel.shared.showNotice(count == 0 ? "Nothing was added." : "Added \(plural(count, "file")). Click Save to keep them.")
        changed()
    }

    func add(_ paths: [String]) {
        guard let session else { return }
        session.add(paths, to: folder)
        changed()
    }

    func newFolder() {
        guard let session else { return }
        naming = Naming(title: "New Folder", text: session.unique(folder, "New Folder")) { name in
            self.selection = [session.newFolder(in: self.folder, name: name)]
            self.changed()
        }
    }

    func rename(_ key: String? = nil) {
        guard let session, let key = key ?? (selection.count == 1 ? selection.first : nil), let item = session.items[key] else { return }
        naming = Naming(title: "Rename", text: item.name) { name in
            do { self.selection = [try session.rename(key, to: name)] } catch { self.fail("It Wasn't Renamed", error) }
            self.changed()
        }
    }

    func delete(_ keys: [String]? = nil) {
        guard let session else { return }
        let keys = keys ?? Array(selection)
        guard !keys.isEmpty else { return }
        AppModel.shared.ask(DialogRequest(title: "Delete \(keys.count == 1 ? (keys[0] as NSString).lastPathComponent : plural(keys.count, "item"))?",
                                          message: "They come out of the archive when you click Save. Nothing on this Mac is deleted.",
                                          confirm: "Delete", danger: true) {
            session.delete(keys)
            self.selection = []
            self.changed()
        })
    }

    func editFile(_ key: String? = nil) {
        guard let session, let key = key ?? (selection.count == 1 ? selection.first : nil), session.items[key]?.folder == false else { return }
        work("Opening \((key as NSString).lastPathComponent)…", { try session.tempCopy(key) }, failTitle: "It Couldn't Be Opened") { copy in
            NSWorkspace.shared.open(URL(fileURLWithPath: copy))
            AppModel.shared.ask(DialogRequest(title: "Put the Changed File Back?",
                                              message: "\((key as NSString).lastPathComponent) is open in its own app. Change it, save it there, then click Put It Back. It goes into the archive when you click Save.",
                                              confirm: "Put It Back") {
                session.replace(key, with: copy)
                self.changed()
            })
        }
    }

    // MARK: Extract

    func extract(_ keys: [String]? = nil, all: Bool = false) {
        guard let session else { return }
        let keys = all ? nil : (keys ?? (selection.isEmpty ? nil : Array(selection)))
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.prompt = "Extract Here"
        if !session.path.isEmpty { panel.directoryURL = URL(fileURLWithPath: (session.path as NSString).deletingLastPathComponent) }
        guard panel.runModal() == .OK, let target = panel.url?.path else { return }
        let base = keys == nil ? "" : folder
        work("Extracting…", { try session.extract(keys, to: target, base: base) }, failTitle: "It Wasn't Extracted") { result in
            AppModel.shared.showNotice("Extracted \(plural(result.written, "file"))" + (result.kept > 0 ? "; kept \(result.kept) already there." : "."))
            NSWorkspace.shared.open(URL(fileURLWithPath: target))
        }
    }

    // MARK: Tools

    func compress() {
        if session != nil { saveAs("zip"); return }
        let pick = NSOpenPanel()
        pick.allowsMultipleSelection = true
        pick.canChooseDirectories = true
        pick.prompt = "Compress"
        pick.message = "Pick the files and folders to put in a ZIP"
        guard pick.runModal() == .OK, !pick.urls.isEmpty else { return }
        let fresh = ArchiveSession(new: "zip")
        fresh.add(pick.urls.map(\.path))
        session = fresh
        folder = ""
        saveAs("zip")
    }

    func logs() {
        try? FileManager.default.createDirectory(atPath: ArchiveEditor.logFolder, withIntermediateDirectories: true)
        NSWorkspace.shared.open(URL(fileURLWithPath: ArchiveEditor.logFolder))
    }

    var imageOpen: Bool {
        guard let session, !session.path.isEmpty else { return false }
        return VirtualDrives.imageTypes.contains((session.path as NSString).pathExtension.lowercased())
    }

    func mount() {
        guard imageOpen else { return }
        AppModel.shared.page = .virtualdrives
        VirtualDrivesState.shared.open([archive])
    }

    func writeToUsb() {
        guard imageOpen else { return }
        AppModel.shared.page = .usbwriter
        UsbWriterState.shared.setImage(archive)
    }

    // MARK: Browsing

    func activate(_ key: String) {
        guard let session, let item = session.items[key] else { return }
        if item.folder { go(key) } else {
            work("Opening \(item.name)…", { try session.tempCopy(key) }, failTitle: "It Couldn't Be Opened") { copy in
                NSWorkspace.shared.open(URL(fileURLWithPath: copy))
            }
        }
    }

    func go(_ folder: String) {
        self.folder = folder
        selection = []
    }

    func up() {
        guard !folder.isEmpty else { return }
        go((folder as NSString).deletingLastPathComponent)
    }
}

struct ArchivesView: View {
    @ObservedObject var state = ArchivesState.shared
    @Environment(\.theme) private var theme
    private let groups = [("file", "File", "folder"), ("edit", "Edit", "pencil"), ("extract", "Extract", "arrow.down.doc"), ("tools", "Tools", "wrench.and.screwdriver")]

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Archives and Discs", subtitle: "Look inside archives (ZIP, 7Z, RAR and more) and disc images (ISO): take files out, add, change or delete them, or save as another format. Files only change when you click Save.")
            toolbar
            if !state.busy.isEmpty {
                HStack(spacing: 8) { ProgressView().controlSize(.small); Caption(state.busy) }
            }
            if let session = state.session { browser(session) } else { nothingOpen.frame(maxHeight: .infinity) }
            statusBar
        }
        .padding(28)
        .onDrop(of: [.fileURL], isTargeted: nil) { providers in
            for provider in providers {
                _ = provider.loadObject(ofClass: URL.self) { url, _ in
                    guard let path = url?.path else { return }
                    Task { @MainActor in
                        let state = ArchivesState.shared
                        if state.session != nil && ArchiveEditor.formatOf(path) == nil { state.add([path]) } else { state.open(path) }
                    }
                }
            }
            return true
        }
        .sheet(item: $state.naming) { naming in NameSheet(naming: naming) }
    }

    // MARK: Toolbar

    private var toolbar: some View {
        let open = state.session != nil
        return Card {
            HStack(spacing: 8) {
                ForEach(groups, id: \.0) { key, title, icon in
                    Button { state.openGroup = state.openGroup == key ? nil : key } label: {
                        Label(title + " ▾", systemImage: icon)
                    }
                    .kcButton(state.openGroup == key ? .primary : .secondary)
                    .accessibilityAddTraits(state.openGroup == key ? .isSelected : [])
                }
                Button { state.close() } label: { Label("Close", systemImage: "xmark") }.kcButton(.secondary).disabled(!open)
                    .help("Closes the open archive or image. If it has changes that aren't saved, you're asked first.")
                Spacer()
            }
            if let group = state.openGroup {
                HStack(spacing: 12) {
                    switch group {
                    case "file":
                        Menu {
                            ForEach(ArchiveEditor.formats, id: \.id) { f in Button(f.label) { state.new(f.id) } }
                        } label: { Label("New", systemImage: "doc.badge.plus") }.menuStyle(.button).fixedSize()
                        Button { state.choose() } label: { Label("Open…", systemImage: "folder") }.kcButton(.secondary).keyboardShortcut("o")
                        Button { state.save() } label: { Label("Save", systemImage: "square.and.arrow.down") }.kcButton(.secondary)
                            .disabled(!open || state.session?.dirty != true && state.session?.path.isEmpty == false).keyboardShortcut("s")
                        Menu {
                            ForEach(ArchiveEditor.formats, id: \.id) { f in Button(f.label) { state.saveAs(f.id) } }
                        } label: { Label("Save As", systemImage: "square.and.arrow.down.on.square") }.menuStyle(.button).fixedSize().disabled(!open)
                    case "edit":
                        Button { state.addFiles(folders: false) } label: { Label("Add Files…", systemImage: "plus") }.kcButton(.secondary).disabled(!open)
                        Button { state.addFiles(folders: true) } label: { Label("Add Folder…", systemImage: "folder.badge.plus") }.kcButton(.secondary).disabled(!open)
                        Button { state.newFolder() } label: { Label("New Folder", systemImage: "folder.badge.plus") }.kcButton(.secondary).disabled(!open)
                        Button { state.rename() } label: { Label("Rename", systemImage: "pencil") }.kcButton(.secondary).disabled(state.selection.count != 1)
                        Button { state.editFile() } label: { Label("Edit File", systemImage: "doc.text") }.kcButton(.secondary).disabled(!oneFile)
                        Button { state.delete() } label: { Label("Delete", systemImage: "trash") }.kcButton(.secondary).disabled(state.selection.isEmpty)
                            .keyboardShortcut(.delete, modifiers: [])
                    case "extract":
                        Button { state.extract() } label: { Label("Extract…", systemImage: "arrow.down.doc") }.kcButton(.secondary).disabled(state.selection.isEmpty)
                        Button { state.extract(all: true) } label: { Label("Extract All…", systemImage: "tray.and.arrow.down") }.kcButton(.secondary).disabled(!open)
                    default:
                        Button { state.compress() } label: { Label("Compress", systemImage: "archivebox") }.kcButton(.secondary)
                            .help("Makes a ZIP from the open archive, or from files and folders you pick.")
                        Button { state.logs() } label: { Label("Logs", systemImage: "list.bullet.rectangle") }.kcButton(.secondary)
                        Button { state.mount() } label: { Label("Mount", systemImage: "opticaldisc") }.kcButton(.secondary).disabled(!state.imageOpen)
                            .help("Opens the image in Virtual Drives as if it were a real disc.")
                        Button { state.writeToUsb() } label: { Label("Write to USB", systemImage: "externaldrive.badge.plus") }.kcButton(.secondary).disabled(!state.imageOpen)
                            .help("Hands the image to USB Writer.")
                    }
                    Spacer()
                }
            }
        }
    }

    private var oneFile: Bool {
        guard state.selection.count == 1, let key = state.selection.first else { return false }
        return state.session?.items[key]?.folder == false
    }

    // MARK: Nothing open

    private var nothingOpen: some View {
        VStack {
            Spacer()
            Card {
                Text("Nothing Open").font(theme.display(17)).foregroundStyle(theme.text).frame(maxWidth: .infinity)
                Caption("Open an archive or disc image to see what's inside, or drop one anywhere on this page. New makes an empty one to add files to.")
                HStack(spacing: 8) {
                    Spacer()
                    Button { state.choose() } label: { Label("Open…", systemImage: "folder") }.kcButton(.primary)
                    Menu("New") { ForEach(ArchiveEditor.formats, id: \.id) { f in Button(f.label) { state.new(f.id) } } }.menuStyle(.button).fixedSize()
                    Spacer()
                }
                fact("Opens", ArchiveEditor.opens)
                fact("Saves", ArchiveEditor.saves)
                fact("Safe", "Nothing changes until you click Save, and the original stays as it was until the new file is checked.")
            }
            .frame(maxWidth: 760)
            Spacer()
        }
        .frame(maxWidth: .infinity)
    }

    private func fact(_ title: String, _ text: String) -> some View {
        HStack(alignment: .top, spacing: 8) {
            Text(title).font(theme.body(12, weight: .semibold)).foregroundStyle(theme.text).frame(width: 44, alignment: .leading)
            Caption(text)
        }
    }

    // MARK: Browser

    private func browser(_ session: ArchiveSession) -> some View {
        let _ = state.revision
        return VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                Button { state.up() } label: { Image(systemName: "arrow.up") }.kcButton(.secondary).disabled(state.folder.isEmpty)
                    .help("Up One Folder (Backspace)").accessibilityLabel("Up One Folder").keyboardShortcut(.delete, modifiers: [.command])
                Text("/" + state.folder).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).truncationMode(.head)
                    .padding(.horizontal, 10).padding(.vertical, 6).frame(maxWidth: .infinity, alignment: .leading)
                    .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.rowAlt))
                Text(session.title + (session.dirty ? " •" : "")).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Chip(text: session.formatText)
                if session.bootable { Chip(text: "Bootable Image", icon: "power") }
            }
            HStack(alignment: .top, spacing: 10) {
                folderTree(session).frame(width: 220)
                KCTable(columns: [("Name", 0), ("Size", 80), ("Packed", 80), ("Type", 90), ("Modified", 130), ("Status", 90)],
                        rows: session.children(state.folder).map { item in
                            (item.path, [item.name, item.folder ? "" : formatBytes(item.size),
                                         item.folder || item.packed == 0 ? "" : formatBytes(item.packed), ArchiveEditor.typeText(item), item.modified, item.status])
                        },
                        empty: state.folder.isEmpty ? "This archive is empty. Use Edit > Add Files… or drop files on this page." : "This folder is empty.",
                        selection: $state.selection,
                        menu: { keys in
                            let one = keys.count == 1 ? keys[0] : nil
                            let file = one.flatMap { session.items[$0] }.map { !$0.folder } ?? false
                            return [("Delete", true, { state.delete(keys) }),
                                    ("Edit", file, { if let one { state.editFile(one) } }),
                                    ("Extract…", true, { state.extract(keys) }),
                                    ("Open", one != nil, { if let one { state.activate(one) } }),
                                    ("Rename", one != nil, { if let one { state.rename(one) } })]
                        },
                        activate: { state.activate($0) })
            }
            .frame(maxHeight: .infinity)
        }
    }

    private func folderTree(_ session: ArchiveSession) -> some View {
        let rows = [("", 0)] + session.folders().map { ($0.path, $0.depth + 1) }
        return VStack(spacing: 0) {
            Text("Folders").font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted)
                .frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 10).padding(.vertical, 7).background(theme.rowAlt)
            ScrollView {
                LazyVStack(spacing: 0) {
                    ForEach(rows, id: \.0) { path, depth in
                        let on = state.folder == path
                        Text(path.isEmpty ? session.title : (path as NSString).lastPathComponent)
                            .font(theme.body(12, weight: on ? .semibold : .regular)).foregroundStyle(theme.text).lineLimit(1)
                            .padding(.leading, 10 + CGFloat(depth) * 12).padding(.vertical, 6).padding(.trailing, 8)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .background(on ? theme.accentTint : Color.clear)
                            .contentShape(Rectangle())
                            .onTapGesture { state.go(path) }
                            .accessibilityAddTraits(on ? [.isButton, .isSelected] : .isButton)
                            .accessibilityAction { state.go(path) }
                    }
                }
            }
        }
        .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
        .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(theme.line, lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: theme.radiusCard))
    }

    // MARK: Status bar

    private var statusBar: some View {
        let _ = state.revision
        let disc = ArchiveEditor.discs[state.disc]
        let total = state.session?.total() ?? 0
        let picked = state.session.map { s in s.total(Array(state.selection)) } ?? 0
        return HStack(spacing: 12) {
            if let session = state.session {
                Caption("Total: \(plural(session.fileCount, "file")), \(formatBytes(total)). \(ArchiveEditor.fitText(total, disc))")
            } else {
                Caption("Nothing open. The total size, how much of a CD, DVD or Blu-ray it would fill, and what you pick show here.")
            }
            Spacer()
            Menu(disc.label) {
                ForEach(ArchiveEditor.discs.indices, id: \.self) { i in Button(ArchiveEditor.discs[i].label) { state.disc = i } }
            }.menuStyle(.button).fixedSize().help("The disc to measure against.")
            ProgressView(value: min(1, Double(total) / Double(disc.bytes))).frame(width: 160).accessibilityLabel("How Full the Disc Would Be")
            if !state.selection.isEmpty {
                Caption("\(plural(state.selection.count, "item")) picked, \(formatBytes(picked))")
            }
        }
        .padding(.horizontal, 14).padding(.vertical, 10)
        .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
        .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(theme.line, lineWidth: 1))
    }
}

/// New Folder and Rename: one name, OK or Cancel.
private struct NameSheet: View {
    var naming: ArchivesState.Naming
    @State private var text = ""
    @Environment(\.dismiss) private var dismiss
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(naming.title).font(theme.display(17)).foregroundStyle(theme.text)
            TextField("Name", text: $text).textFieldStyle(.roundedBorder).frame(width: 340).onSubmit(done)
            HStack(spacing: 12) {
                Spacer()
                Button("Cancel") { dismiss() }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("OK") { done() }.kcButton(.primary).disabled(ArchiveEditor.validName(text) == nil)
            }
        }
        .padding(22)
        .background(theme.bg)
        .onAppear { text = naming.text }
    }

    private func done() {
        guard ArchiveEditor.validName(text) != nil else { return }
        naming.done(text)
        dismiss()
    }
}
