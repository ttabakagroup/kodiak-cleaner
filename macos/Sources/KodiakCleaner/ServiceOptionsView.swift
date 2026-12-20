import AppKit
import KodiakCore
import SwiftUI

/// Service Options (Ted, 2026-12-07; the Windows edition 0.9.54's ServiceOptionsWindow and Linux 0.8.35's): for the chosen
/// launch agents and launch daemons, whether each runs now with Start, Stop and Restart, and the start type as choice cards.
/// Opened from the row's menu, its right-click menu, a double-click, or the Service Options button. Logic in
/// KodiakCore/Triggers.swift (serviceState, serviceAction; the start type is Turn On / Turn Off, kept in History).
@MainActor
final class ServiceOptionsState: ObservableObject {
    static let shared = ServiceOptionsState()
    @Published var items: [Trigger] = []
    @Published var states: [String: Triggers.ServiceState] = [:]
    @Published var wanted: Bool?            // true: Automatic, false: Disabled, nil: unchanged
    @Published var working: String?
    @Published var note = ""

    static func hasOptions(_ item: Trigger) -> Bool {
        [.userAgent, .globalAgent, .daemon].contains(item.kind) && !item.isProtected
    }

    func open(_ items: [Trigger]) {
        let model = AppModel.shared
        let chosen = items.filter(ServiceOptionsState.hasOptions)
        guard !chosen.isEmpty else {
            model.tell("No Service Picked", "Pick one or more launch agents or launch daemons. Apple's own stay as they are.")
            return
        }
        self.items = chosen
        states = [:]
        wanted = nil
        note = ""
        working = nil
        read()
        model.sheet = .serviceOptions
    }

    func read() {
        let items = self.items
        Task.detached(priority: .userInitiated) {
            var found: [String: Triggers.ServiceState] = [:]
            for item in items { found[item.id] = Triggers.serviceState(item) }
            await MainActor.run { ServiceOptionsState.shared.states = found }
        }
    }

    /// Automatic when every one is on, Disabled when every one is off, else nil.
    var current: Bool? {
        let on = Set(items.map { $0.enabled != false })
        return on.count == 1 ? on.first : nil
    }

    func act(_ verb: String) {
        let model = AppModel.shared
        let go = {
            let items = self.items
            self.working = ["start": "Starting…", "stop": "Stopping…", "restart": "Restarting…"][verb]
            Task.detached(priority: .userInitiated) {
                let errors = Triggers.serviceAction(items, verb: verb)
                await MainActor.run { ServiceOptionsState.shared.finished(errors) }
            }
        }
        if verb == "stop" {
            model.ask(DialogRequest(title: "Stop Now?", message: "Whatever it does stops until it's started again, or until the next login or startup while its start type is Automatic. Programs that need it may stop working.",
                                    confirm: "Stop", danger: true, delete: false) { go() })
        } else {
            go()
        }
    }

    func save() {
        guard let wanted, wanted != current else { return }
        let model = AppModel.shared
        let action: Triggers.Action = wanted ? .turnedOn : .turnedOff
        let go = {
            let items = self.items
            self.working = "Setting the start type…" + (items.contains(where: \.needsAdmin) ? " Launch daemons ask for your administrator password." : "")
            Task.detached(priority: .userInitiated) {
                let errors = Triggers.change(items, to: action)
                await MainActor.run {
                    let state = ServiceOptionsState.shared
                    state.items = state.items.map { var item = $0; if errors[item.id] == nil { item.enabled = wanted }; return item }
                    state.wanted = nil
                    state.finished(errors)
                    AppModel.shared.loadTriggers()
                }
            }
        }
        if wanted {
            go()
        } else {
            model.ask(DialogRequest(title: "Set to Disabled?", message: "\(items.count == 1 ? "It" : "They") won't start at login or startup any more, until you change it back. A backup copy goes into Triggers History first.",
                                    confirm: "Set to Disabled", danger: true, delete: false) { go() })
        }
    }

    private func finished(_ errors: [String: String]) {
        working = nil
        if errors.isEmpty {
            note = "Done."
        } else {
            note = ""
            AppModel.shared.tell("Some Changes Didn't Finish", items.filter { errors[$0.id] != nil }.map { "\($0.name): \(errors[$0.id]!)" }.joined(separator: "\n"))
        }
        read()
    }
}

struct ServiceOptionsView: View {
    @ObservedObject var state = ServiceOptionsState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let items = state.items
        let states = items.compactMap { state.states[$0.id] }
        let anyRunning = states.contains(where: \.isRunning)
        let busy = state.working != nil
        let picked = state.wanted ?? state.current
        VStack(alignment: .leading, spacing: 12) {
            Label(items.count == 1 ? items[0].name : "\(items.count) Services", systemImage: "gearshape.2")
                .font(theme.display(22)).foregroundStyle(theme.accentText).lineLimit(1)
            Text(items.count == 1 ? "\(items[0].label) · \(items[0].needsAdmin ? "System" : "Yours")" : items.prefix(6).map(\.name).joined(separator: ", "))
                .font(theme.body(13)).foregroundStyle(theme.muted).lineLimit(2)
            Card(title: "Status") {
                HStack(spacing: 12) {
                    Caption(states.count < items.count ? "Reading…" : Set(states.map(\.text)).sorted().joined(separator: " · "))
                    Spacer()
                    Button { state.act("start") } label: { Label("Start", systemImage: "play.fill") }.kcButton(.secondary)
                        .disabled(busy || (states.count == items.count && states.allSatisfy(\.isRunning)))
                    Button { state.act("stop") } label: { Label("Stop", systemImage: "stop.fill") }.kcButton(.secondary)
                        .disabled(busy || !states.contains(where: \.isLoaded))
                    Button { state.act("restart") } label: { Label("Restart", systemImage: "arrow.clockwise") }.kcButton(.secondary)
                        .disabled(busy || !anyRunning)
                }
            }
            Card(title: "Start Type") {
                VStack(alignment: .leading, spacing: 10) {
                    Caption("Now: " + (state.current.map { $0 ? "Automatic." : "Disabled." } ?? "Some Automatic, some Disabled."))
                    ChoiceCard(title: "Automatic", caption: items.contains(where: \.needsAdmin)
                               ? "launchd starts it when the Mac starts, or when its own file says (at a time, or when asked)."
                               : "launchd starts it when you log in, or when its own file says (at a time, or when asked).",
                               picked: picked == true, pick: { state.wanted = true })
                    ChoiceCard(title: "Disabled", caption: "launchd won't start it at all until you change it back.",
                               picked: picked == false, pick: { state.wanted = false })
                    Caption("There's no Manual or Automatic (Delayed) on a Mac: when an enabled agent runs is written in its own file, and Kodiak Cleaner doesn't edit other programs' files.")
                }
            }
            HStack(spacing: 8) {
                if let working = state.working {
                    ProgressView().controlSize(.small)
                    Caption(working)
                } else if !state.note.isEmpty {
                    Caption(state.note)
                } else if state.wanted != nil && state.wanted != state.current {
                    Caption("Kodiak Cleaner keeps a backup in Triggers History so you can change it back.")
                }
            }
            .frame(minHeight: 22)
            HStack(spacing: 12) {
                Spacer()
                Button("Close") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button { state.save() } label: { Label("Set Start Type", systemImage: "checkmark") }
                    .kcButton(.primary).keyboardShortcut(.defaultAction)
                    .disabled(busy || state.wanted == nil || state.wanted == state.current)
            }
        }
        .padding(24)
        .frame(width: 600)
        .background(theme.bg)
    }
}
