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
        panel.prompt = "Open"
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
                if !problems.isEmpty { AppModel.shared.tell("The Image Didn't Open", problems.prefix(5).joined(separator: "\n")) }
                if problems.count < paths.count { AppModel.shared.showNotice("Opened \(plural(paths.count - problems.count, "image")).") }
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
                if !problems.isEmpty { AppModel.shared.tell("Some Didn't Eject", problems.prefix(5).joined(separator: "\n")) }
                state.load()
            }
        }
    }
}

private extension String {
    func nonEmptyProblem(_ name: String) -> String? { isEmpty ? nil : "\(name): \(self)" }
}

struct VirtualDrivesView: View {
    @ObservedObject var state = VirtualDrivesState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        let ticked = state.items.filter { state.ticked.contains($0.id) }
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Virtual Drives", subtitle: "Use a disk image as if it were a real drive, without writing it to anything. It opens read-only, and Eject takes it away again.")
            HStack(spacing: 10) {
                Button { state.choose() } label: { Label("Open Image", systemImage: "opticaldisc") }.kcButton(.primary).disabled(state.busy)
                Button("Eject") { state.eject(ticked) }.kcButton(.secondary).disabled(ticked.isEmpty || state.busy)
                Button("Eject All") { state.eject(state.items) }.kcButton(.secondary).disabled(state.items.isEmpty || state.busy)
                Spacer()
                Button("Refresh") { state.load() }.kcButton(.secondary)
            }
            HStack(spacing: 0) {
                Text("").frame(width: 30)
                Text("Image").frame(maxWidth: .infinity, alignment: .leading)
                Text("Device").frame(width: 110, alignment: .leading)
                Text("Opened At").frame(width: 260, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                if !state.loaded {
                    Caption("Looking for open images…").padding(20)
                } else if state.items.isEmpty {
                    Caption("Opened images show here. Click Open Image, or drop one on this page.").padding(20)
                }
                ForEach(Array(state.items.enumerated()), id: \.element.id) { index, item in
                    HStack(spacing: 0) {
                        Toggle(item.name, isOn: Binding(get: { state.ticked.contains(item.id) },
                                                        set: { on in if on { state.ticked.insert(item.id) } else { state.ticked.remove(item.id) } }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 30, alignment: .leading)
                        Text(item.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                        Text(item.device).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 110, alignment: .leading)
                        Text(item.mountPoints.joined(separator: ", ").nonEmptyText ?? "Not mounted").font(theme.body(12)).foregroundStyle(theme.text)
                            .lineLimit(1).frame(width: 260, alignment: .leading)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(item.image)
                    .accessibilityElement(children: .combine)
                    .contextMenu {
                        if let point = item.mountPoints.first { Button("Open Drive") { NSWorkspace.shared.open(URL(fileURLWithPath: point)) } }
                        Button("Show Image in Finder") { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: item.image)]) }
                        Button("Eject") { state.eject([item]) }
                    }
                }
            }
            Caption("DMG, ISO, IMG, CDR and sparse images. macOS opens them itself, so no password is needed.")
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
}

private extension String {
    var nonEmptyText: String? { isEmpty ? nil : self }
}
