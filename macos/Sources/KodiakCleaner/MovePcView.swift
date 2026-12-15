import AppKit
import KodiakCore
import SwiftUI
import UniformTypeIdentifiers

/// Move to a New PC (as Windows 0.9.76 and Linux 0.8.50, Ted 2026-12-15): one ZIP with the saved Wi-Fi networks and the list
/// of apps, in the same format on every edition. macOS keeps Wi-Fi passwords in the keychain, so a Mac kit holds the names only.
/// Logic in KodiakCore/MoveKit.swift.
@MainActor
final class MovePcState: ObservableObject {
    static let shared = MovePcState()
    @Published var mode = "make"
    @Published var making = false
    @Published var makeStatus = ""
    @Published var saved = ""
    @Published var kit: MoveKit.Contents?
    @Published var openStatus = ""
    @Published var adding = false
    @Published var wifiStatus: [String: (Bool, String)] = [:]
    @Published var wifiSelection = Set<String>()
    @Published var programSelection = Set<String>()

    func make() {
        let panel = NSSavePanel()
        panel.nameFieldStringValue = MoveKit.defaultFileName(Host.current().localizedName ?? "Mac")
        panel.directoryURL = URL(fileURLWithPath: Paths.home + "/Documents")
        panel.allowedContentTypes = [.zip]
        guard panel.runModal() == .OK, let url = panel.url else { return }
        making = true
        makeStatus = "Making the Move Kit…"
        let path = url.path
        Task.detached(priority: .userInitiated) {
            let wifi = MoveKit.savedWifi(), programs = MoveKit.installedPrograms()
            var problem = ""
            do { try MoveKit.make(path, wifi: wifi, programs: programs) } catch { problem = error.localizedDescription }
            let failed = problem
            await MainActor.run {
                let s = MovePcState.shared
                s.making = false
                if failed.isEmpty {
                    s.saved = path
                    s.makeStatus = "Saved \(plural(wifi.count, "Wi-Fi network")) and \(plural(programs.count, "app")) to \((path as NSString).lastPathComponent)."
                    ActivityLog.log("Move to a New PC", "Made a kit: \(plural(wifi.count, "network")), \(plural(programs.count, "app"))")
                    // Counts and where it went only, never a password (Ted, 2026-12-15).
                    ToolReport.save("Move to a New PC", "Make a Move Kit", [s.makeStatus, "Saved to: \(path)", "Wi-Fi networks: \(wifi.count) (names only)", "Apps: \(programs.count)"])
                    AppModel.shared.showNotice(s.makeStatus, kind: .good)
                } else {
                    s.makeStatus = ""
                    AppModel.shared.tell("Couldn't Save the Kit", failed)
                }
            }
        }
    }

    func choose() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.zip]
        panel.message = "Open a Move Kit"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        let path = url.path
        Task.detached(priority: .userInitiated) {
            let kit = MoveKit.read(zip: path)
            await MainActor.run {
                let s = MovePcState.shared
                guard let kit else { AppModel.shared.tell("Couldn't Open the Kit", "That ZIP isn't a Move to a New PC kit."); return }
                s.kit = kit
                s.wifiStatus = [:]
                let made = String(kit.made.prefix(10))
                s.openStatus = "Kit from \(kit.computer.isEmpty ? "another computer" : kit.computer)" + (made.isEmpty ? "" : ", made \(made)")
                    + ": \(plural(kit.wifi.count, "network")), \(plural(kit.programs.count, "program"))."
            }
        }
    }

    func addWifi() {
        guard let kit, !adding else { return }
        guard let port = MoveKit.wifiPort() else { AppModel.shared.tell("No Wi-Fi on This Mac", "This Mac has no Wi-Fi port to add the networks to."); return }
        adding = true
        let networks = kit.wifi
        Task.detached(priority: .userInitiated) {
            let script = MoveKit.addScript(networks, port: port)
            var ok = true, message = ""
            if !script.isEmpty {
                let r = Run.program("/usr/bin/osascript", ["-e", DiskEraser.appleScript(script)])
                ok = r.code == 0
                message = r.error.contains("-128") ? "Cancelled" : r.error.trimmingCharacters(in: .whitespacesAndNewlines)
            }
            let worked = ok, why = message
            await MainActor.run {
                let s = MovePcState.shared
                s.adding = false
                var added = 0
                for n in networks {
                    if let skip = MoveKit.skipReason(n) { s.wifiStatus[n.name] = (false, skip) }
                    else if worked { s.wifiStatus[n.name] = (true, "Added"); added += 1 }
                    else { s.wifiStatus[n.name] = (false, why.isEmpty ? "Not Added" : why) }
                }
                s.openStatus = "Added \(plural(added, "network"))." + (added < networks.count ? " \(networks.count - added) need a look; see Status." : "")
                ActivityLog.log("Move to a New PC", "Added \(plural(added, "Wi-Fi network"))")
                ToolReport.save("Move to a New PC", "Add the Wi-Fi Networks", [s.openStatus, ""] + networks.map { "  \($0.name): \(s.wifiStatus[$0.name]?.1 ?? "")" })
            }
        }
    }
}

struct MovePcView: View {
    @ObservedObject var state = MovePcState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        PageScroll {
            HStack(alignment: .top) {
                PageHeader(title: "Move to a New PC", subtitle: "Take your saved Wi-Fi networks and the list of your apps to a new computer in one ZIP file.")
                Spacer()
                Segmented(options: [("make", "Make a Kit"), ("open", "Open a Kit")], selection: $state.mode)
            }
            if state.mode == "make" { make } else { open }
        }
    }

    private var make: some View {
        VStack(alignment: .leading, spacing: 14) {
            Card(title: "On Your Old PC", subtitle: "Saves one ZIP with your Wi-Fi network names and a list of your apps to reinstall. Nothing is uploaded.") {
                HStack(spacing: 10) {
                    Button("Make a Move Kit") { state.make() }.kcButton(.primary).disabled(state.making)
                    OpenReportsButton(tool: "Move to a New PC", help: "Every kit and every Wi-Fi add saves a report here (never passwords)")
                    if state.making { ProgressView().controlSize(.small) }
                    Caption(state.makeStatus)
                    Spacer(minLength: 0)
                    if !state.saved.isEmpty {
                        Button("Open File Location") { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: state.saved)]) }.kcButton(.secondary)
                    }
                }
            }
            AdvancedSection {
                Caption("macOS keeps Wi-Fi passwords in your keychain and doesn't hand them to apps, so a Mac kit lists the network names only. On the new computer, join each one from the Wi-Fi menu and type its password once. A kit made on Windows or Linux can hold the passwords, and Open a Kit adds those networks here.")
            }
        }
    }

    private var open: some View {
        VStack(alignment: .leading, spacing: 14) {
            Card(title: "On Your New PC") {
                HStack(spacing: 10) {
                    Button("Open a Kit…") { state.choose() }.kcButton(.secondary)
                    Button("Add the Wi-Fi Networks") { state.addWifi() }.kcButton(.primary).disabled(state.kit?.wifi.isEmpty ?? true || state.adding)
                    if state.adding { ProgressView().controlSize(.small) }
                    Caption(state.openStatus)
                    Spacer(minLength: 0)
                }
                if let key = state.kit?.productKey, !key.isEmpty {
                    Caption("This kit holds a Windows product key, for a Windows computer. It isn't used on a Mac.")
                }
            }
            Text("Wi-Fi Networks").font(theme.display(17)).foregroundStyle(theme.text)
            KCTable(columns: [("Network", 0), ("Security", 130), ("Password", 100), ("Status", 260)],
                    rows: (state.kit?.wifi ?? []).map { n in (n.name, [n.name, n.security, n.passwordText, state.wifiStatus[n.name]?.1 ?? "Not Added Yet"]) },
                    empty: "The Wi-Fi networks saved in a kit show here after you open it.", selection: $state.wifiSelection)
                .frame(minHeight: 140, maxHeight: 260)
            Text("Programs to Reinstall").font(theme.display(17)).foregroundStyle(theme.text)
            KCTable(columns: [("Program", 0), ("Maker", 200), ("Version", 130)],
                    rows: (state.kit?.programs ?? []).enumerated().map { i, p in ("\(i)", [p.name, p.publisher, p.version]) },
                    empty: "The programs listed in a kit show here after you open it, so you can reinstall the ones you still use.",
                    selection: $state.programSelection,
                    menu: { keys in
                        let names = keys.compactMap { Int($0) }.compactMap { i in state.kit?.programs.indices.contains(i) == true ? state.kit?.programs[i].name : nil }
                        return [("Copy Name", true, {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(names.joined(separator: "\n"), forType: .string)
                        }), ("Open Programs", true, { model.page = .programs })]
                    })
                .frame(minHeight: 160, maxHeight: 320)
        }
    }
}
