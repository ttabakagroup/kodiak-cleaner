import AppKit
import KodiakCore
import SwiftUI

/// Hosts File (as the Windows and Linux editions): the entries in /etc/hosts. Block a site by sending its name to
/// 0.0.0.0, send a name to another computer, or turn entries off and on. A copy is kept before each save, and saving
/// asks for the administrator password. Logic in KodiakCore/HostsFile.swift.
@MainActor
final class HostsFileState: ObservableObject {
    static let shared = HostsFileState()
    @Published var text = ""
    @Published var entries: [HostsEntry] = []
    @Published var search = ""
    @Published var ticked = Set<Int>()
    @Published var loaded = false
    @Published var busy = false
    @Published var newAddress = "0.0.0.0"
    @Published var newNames = ""
    @Published var newNote = ""

    func load() {
        loaded = true
        text = HostsFile.read() ?? ""
        entries = HostsFile.parse(text)
        ticked = []
    }

    var visible: [HostsEntry] { entries.filter { HostsFile.matches($0, query: search) } }
    var mine: [HostsEntry] { entries.filter { !$0.isSystem } }
    var tickedEntries: [HostsEntry] { entries.filter { ticked.contains($0.line) } }

    var allTicked: Bool {
        let can = visible.filter { !$0.isSystem }
        return !can.isEmpty && can.allSatisfy { ticked.contains($0.line) }
    }

    func selectAll(_ on: Bool) {
        var set = ticked
        for e in visible where !e.isSystem { if on { set.insert(e.line) } else { set.remove(e.line) } }
        ticked = set
    }

    func save(_ newText: String) {
        guard !busy, newText != text else { return }
        busy = true
        let old = text
        Task.detached(priority: .userInitiated) {
            let (ok, message) = HostsFile.save(newText, old: old)
            await MainActor.run {
                let state = HostsFileState.shared
                state.busy = false
                if !ok && message != "Cancelled" { AppModel.shared.tell("Hosts File Not Saved", message) }
                state.load()
            }
        }
    }

    func add() {
        let problem = HostsFile.problem(address: newAddress, hosts: newNames)
        guard problem.isEmpty else { AppModel.shared.tell("Can't Add This Entry", problem); return }
        let new = HostsFile.add(text, address: newAddress, hosts: newNames, comment: newNote)
        newNames = ""
        newNote = ""
        save(new)
    }

    func setOn(_ on: Bool, _ list: [HostsEntry]? = nil) {
        let chosen = list ?? tickedEntries
        guard !chosen.isEmpty else { AppModel.shared.tell("Nothing Ticked", "Tick at least one entry first."); return }
        save(HostsFile.setOn(text, chosen, on))
    }

    func remove(_ list: [HostsEntry]? = nil) {
        let chosen = list ?? tickedEntries
        guard !chosen.isEmpty else { AppModel.shared.tell("Nothing Ticked", "Tick at least one entry first."); return }
        let count = chosen.count == 1 ? "1 Entry" : "\(chosen.count) Entries"
        AppModel.shared.ask(DialogRequest(title: "Remove \(count)?",
                                          message: "They come out of /etc/hosts. A copy of the file is kept first, so Restore Last Backup can put them back.",
                                          confirm: "Remove", danger: true) {
            HostsFileState.shared.save(HostsFile.remove(HostsFileState.shared.text, chosen))
        })
    }

    func restoreLast() {
        guard let (path, _) = HostsFile.backups().first, let old = try? String(contentsOfFile: path, encoding: .utf8) else {
            AppModel.shared.tell("No Backups Yet", "A copy is kept each time this page changes the hosts file.")
            return
        }
        let name = ((path as NSString).lastPathComponent as NSString).deletingPathExtension
        AppModel.shared.ask(DialogRequest(title: "Restore Last Backup?",
                                          message: "/etc/hosts goes back to the copy \(name.dropFirst(6)). The file as it is now is kept as a copy too.",
                                          confirm: "Restore", danger: false) {
            HostsFileState.shared.save(old)
        })
    }
}

struct HostsFileView: View {
    @ObservedObject var state = HostsFileState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let shown = state.visible
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Hosts File", subtitle: "Block a site on this Mac by sending its name to 0.0.0.0, or send a name to another computer. Every other line of /etc/hosts stays as it was, and a copy is kept before each change.")
            HStack(spacing: 10) {
                SearchField(text: $state.search, focusRequest: model.findRequest)
                Spacer()
                Button("Open Backups Folder") {
                    try? FileManager.default.createDirectory(atPath: HostsFile.backupsFolder, withIntermediateDirectories: true)
                    NSWorkspace.shared.open(URL(fileURLWithPath: HostsFile.backupsFolder))
                }.kcButton(.secondary)
                Button("Restore Last Backup") { state.restoreLast() }.kcButton(.secondary)
                Button("Refresh") { state.load() }.kcButton(.secondary)
            }
            Card(title: "Add an Entry", subtitle: "0.0.0.0 blocks the names. Separate names with spaces or commas.") {
                HStack(spacing: 8) {
                    TextField("Address", text: $state.newAddress, prompt: Text("0.0.0.0")).kcField().frame(width: 150)
                    TextField("Names", text: $state.newNames, prompt: Text("ads.example.com")).kcField()
                    TextField("Note", text: $state.newNote, prompt: Text("Note (optional)")).kcField().frame(width: 200)
                    Button("Add") { state.add() }.kcButton(.primary).disabled(state.busy)
                }
                .onSubmit { state.add() }
            }
            HStack(spacing: 0) {
                Toggle("Select All", isOn: Binding(get: { state.allTicked }, set: { state.selectAll($0) }))
                    .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 30, alignment: .leading)
                Text("Names").frame(maxWidth: .infinity, alignment: .leading)
                Text("What It Does").frame(width: 190, alignment: .leading)
                Text("Note").frame(width: 180, alignment: .leading)
                Text("State").frame(width: 60, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                ForEach(Array(shown.enumerated()), id: \.element.id) { index, e in
                    HStack(spacing: 0) {
                        Toggle(e.hosts, isOn: Binding(get: { state.ticked.contains(e.line) },
                                                      set: { on in if on { state.ticked.insert(e.line) } else { state.ticked.remove(e.line) } }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().disabled(e.isSystem).frame(width: 30, alignment: .leading)
                        Text(e.hosts).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                        Text(e.what).font(theme.body(12)).foregroundStyle(theme.text).lineLimit(1).frame(width: 190, alignment: .leading)
                        Text(e.comment).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).frame(width: 180, alignment: .leading)
                        Text(e.isOn ? "On" : "Off").font(theme.body(12)).foregroundStyle(e.isOn ? theme.text : theme.muted).frame(width: 60, alignment: .leading)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help("\(e.address)  \(e.hosts)" + (e.comment.isEmpty ? "" : "\n\(e.comment)") + (e.isSystem ? "\nmacOS's own entry: it stays." : ""))
                    .accessibilityElement(children: .combine)
                    .contextMenu {
                        if !e.isSystem {
                            if e.isOn { Button("Turn Off") { state.setOn(false, [e]) } } else { Button("Turn On") { state.setOn(true, [e]) } }
                            Button("Remove") { state.remove([e]) }
                        }
                        Button("Copy Names") {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(e.hosts, forType: .string)
                        }
                    }
                }
                if shown.isEmpty {
                    Caption(state.entries.isEmpty ? "No entries yet. Add one above." : "Nothing matches. Clear the search.").padding(20)
                }
            }
            HStack(spacing: 10) {
                Button("Turn On") { state.setOn(true) }.kcButton(.secondary).disabled(state.ticked.isEmpty || state.busy)
                Button("Turn Off") { state.setOn(false) }.kcButton(.secondary).disabled(state.ticked.isEmpty || state.busy)
                Button("Remove") { state.remove() }.kcButton(.danger).disabled(state.ticked.isEmpty || state.busy)
                Spacer()
                Caption(state.busy ? "Saving… (asks for the administrator password)"
                        : "\(plural(state.mine.count, "entry", "entries")) you can change, \(state.mine.filter { !$0.isOn }.count) off."
                        + (state.ticked.isEmpty ? "" : " \(plural(state.ticked.count, "entry", "entries")) ticked."))
            }
        }
        .padding(28)
        .onAppear { if !state.loaded { state.load() } }
    }
}
