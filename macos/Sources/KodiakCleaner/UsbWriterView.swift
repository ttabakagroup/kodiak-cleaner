import AppKit
import KodiakCore
import SwiftUI
import UniformTypeIdentifiers

/// USB Writer, laid out and working like the Windows edition's (Views/UsbDrivesTab.xaml) and the Linux edition's (Ted,
/// 2026-12-06: "look as similar as possible, with the same interaction model"). Simple is three steps, Select Image,
/// Select Target and Flash, with everything picked from the image and drive; Advanced has every setting in Drive
/// Properties, Format Options, Windows Setup Choices, Before Writing and Status. Download Linux, History and Download
/// Windows sit at the top right. Each job is one administrator prompt. Logic in KodiakCore/UsbWriter*.swift.
@MainActor
final class UsbWriterState: ObservableObject {
    static let shared = UsbWriterState()
    @Published var simple = true
    @Published var advancedMode: UsbMode = .flash
    @Published var image = ""
    @Published var info = UsbImageInfo()
    @Published var everything: [WipeDisk] = []
    @Published var loaded = false
    @Published var chosen: String?
    @Published var source: String?
    @Published var showEvery = false
    @Published var verify = true
    @Published var gpt = true
    @Published var label = ""
    @Published var labelEdited = false
    @Published var choices: Set<String> = UsbWriter.simpleChoices
    @Published var account = ""
    @Published var names: [String] = UsbWriter.usedNames()
    @Published var hash = ""
    @Published var busy = false
    @Published var fraction: Double?
    @Published var status = "" { didSet { if status != oldValue { Announcer.say(status) } } }  // read aloud (WCAG 4.1.3)
    private var stop: WipeStop?

    init() { simple = AppModel.shared.startsSimple("usbwriter") }

    var mode: UsbMode {
        if simple { return image.isEmpty ? .flash : UsbWriter.plan(info).mode }
        return advancedMode
    }
    var drives: [WipeDisk] { UsbWriter.drives(everything, showEvery: showEvery) }
    var target: WipeDisk? { drives.first { $0.id == chosen } }
    var sourceDisk: WipeDisk? { everything.first { $0.id == source } }
    var isWindows: Bool { info.kind == "windows" }

    /// Why Start can't run now, or nil.
    var problem: String? {
        if (mode == .flash || mode == .boot) && image.isEmpty { return "Select an image first." }
        guard let disk = target else { return "Pick a drive." }
        switch mode {
        case .save: return nil
        case .clone:
            guard let from = sourceDisk else { return "Pick the drive to copy." }
            if from.id == disk.id { return "The source and target are the same drive." }
            return UsbWriter.refusal(disk, imageSize: from.size)
        case .flash: return UsbWriter.refusal(disk, imageSize: info.size)
        case .boot: return UsbWriter.refusal(disk, imageSize: 0)
        }
    }

    func setView(_ simple: Bool) {
        self.simple = simple
        if !simple && !image.isEmpty && (advancedMode == .flash || advancedMode == .boot) { advancedMode = UsbWriter.plan(info).mode }
    }

    func load() {
        let app = Bundle.main.bundlePath
        Task.detached(priority: .userInitiated) {
            let found = WipeDisks.list(protectedPaths: WipeDisks.defaultProtectedPaths(appPath: app)).disks
            await MainActor.run { UsbWriterState.shared.show(found) }
        }
    }

    func show(_ found: [WipeDisk]) {
        everything = found
        if chosen == nil || !drives.contains(where: { $0.id == chosen }) { chosen = drives.first?.id }
        if source == nil || !found.contains(where: { $0.id == source }) { source = found.first?.id }
        loaded = true
    }

    func setEvery(_ on: Bool) {
        showEvery = on
        if !drives.contains(where: { $0.id == chosen }) { chosen = drives.first?.id }
    }

    // MARK: Image

    func choose() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = false
        panel.allowedContentTypes = UsbWriter.imageTypes.compactMap { UTType(filenameExtension: $0) }
        panel.prompt = "Select"
        if panel.runModal() == .OK, let url = panel.url { setImage(url.path) }
    }

    func setImage(_ path: String) {
        guard UsbWriter.isImage(path) else {
            AppModel.shared.tell("That Isn't an Image", "Pick an ISO, IMG, RAW, BIN or DMG file.")
            return
        }
        image = path
        info = UsbWriter.inspect(path)
        hash = ""
        if !labelEdited || label.isEmpty { setLabel(UsbWriter.defaultLabel(path, info), edited: false) }
        if !simple && (advancedMode == .flash || advancedMode == .boot) { advancedMode = UsbWriter.plan(info).mode }
    }

    func useOpenImage() {
        let open = ArchivesState.shared.archive
        if !open.isEmpty && UsbWriter.isImage(open) { setImage(open) }
        else { AppModel.shared.tell("No Image Is Open in Archives", "Open an ISO or IMG file in Archives first, or click Select Image… here.") }
    }

    func setLabel(_ text: String, edited: Bool) {
        label = text
        labelEdited = edited
    }

    func clearNames() {
        UsbWriter.clearNames()
        names = []
    }

    func calculateHash() {
        guard !image.isEmpty else { return }
        let path = image
        hash = "Working out the SHA-256…"
        Task.detached(priority: .userInitiated) {
            let text = HashChecker.compute(path)?.hashes["sha256"].map { "SHA-256: \($0)" } ?? "Couldn't read it."
            await MainActor.run { UsbWriterState.shared.hash = text }
        }
    }

    func downloadWindows() {
        var arm = false
        var size = 0
        sysctlbyname("hw.optional.arm64", nil, &size, nil, 0)
        if size > 0 { var value: Int32 = 0; sysctlbyname("hw.optional.arm64", &value, &size, nil, 0); arm = value == 1 }
        openLink(URL(string: arm ? UsbWriter.downloadWindowsArm : UsbWriter.downloadWindows))
    }

    func details() {
        guard let disk = target else {
            AppModel.shared.tell("No Drive", "Plug in a USB drive or memory card, then click Refresh.")
            return
        }
        AppModel.shared.ask(DialogRequest(title: "Drive Details", message: UsbWriter.detailsText(disk), confirm: "OK", cancel: nil))
    }

    // MARK: Start

    func start() {
        guard !busy, problem == nil, let disk = target else { return }
        let mode = self.mode
        let name = (image as NSString).lastPathComponent
        switch mode {
        case .save:
            let panel = NSSavePanel()
            let day = DateFormatter()
            day.dateFormat = "yyyy-MM-dd"
            panel.nameFieldStringValue = "\(disk.id) \(day.string(from: Date())).img"
            panel.prompt = "Save"
            if panel.runModal() == .OK, let url = panel.url {
                let owner = "\(getuid()):\(getgid())"
                run(mode, image: url.lastPathComponent, disk: disk, verify: false) { log, stopFile in
                    UsbWriter.saveScript(disk: disk.id, target: url.path, owner: owner, log: log, stopFile: stopFile)
                }
            }
        case .clone:
            guard let from = sourceDisk else { return }
            let verify = self.verify
            checks(disk, what: "Clone Drive", question: "Copy every sector of \(from.name) (\(formatBytes(from.size))) onto \(disk.name) (\(formatBytes(disk.size)))?") {
                self.run(mode, image: from.name, disk: disk, verify: verify) { log, stopFile in
                    UsbWriter.cloneScript(source: from.id, target: disk.id, size: from.size, verify: verify, log: log, stopFile: stopFile)
                }
            }
        case .boot:
            let label = self.label.isEmpty ? UsbWriter.defaultLabel(image, info) : self.label
            UsbWriter.rememberName(label)
            names = UsbWriter.usedNames()
            let unattend = isWindows ? UsbWriter.autounattend(choices, arch: info.arch, account: simple ? "" : account.trimmingCharacters(in: .whitespaces)) : ""
            let image = self.image, gpt = simple ? true : self.gpt, verify = self.verify
            checks(disk, what: UsbWriter.startLabel(mode), question: writeQuestion(name, disk)) {
                self.run(mode, image: name, disk: disk, verify: verify) { log, stopFile in
                    UsbWriter.bootScript(image: image, disk: disk.id, label: label, gpt: gpt, unattend: unattend, verify: verify, log: log, stopFile: stopFile)
                }
            }
        case .flash:
            let image = self.image, size = info.size, verify = self.verify
            checks(disk, what: UsbWriter.startLabel(mode), question: writeQuestion(name, disk)) {
                self.run(mode, image: name, disk: disk, verify: verify) { log, stopFile in
                    UsbWriter.script(image: image, disk: disk.id, size: size, verify: verify, log: log, stopFile: stopFile)
                }
            }
        }
    }

    func factoryDefaults() {
        guard !busy, let disk = target else { return }
        if let reason = disk.reason { AppModel.shared.tell("It Can't Be Erased", reason); return }
        let format = WipeMethods.recommended(kind: disk.kind, size: disk.size, label: "")
        checks(disk, what: "Factory Defaults", question: "Erase \(disk.name) (\(formatBytes(disk.size))) and set it back to how it came: one \(format.partitionStyle) partition, \(format.fileSystem.short)?") {
            self.run(.flash, job: "Factory Defaults", image: "", disk: disk, verify: false) { log, _ in
                UsbWriter.factoryScript(disk: disk, log: log).script
            }
        }
    }

    private func writeQuestion(_ name: String, _ disk: WipeDisk) -> String {
        "Write \(name) (\(formatBytes(info.size))) to \(disk.name) (\(formatBytes(disk.size)), \(disk.kindName), \(disk.volumesText))?"
    }

    /// Three checks before a drive is erased, as Drive Wiper's Entire Drive.
    private func checks(_ disk: WipeDisk, what: String, question: String, go: @escaping () -> Void) {
        var caution = "Every file and partition on this drive is replaced and can't be recovered."
        if disk.isInternal { caution += " This isn't a USB drive or memory card." }
        AppModel.shared.ask(DialogRequest(title: "Check 1 of 3: \(what)", message: question + "\n\n" + caution, confirm: "Continue", danger: true) {
            self.after {
                let message = "\(disk.name)\n\(formatBytes(disk.size)), \(disk.kindName), \(disk.volumesText)\n\nType its disk identifier (\(disk.id)) to confirm this is the right drive:"
                AppModel.shared.sheet = .typedCheck(TypedCheck(title: "Check 2 of 3: Confirm the Drive", message: message, expected: disk.id, confirm: "Confirm") {
                    self.after {
                        AppModel.shared.sheet = .typedCheck(TypedCheck(title: "Check 3 of 3: Start",
                                                                      message: "Everything on the drive will be replaced.\n\nType ERASE to start:",
                                                                      expected: "ERASE", confirm: "Start", action: go))
                    }
                })
            }
        })
    }

    private func after(_ next: @escaping () -> Void) {
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.35, execute: next)
    }

    func stopWriting() {
        stop?.stop()
        status = "Stopping…"
    }

    private func run(_ mode: UsbMode, job: String? = nil, image: String, disk: WipeDisk, verify: Bool,
                     script: (String, String) -> String) {
        guard !busy else { return }
        busy = true
        fraction = nil
        status = "Waiting for the administrator password…"
        let stop = WipeStop()
        self.stop = stop
        let total = mode == .flash ? info.size : mode == .clone ? (sourceDisk?.size ?? disk.size) : disk.size
        let app = Bundle.main.bundlePath
        let started = Date()
        let jobName = job ?? mode.name
        let folder = (NSTemporaryDirectory() as NSString).appendingPathComponent("kodiak-usb-" + UUID().uuidString)
        let log = (folder as NSString).appendingPathComponent("write.log")
        let stopFile = (folder as NSString).appendingPathComponent("stop")
        let text = script(log, stopFile)
        Task.detached(priority: .userInitiated) {
            // The drive must still be the one that was picked (same identifier, size and name).
            let now = WipeDisks.list(protectedPaths: WipeDisks.defaultProtectedPaths(appPath: app)).disks.first { $0.id == disk.id }
            // ...and still allowed (not the Mac's own disk, not holding the app), like Drive Wiper checks (audit 2026-12-24).
            guard let now, now.canWipe, now.isSameDrive(as: disk) else {
                await MainActor.run { UsbWriterState.shared.finish(jobName, image, disk, false, "The drive changed since it was listed. Refresh and pick it again.", started) }
                return
            }
            let manager = FileManager.default
            try? manager.createDirectory(atPath: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
            defer { try? manager.removeItem(atPath: folder) }
            manager.createFile(atPath: log, contents: nil)
            let watching = WipeStop()
            let watcher = Thread {
                var stopWritten = false
                while !watching.isStopped {
                    if stop.isStopped && !stopWritten {
                        manager.createFile(atPath: stopFile, contents: Data())
                        stopWritten = true
                    }
                    let raw = (try? String(contentsOfFile: log, encoding: .utf8)) ?? ""
                    let state = UsbWriter.readLog(raw)
                    let stage = UsbWriter.stageText(raw)
                    Task { @MainActor in UsbWriterState.shared.progress(state, stage: stage, total: total, verify: verify) }
                    Thread.sleep(forTimeInterval: 0.5)
                }
                watching.finish()
            }
            watcher.start()
            let ran = SystemDiskRunner().runAsAdministrator(text)
            watching.stop()
            watching.wait(seconds: 2)
            let raw = (try? String(contentsOfFile: log, encoding: .utf8)) ?? ""
            let state = UsbWriter.readLog(raw)
            let result = mode == .boot ? UsbWriter.bootOutcome(raw, state, verify: verify, adminError: ran.error)
                                       : UsbWriter.outcome(state, verify: verify, adminCode: ran.code, adminError: ran.error)
            await MainActor.run { UsbWriterState.shared.finish(jobName, image, disk, result.ok, result.message, started) }
        }
    }

    private func progress(_ state: UsbWriter.LogState, stage: String?, total: Int64, verify: Bool) {
        guard busy else { return }
        if let stage {
            fraction = nil
            status = stage
        } else if state.writeExit == 0 {
            fraction = verify ? 0.75 : 1
            status = verify ? "Checking the drive…" : "Ejecting…"
        } else if state.written > 0 && total > 0 {
            let part = min(1, Double(state.written) / Double(total))
            fraction = verify ? part * 0.5 : part
            status = "Writing: \(formatBytes(state.written)) of \(formatBytes(total))"
        }
    }

    private func finish(_ job: String, _ image: String, _ disk: WipeDisk, _ ok: Bool, _ message: String, _ started: Date) {
        busy = false
        stop = nil
        fraction = ok ? 1 : nil
        status = message
        UsbWriter.record(UsbJob(when: Date().timeIntervalSince1970, job: job, image: image, drive: disk.name,
                                seconds: Date().timeIntervalSince(started), result: ok ? "Done" : message, size: info.size))
        if ok { AppModel.shared.showNotice("\(job): \(disk.name) is ready.") }
        else { AppModel.shared.tell("It Didn't Finish", message) }
        load()
    }
}

struct UsbWriterView: View {
    @ObservedObject var state = UsbWriterState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        PageScroll {
            HStack(alignment: .top) {
                PageHeader(title: "USB Writer", subtitle: "Puts an ISO or disk image onto a USB drive or memory card so a computer can start from it, copies a whole drive, or saves one as an image file.")
                Spacer()
            }
            HStack(alignment: .top, spacing: 12) {
                VStack(alignment: .leading, spacing: 4) {
                    Segmented(options: [("simple", "Simple"), ("advanced", "Advanced")],
                              selection: Binding(get: { state.simple ? "simple" : "advanced" },
                                                 set: { state.setView($0 == "simple"); AppModel.shared.rememberView("usbwriter", simple: $0 == "simple") }))
                    Caption(ToolViews.hint("usbwriter", last: AppModel.shared.settings.toolViews))
                }
                Spacer()
                Menu {
                    ForEach(UsbWriter.linuxDownloads, id: \.name) { item in
                        Button(item.name) { openLink(URL(string: item.page)) }.help(item.about)
                    }
                } label: { Label("Download Linux", systemImage: "arrow.down.circle") }
                    .menuStyle(.borderlessButton).fixedSize()
                    .help("Opens the download page of a popular Linux in your browser. Kodiak Cleaner never goes online itself.")
                Button { AppModel.shared.sheet = .usbHistory } label: { Label("History", systemImage: "clock.arrow.circlepath") }
                    .kcButton(.secondary).help("How long each drive made here took. Kept only on this Mac; remove any job or clear it all.")
                Button { state.downloadWindows() } label: { Label("Download Windows", systemImage: "arrow.down.circle") }
                    .kcButton(.secondary).help("Opens Microsoft's own Windows 11 download page in your browser.")
            }
            if state.simple { simple } else { advanced }
        }
        .onDrop(of: [.fileURL], isTargeted: nil) { providers in
            _ = providers.first?.loadObject(ofClass: URL.self) { url, _ in
                if let path = url?.path { Task { @MainActor in UsbWriterState.shared.setImage(path) } }
            }
            return true
        }
        .onAppear { if !state.loaded { state.load() } }
    }

    // MARK: Simple: 1 2 3

    private var statusBox: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                if !state.status.isEmpty {
                    Text(state.status).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                }
                Spacer()
                if state.busy { Button("Stop") { state.stopWriting() }.kcButton(.secondary) }
            }
            if let f = state.fraction { ProgressView(value: f).tint(theme.accent) }
            else if state.busy { ProgressView().progressViewStyle(.linear).tint(theme.accent) }
        }
        .padding(14)
        .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.accentTint))
        .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.accent, lineWidth: 1))
    }

    private var simple: some View {
        let done1 = !state.image.isEmpty
        let done2 = state.target != nil && state.problem == nil
        return VStack(alignment: .leading, spacing: 16) {
            if state.busy || !state.status.isEmpty { statusBox }
            HStack(alignment: .top, spacing: 0) {
                StepTile(number: 1, title: "Select Image", done: done1, current: !done1) {
                    Text(done1 ? (state.image as NSString).lastPathComponent : "No Image Selected")
                        .font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).lineLimit(1)
                    Caption(done1 ? UsbWriter.imageText(state.image, state.info) : "An ISO or IMG file. Drop one on this page, or download one at the top right.")
                        .multilineTextAlignment(.center)
                    Button { state.choose() } label: { Label("Select Image…", systemImage: "folder") }.kcButton(.secondary).disabled(state.busy)
                    Button("Use Image Open in Archives") { state.useOpenImage() }.kcButton(.link)
                }
                StepTrack(done: done1)
                StepTile(number: 2, title: "Select Target", done: done2, current: done1 && !done2) {
                    Caption("The USB drive or memory card to write.")
                    drivePicker
                    Caption(UsbWriter.driveText(state.target, mode: state.mode, foundAny: !state.drives.isEmpty) + extraProblem)
                        .multilineTextAlignment(.center)
                    HStack(spacing: 12) {
                        Button("Refresh") { state.load() }.kcButton(.link)
                        Button("Drive Details") { state.details() }.kcButton(.link)
                        Button("Factory Defaults…") { state.factoryDefaults() }.kcButton(.link)
                    }
                    LabeledCheckbox(title: "Show Non-USB Drives", isOn: Binding(get: { state.showEvery }, set: { state.setEvery($0) }))
                        .help("Also list internal drives. The startup disk is never listed, and you're warned again before one of these is erased.")
                }
                StepTrack(done: done1 && done2)
                StepTile(number: 3, title: "Flash", done: false, current: done1 && done2) {
                    Caption(done1 ? UsbWriter.plan(state.info).why : "Select an image, then a drive. Kodiak Cleaner picks how to write it.")
                        .multilineTextAlignment(.center)
                    startButton
                    DangerBanner(text: UsbWriter.eraseText(state.target))
                }
            }
            nameCard(title: "Drive Name", help: "The name Finder shows for the drive. It starts as the image's own name; type your own, or click a name used before.")
            if state.isWindows {
                Card(title: "Windows Setup Choices", subtitle: "Saved on the drive as setup's answer file, so setup skips these steps. Advanced has more: the privacy questions, a local account, BitLocker and extras.") {
                    ForEach(UsbWriter.setupChoices.filter { UsbWriter.simpleChoices.contains($0.key) }, id: \.key) { choice in
                        SwitchRow(title: choice.title, help: choice.help, isOn: choiceBinding(choice.key))
                    }
                }
            }
            Caption("The drive is formatted: every partition is removed first and everything on it is deleted. It's checked afterwards by reading it back. Advanced shows every setting, starting from these choices.")
        }
    }

    private var extraProblem: String {
        guard state.target != nil, let p = state.problem, p != "Select an image first." else { return "" }
        return " " + p
    }

    private var drivePicker: some View {
        Picker("Target Drive", selection: Binding(get: { state.chosen ?? "" }, set: { state.chosen = $0 })) {
            if state.drives.isEmpty { Text("(None)").tag("") }
            ForEach(state.drives) { disk in Text("\(disk.name) (\(formatBytes(disk.size)))").tag(disk.id) }
        }
        .labelsHidden()
        .disabled(state.busy)
    }

    private var startButton: some View {
        Button { state.start() } label: { Label(UsbWriter.startLabel(state.mode), systemImage: "bolt.fill") }
            .kcStepButton(.danger).disabled(state.busy || state.problem != nil)
    }

    private func choiceBinding(_ key: String) -> Binding<Bool> {
        Binding(get: { state.choices.contains(key) }, set: { on in if on { state.choices.insert(key) } else { state.choices.remove(key) } })
    }

    private func nameCard(title: String, help: String) -> some View {
        Card(title: title, subtitle: help) {
            HStack(spacing: 8) {
                TextField("Drive Name", text: Binding(get: { state.label }, set: { state.setLabel($0, edited: true) }))
                    .textFieldStyle(.roundedBorder).frame(width: 200)
                if !state.names.isEmpty {
                    Caption("Used before:")
                    ForEach(state.names.prefix(4), id: \.self) { name in
                        Button(name) { state.setLabel(name, edited: true) }.kcButton(.link).help("Use this name")
                    }
                }
                Spacer()
                Button("Clear Names") { state.clearNames() }.kcButton(.secondary).help("Forget the drive names used before")
            }
            let warning = UsbWriter.labelWarning(state.label)
            if !warning.isEmpty { Caption(warning) }
        }
    }

    // MARK: Advanced

    private var advanced: some View {
        let mode = state.mode
        return VStack(alignment: .leading, spacing: 16) {
            Segmented(options: UsbMode.advanced.map { ($0.rawValue, $0.name) },
                      selection: Binding(get: { state.advancedMode.rawValue }, set: { state.advancedMode = UsbMode(rawValue: $0) ?? .flash }))
            Card(title: "Drive Properties") {
                if mode == .clone {
                    Text("Source").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    Caption("The drive to copy. It's only read.")
                    Picker("Source Drive", selection: Binding(get: { state.source ?? "" }, set: { state.source = $0 })) {
                        ForEach(state.everything) { disk in Text("\(disk.name) (\(formatBytes(disk.size)))").tag(disk.id) }
                    }
                    .labelsHidden()
                }
                Text(mode == .clone ? "Target" : "Device").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                HStack(spacing: 12) {
                    drivePicker
                    Button { state.load() } label: { Label("Refresh", systemImage: "arrow.clockwise") }.kcButton(.secondary)
                    Button("Drive Details") { state.details() }.kcButton(.secondary)
                }
                Caption(UsbWriter.driveText(state.target, mode: mode, foundAny: !state.drives.isEmpty) + extraProblem)
                SwitchRow(title: "Show Non-USB Drives", help: "Lists internal drives too: an external drive macOS calls internal, or, for saving or as a clone's source, any other drive.",
                          isOn: Binding(get: { state.showEvery }, set: { state.setEvery($0) }))
                if mode == .flash || mode == .boot {
                    Text("Boot Selection").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    HStack(spacing: 8) {
                        TextField("An ISO or IMG File", text: Binding(get: { state.image }, set: { state.image = $0 }))
                            .textFieldStyle(.roundedBorder).onSubmit { state.setImage(state.image) }
                        Button("Select…") { state.choose() }.kcButton(.secondary)
                    }
                    Button("Use Image Open in Archives") { state.useOpenImage() }.kcButton(.link)
                    if !state.image.isEmpty { Caption(UsbWriter.imageText(state.image, state.info)) }
                    HStack(spacing: 8) {
                        Button { state.calculateHash() } label: { Label("Calculate Hash", systemImage: "checkmark") }.kcButton(.secondary)
                            .help("Works out the image's SHA-256, to compare with the one on its download page.")
                        Text(state.hash).font(theme.body(12)).foregroundStyle(theme.muted).textSelection(.enabled)
                    }
                }
                if mode == .boot {
                    Text("Partition Scheme").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    Segmented(options: [("gpt", "GPT"), ("mbr", "MBR")], selection: Binding(get: { state.gpt ? "gpt" : "mbr" }, set: { state.gpt = $0 == "gpt" }))
                    Caption("Target System: newer PCs start from UEFI and GPT; older ones need BIOS and MBR.")
                }
            }
            if mode == .boot {
                nameCard(title: "Format Options", help: "Volume Label: the name Finder shows.")
                Card(title: "File System") {
                    Caption("FAT32, which every UEFI PC starts from. A Windows image file over FAT32's 4 GB limit is split into parts Windows Setup reads (needs wimlib: brew install wimlib), where Windows makes an NTFS drive with a small start-up partition instead. macOS can't write NTFS.")
                }
                if state.isWindows {
                    Card(title: "Windows Setup Choices", subtitle: "Saved on the drive as setup's answer file (autounattend.xml), so setup skips these steps.") {
                        HStack(spacing: 8) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text("Create a Local Account").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                                Caption("With no password; Windows asks for one at the first sign-in.")
                            }
                            Spacer()
                            TextField("Name", text: $state.account).textFieldStyle(.roundedBorder).frame(width: 160)
                            Button("Use My Name") { state.account = UsbWriter.safeAccountName(NSFullUserName()) }.kcButton(.secondary)
                        }
                        ForEach(UsbWriter.setupChoices.sorted { $0.title < $1.title }, id: \.key) { choice in
                            SwitchRow(title: choice.title, help: choice.help, isOn: choiceBinding(choice.key))
                        }
                    }
                }
            }
            if mode != .save {
                Card(title: "Before Writing") {
                    Text("Every Partition Is Removed First").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    Caption("Always: every partition and the partition map are removed before writing, like the Drive Wiper.")
                    HStack(spacing: 8) {
                        Button { state.factoryDefaults() } label: { Label("Factory Defaults…", systemImage: "arrow.uturn.backward") }.kcButton(.secondary)
                        Caption("Or just set the drive back to how it came: one partition (MBR, FAT32 up to 32 GB, else exFAT).")
                    }
                }
            }
            Card(title: "Status") {
                if state.busy || !state.status.isEmpty { statusBox }
                if mode == .save {
                    Caption("The drive is only read; nothing on it changes.")
                } else {
                    DangerBanner(text: UsbWriter.eraseText(state.target))
                }
                if mode != .save {
                    SwitchRow(title: "Check the Drive Afterwards", help: "Reads the drive back and compares it with what was written, so a bad or fake drive shows up now and not when you need it.", isOn: $state.verify)
                }
                HStack(spacing: 10) {
                    startButton
                    Caption(UsbWriter.startCaption(mode))
                }
            }
        }
    }
}

/// One step of Simple (the Windows edition's StepTile): a numbered badge (a check once done), a title and its controls.
private struct StepTile<Content: View>: View {
    var number: Int
    var title: String
    var done: Bool
    var current: Bool
    @ViewBuilder var content: Content
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(spacing: 10) {
            ZStack {
                Circle().fill(done || current ? theme.primary : theme.surfaceAlt).frame(width: 40, height: 40)
                Circle().strokeBorder(done || current ? theme.primary : theme.line, lineWidth: 1.5).frame(width: 40, height: 40)
                if done { Image(systemName: "checkmark").font(.system(size: 16, weight: .bold)).foregroundStyle(theme.onPrimary) }
                else { Text("\(number)").font(theme.body(18, weight: .semibold)).foregroundStyle(current ? theme.onPrimary : theme.text) }
            }
            .accessibilityLabel("Step \(number)")
            Text(title).font(theme.display(17)).foregroundStyle(theme.text)
            content
        }
        .padding(18)
        .frame(maxWidth: .infinity, alignment: .top)
        .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
        .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(current ? theme.accent : theme.line, lineWidth: current ? 2 : 1))
        .opacity(done || current ? 1 : 0.85)
    }
}

/// The line between two steps; it fills once the step before is done.
private struct StepTrack: View {
    var done: Bool
    @Environment(\.theme) private var theme

    var body: some View {
        RoundedRectangle(cornerRadius: 2).fill(done ? theme.accent : theme.line).frame(width: 32, height: 4).padding(.top, 38)
    }
}

/// History (Windows' UsbHistoryWindow): every job made here, how long it took and how it went. Click, Command-click and
/// Shift-click select rows; right-click for Copy and Remove.
struct UsbHistoryView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var items = UsbWriter.history()
    @State private var selection: Set<String> = []

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("USB Writer History").font(theme.display(22)).foregroundStyle(theme.text)
            Caption("How long each drive made here took. Kept only on this Mac.")
            KCTable(columns: [("Date", 130), ("Job", 140), ("Image", 0), ("Drive", 170), ("Time", 80), ("Result", 140)],
                    rows: rows, empty: "Nothing made here yet. Each drive you write shows up here.", selection: $selection,
                    menu: { keys in [("Copy", true, { copy(keys) }), ("Remove", true, { remove(keys) })] })
                .frame(minHeight: 260)
            HStack(spacing: 12) {
                Button("Export…") { export() }.kcButton(.secondary)
                Button("Remove Selected") { remove(Array(selection)) }.kcButton(.secondary).disabled(selection.isEmpty)
                Button("Clear All") {
                    model.ask(DialogRequest(title: "Clear All History?", message: "Every job in USB Writer's history is removed.", confirm: "Clear All", danger: true) {
                        UsbWriter.clearHistory()
                        items = []
                        selection = []
                    })
                }.kcButton(.secondary).disabled(items.isEmpty)
                Spacer()
                Button("Close") { model.sheet = nil }.kcButton(.primary).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 900, height: 480)
        .background(theme.bg)
    }

    private var rows: [(String, [String])] {
        let format = DateFormatter()
        format.dateFormat = "yyyy-MM-dd HH:mm"
        return items.indices.reversed().map { i in
            let item = items[i]
            return (String(i), [format.string(from: Date(timeIntervalSince1970: item.when)), item.job, item.image, item.drive,
                                UsbWriter.timeText(item.seconds), item.result])
        }
    }

    private func remove(_ keys: [String]) {
        UsbWriter.removeHistory(Set(keys.compactMap { Int($0) }))
        items = UsbWriter.history()
        selection = []
    }

    private func copy(_ keys: [String]) {
        let chosen = keys.compactMap { Int($0) }.filter { $0 < items.count }.map { items[$0] }
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(UsbWriter.historyCSV(chosen), forType: .string)
    }

    private func export() {
        let panel = NSSavePanel()
        panel.nameFieldStringValue = "USB Writer History.csv"
        if panel.runModal() == .OK, let url = panel.url {
            try? UsbWriter.historyCSV(items).write(to: url, atomically: true, encoding: .utf8)
        }
    }
}
