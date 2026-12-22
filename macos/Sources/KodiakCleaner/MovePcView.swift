import AppKit
import KodiakCore
import SwiftUI
import UniformTypeIdentifiers

/// Move to a New PC (as Windows 0.9.76 and Linux 0.8.50, Ted 2026-12-15): one ZIP with the saved Wi-Fi networks and the list
/// of apps, in the same format on every edition. macOS keeps Wi-Fi passwords in the keychain, so a Mac kit holds the names only.
/// Ted 2026-12-17 ("a record of everything", "set a direct backup"), as Windows 0.9.77 and Linux 0.8.51: every kit holds
/// Everything on This PC and Kodiak Cleaner's settings and backups; Advanced has Save Kits To, Kits to Keep and Make a New Kit
/// Automatically (a launch agent); Open a Kit has Restore Everything and Open the Full Record. Logic in KodiakCore/MoveKit.swift
/// and PcRecord.swift.
@MainActor
final class MovePcState: ObservableObject {
    static let shared = MovePcState()
    @Published var mode = "make"
    @Published var making = false
    @Published var makeStatus = ""
    @Published var step = ""
    @Published var saved = ""
    @Published var kit: MoveKit.Contents?
    @Published var kitPath = ""
    @Published var openStatus = ""
    @Published var adding = false
    @Published var restoring = false
    @Published var restoreStatus = ""
    @Published var wifiStatus: [String: (Bool, String)] = [:]
    @Published var wifiSelection = Set<String>()
    @Published var programSelection = Set<String>()

    var computer: String { Host.current().localizedName ?? "Mac" }

    /// Make a Move Kit: straight into Save Kits To when it's set (no questions), else a Save panel.
    func make() {
        let settings = AppModel.shared.settings
        var target = settings.moveKitFolder
        if target.isEmpty {
            let panel = NSSavePanel()
            panel.nameFieldStringValue = MoveKit.defaultFileName(computer)
            panel.directoryURL = URL(fileURLWithPath: Paths.home + "/Documents")
            panel.allowedContentTypes = [.zip]
            guard panel.runModal() == .OK, let url = panel.url else { return }
            target = url.path
        }
        making = true
        makeStatus = "Making the Move Kit…"
        let path = target, inFolder = !settings.moveKitFolder.isEmpty, keep = settings.moveKitKeep, kodiak = settings.moveKitKodiak
        Task.detached(priority: .userInitiated) {
            let say: @Sendable (String) -> Void = { what in Task { @MainActor in MovePcState.shared.step = "Reading \(what)…" } }
            var made: MoveKit.Made?
            var problem = ""
            do { made = inFolder ? try MoveKit.buildInFolder(path, keep: keep, includeKodiak: kodiak, step: say) : try MoveKit.build(path, includeKodiak: kodiak, step: say) }
            catch { problem = error.localizedDescription }
            let result = made, failed = problem
            await MainActor.run {
                let s = MovePcState.shared
                s.making = false
                s.step = ""
                if let result {
                    s.saved = result.path
                    s.makeStatus = result.summary + (result.missing.isEmpty ? "" : " Couldn't read: \(result.missing.joined(separator: ", ")).")
                    ActivityLog.log("Move to a New PC", result.summary)
                    // Counts and where it went only, never a password (Ted, 2026-12-15).
                    ToolReport.save("Move to a New PC", "Make a Move Kit", result.reportLines("from the Move to a New PC page"))
                    AppModel.shared.showNotice(result.summary, kind: result.missing.isEmpty ? .good : .warning)
                } else {
                    s.makeStatus = ""
                    AppModel.shared.tell("Couldn't Save the Kit", failed)
                }
            }
        }
    }

    func chooseFolder() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.message = "Choose where Make a Move Kit saves kits"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        let model = AppModel.shared
        model.settings.moveKitFolder = url.path
        applyAutomatic()
        if url.path.hasPrefix(Paths.home + "/Library/Mobile Documents") || url.path.hasPrefix(Paths.home + "/Library/CloudStorage") {
            model.tell("This Folder Is in Your Cloud Storage", "Kits saved here are uploaded to your cloud storage. They hold your Wi-Fi network names and app list; Kodiak Cleaner never uploads anything itself.")
        }
    }

    func askEachTime() {
        AppModel.shared.settings.moveKitFolder = ""
        applyAutomatic()
    }

    func setEvery(_ choice: String) {
        AppModel.shared.settings.moveKitEvery = choice
        applyAutomatic()
    }

    func applyAutomatic() {
        let s = AppModel.shared.settings
        if let problem = MoveKit.applyAutomatic(s.moveKitEvery, folder: s.moveKitFolder, executable: Bundle.main.executablePath ?? "") {
            AppModel.shared.tell("Couldn't Set Up the Automatic Kit", problem)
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
                s.kitPath = path
                s.wifiStatus = [:]
                s.restoreStatus = ""
                let made = String(kit.made.prefix(10))
                s.openStatus = "Kit from \(kit.computer.isEmpty ? "another computer" : kit.computer)" + (made.isEmpty ? "" : ", made \(made)")
                    + ": \(plural(kit.wifi.count, "network")), \(plural(kit.programs.count, "program"))"
                    + (kit.backupFiles > 0 ? ", \(plural(kit.backupFiles, "backup file"))" : "") + "."
                    + (kit.hasRecord ? " Open the Full Record lists everything the old computer had." : "")
            }
        }
    }

    /// Open the Full Record: the kit's Everything on This PC page, copied out to the temporary folder and opened in the browser.
    func openRecord() {
        guard let temp = MoveKit.unzip(kitPath) else { AppModel.shared.tell("Couldn't Open the Record", "The kit couldn't be read."); return }
        defer { try? FileManager.default.removeItem(atPath: temp) }
        let folder = NSTemporaryDirectory() + "kodiak-cleaner-move-kit"
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let target = folder + "/Everything on \(MoveKit.safeName(kit?.computer ?? "Mac")).html"
        try? FileManager.default.removeItem(atPath: target)
        guard (try? FileManager.default.copyItem(atPath: temp + "/" + PcRecord.pageFile, toPath: target)) != nil else {
            AppModel.shared.tell("Couldn't Open the Record", "This kit has no Everything on This PC page; it was made by an older Kodiak Cleaner.")
            return
        }
        NSWorkspace.shared.open(URL(fileURLWithPath: target))
    }

    /// Restore Everything: asks once with the steps, then adds the networks, puts the backups back and restores the settings.
    func restoreAll() {
        guard let kit, !restoring, !adding else { return }
        var steps: [String] = []
        if !kit.wifi.isEmpty { steps.append("• Add \(plural(kit.wifi.count, "Wi-Fi network")) (macOS asks for your password once)") }
        if kit.backupFiles > 0 { steps.append("• Put \(plural(kit.backupFiles, "backup file")) in Backups (any already there are kept)") }
        if kit.hasSettings { steps.append("• Restore Kodiak Cleaner's settings (yours are backed up first)") }
        AppModel.shared.ask(DialogRequest(title: "Restore Everything?",
                                          message: "Restore from the kit made on \(kit.computer.isEmpty ? "another computer" : kit.computer)?\n\n" + steps.joined(separator: "\n"),
                                          confirm: "Restore", danger: false) { [weak self] in
            guard let self else { return }
            if kit.wifi.isEmpty { self.restoreRest("") } else { self.addWifi { self.restoreRest($0) } }
        })
    }

    func restoreRest(_ wifiLine: String) {
        guard let kit else { return }
        restoring = true
        let path = kitPath
        Task.detached(priority: .userInitiated) {
            var lines = wifiLine.isEmpty ? [String]() : [wifiLine]
            var settingsFile: String?
            if let folder = MoveKit.unzip(path) {
                if kit.backupFiles > 0 {
                    let (copied, kept) = MoveKit.restoreBackups(fromFolder: folder, to: Paths.backups)
                    lines.append("Backups: \(plural(copied, "file")) put back" + (kept > 0 ? ", \(kept) already here and kept." : "."))
                }
                if kit.hasSettings {
                    settingsFile = MoveKit.extractSettings(fromFolder: folder)
                    if settingsFile == nil { lines.append("The kit's settings couldn't be read, so your settings stay as they are.") }
                }
                try? FileManager.default.removeItem(atPath: folder)
            } else {
                lines.append("The kit couldn't be read, so nothing else was put back.")
            }
            let restoredFile = settingsFile, result = lines
            await MainActor.run {
                let s = MovePcState.shared, model = AppModel.shared
                var all = result
                if let restoredFile {
                    _ = try? model.settings.backUp()
                    var restored = AppSettings.load(from: restoredFile)
                    if restored.supporterCode.isEmpty { restored.supporterCode = model.settings.supporterCode }
                    model.settings = restored
                    model.applyAppearance()
                    s.applyAutomatic()
                    all.append("Settings: restored.")
                }
                s.restoring = false
                s.restoreStatus = all.joined(separator: " ")
                ActivityLog.log("Move to a New PC", "Restored from a kit of \(kit.computer): " + s.restoreStatus)
                ToolReport.save("Move to a New PC", "Restore Everything",
                                ["Restored from the kit made on \(kit.computer) (\((path as NSString).lastPathComponent)).", ""] + all)
                model.showNotice("Restored from the kit.", kind: .good)
            }
        }
    }

    func addWifi(then: (@MainActor @Sendable (String) -> Void)? = nil) {
        guard let kit, !adding else { return }
        guard let port = MoveKit.wifiPort() else {
            if let then { then("This Mac has no Wi-Fi, so no networks were added.") } else { AppModel.shared.tell("No Wi-Fi on This Mac", "This Mac has no Wi-Fi port to add the networks to.") }
            return
        }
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
                let line = "Added \(plural(added, "network"))." + (added < networks.count ? " \(networks.count - added) need a look; see Status." : "")
                ActivityLog.log("Move to a New PC", "Added \(plural(added, "Wi-Fi network"))")
                ToolReport.save("Move to a New PC", "Add the Wi-Fi Networks", [line, ""] + networks.map { "  \($0.name): \(s.wifiStatus[$0.name]?.1 ?? "")" })
                if let then { then("Wi-Fi: " + line) } else { s.openStatus = line }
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
                PageHeader(title: "Move to a New PC", subtitle: "Take a record of everything on this Mac, your Wi-Fi networks, the list of your apps and Kodiak Cleaner's settings and backups to a new computer in one ZIP file.")
                Spacer()
                Segmented(options: [("make", "Make a Kit"), ("open", "Open a Kit")], selection: $state.mode)
            }
            if state.mode == "make" { make } else { open }
        }
    }

    private var saveToText: String {
        model.settings.moveKitFolder.isEmpty ? "Asks where to save each kit." : "Saves straight to \(Paths.display(model.settings.moveKitFolder)), keeping the newest \(model.settings.moveKitKeep)."
    }

    private var make: some View {
        VStack(alignment: .leading, spacing: 14) {
            Card(title: "On Your Old PC", subtitle: "Saves one ZIP with the full record of this Mac (Everything on This PC), your Wi-Fi network names, a list of your apps and Kodiak Cleaner's settings and backups. Nothing is uploaded.") {
                HStack(spacing: 12) {
                    if state.making { ProgressView().controlSize(.small) }
                    Caption(state.makeStatus)
                    Spacer(minLength: 0)
                    if !state.saved.isEmpty {
                        Button("Open File Location") { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: state.saved)]) }.kcButton(.secondary)
                    }
                    OpenReportsButton(tool: "Move to a New PC", help: "Every kit, restore and Wi-Fi add saves a report here (never passwords)")
                    // The filled main button last on the right, as Windows (speed and design audit, 2026-12-22).
                    Button("Make a Move Kit") { state.make() }.kcButton(.primary).disabled(state.making)
                }
                Caption(state.step.isEmpty ? saveToText : state.step)
            }
            AdvancedSection {
                SwitchRow(title: "Include Kodiak Cleaner's Settings and Backups",
                          help: "Your settings plus the hosts file, network, programs and triggers backups, so Restore Everything puts them on the new computer.",
                          isOn: $model.settings.moveKitKodiak)
                HStack(alignment: .center, spacing: 12) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Save Kits To").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                        Text(model.settings.moveKitFolder.isEmpty ? "Ask Each Time" : Paths.display(model.settings.moveKitFolder)).font(theme.body(13)).foregroundStyle(theme.text)
                        Caption("Pick a folder on a USB drive, another drive or a network share, and Make a Move Kit saves straight there with no questions, ready for the day you change computers.")
                    }
                    Spacer(minLength: 0)
                    if !model.settings.moveKitFolder.isEmpty {
                        Button("Open Folder") { NSWorkspace.shared.open(URL(fileURLWithPath: model.settings.moveKitFolder)) }.kcButton(.secondary)
                        Button("Ask Each Time") { state.askEachTime() }.kcButton(.secondary)
                    }
                    Button("Choose Folder…") { state.chooseFolder() }.kcButton(.secondary)
                }
                PickerRow(title: "Kits to Keep", help: "Older kits of this computer in that folder are deleted once there are more than this. Nothing else in the folder is touched.") {
                    Picker("Kits to Keep", selection: $model.settings.moveKitKeep) {
                        ForEach(MoveKit.keepChoices, id: \.self) { Text("\($0)").tag($0) }
                    }.labelsHidden().frame(width: 90)
                }
                .disabled(model.settings.moveKitFolder.isEmpty)
                PickerRow(title: "Make a New Kit Automatically", help: "A launch agent saves a fresh kit in that folder at noon, even while Kodiak Cleaner is closed. Choose a folder first.") {
                    Segmented(options: MoveKit.every, selection: Binding(get: { model.settings.moveKitEvery }, set: { state.setEvery($0) }))
                }
                .disabled(model.settings.moveKitFolder.isEmpty)
                if !model.settings.moveKitLast.isEmpty { Caption("Last automatic kit: \(model.settings.moveKitLast).") }
                Caption("macOS keeps Wi-Fi passwords in your keychain and doesn't hand them to apps, so a Mac kit lists the network names only. On the new computer, join each one from the Wi-Fi menu and type its password once. A kit made on Windows or Linux can hold the passwords, and Restore Everything adds those networks here. Settings restore between Macs only; Windows and Linux keep theirs in another form.")
            }
        }
    }

    private var open: some View {
        VStack(alignment: .leading, spacing: 14) {
            Card(title: "On Your New PC") {
                HStack(spacing: 12) {
                    Button("Open a Kit…") { state.choose() }.kcButton(.secondary)
                    Button("Restore Everything") { state.restoreAll() }.kcButton(.primary)
                        .disabled(!(state.kit?.canRestore ?? false) || state.adding || state.restoring)
                        .help("Adds the Wi-Fi networks, puts the backups in place and restores Kodiak Cleaner's settings")
                    if state.adding || state.restoring { ProgressView().controlSize(.small) }
                    Caption(state.kit == nil ? "Open a kit you made on your old computer." : state.openStatus)
                    Spacer(minLength: 0)
                }
                if !state.restoreStatus.isEmpty { Text(state.restoreStatus).font(theme.body(13)).foregroundStyle(theme.text) }
                HStack(spacing: 12) {
                    Button("Open the Full Record") { state.openRecord() }.kcButton(.secondary).disabled(!(state.kit?.hasRecord ?? false))
                        .help("Everything the old computer had, in your browser")
                    Button("Add the Wi-Fi Networks Only") { state.addWifi() }.kcButton(.secondary).disabled(state.kit?.wifi.isEmpty ?? true || state.adding || state.restoring)
                    OpenReportsButton(tool: "Move to a New PC", help: "Every kit, restore and Wi-Fi add saves a report here (never passwords)")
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
