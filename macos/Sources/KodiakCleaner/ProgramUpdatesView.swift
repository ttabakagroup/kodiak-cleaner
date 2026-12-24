import AppKit
import KodiakCore
import SwiftUI

/// Program Updates (as the Windows and Linux editions): programs with a newer version, with Update All in one click. Off until
/// turned on, because Homebrew, mas and Software Update look versions up online. Logic in KodiakCore/ProgramUpdates.swift.
@MainActor
final class ProgramUpdatesState: ObservableObject {
    static let shared = ProgramUpdatesState()
    @Published var upgrades: [ProgramUpdates.Upgrade] = []
    @Published var loaded = false
    @Published var busy = false
    @Published var ticked = Set<String>()
    @Published var summary = ""

    var updatable: [ProgramUpdates.Upgrade] { upgrades.filter { $0.source != .macOS } }

    func check() {
        guard !busy, AppModel.shared.settings.programUpdatesAllowed else { return }
        busy = true
        summary = "Asking Homebrew, the App Store and Software Update…"
        Task.detached(priority: .userInitiated) {
            let found = ProgramUpdates.check()
            await MainActor.run {
                let state = ProgramUpdatesState.shared
                state.upgrades = found
                state.ticked = []
                state.loaded = true
                state.busy = false
                state.summary = found.isEmpty ? "Everything is up to date." : "\(plural(found.count, "program has", "programs have")) updates."
            }
        }
    }

    func update(_ chosen: [ProgramUpdates.Upgrade]) {
        let list = chosen.filter { $0.source != .macOS }
        if chosen.contains(where: { $0.source == .macOS }) { openLink(AppModel.softwareUpdateURL) }
        guard !list.isEmpty, !busy else { return }
        var names = list.prefix(15).map { "• " + $0.name }.joined(separator: "\n")
        if list.count > 15 { names += "\n…and \(list.count - 15) more" }
        AppModel.shared.ask(DialogRequest(title: "Update \(plural(list.count, "Program"))?", message: names + "\n\nHomebrew apps may ask for your password.", confirm: "Update") {
            let state = ProgramUpdatesState.shared
            state.busy = true
            state.summary = "Updating \(plural(list.count, "program"))…"
            Task.detached(priority: .userInitiated) {
                let problems = ProgramUpdates.update(list)
                await MainActor.run {
                    ProgramUpdatesState.shared.busy = false
                    var lines: [String] = [problems.isEmpty ? "Updated \(plural(list.count, "program"))." : "\(plural(list.count, "program")) chosen; some didn't update.", ""]
                    lines += list.map { u -> String in "  \(u.name) (\(u.source.rawValue)) \(u.version) to \(u.available)" }
                    if !problems.isEmpty { lines += ["", "Problems"] + problems.map { "  " + $0 } }
                    ToolReport.save("Program Updates", "Update Programs", lines)
                    if !problems.isEmpty { AppModel.shared.tell("Some Didn't Update", problems.prefix(10).joined(separator: "\n")) }
                    AppModel.shared.showNotice("Updated \(list.count - problems.count) of \(plural(list.count, "program")).", kind: problems.isEmpty ? .good : .warning)
                    ProgramUpdatesState.shared.check()
                }
            }
        })
    }
}

struct ProgramUpdatesView: View {
    @ObservedObject var state = ProgramUpdatesState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let allowed = model.settings.programUpdatesAllowed
        let ticked = state.upgrades.filter { state.ticked.contains($0.id) }
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Apps and Updates", subtitle: "The programs on this Mac that have a newer version, from Homebrew, the App Store and Software Update. Update All brings them up to date in one click.")
            if !allowed {
                Card(title: "Check for Updates Online?", subtitle: "Homebrew, the App Store (with mas installed) and Software Update look up the newest versions online, as they do when you update them yourself. Kodiak Cleaner itself sends nothing.") {
                    Button("Turn Program Updates On") {
                        model.settings.programUpdatesAllowed = true
                        state.check()
                    }.kcButton(.primary)
                }
            }
            HStack(spacing: 12) {
                Button("Update Selected") { state.update(ticked) }.kcButton(.secondary).disabled(!allowed || state.busy || ticked.isEmpty)
                Spacer()
                Caption(state.summary)
                OpenReportsButton(tool: "Program Updates", help: "Every update run saves a report here")
                Button("Check for Updates") { state.check() }.kcButton(.secondary).disabled(!allowed || state.busy)
                // Update All, the filled main button, last on the right, as Windows (speed and design audit, 2026-12-22).
                Button { state.update(state.upgrades) } label: { Label("Update All", systemImage: "arrow.down.circle") }
                    .kcButton(.primary).disabled(!allowed || state.busy || state.upgrades.isEmpty)
            }
            HStack(spacing: 0) {
                Text("").frame(width: 30)
                Text("Program").frame(maxWidth: .infinity, alignment: .leading)
                Text("From").frame(width: 110, alignment: .leading)
                Text("Installed").frame(width: 140, alignment: .leading)
                Text("New Version").frame(width: 140, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                if !allowed {
                    Caption("Turn Program Updates on to check.").padding(20)
                } else if !state.loaded {
                    // Opening a tool doesn't check; only its button does (Ted, 2026-12-23 22:43Z, as Windows).
                    Caption(state.busy ? "Checking for updates…" : "Programs with a newer version show here after a check. Click Check for Updates to look.").padding(20)
                } else if state.upgrades.isEmpty {
                    Caption("Everything is up to date.").padding(20)
                }
                ForEach(Array(state.upgrades.enumerated()), id: \.element.id) { index, u in
                    HStack(spacing: 0) {
                        Toggle(u.name, isOn: Binding(get: { state.ticked.contains(u.id) },
                                                     set: { on in if on { state.ticked.insert(u.id) } else { state.ticked.remove(u.id) } }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 30, alignment: .leading)
                        Text(u.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                        Text(u.source.rawValue).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 110, alignment: .leading)
                        Text(u.version.isEmpty ? "—" : u.version).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 140, alignment: .leading)
                        Text(u.available).font(theme.body(12)).foregroundStyle(theme.text).frame(width: 140, alignment: .leading)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(u.source == .macOS ? "macOS updates install through Software Update in System Settings." : "\(u.source.rawValue): \(u.key)")
                    .accessibilityElement(children: .combine)
                    .contextMenu {
                        Button(u.source == .macOS ? "Open Software Update" : "Update \(u.name)") { state.update([u]) }.disabled(state.busy)
                        Button("Select All") { state.ticked = Set(state.upgrades.map(\.id)) }
                        Button("Select None") { state.ticked = [] }
                    }
                }
            }
            Caption("macOS updates open Software Update in System Settings, which installs them. Restart a program after it's updated.")
        }
        .padding(28)
    }
}
