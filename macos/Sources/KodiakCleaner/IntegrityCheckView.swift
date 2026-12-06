import AppKit
import KodiakCore
import SwiftUI

/// Integrity Check (as the Windows and Linux editions): macOS's protection, the startup disk and every app's signature, read-only.
/// Logic in KodiakCore/IntegrityCheck.swift.
@MainActor
final class IntegrityCheckState: ObservableObject {
    static let shared = IntegrityCheckState()
    @Published var found: [IntegrityCheck.Finding] = []
    @Published var checked = false
    @Published var busy = false
    @Published var progress = ""
    @Published var problemsOnly = false

    func check(asAdministrator: Bool = false) {
        busy = true
        progress = "Checking macOS's protection and the startup disk…"
        Task.detached(priority: .userInitiated) {
            let result = IntegrityCheck.check(asAdministrator: asAdministrator) { done, total in
                Task { @MainActor in IntegrityCheckState.shared.progress = "Checking apps: \(done) of \(total)…" }
            }
            await MainActor.run {
                let state = IntegrityCheckState.shared
                state.found = result
                state.checked = true
                state.busy = false
                state.progress = IntegrityCheck.summary(result)
            }
        }
    }

    func checkDiskAsAdministrator() {
        busy = true
        progress = "Checking the startup disk…"
        Task.detached(priority: .userInitiated) {
            let disk = IntegrityCheck.startupDisk(asAdministrator: true)
            await MainActor.run {
                let state = IntegrityCheckState.shared
                if let i = state.found.firstIndex(where: { $0.kind == "Startup Disk" }) { state.found[i] = disk }
                state.busy = false
                state.progress = IntegrityCheck.summary(state.found)
            }
        }
    }
}

struct IntegrityCheckView: View {
    @ObservedObject var state = IntegrityCheckState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        let shown = state.problemsOnly ? state.found.filter { $0.status != .ok } : state.found
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Integrity Check", subtitle: "Checks that macOS's own protection is on, that the startup disk is sound and that every app still matches its developer's signature. Nothing is changed.")
            HStack(spacing: 10) {
                Button { state.check() } label: { Label("Check My Mac", systemImage: "checkmark.shield") }.kcButton(.primary).disabled(state.busy)
                if state.found.contains(where: IntegrityCheck.needsAdmin) {
                    Button("Check the Startup Disk as Administrator") { state.checkDiskAsAdministrator() }.kcButton(.secondary).disabled(state.busy)
                }
                Spacer()
                Toggle("Problems Only", isOn: $state.problemsOnly).toggleStyle(KCSwitchStyle()).disabled(!state.checked)
            }
            if !state.progress.isEmpty { Caption(state.progress) }
            HStack(spacing: 0) {
                Text("Name").frame(width: 220, alignment: .leading)
                Text("Kind").frame(width: 110, alignment: .leading)
                Text("Result").frame(width: 110, alignment: .leading)
                Text("Details").frame(maxWidth: .infinity, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                if state.busy && state.found.isEmpty {
                    Caption("Checking… Every app is read, so this can take a minute or two.").padding(20)
                } else if !state.checked {
                    Caption("Click Check My Mac to look for problems.").padding(20)
                } else if shown.isEmpty {
                    Caption("No problems found.").padding(20)
                }
                ForEach(Array(shown.enumerated()), id: \.element.id) { index, item in
                    HStack(spacing: 0) {
                        Text(item.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(width: 220, alignment: .leading)
                        Text(item.kind).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 110, alignment: .leading)
                        Text(item.status.rawValue).font(theme.body(12, weight: item.status == .problem ? .semibold : .regular))
                            .foregroundStyle(item.status == .problem ? theme.danger : theme.text).frame(width: 110, alignment: .leading)
                        Text(item.detail).font(theme.body(12)).foregroundStyle(theme.text).lineLimit(2).frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(item.path.isEmpty ? item.detail : item.path + "\n" + item.detail)
                    .accessibilityElement(children: .combine)
                    .contextMenu {
                        if item.kind == "App" {
                            Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: item.path)]) }
                        }
                        Button("Copy Details") {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString("\(item.name): \(item.status.rawValue). \(item.detail)", forType: .string)
                        }
                    }
                }
            }
            Caption("macOS keeps its system files on a sealed volume it checks at every start, so they can't be put back one by one. A disk problem is fixed with First Aid in macOS Recovery; a damaged app by installing it again.")
        }
        .padding(28)
    }
}
