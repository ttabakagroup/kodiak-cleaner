import AppKit
import KodiakCore
import SwiftUI

/// Privacy Switches (as the Windows and Linux editions): macOS privacy choices in one list. Ticking a switch makes the private
/// choice at once; unticking puts macOS's default back. Logic in KodiakCore/PrivacySwitches.swift.
@MainActor
final class PrivacySwitchesState: ObservableObject {
    static let shared = PrivacySwitchesState()
    @Published var on = Set<String>()
    @Published var loaded = false
    @Published var busy = false

    func load() {
        Task.detached(priority: .userInitiated) {
            let found = Set(PrivacySwitches.all.filter { PrivacySwitches.isOn($0) }.map(\.id))
            await MainActor.run {
                let state = PrivacySwitchesState.shared
                state.on = found
                state.loaded = true
            }
        }
    }

    var allOn: Bool { on.count == PrivacySwitches.all.count }

    /// Turns the given switches on (private) or off (macOS's default), then restarts the Dock or Finder when one needs it.
    /// what names the report (Ted 2026-12-16: every change saves one in Reports/Privacy Switches).
    func set(_ switches: [PrivacySwitches.Switch], _ value: Bool, what: String? = nil) {
        let changing = switches.filter { on.contains($0.id) != value }
        guard !changing.isEmpty, !busy else { return }
        busy = true
        let title = what ?? (changing.count == 1 ? "Turned \(value ? "On" : "Off") \(changing[0].title)" : value ? "Turn On Switches" : "Turn Off Switches")
        Task.detached(priority: .userInitiated) {
            let answers = changing.map { ($0.title, PrivacySwitches.set($0, on: value)) }
            for (s, answer) in zip(changing, answers) where answer.1.isEmpty { GuardState.recordPrivacy(s.id, on: value) }   // Privacy Guard keeps it
            let problems = answers.map(\.1).filter { !$0.isEmpty }
            PrivacySwitches.restarts(changing).forEach(PrivacySwitches.restart)
            let found = Set(PrivacySwitches.all.filter { PrivacySwitches.isOn($0) }.map(\.id))
            ToolReport.save("Privacy Switches", title, PrivacySwitches.reportLines(
                changed: answers.filter { $0.1.isEmpty }.map { (title: $0.0, on: value) },
                refused: answers.filter { !$0.1.isEmpty }.map { "\($0.0): \($0.1)" },
                now: PrivacySwitches.all.map { (title: $0.title, on: found.contains($0.id)) }))
            await MainActor.run {
                let state = PrivacySwitchesState.shared
                state.on = found
                state.busy = false
                if !problems.isEmpty { AppModel.shared.tell("Some Switches Didn't Change", problems.joined(separator: "\n")) }
            }
        }
    }

    func makeEverythingPrivate() { set(PrivacySwitches.all, true, what: "Make Everything Private") }

    func putDefaultsBack() {
        AppModel.shared.ask(DialogRequest(title: "Put the Defaults Back?",
                                          message: "Every switch here goes back to how macOS sets it out of the box.",
                                          confirm: "Put Defaults Back") {
            PrivacySwitchesState.shared.set(PrivacySwitches.all, false, what: "Put the Defaults Back")
        })
    }
}

struct PrivacySwitchesView: View {
    @ObservedObject var state = PrivacySwitchesState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Privacy Switches", subtitle: "macOS's own privacy choices from several Settings panels in one list. A ticked switch is the private choice; untick it to put macOS's default back. Only your account changes, so no password is needed.")
            HStack(spacing: 12) {
                Button("Put the Defaults Back") { state.putDefaultsBack() }.kcButton(.secondary).disabled(state.busy || state.on.isEmpty)
                OpenReportsButton(tool: "Privacy Switches", help: "Every change saves a report here")
                Spacer()
                Button("Refresh") { state.load() }.kcButton(.secondary).disabled(state.busy)
                // The filled main button last on the right, Refresh just left of it, as Windows (speed and design audit, 2026-12-22).
                Button("Make Everything Private") { state.makeEverythingPrivate() }.kcButton(.primary).disabled(state.busy || state.allOn)
            }
            HStack(spacing: 0) {
                Text("").frame(width: 30)
                Text("Switch").frame(width: 280, alignment: .leading)
                Text("What It Does").frame(maxWidth: .infinity, alignment: .leading)
                Text("State").frame(width: 60, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                if !state.loaded {
                    Caption("Reading your privacy settings…").padding(20)
                } else {
                    ForEach(Array(PrivacySwitches.all.enumerated()), id: \.element.id) { index, s in
                        let isOn = state.on.contains(s.id)
                        HStack(spacing: 0) {
                            Toggle(s.title, isOn: Binding(get: { isOn }, set: { state.set([s], $0) }))
                                .toggleStyle(KCCheckboxStyle()).labelsHidden().disabled(state.busy).frame(width: 30, alignment: .leading)
                            Text(s.title).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(width: 280, alignment: .leading)
                            Text(s.what).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(2).frame(maxWidth: .infinity, alignment: .leading)
                            Text(isOn ? "On" : "Off").font(theme.body(12)).foregroundStyle(isOn ? theme.text : theme.muted).frame(width: 60, alignment: .leading)
                        }
                        .padding(.horizontal, 12).padding(.vertical, 6)
                        .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                        .help(s.what + (s.restart.isEmpty ? "" : "\nThe \(s.restart) restarts so the change shows."))
                        .accessibilityElement(children: .combine)
                        .contextMenu {
                            if isOn { Button("Turn Off") { state.set([s], false) } } else { Button("Turn On") { state.set([s], true) } }
                            Button("Copy Name") {
                                NSPasteboard.general.clearContents()
                                NSPasteboard.general.setString(s.title, forType: .string)
                            }
                        }
                    }
                }
            }
            Caption(state.busy ? "Changing…" : "\(state.on.count) of \(PrivacySwitches.all.count) switches on.")
        }
        .padding(28)
        .onAppear { if !state.loaded { state.load() } }
    }
}
