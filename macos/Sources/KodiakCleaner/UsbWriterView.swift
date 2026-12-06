import AppKit
import KodiakCore
import SwiftUI
import UniformTypeIdentifiers

/// USB Writer (as the Windows and Linux editions): put an ISO or disk image onto an external drive or memory card. Three
/// checks like Drive Wiper's Entire Drive, then one administrator prompt. Logic in KodiakCore/UsbWriter.swift.
@MainActor
final class UsbWriterState: ObservableObject {
    static let shared = UsbWriterState()
    @Published var image = ""
    @Published var imageSize: Int64 = 0
    @Published var disks: [WipeDisk] = []
    @Published var loaded = false
    @Published var chosen: String?
    @Published var verify = true
    @Published var busy = false
    @Published var fraction: Double?
    @Published var status = ""
    private var stop: WipeStop?

    var chosenDisk: WipeDisk? { disks.first { $0.id == chosen } }
    var canWrite: Bool {
        guard !busy, !image.isEmpty, let disk = chosenDisk else { return false }
        return UsbWriter.refusal(disk, imageSize: imageSize) == nil
    }

    func load() {
        let app = Bundle.main.bundlePath
        Task.detached(priority: .userInitiated) {
            let found = UsbWriter.candidates(WipeDisks.list(protectedPaths: WipeDisks.defaultProtectedPaths(appPath: app)).disks)
            await MainActor.run {
                let state = UsbWriterState.shared
                state.disks = found
                if let id = state.chosen, !found.contains(where: { $0.id == id }) { state.chosen = nil }
                state.loaded = true
            }
        }
    }

    func choose() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = false
        panel.allowedContentTypes = UsbWriter.imageTypes.compactMap { UTType(filenameExtension: $0) }
        panel.prompt = "Choose"
        if panel.runModal() == .OK, let url = panel.url { setImage(url.path) }
    }

    func setImage(_ path: String) {
        guard UsbWriter.isImage(path) else {
            AppModel.shared.tell("That Isn't an Image", "Pick an ISO, IMG, RAW, BIN or DMG file.")
            return
        }
        image = path
        imageSize = ((try? FileManager.default.attributesOfItem(atPath: path)[.size]) as? NSNumber)?.int64Value ?? 0
    }

    func confirm() {
        guard canWrite, let disk = chosenDisk else { return }
        let name = (image as NSString).lastPathComponent
        let message = "Write \(name) (\(formatBytes(imageSize))) to \(disk.name) (\(formatBytes(disk.size)), \(disk.kindName), \(disk.volumesText))?\n\nEvery file and partition on this drive is replaced and can't be recovered."
        AppModel.shared.ask(DialogRequest(title: "Check 1 of 3: Write to Drive", message: message, confirm: "Continue", danger: true) {
            self.after { self.askIdentifier(disk) }
        })
    }

    private func askIdentifier(_ disk: WipeDisk) {
        let message = "\(disk.name)\n\(formatBytes(disk.size)), \(disk.kindName), \(disk.volumesText)\n\nType its disk identifier (\(disk.id)) to confirm this is the right drive:"
        AppModel.shared.sheet = .typedCheck(TypedCheck(title: "Check 2 of 3: Confirm the Drive", message: message, expected: disk.id, confirm: "Confirm") {
            self.after { self.askErase(disk) }
        })
    }

    private func askErase(_ disk: WipeDisk) {
        AppModel.shared.sheet = .typedCheck(TypedCheck(title: "Check 3 of 3: Start Writing",
                                                      message: "Everything on the drive will be replaced by the image.\n\nType ERASE to start:",
                                                      expected: "ERASE", confirm: "Start Writing") {
            self.write(disk)
        })
    }

    private func after(_ next: @escaping () -> Void) {
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.35, execute: next)
    }

    func stopWriting() {
        stop?.stop()
        status = "Stopping…"
    }

    private func write(_ disk: WipeDisk) {
        guard !busy else { return }
        busy = true
        fraction = nil
        status = "Waiting for the administrator password…"
        let stop = WipeStop()
        self.stop = stop
        let image = self.image, size = self.imageSize, verify = self.verify
        let app = Bundle.main.bundlePath
        Task.detached(priority: .userInitiated) {
            // The drive must still be the one that was picked (same identifier, size and name).
            let now = WipeDisks.list(protectedPaths: WipeDisks.defaultProtectedPaths(appPath: app)).disks.first { $0.id == disk.id }
            guard let now, now.isSameDrive(as: disk), UsbWriter.refusal(now, imageSize: size) == nil else {
                await MainActor.run { UsbWriterState.shared.finish(disk, false, "The drive changed since it was listed. Refresh and pick it again.") }
                return
            }
            let manager = FileManager.default
            let folder = (NSTemporaryDirectory() as NSString).appendingPathComponent("kodiak-usb-" + UUID().uuidString)
            try? manager.createDirectory(atPath: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
            defer { try? manager.removeItem(atPath: folder) }
            let log = (folder as NSString).appendingPathComponent("write.log")
            let stopFile = (folder as NSString).appendingPathComponent("stop")
            manager.createFile(atPath: log, contents: nil)
            let script = UsbWriter.script(image: image, disk: disk.id, size: size, verify: verify, log: log, stopFile: stopFile)
            let watching = WipeStop()
            let watcher = Thread {
                var stopWritten = false
                while !watching.isStopped {
                    if stop.isStopped && !stopWritten {
                        manager.createFile(atPath: stopFile, contents: Data())
                        stopWritten = true
                    }
                    let state = UsbWriter.readLog((try? String(contentsOfFile: log, encoding: .utf8)) ?? "")
                    let written = state.written
                    let checking = state.writeExit == 0
                    Task { @MainActor in UsbWriterState.shared.progress(written: written, total: size, checking: checking, verify: verify) }
                    Thread.sleep(forTimeInterval: 0.5)
                }
                watching.finish()
            }
            watcher.start()
            let ran = SystemDiskRunner().runAsAdministrator(script)
            watching.stop()
            watching.wait(seconds: 2)
            let state = UsbWriter.readLog((try? String(contentsOfFile: log, encoding: .utf8)) ?? "")
            let result = UsbWriter.outcome(state, verify: verify, adminCode: ran.code, adminError: ran.error)
            await MainActor.run { UsbWriterState.shared.finish(disk, result.ok, result.message) }
        }
    }

    private func progress(written: Int64, total: Int64, checking: Bool, verify: Bool) {
        guard busy, total > 0 else { return }
        if checking {
            fraction = verify ? 0.75 : 1
            status = verify ? "Checking the drive against the image…" : "Ejecting…"
        } else if written > 0 {
            let part = min(1, Double(written) / Double(total))
            fraction = verify ? part * 0.5 : part
            status = "Writing: \(formatBytes(written)) of \(formatBytes(total))"
        }
    }

    private func finish(_ disk: WipeDisk, _ ok: Bool, _ message: String) {
        busy = false
        stop = nil
        fraction = ok ? 1 : nil
        status = message
        if ok { AppModel.shared.showNotice("\((image as NSString).lastPathComponent) written to \(disk.name).") }
        else { AppModel.shared.tell("It Wasn't Written", message) }
        load()
    }
}

struct UsbWriterView: View {
    @ObservedObject var state = UsbWriterState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "USB Writer", subtitle: "Puts an ISO or disk image onto a USB drive or memory card, so a computer can start from it (to install macOS, Linux or Windows, for example). Everything already on the drive is replaced.")
            Card(title: "1. Pick the Image") {
                HStack(spacing: 10) {
                    Button { state.choose() } label: { Label("Choose Image", systemImage: "opticaldisc") }.kcButton(.primary).disabled(state.busy)
                    Text(state.image.isEmpty ? "No image picked yet. Choose one, or drop it on this page." : "\((state.image as NSString).lastPathComponent) (\(formatBytes(state.imageSize)))")
                        .font(theme.body(13)).foregroundStyle(state.image.isEmpty ? theme.muted : theme.text).lineLimit(1)
                    Spacer()
                }
            }
            Card(title: "2. Pick the Drive") {
                HStack {
                    Caption("Only external drives and memory cards are listed. Pick one.")
                    Spacer()
                    Button("Refresh") { state.load() }.kcButton(.secondary).disabled(state.busy)
                }
                HStack(spacing: 0) {
                    Text("").frame(width: 30)
                    Text("Drive").frame(maxWidth: .infinity, alignment: .leading)
                    Text("Size").frame(width: 90, alignment: .leading)
                    Text("Type").frame(width: 110, alignment: .leading)
                    Text("Can It Be Used?").frame(width: 240, alignment: .leading)
                }
                .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
                ListBox {
                    if !state.loaded {
                        Caption("Looking for drives…").padding(20)
                    } else if state.disks.isEmpty {
                        Caption("Plug in a USB drive or memory card, then click Refresh.").padding(20)
                    }
                    ForEach(Array(state.disks.enumerated()), id: \.element.id) { index, disk in
                        let why = UsbWriter.refusal(disk, imageSize: state.imageSize)
                        HStack(spacing: 0) {
                            Toggle(disk.name, isOn: Binding(get: { state.chosen == disk.id }, set: { on in state.chosen = on ? disk.id : nil }))
                                .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 30, alignment: .leading).disabled(state.busy)
                            Text(disk.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                            Text(formatBytes(disk.size)).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 90, alignment: .leading)
                            Text(disk.kindName).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 110, alignment: .leading)
                            Text(why ?? "Yes").font(theme.body(12)).foregroundStyle(why == nil ? theme.text : theme.muted).lineLimit(2)
                                .frame(width: 240, alignment: .leading)
                        }
                        .padding(.horizontal, 12).padding(.vertical, 6)
                        .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                        .help(disk.volumesText)
                        .accessibilityElement(children: .combine)
                    }
                }
                .frame(minHeight: 140)
            }
            HStack(spacing: 10) {
                Toggle("Check the Drive Afterwards", isOn: $state.verify).toggleStyle(KCCheckboxStyle()).disabled(state.busy)
                Spacer()
                if state.busy { Button("Stop") { state.stopWriting() }.kcButton(.secondary) }
                Button { state.confirm() } label: { Label("Write to Drive", systemImage: "square.and.arrow.down") }
                    .kcButton(.danger).disabled(!state.canWrite)
            }
            if state.busy || state.fraction != nil {
                if let f = state.fraction { ProgressView(value: f).tint(theme.accent) } else { ProgressView().progressViewStyle(.linear).tint(theme.accent) }
            }
            if !state.status.isEmpty { Caption(state.status) }
            Spacer(minLength: 0)
        }
        .padding(28)
        .onDrop(of: [.fileURL], isTargeted: nil) { providers in
            _ = providers.first?.loadObject(ofClass: URL.self) { url, _ in
                if let path = url?.path { Task { @MainActor in UsbWriterState.shared.setImage(path) } }
            }
            return true
        }
        .onAppear { if !state.loaded { state.load() } }
    }
}
