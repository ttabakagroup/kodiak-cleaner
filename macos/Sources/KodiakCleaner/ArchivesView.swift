import AppKit
import KodiakCore
import SwiftUI
import UniformTypeIdentifiers

/// Archives (as the Windows and Linux editions): see what's inside an archive, extract it, or make a ZIP, TAR or TAR.GZ.
/// Logic in KodiakCore/Archives.swift.
@MainActor
final class ArchivesState: ObservableObject {
    static let shared = ArchivesState()
    @Published var archive = ""
    @Published var entries: [Archives.Entry] = []
    @Published var reading = false
    @Published var busy = false
    @Published var overwrite = false
    @Published var status = ""

    func choose() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = false
        panel.prompt = "Open"
        if panel.runModal() == .OK, let url = panel.url { open(url.path) }
    }

    func open(_ path: String) {
        guard Archives.isArchive(path) else {
            AppModel.shared.tell("That Isn't an Archive", "Pick a ZIP, TAR, TAR.GZ, 7Z, RAR, ISO, XAR or CAB file.")
            return
        }
        reading = true
        Task.detached(priority: .userInitiated) {
            let result = Result { try Archives.entries(path) }
            await MainActor.run {
                let state = ArchivesState.shared
                state.reading = false
                switch result {
                case .success(let found):
                    state.archive = path
                    state.entries = found
                    state.status = "\((path as NSString).lastPathComponent): \(Archives.summary(found))"
                case .failure(let error):
                    AppModel.shared.tell("It Couldn't Be Opened", (error as? ArchiveError)?.message ?? error.localizedDescription)
                }
            }
        }
    }

    func extractTo() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.prompt = "Extract Here"
        panel.directoryURL = URL(fileURLWithPath: (archive as NSString).deletingLastPathComponent)
        if panel.runModal() == .OK, let url = panel.url { extract(to: url.path) }
    }

    func extract(to folder: String?) {
        guard !archive.isEmpty, !busy else { return }
        busy = true
        status = "Extracting…"
        let path = archive, overwrite = self.overwrite
        Task.detached(priority: .userInitiated) {
            let result = Result { try Archives.extract(path, to: folder, overwrite: overwrite) }
            await MainActor.run {
                let state = ArchivesState.shared
                state.busy = false
                switch result {
                case .success(let folder):
                    state.status = "Extracted to \(folder)." + (overwrite ? "" : " Files already there were kept.")
                    NSWorkspace.shared.open(URL(fileURLWithPath: folder))
                case .failure(let error):
                    state.status = ""
                    AppModel.shared.tell("It Wasn't Extracted", (error as? ArchiveError)?.message ?? error.localizedDescription)
                }
            }
        }
    }

    func create() {
        let pick = NSOpenPanel()
        pick.allowsMultipleSelection = true
        pick.canChooseDirectories = true
        pick.prompt = "Choose"
        pick.message = "Pick the files and folders for the archive"
        guard pick.runModal() == .OK, !pick.urls.isEmpty else { return }
        let sources = pick.urls.map(\.path)
        let save = NSSavePanel()
        save.nameFieldStringValue = (sources.count == 1 ? (sources[0] as NSString).lastPathComponent : "Archive") + ".zip"
        save.directoryURL = URL(fileURLWithPath: (sources[0] as NSString).deletingLastPathComponent)
        save.allowedContentTypes = [.zip, UTType(filenameExtension: "tar"), UTType(filenameExtension: "gz")].compactMap { $0 }
        guard save.runModal() == .OK, let target = save.url?.path else { return }
        Task.detached(priority: .userInitiated) {
            let result = Result { try Archives.create(target, sources) }
            await MainActor.run {
                switch result {
                case .success:
                    AppModel.shared.showNotice("Created \((target as NSString).lastPathComponent).")
                    ArchivesState.shared.open(target)
                case .failure(let error):
                    AppModel.shared.tell("The Archive Wasn't Made", (error as? ArchiveError)?.message ?? error.localizedDescription)
                }
            }
        }
    }
}

struct ArchivesView: View {
    @ObservedObject var state = ArchivesState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Archives", subtitle: "See what's inside a ZIP, TAR, 7Z, RAR or ISO, and copy it all out in one click. Create Archive packs files and folders into a ZIP, TAR or TAR.GZ.")
            HStack(spacing: 10) {
                Button { state.choose() } label: { Label("Open Archive", systemImage: "archivebox") }.kcButton(.primary)
                Button("Extract All") { state.extract(to: nil) }.kcButton(.secondary).disabled(state.archive.isEmpty || state.busy)
                Button("Extract To…") { state.extractTo() }.kcButton(.secondary).disabled(state.archive.isEmpty || state.busy)
                LabeledCheckbox(title: "Replace Files Already There", isOn: $state.overwrite)
                Spacer()
                Button("Create Archive") { state.create() }.kcButton(.secondary)
            }
            if !state.status.isEmpty { Caption(state.status) }
            HStack(spacing: 0) {
                Text("Name").frame(maxWidth: .infinity, alignment: .leading)
                Text("Size").frame(width: 110, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                if state.reading {
                    Caption("Reading…").padding(20)
                } else if state.archive.isEmpty {
                    Caption("Open an archive, or drop one on this page, to see what's inside.").padding(20)
                } else if state.entries.isEmpty {
                    Caption("This archive is empty.").padding(20)
                }
                ForEach(Array(state.entries.enumerated()), id: \.offset) { index, e in
                    HStack(spacing: 0) {
                        Text(e.name + (e.folder ? "/" : "")).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1)
                            .frame(maxWidth: .infinity, alignment: .leading)
                        Text(e.folder ? "" : formatBytes(e.size)).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 110, alignment: .leading)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .contentShape(Rectangle())
                    .contextMenu {
                        Button("Extract All…") { state.extractTo() }.disabled(state.reading)
                        Button("Copy Name") { copyPath(e.name) }
                        Button("Show Archive in Finder") { AppModel.shared.reveal(state.archive) }
                    }
                    .accessibilityElement(children: .combine)
                }
            }
            Caption("macOS's own bsdtar opens them. Nothing is ever written outside the folder you extract to.")
        }
        .padding(28)
        .onDrop(of: [.fileURL], isTargeted: nil) { providers in
            _ = providers.first?.loadObject(ofClass: URL.self) { url, _ in
                if let path = url?.path { Task { @MainActor in ArchivesState.shared.open(path) } }
            }
            return true
        }
    }
}
