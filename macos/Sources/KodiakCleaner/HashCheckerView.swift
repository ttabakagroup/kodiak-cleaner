import AppKit
import KodiakCore
import SwiftUI
import UniformTypeIdentifiers

/// Hash Checker (Ted, 2026-12-06, as the Windows and Linux editions): MD5, SHA-1, SHA-256, SHA-384 and SHA-512 of files, checked
/// against pasted or loaded lists. Files are only read; nothing goes online. Logic in KodiakCore/HashChecker.swift.
@MainActor
final class HashState: ObservableObject {
    static let shared = HashState()

    struct Row: Identifiable, Equatable {
        var path: String
        var size: Int64
        var hashes: HashChecker.FileHashes?
        var failed = false
        var id: String { path }
        var name: String { (path as NSString).lastPathComponent }
    }

    @Published var rows: [Row] = []
    @Published var expectedText = ""
    @Published var listFolder: String?
    // The hash shown is remembered between starts (missing-settings audit, as Windows and Linux).
    @Published var kind = HashState.savedKind() { didSet { AppModel.shared.remember("hash.kind", kind) } }
    static func savedKind() -> String {
        let saved = AppModel.shared.settings.choice("hash.kind", "sha256")
        return HashChecker.kinds.contains(saved) ? saved : "sha256"
    }
    @Published var ticked: Set<String> = []
    @Published var search = ""
    @Published var working = false
    @Published var progress = ""
    private var cancel: ScanCancel?

    var expected: [HashChecker.Expected] { HashChecker.parseList(expectedText) }

    /// Adds files (a checksum list is read as a list, and the files it names beside it are added too).
    func add(_ paths: [String]) {
        var files: [String] = []
        for path in paths {
            if FS.info(path)?.kind == .directory {
                files += HashChecker.files(in: path).filter { !HashChecker.isListFile($0) }
            } else if HashChecker.isListFile(path), let text = try? String(contentsOfFile: path, encoding: .utf8) {
                expectedText += (expectedText.isEmpty || expectedText.hasSuffix("\n") ? "" : "\n") + text
                let folder = (path as NSString).deletingLastPathComponent
                listFolder = folder
                files += HashChecker.listedFiles(HashChecker.parseList(text), listFolder: folder)
            } else if FS.info(path)?.kind == .file {
                files.append(path)
            }
        }
        let known = Set(rows.map(\.path))
        for path in files where !known.contains(path) {
            rows.append(Row(path: path, size: FS.info(path)?.size ?? 0))
        }
        computeWaiting()
    }

    func computeWaiting() {
        guard !working else { return }
        let waiting = rows.filter { $0.hashes == nil && !$0.failed }.map(\.path)
        guard !waiting.isEmpty else { return }
        let cancel = ScanCancel()
        self.cancel = cancel
        working = true
        Task.detached(priority: .userInitiated) {
            for (index, path) in waiting.enumerated() {
                if cancel.isSet { break }
                await MainActor.run { HashState.shared.progress = "Working out \(index + 1) of \(waiting.count): \((path as NSString).lastPathComponent)" }
                let result = HashChecker.compute(path, cancel: cancel)
                await MainActor.run {
                    let state = HashState.shared
                    if let i = state.rows.firstIndex(where: { $0.path == path }) {
                        if let result { state.rows[i].hashes = result } else if !cancel.isSet { state.rows[i].failed = true }
                    }
                }
            }
            await MainActor.run {
                let state = HashState.shared
                state.working = false
                state.progress = cancel.isSet ? "Stopped. Compute Hashes finishes the rest." : ""
                state.cancel = nil
            }
        }
    }

    func stop() { cancel?.set() }

    // MARK: Pause and Resume Later (Ted 2026-12-16, as Windows 0.9.76)

    /// "size|modified": a file whose hash was worked out is only kept on resume when this hasn't changed.
    nonisolated static func stamp(_ path: String) -> String {
        guard let info = FS.info(path) else { return "" }
        return "\(info.size)|\(Int64(info.modified))"
    }

    /// The files, the list and the hashes done so far; resume carries on with the files not done.
    func saveForLater() -> PausedTask? {
        guard working, !rows.isEmpty else { return nil }
        var data = ["list": expectedText, "kind": kind]
        if let listFolder { data["listFolder"] = listFolder }
        for (i, row) in rows.enumerated() {
            guard let hashes = row.hashes else { continue }
            data["hash:\(i)"] = HashChecker.kinds.compactMap { k in hashes.hashes[k].map { "\(k)=\($0)" } }.joined(separator: ";")
            data["stamp:\(i)"] = HashState.stamp(row.path)
        }
        let done = rows.filter { $0.hashes != nil }.count
        return PausedTask(page: "hash", title: "Working Out Hashes", picksUp: true,
                          progress: "\(done) of \(rows.count) files done", data: data, items: rows.map(\.path))
    }

    func resume(_ task: PausedTask) {
        guard !working else { return }
        if rows.isEmpty && expectedText.isEmpty {
            expectedText = task.get("list") ?? ""
            listFolder = task.get("listFolder")
            if let k = task.get("kind"), HashChecker.kinds.contains(k) { kind = k }
        }
        let known = Set(rows.map(\.path))
        for (i, path) in task.items.enumerated() where !known.contains(path) {
            guard let info = FS.info(path), info.kind == .file else { continue }
            var row = Row(path: path, size: info.size)
            if let text = task.get("hash:\(i)"), task.get("stamp:\(i)") == HashState.stamp(path) {
                var hashes: [String: String] = [:]
                for pair in text.split(separator: ";") {
                    let parts = pair.split(separator: "=", maxSplits: 1).map(String.init)
                    if parts.count == 2 { hashes[parts[0]] = parts[1] }
                }
                if !hashes.isEmpty { row.hashes = HashChecker.FileHashes(path: path, size: info.size, hashes: hashes) }
            }
            rows.append(row)
        }
        computeWaiting()
    }

    func check(_ row: Row) -> HashChecker.Check? {
        guard let hashes = row.hashes else { return nil }
        return HashChecker.check(hashes, expected, listFolder: listFolder)
    }

    var visible: [Row] {
        rows.filter { row in
            if search.trimmingCharacters(in: .whitespaces).isEmpty { return true }
            return HashChecker.matchesSearch(row.hashes ?? HashChecker.FileHashes(path: row.path, size: row.size, hashes: [:]), search)
        }
    }
}

struct HashCheckerView: View {
    @ObservedObject var state = HashState.shared
    @EnvironmentObject var model: AppModel
    @StateObject private var drag = TickDrag()
    @Environment(\.theme) private var theme
    @State private var dropping = false

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Hash Checker", subtitle: "Work out a file's MD5, SHA-1, SHA-256, SHA-384 and SHA-512, and check files against a list of hashes. Drop files here, or a .sha256 or .md5 list.")
            HStack(spacing: 12) {
                Button("Add Files…") { pick(folders: false) }.kcButton(.secondary)
                Button("Add Folder…") { pick(folders: true) }.kcButton(.secondary)
                Button("Load List…") { pick(folders: false) }.kcButton(.secondary).help("A .sha256, .md5 or SHA256SUMS file")
                Button("Clear") {
                    state.stop()
                    state.rows = []
                    state.ticked = []
                    state.expectedText = ""
                    state.listFolder = nil
                }
                .kcButton(.secondary).disabled(state.rows.isEmpty && state.expectedText.isEmpty)
                Spacer()
                SearchField(prompt: "Find a File or Hash", text: $state.search, focusRequest: model.findRequest, width: 200)
            }
            Card(title: "Expected Hashes", subtitle: summary) {
                TextEditor(text: $state.expectedText)
                    .font(.system(size: 12 * theme.scale, design: .monospaced))
                    .foregroundStyle(theme.text)
                    .scrollContentBackground(.hidden)
                    .frame(height: 64)
                    .padding(6)
                    .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.bg))
                    .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.controlBorder, lineWidth: 1))
                    .accessibilityLabel("Expected Hashes")
            }
            HStack(spacing: 8) {
                Caption("Show:")
                Segmented(options: HashChecker.kinds.map { ($0, HashChecker.names[$0]!) }, selection: $state.kind)
            }
            ListBox {
                ForEach(Array(state.visible.enumerated()), id: \.element.id) { index, row in
                    line(row, alternate: index % 2 == 1)
                        .tickDragRow(row.path, drag: drag, isTicked: { state.ticked.contains($0) }, apply: tick)
                }
                if state.rows.isEmpty { Caption("Add or drop files to see their hashes.").padding(20) }
            }
            .tickDragOutline(drag, theme: theme)
            .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(dropping ? theme.accent : .clear, lineWidth: 2))
            if state.working || !state.progress.isEmpty {
                HStack(spacing: 12) {
                    if state.working { ProgressView().controlSize(.small) }
                    Caption(state.progress)
                    Spacer()
                    if state.working {
                        Button("Stop") { state.stop() }.kcButton(.danger)
                    } else if state.rows.contains(where: { $0.hashes == nil && !$0.failed }) {
                        Button("Compute Hashes") { state.computeWaiting() }.kcButton(.primary)
                    }
                }
            }
            TickFooter(text: "\(plural(state.rows.count, "file")), \(state.ticked.count.formatted()) ticked") {
                Button("Save Checksum File…") { save() }.kcButton(.secondary).disabled(!state.rows.contains { $0.hashes != nil })
                    .help("Saves the shown kind of hash for the ticked files (or all of them), as shasum writes it.")
                Button("Remove from List") {
                    state.rows.removeAll { state.ticked.contains($0.path) }
                    state.ticked = []
                }
                .kcButton(.secondary).disabled(state.ticked.isEmpty).help("The files themselves aren't touched.")
            }
        }
        .padding(28)
        .onDrop(of: [.fileURL], isTargeted: $dropping) { providers in
            for provider in providers {
                _ = provider.loadObject(ofClass: URL.self) { url, _ in
                    if let path = url?.path { Task { @MainActor in HashState.shared.add([path]) } }
                }
            }
            return true
        }
    }

    private var summary: String {
        let count = state.expected.count
        if count == 0 { return "Paste hashes from a download page, or load a checksum file. Every file then shows Verified, Doesn't Match or Not in the List." }
        let checks = state.rows.compactMap(state.check)
        let verified = checks.filter { $0.verdict == .verified }.count
        let bad = checks.filter { $0.verdict == .mismatch }.count
        return "\(plural(count, "hash", "hashes")) in the list. \(verified.formatted()) verified\(bad > 0 ? ", \(bad.formatted()) \(bad == 1 ? "doesn't" : "don't") match" : "")."
    }

    private func line(_ row: HashState.Row, alternate: Bool) -> some View {
        let ticked = state.ticked.contains(row.path)
        let digest = row.hashes?.hashes[state.kind]
        let check = state.check(row)
        return HStack(spacing: 12) {
            Toggle(row.name, isOn: Binding(get: { ticked }, set: { tick([row.path], $0) })).toggleStyle(KCCheckboxStyle()).labelsHidden()
            VStack(alignment: .leading, spacing: 1) {
                Text(row.name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).lineLimit(1).truncationMode(.middle)
                Text("\(Paths.display((row.path as NSString).deletingLastPathComponent)) · \(formatBytes(row.size))")
                    .font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).truncationMode(.middle)
            }
            .frame(width: 230, alignment: .leading)
            Text(row.failed ? "Couldn't read it" : digest ?? "Waiting…")
                .font(.system(size: 11 * theme.scale, design: .monospaced)).foregroundStyle(digest == nil ? theme.muted : theme.text)
                .lineLimit(1).truncationMode(.middle).textSelection(.enabled)
                .frame(maxWidth: .infinity, alignment: .leading)
            if let check, check.verdict != .noList {
                let good = check.verdict == .verified
                Label(HashChecker.verdictText[check.verdict]!, systemImage: good ? "checkmark.seal.fill" : check.verdict == .mismatch ? "xmark.octagon.fill" : "questionmark.circle")
                    .font(theme.body(12, weight: .semibold))
                    .foregroundStyle(good ? theme.success : check.verdict == .mismatch ? theme.danger : theme.muted)
                    .frame(width: 130, alignment: .leading)
            }
            if let digest {
                Button { copy(digest) } label: { Image(systemName: "doc.on.clipboard") }
                    .buttonStyle(.plain).foregroundStyle(theme.muted).help("Copy the \(HashChecker.names[state.kind]!)")
                    .accessibilityLabel("Copy the \(HashChecker.names[state.kind]!) of \(row.name)")
            }
            Button { model.reveal(row.path) } label: { Image(systemName: "magnifyingglass.circle") }
                .buttonStyle(.plain).foregroundStyle(theme.muted).help("Show in Finder").accessibilityLabel("Show \(row.name) in Finder")
        }
        .padding(.horizontal, 12).padding(.vertical, 7)
        .background(alternate ? theme.rowAlt : Color.clear)
        .contentShape(Rectangle())
        .onTapGesture { tick([row.path], !ticked) }
        .contextMenu {
            if let hashes = row.hashes {
                ForEach(HashChecker.kinds, id: \.self) { kind in
                    Button("Copy \(HashChecker.names[kind]!)") { copy(hashes.hashes[kind] ?? "") }
                }
                Button("Copy All Hashes") {
                    copy(HashChecker.kinds.map { "\(HashChecker.names[$0]!): \(hashes.hashes[$0] ?? "")" }.joined(separator: "\n"))
                }
                Button("Save \(HashChecker.names[state.kind]!) File Beside It") {
                    if let digest = hashes.hashes[state.kind] {
                        do {
                            let target = try HashChecker.writeHashFile(row.path, kind: state.kind, digest: digest)
                            model.showNotice("Saved \((target as NSString).lastPathComponent).", kind: .good)
                        } catch {
                            model.tell("Couldn't Save the Hash File", "macOS didn't let Kodiak Cleaner write beside that file.")
                        }
                    }
                }
            }
        }
    }

    private func tick(_ ids: [String], _ on: Bool) {
        if on { state.ticked.formUnion(ids) } else { state.ticked.subtract(ids) }
    }

    private func copy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
        model.showNotice("Copied.")
    }

    private func pick(folders: Bool) {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = folders
        panel.canChooseFiles = !folders
        panel.allowsMultipleSelection = true
        panel.prompt = "Add"
        if panel.runModal() == .OK { state.add(panel.urls.map(\.path)) }
    }

    private func save() {
        let rows = state.rows.filter { $0.hashes != nil && (state.ticked.isEmpty || state.ticked.contains($0.path)) }
        guard !rows.isEmpty else { return }
        let panel = NSSavePanel()
        panel.nameFieldStringValue = rows.count == 1 ? rows[0].name + "." + state.kind : "\(state.kind.uppercased())SUMS"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        let folder = url.deletingLastPathComponent().path
        let lines = rows.map { row -> String in
            let name = row.path.hasPrefix(folder + "/") ? String(row.path.dropFirst(folder.count + 1)) : row.path
            return HashChecker.checksumLine(row.hashes!.hashes[state.kind] ?? "", name)
        }
        do {
            try (lines.joined(separator: "\n") + "\n").write(to: url, atomically: true, encoding: .utf8)
            model.showNotice("Saved \(url.lastPathComponent).", kind: .good)
        } catch {
            model.tell("Couldn't Save the Checksum File", "macOS didn't let Kodiak Cleaner write there.")
        }
    }
}
