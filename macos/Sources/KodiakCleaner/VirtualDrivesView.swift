import AppKit
import KodiakCore
import SwiftUI
import UniformTypeIdentifiers

/// Virtual Drives (as the Windows and Linux editions): open a disk image as a drive, read-only, and eject it again. Logic in
/// KodiakCore/VirtualDrives.swift.
@MainActor
final class VirtualDrivesState: ObservableObject {
    static let shared = VirtualDrivesState()
    @Published var items: [VirtualDrives.Opened] = []
    @Published var loaded = false
    @Published var busy = false
    @Published var ticked = Set<String>()

    func load() {
        Task.detached(priority: .userInitiated) {
            let found = VirtualDrives.opened()
            await MainActor.run {
                let state = VirtualDrivesState.shared
                state.items = found
                state.ticked = state.ticked.filter { id in found.contains { $0.id == id } }
                state.loaded = true
            }
        }
    }

    func choose() {
        let panel = NSOpenPanel()
        panel.allowsMultipleSelection = true
        panel.canChooseDirectories = false
        panel.allowedContentTypes = VirtualDrives.imageTypes.compactMap { UTType(filenameExtension: $0) }
        panel.prompt = "Mount"
        if panel.runModal() == .OK { open(panel.urls.map(\.path)) }
    }

    func open(_ paths: [String]) {
        guard !paths.isEmpty else { return }
        busy = true
        Task.detached(priority: .userInitiated) {
            let problems = paths.map { VirtualDrives.open($0) }.filter { !$0.isEmpty }
            await MainActor.run {
                let state = VirtualDrivesState.shared
                state.busy = false
                if !problems.isEmpty { AppModel.shared.tell("The Image Didn't Mount", problems.prefix(5).joined(separator: "\n")) }
                if problems.count < paths.count { AppModel.shared.showNotice("Mounted \(plural(paths.count - problems.count, "image")).", kind: .good) }
                state.load()
            }
        }
    }

    func eject(_ chosen: [VirtualDrives.Opened]) {
        guard !chosen.isEmpty else { return }
        busy = true
        Task.detached(priority: .userInitiated) {
            let problems = chosen.map { item in VirtualDrives.eject(item).nonEmptyProblem(item.name) }.compactMap { $0 }
            await MainActor.run {
                let state = VirtualDrivesState.shared
                state.busy = false
                if !problems.isEmpty { AppModel.shared.tell("Some Didn't Unmount", problems.prefix(5).joined(separator: "\n")) }
                state.load()
            }
        }
    }
}

private extension String {
    func nonEmptyProblem(_ name: String) -> String? { isEmpty ? nil : "\(name): \(self)" }
}

/// Laid out like the Windows edition's Virtual Drives (Ted, 2026-12-06: same look and interaction): Mount an Image, then
/// Mounted Images with its buttons over a table whose rows are selected (click, Command-click, Shift-click) and
/// right-clicked. macOS calls it Eject in Finder; the page uses Windows' Mount and Unmount like Linux.
struct VirtualDrivesView: View {
    @ObservedObject var state = VirtualDrivesState.shared
    @State private var selection: Set<String> = []
    @Environment(\.theme) private var theme

    var body: some View {
        let chosen = state.items.filter { selection.contains($0.id) }
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Virtual Drives", subtitle: "Use a disk image as if it were a real disc or drive, without writing it to anything. macOS does the mounting, and Unmount takes it away again.")
            Card(title: "Mount an Image") {
                HStack(spacing: 10) {
                    Caption("DMG, ISO, IMG, CDR and sparse images. macOS mounts them itself, read-only, so no password is needed.")
                    Spacer()
                    Button { state.load() } label: { Label("Refresh", systemImage: "arrow.clockwise") }.kcButton(.secondary)
                    Button { state.choose() } label: { Label("Mount Image…", systemImage: "opticaldisc") }.kcButton(.primary).disabled(state.busy)
                }
            }
            Card(title: "Mounted Images") {
                HStack(spacing: 10) {
                    Button { openDrive(chosen) } label: { Label("Open Drive", systemImage: "folder") }.kcButton(.secondary)
                        .disabled(!chosen.contains { !$0.mountPoints.isEmpty })
                    Button { state.eject(chosen) } label: { Label("Unmount", systemImage: "eject") }.kcButton(.secondary)
                        .disabled(chosen.isEmpty || state.busy)
                    Button("Unmount All") { state.eject(state.items) }.kcButton(.secondary).disabled(state.items.isEmpty || state.busy)
                }
                KCTable(columns: [("Drive", 120), ("Image", 0), ("Type", 110), ("Folder", 260)],
                        rows: state.items.map { ($0.id, [$0.device, $0.name, $0.kind, $0.mountPoints.joined(separator: ", ").nonEmptyText ?? "Not Mounted"]) },
                        empty: state.loaded ? "No virtual drives. Mounted images show here; click Mount Image… or drop one on this page." : "Looking for mounted images…",
                        selection: $selection,
                        menu: { keys in
                            let items = state.items.filter { keys.contains($0.id) }
                            let one = items.count == 1 ? items.first : nil
                            return [("Browse Image", one != nil, { if let one { browse(one) } }),
                                    ("Open Drive", items.contains { !$0.mountPoints.isEmpty }, { openDrive(items) }),
                                    ("Show Image in Finder", one != nil, { if let one { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: one.image)]) } }),
                                    ("Unmount", true, { state.eject(items) })]
                        })
                    .frame(minHeight: 220)
            }
        }
        .padding(28)
        .onDrop(of: [.fileURL], isTargeted: nil) { providers in
            for p in providers {
                _ = p.loadObject(ofClass: URL.self) { url, _ in
                    if let path = url?.path { Task { @MainActor in VirtualDrivesState.shared.open([path]) } }
                }
            }
            return true
        }
        .onAppear { if !state.loaded { state.load() } }
    }

    private func openDrive(_ items: [VirtualDrives.Opened]) {
        for item in items { if let point = item.mountPoints.first { NSWorkspace.shared.open(URL(fileURLWithPath: point)) } }
    }

    /// Browse Image: opens the image in Archives, as on Windows.
    private func browse(_ item: VirtualDrives.Opened) {
        AppModel.shared.page = .archives
        ArchivesState.shared.open(item.image)
    }
}

private extension String {
    var nonEmptyText: String? { isEmpty ? nil : self }
}
