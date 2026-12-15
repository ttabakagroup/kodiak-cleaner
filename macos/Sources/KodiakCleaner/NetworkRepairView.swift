import AppKit
import KodiakCore
import SwiftUI

/// Network Repair (as Windows 0.9.76 and Linux 0.8.50, Ted 2026-12-15): one click runs macOS's own network fixes;
/// Advanced picks the steps. Logic in KodiakCore/NetworkRepair.swift.
@MainActor
final class NetworkRepairState: ObservableObject {
    static let shared = NetworkRepairState()
    @Published var found: [NetworkRepair.Adapter] = []
    @Published var loaded = false
    @Published var reading = false
    @Published var repairing = false
    @Published var status = ""
    @Published var ticked = Set(NetworkRepair.recommended)
    @Published var selection = Set<String>()
    @Published var results: [String: (Bool, String)] = [:]

    func load() {
        reading = true
        Task.detached(priority: .userInitiated) {
            let found = NetworkRepair.adapters()
            await MainActor.run {
                let s = NetworkRepairState.shared
                s.found = found
                s.loaded = true
                s.reading = false
            }
        }
    }

    func run(_ keys: [String]) {
        guard !repairing, !keys.isEmpty else { return }
        repairing = true
        status = "Repairing the network…"
        results = [:]
        let found = self.found
        Task.detached(priority: .userInitiated) {
            _ = try? NetworkRepair.backUp()
            let results = NetworkRepair.run(keys, found: found)
            await MainActor.run {
                let s = NetworkRepairState.shared
                s.repairing = false
                s.status = NetworkRepair.resultText(results)
                for (key, ok, message) in results { s.results[key] = (ok, message) }
                ActivityLog.log("Network Repair", "Ran " + results.map { NetworkRepair.title($0.0) + ($0.1 ? "" : " (didn't work)") }.joined(separator: ", "))
                AppModel.shared.showNotice(s.status, kind: results.allSatisfy(\.1) ? .good : .warning)
                s.load()
            }
        }
    }
}

struct NetworkRepairView: View {
    @ObservedObject var state = NetworkRepairState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        PageScroll {
            PageHeader(title: "Network Repair", subtitle: "Connected but no internet, or sites that won't open? One click runs macOS's own network fixes. The settings they change are backed up first.")
            HStack(spacing: 12) {
                Button("Repair the Network") { state.run(NetworkRepair.recommended) }.kcButton(.primary)
                    .disabled(state.repairing)
                    .help("Clears the DNS cache, gets a new address and restarts Wi-Fi")
                if state.repairing { ProgressView().controlSize(.small) }
                Caption(state.status)
                Spacer(minLength: 0)
            }
            Card(title: "Your Connection") {
                Text(state.loaded ? NetworkRepair.summary(state.found) : "Reading your network adapters…")
                    .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            }
            HStack {
                Text("Network Adapters").font(theme.display(17)).foregroundStyle(theme.text)
                Spacer()
                Button("Refresh") { state.load() }.kcButton(.secondary).disabled(state.reading)
            }
            KCTable(columns: [("Adapter", 0), ("Kind", 90), ("Status", 110), ("Addresses", 200), ("Router", 120), ("DNS Servers", 160)],
                    rows: state.found.map { a in (a.service, [a.service, a.kind, a.status, a.addresses.joined(separator: ", "), a.router, a.dns.joined(separator: ", ")]) },
                    empty: state.reading ? "Reading your network adapters…" : "Your network adapters, their addresses and router show here when the page opens.",
                    selection: $state.selection,
                    menu: { keys in
                        let chosen = state.found.filter { keys.contains($0.service) }
                        return [("Copy Addresses", true, { copy(chosen.flatMap(\.addresses).joined(separator: ", ")) }),
                                ("Copy Name", true, { copy(chosen.map(\.service).joined(separator: "\n")) })]
                    })
                .frame(minHeight: 160, maxHeight: 260)
            AdvancedSection {
                Text("Steps").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Caption("Tick the steps to run, in this order. Repair the Network runs the first three.")
                VStack(alignment: .leading, spacing: 8) {
                    ForEach(NetworkRepair.steps, id: \.key) { step in
                        HStack(alignment: .top, spacing: 10) {
                            Toggle(step.title, isOn: Binding(get: { state.ticked.contains(step.key) },
                                                             set: { if $0 { state.ticked.insert(step.key) } else { state.ticked.remove(step.key) } }))
                                .toggleStyle(KCCheckboxStyle()).labelsHidden()
                            VStack(alignment: .leading, spacing: 2) {
                                Text(step.title).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                                Caption(step.explain)
                                if let r = state.results[step.key] {
                                    Text(r.1).font(theme.body(12)).foregroundStyle(r.0 ? theme.success : theme.danger)
                                }
                            }
                        }
                    }
                }
                HStack(spacing: 8) {
                    Button("Run Ticked Steps") { state.run(NetworkRepair.plan(state.ticked)) }.kcButton(.secondary)
                        .disabled(state.repairing || state.ticked.isEmpty)
                    Button("Use Recommended") { state.ticked = Set(NetworkRepair.recommended) }.kcButton(.secondary)
                }
            }
        }
        .onAppear { if !state.loaded { state.load() } }
    }

    private func copy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }
}
