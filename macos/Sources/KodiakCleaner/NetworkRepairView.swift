import AppKit
import KodiakCore
import SwiftUI

/// Network Repair (as Windows 0.9.76 and Linux 0.8.50, Ted 2026-12-15): one click runs macOS's own network fixes;
/// Advanced picks the steps. Logic in KodiakCore/NetworkRepair.swift. Repair the Network tests the connection first
/// (KodiakCore/NetworkTest.swift, Ted 2026-12-15), says what it found in the question, repairs, then tests again.
@MainActor
final class NetworkRepairState: ObservableObject {
    static let shared = NetworkRepairState()
    @Published var found: [NetworkRepair.Adapter] = []
    @Published var loaded = false
    @Published var reading = false
    @Published var repairing = false
    @Published var status = "" { didSet { if status != oldValue { Announcer.say(status) } } }  // read aloud (WCAG 4.1.3)
    /// The steps Repair the Network runs; saved in the settings as they change (Windows 0.9.77).
    @Published var ticked = NetworkRepair.startTicks(AppModel.shared.settings.networkRepairSteps) {
        didSet { AppModel.shared.settings.networkRepairSteps = NetworkRepair.plan(ticked) }
    }
    @Published var selection = Set<String>()
    @Published var results: [String: (Bool, String)] = [:]
    @Published var testing = false
    @Published var checks: [NetworkTest.Check] = []
    @Published var verdict = ""
    private var before: [NetworkTest.Check]?

    /// Runs the Network Test and shows each check; then(checks) runs after.
    func test(report: Bool = false, then: (([NetworkTest.Check]) -> Void)? = nil) {
        guard !testing, !repairing else { return }
        testing = true
        status = "Testing the network…"
        Task.detached(priority: .userInitiated) {
            let checks = NetworkTest.runHere()
            await MainActor.run {
                let s = NetworkRepairState.shared
                s.testing = false
                s.status = ""
                s.checks = checks
                s.verdict = NetworkTest.verdict(checks)
                ActivityLog.log("Network Repair", "Network Test: " + checks.map { "\($0.title) \($0.stateText)" }.joined(separator: ", "))
                if report { ToolReport.save("Network Repair", "Network Test", NetworkTest.reportLines("Network Test", checks) + NetworkTest.adapterLines(s.found)) }
                then?(checks)
            }
        }
    }

    /// Repair the Network (the ticked steps): test, ask with what the test found, repair, test again.
    func repair(_ keys: [String]) {
        guard !repairing, !testing, !keys.isEmpty else { return }
        test { checks in
            if checks.first?.state == .failed {
                self.status = "Not connected to any network, so there's nothing to repair yet. Plug in the cable or join a Wi-Fi network, then try again."
                return
            }
            let found = NetworkTest.allPassed(checks)
                ? "The test found nothing wrong: every check passed. Repair anyway with these steps?"
                : "The test found: \(NetworkTest.verdict(checks))\n\nRepair the network with these steps?"
            AppModel.shared.ask(DialogRequest(title: "Repair the Network",
                                              message: found + "\n\n" + keys.map { "•  " + NetworkRepair.title($0) }.joined(separator: "\n"),
                                              confirm: "Repair", cancel: "No") {
                self.before = checks
                self.run(keys)
            })
        }
    }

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
                if let before = s.before {
                    s.before = nil
                    let done = s.status
                    s.test { after in
                        s.status = done + " " + NetworkTest.afterRepair(before, after)
                        var lines: [String] = ["Result: " + s.status, ""]
                        lines += NetworkTest.reportLines("Test Before the Repair", before)
                        lines.append("Steps")
                        lines += results.map { (key: String, _: Bool, message: String) -> String in "  \(NetworkRepair.title(key)): \(message)" }
                        lines.append("")
                        lines += NetworkTest.reportLines("Test After the Repair", after)
                        lines += NetworkTest.adapterLines(s.found)
                        ToolReport.save("Network Repair", "Repair the Network", lines)
                    }
                }
            }
        }
    }
}

struct NetworkRepairView: View {
    @ObservedObject var state = NetworkRepairState.shared
    @Environment(\.theme) private var theme
    @State private var testSelection = Set<String>()

    var body: some View {
        PageScroll {
            PageHeader(title: "Network Repair", subtitle: "Connected but no internet, or sites that won't open? One click tests the connection, runs macOS's own network fixes and tests again. The settings they change are backed up first.")
            // As Windows (speed and design audit, 2026-12-22): what it found on the left, the filled main button last on the right.
            HStack(spacing: 12) {
                if state.repairing || state.testing { ProgressView().controlSize(.small) }
                Caption(state.status)
                Spacer(minLength: 0)
                OpenReportsButton(tool: "Network Repair", help: "Every test and repair saves a report here")
                Button("Test the Network") { state.test(report: true) }.kcButton(.secondary)
                    .disabled(state.repairing || state.testing)
                    .help("Checks the adapter, address, router, DNS, website names and the internet without changing anything")
                Button("Repair the Network (\(NetworkRepair.setName(state.ticked)))") { state.repair(NetworkRepair.plan(state.ticked)) }
                    .kcButton(.primary).help(NetworkRepair.setTip(state.ticked))
                    .disabled(state.repairing || state.testing || state.ticked.isEmpty)
            }
            Card(title: "Your Connection") {
                Text(state.loaded ? NetworkRepair.summary(state.found) : "Reading your network adapters…")
                    .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            }
            Text("Network Test").font(theme.display(17)).foregroundStyle(theme.text)
            if !state.verdict.isEmpty {
                Text(state.verdict).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            }
            KCTable(columns: [("Check", 190), ("Result", 110), ("Details", 0)],
                    rows: state.checks.map { c in (c.key, [c.title, c.stateText, c.detail]) },
                    empty: state.testing ? "Testing the network…" : "Each check of the connection shows here: adapter, address, router, DNS, website names, the internet and proxy. Click Test the Network.",
                    selection: $testSelection,
                    menu: { keys in
                        let chosen = state.checks.filter { keys.contains($0.key) }
                        return [("Copy Results", true, { copy(chosen.map { "\($0.title): \($0.stateText). \($0.detail)" }.joined(separator: "\n")) })]
                    })
                .frame(minHeight: 160, maxHeight: 300)
            HStack {
                Text("Network Adapters").font(theme.display(17)).foregroundStyle(theme.text)
                Spacer()
                Button("Refresh") { state.load() }.kcButton(.secondary).disabled(state.reading)
            }
            KCTable(columns: [("Adapter", 0), ("Type", 90), ("Status", 110), ("Addresses", 200), ("Router", 120), ("DNS Servers", 160)],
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
                Caption("Tick the steps Repair the Network runs, in this order. Your ticks are remembered; Use Recommended puts the first three back.")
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
                HStack(spacing: 12) {
                    Button("Select All") { state.ticked = Set(NetworkRepair.steps.map(\.key)) }.kcButton(.secondary)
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
