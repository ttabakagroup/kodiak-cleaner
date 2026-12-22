import AppKit
import KodiakCore
import SwiftUI

/// Integrity Check, laid out like the Windows edition's: a Check and Repair card with Check Everything and Open Reports, then
/// one card per check, A to Z (Apps, Drive Error History, Drive File System, Drive Health, System Protection), each with its
/// result, what it found, when it last ran and its own Check. Read-only. Logic in KodiakCore/IntegrityCheck.swift.
@MainActor
final class IntegrityCheckState: ObservableObject {
    static let shared = IntegrityCheckState()
    @Published var found: [IntegrityCheck.Finding] = []
    @Published var errors: [IntegrityCheck.DiskError] = []
    @Published var drives: [DriveHealth.Snapshot] = []
    @Published var results: [String: (IntegrityCheck.Result, String, String)] = [:]   // card -> (result, summary, last run)
    @Published var busy = Set<String>()
    @Published var progress = ""
    @Published var status = "" { didSet { if status != oldValue { Announcer.say(status) } } }  // read aloud (WCAG 4.1.3)
    @Published var problemsOnly = false
    @Published var selection = Set<String>()
    @Published var errorSelection = Set<String>()
    @Published var driveSelection = Set<String>()
    private var queue: [() -> Void]?

    var checked: Bool { results["apps"] != nil }

    func result(_ card: String) -> (IntegrityCheck.Result, String, String) { results[card] ?? (.notChecked, "", "Not checked yet.") }

    private func set(_ card: String, _ result: IntegrityCheck.Result, _ summary: String) {
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd HH:mm"
        results[card] = (result, summary, "Last checked \(f.string(from: Date())).")
        busy.remove(card)
        next()
    }

    func checkApps() {
        guard busy.insert("apps").inserted else { return }
        progress = "Checking apps…"
        Task.detached(priority: .userInitiated) {
            let list = IntegrityCheck.apps()
            var out: [IntegrityCheck.Finding] = []
            for (i, app) in list.enumerated() {
                out.append(IntegrityCheck.checkApp(app))
                if i % 10 == 0 { Task { @MainActor in IntegrityCheckState.shared.progress = "Checking apps: \(i + 1) of \(list.count)…" } }
            }
            let apps = out
            await MainActor.run {
                let state = IntegrityCheckState.shared
                state.found = state.found.filter { $0.kind != "App" } + apps
                state.progress = ""
                let bad = apps.filter { $0.status == .problem }.count
                state.set("apps", bad > 0 ? .problems : .noProblems, bad > 0 ? "\(plural(bad, "app")) no longer match their developer's signature." : "\(plural(apps.count, "app")) checked; every signed app is whole.")
            }
        }
    }

    func checkProtection() {
        guard busy.insert("protection").inserted else { return }
        Task.detached(priority: .userInitiated) {
            let found = IntegrityCheck.protection()
            await MainActor.run {
                let state = IntegrityCheckState.shared
                state.found = state.found.filter { $0.kind != "Protection" } + found
                let off = found.filter { $0.status == .problem }
                state.set("protection", found.isEmpty ? .couldnt : off.isEmpty ? .noProblems : .problems,
                          found.isEmpty ? "csrutil didn't answer." : off.isEmpty ? "System Integrity Protection and the Sealed System Volume are on." : off.map(\.detail).joined(separator: " "))
            }
        }
    }

    func checkDisk(asAdministrator: Bool = false) {
        guard busy.insert("filesystem").inserted else { return }
        Task.detached(priority: .userInitiated) {
            let disk = IntegrityCheck.startupDisk(asAdministrator: asAdministrator)
            await MainActor.run {
                let state = IntegrityCheckState.shared
                state.found = state.found.filter { $0.kind != "Startup Disk" } + [disk]
                state.set("filesystem", disk.status == .ok ? .noProblems : disk.status == .problem ? .problems : .couldnt, disk.detail)
            }
        }
    }

    func checkErrors() {
        guard busy.insert("history").inserted else { return }
        Task.detached(priority: .userInitiated) {
            let (errors, why) = IntegrityCheck.diskErrors()
            await MainActor.run {
                let state = IntegrityCheckState.shared
                state.errors = errors
                let total = errors.reduce(0) { $0 + $1.times }
                state.set("history", why != nil ? .couldnt : errors.isEmpty ? .noProblems : .problems,
                          why ?? (errors.isEmpty ? "No drive errors in the last 30 days." : "\(plural(total, "error")) on \(plural(Set(errors.map(\.device)).count, "device")) in the last 30 days."))
            }
        }
    }

    func checkHealth() {
        guard busy.insert("health").inserted else { return }
        Task.detached(priority: .userInitiated) {
            let drives = DriveHealth.check(DriveHealth.read()).map(\.0)
            await MainActor.run {
                let state = IntegrityCheckState.shared
                state.drives = drives
                let bad = drives.filter { $0.outlook >= .soon }
                state.set("health", drives.isEmpty ? .couldnt : bad.isEmpty ? .noProblems : .problems,
                          drives.isEmpty ? "No drive shared its self-monitoring." : bad.isEmpty ? "\(plural(drives.count, "drive")) checked; none needs replacing." : "\(plural(bad.count, "drive")) should be replaced: \(bad.map(\.name).joined(separator: ", ")).")
            }
        }
    }

    func checkEverything() {
        guard busy.isEmpty, queue == nil else { return }
        status = "Checking everything…"
        queue = [{ self.checkApps() }, { self.checkErrors() }, { self.checkDisk() }, { self.checkHealth() }, { self.checkProtection() }]
        next()
    }

    private func next() {
        guard var q = queue, busy.isEmpty else { return }
        if !q.isEmpty {
            let step = q.removeFirst()
            queue = q
            step()
            return
        }
        queue = nil
        let titles = [("apps", "Apps"), ("history", "Drive Error History"), ("filesystem", "Drive File System"), ("health", "Drive Health"), ("protection", "System Protection")]
        var sections: [(String, IntegrityCheck.Result, [String])] = titles.map { key, title in (title, result(key).0, [result(key).1]) }
        sections[0].2 += found.filter { $0.kind == "App" && $0.status == .problem }.map { "\($0.name): \($0.detail)" }
        sections[1].2 += errors.map { "\($0.lastSeen)  \($0.device)  \($0.times)x  \($0.meaning)" }
        sections[3].2 += drives.map { "\($0.name) (\($0.device)): \($0.outlook.name)" }
        let saved = (try? IntegrityCheck.writeReport(sections)) != nil ? " Report saved." : ""
        let bad = titles.filter { result($0.0).0 == .problems }.map(\.1)
        status = (bad.isEmpty ? "No problems found." : "Problems found in \(bad.joined(separator: ", ")).") + saved
    }

    func openReports() {
        try? FileManager.default.createDirectory(atPath: IntegrityCheck.reportsFolder, withIntermediateDirectories: true)
        NSWorkspace.shared.open(URL(fileURLWithPath: IntegrityCheck.reportsFolder))
    }
}

struct IntegrityCheckView: View {
    @ObservedObject var state = IntegrityCheckState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                PageHeader(title: "Integrity Check", subtitle: "Check macOS's own protection, your drives and apps for damage, using macOS's own tools. Checking only reads.")
                Card(title: "Check and Repair", subtitle: "Runs every check below, one after another, and saves a report.") {
                    HStack(spacing: 12) {
                        // What it found on the left, the filled main button last on the right, as Windows (2026-12-22).
                        Caption(state.status)
                        Spacer()
                        Button { state.openReports() } label: { Label("Open Reports", systemImage: "folder") }.kcButton(.secondary)
                        Button { state.checkEverything() } label: { Label("Check Everything", systemImage: "checkmark.shield") }.kcButton(.primary).disabled(!state.busy.isEmpty)
                    }
                }
                appsCard
                historyCard
                fileSystemCard
                healthCard
                protectionCard
                Caption("Not on Mac: Memory Test (Apple Diagnostics: hold D, or the power button on Apple silicon, while the Mac starts) and Package Database (macOS has none).")
            }
            .padding(28)
        }
    }

    private var historyCard: some View {
        checkCard("history", "Drive Error History", "Read and write errors macOS logged for your drives in the last 30 days. A few now and then is normal; many, or more each week, points to a cable or a failing drive.",
                  buttons: AnyView(Button("Check") { state.checkErrors() }.kcButton(.secondary).disabled(state.busy.contains("history")))) {
            KCTable(columns: [("Last Seen", 130), ("Device", 90), ("Times", 60), ("What It Means", 0)],
                    rows: state.errors.map { ($0.id, [$0.lastSeen, $0.device, "\($0.times)", $0.meaning]) },
                    empty: state.result("history").0 == .notChecked ? "Click Check to read the system log. It can take a minute." : "No drive errors in the last 30 days.",
                    selection: $state.errorSelection,
                    menu: { (keys: [String]) -> [(String, Bool, () -> Void)] in
                        let items = state.errors.filter { keys.contains($0.id) }
                        return [("Copy Details", true, { copy(items.map { "\($0.lastSeen) \($0.device) \($0.times)x: \($0.meaning)" }.joined(separator: "\n")) }),
                                ("Open Drive Health", true, { AppModel.shared.page = .drivehealth })]
                    })
            .frame(height: 150)
        }
    }

    private var fileSystemCard: some View {
        checkCard("filesystem", "Drive File System", "Checks the startup disk's file system with diskutil verifyVolume, read-only. A problem is fixed with First Aid in macOS Recovery.",
                  buttons: AnyView(HStack(spacing: 12) {
                      Button("Check") { state.checkDisk() }.kcButton(.secondary).disabled(state.busy.contains("filesystem"))
                      if state.found.contains(where: IntegrityCheck.needsAdmin) {
                          Button("Check as Administrator") { state.checkDisk(asAdministrator: true) }.kcButton(.secondary).disabled(state.busy.contains("filesystem"))
                      }
                  })) { EmptyView() }
    }

    private var healthCard: some View {
        checkCard("health", "Drive Health", "What each drive's own self-monitoring says. Drive Health has the details and the surface test.",
                  buttons: AnyView(HStack(spacing: 12) {
                      Button("Check") { state.checkHealth() }.kcButton(.secondary).disabled(state.busy.contains("health"))
                      Button { AppModel.shared.page = .drivehealth } label: { Label("Open Drive Health", systemImage: "internaldrive") }.kcButton(.secondary)
                  })) {
            KCTable(columns: [("Drive", 0), ("Type", 100), ("Size", 90), ("Health", 150)],
                    rows: state.drives.map { ($0.key, [$0.name + " (\($0.device))", $0.kind, $0.size > 0 ? formatBytes($0.size) : "", $0.outlook.name]) },
                    empty: "Click Check to read each drive's self-monitoring.",
                    selection: $state.driveSelection,
                    menu: { (keys: [String]) -> [(String, Bool, () -> Void)] in
                        let items = state.drives.filter { keys.contains($0.key) }
                        return [("Copy Details", true, { copy(items.map { "\($0.name) (\($0.device)): \($0.outlook.name)" }.joined(separator: "\n")) }),
                                ("Open Drive Health", true, { AppModel.shared.page = .drivehealth })]
                    },
                    activate: { _ in AppModel.shared.page = .drivehealth })
            .frame(height: 130)
        }
    }

    private var protectionCard: some View {
        checkCard("protection", "System Protection", "Checks that System Integrity Protection and the Sealed System Volume are on. macOS checks its own files against Apple's signature at every start, so they can't be put back one by one; turn protection back on from macOS Recovery.",
                  buttons: AnyView(Button("Check") { state.checkProtection() }.kcButton(.secondary).disabled(state.busy.contains("protection")))) { EmptyView() }
    }

    private var appsCard: some View {
        let apps = state.found.filter { $0.kind == "App" }
        let shown = state.problemsOnly ? apps.filter { $0.status != .ok } : apps
        return checkCard("apps", "Apps", "Checks that every app in Applications still matches its developer's signature (codesign). A damaged app is fixed by installing it again.",
                         buttons: AnyView(HStack(spacing: 8) {
                             LabeledSwitch(title: "Problems Only", isOn: $state.problemsOnly).disabled(!state.checked)
                             Button("Check") { state.checkApps() }.kcButton(.secondary).disabled(state.busy.contains("apps"))
                         })) {
            if !state.progress.isEmpty { Caption(state.progress) }
            KCTable(columns: [("Name", 220), ("Result", 110), ("Details", 0)],
                    rows: shown.map { ($0.id, [$0.name, $0.status.rawValue, $0.detail]) },
                    empty: !state.checked ? "Click Check. Every app is read, so this can take a minute or two." : "No problems found.",
                    selection: $state.selection,
                    menu: { (keys: [String]) -> [(String, Bool, () -> Void)] in
                        let items = apps.filter { keys.contains($0.id) }
                        return [("Copy Details", true, { copy(items.map { "\($0.name): \($0.status.rawValue). \($0.detail)" }.joined(separator: "\n")) }),
                                ("Show in Finder", !items.isEmpty, { NSWorkspace.shared.activateFileViewerSelecting(items.map { URL(fileURLWithPath: $0.path) }) })]
                    })
            .frame(height: 220)
        }
    }

    private func checkCard<Content: View>(_ key: String, _ title: String, _ description: String, buttons: AnyView, @ViewBuilder content: () -> Content) -> some View {
        let (result, summary, lastRun) = state.result(key)
        return Card {
            HStack(spacing: 10) {
                Text(title).font(theme.display(17)).foregroundStyle(theme.text)
                Chip(text: state.busy.contains(key) ? "Checking…" : result.rawValue, icon: chipIcon(result))
                Spacer()
                buttons
            }
            Caption(description)
            if !summary.isEmpty { Text(summary).font(theme.body(13)).foregroundStyle(result == .problems ? theme.danger : theme.text) }
            Caption(lastRun)
            content()
        }
    }

    private func chipIcon(_ result: IntegrityCheck.Result) -> String? {
        switch result {
        case .noProblems: return "checkmark"
        case .problems: return "exclamationmark.triangle.fill"
        default: return nil
        }
    }

    private func copy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }
}
