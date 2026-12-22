import AppKit
import KodiakCore
import SwiftUI

/// Right-Click Menu Cleanup (as the Windows and Linux editions): what apps and you add to Finder's right-click menu. Logic in
/// KodiakCore/RightClickMenu.swift.
@MainActor
final class RightClickState: ObservableObject {
    static let shared = RightClickState()
    @Published var entries: [RightClickMenu.Entry] = []
    @Published var loaded = false
    @Published var busy = false
    @Published var showEveryone = false
    @Published var ticked = Set<String>()

    var visible: [RightClickMenu.Entry] { entries.filter { $0.canChange || showEveryone } }
    var tickedEntries: [RightClickMenu.Entry] { entries.filter { ticked.contains($0.id) && $0.canChange } }

    func load() {
        Task.detached(priority: .userInitiated) {
            let found = RightClickMenu.scan()
            await MainActor.run {
                let state = RightClickState.shared
                state.entries = found
                state.ticked = state.ticked.filter { id in found.contains { $0.id == id } }
                state.loaded = true
            }
        }
    }

    func set(_ chosen: [RightClickMenu.Entry], on: Bool) {
        let changing = chosen.filter { $0.canChange && $0.on != on }
        guard !changing.isEmpty, !busy else { return }
        let go = {
            let state = RightClickState.shared
            state.busy = true
            Task.detached(priority: .userInitiated) {
                let problems = RightClickMenu.set(changing, on: on)
                await MainActor.run {
                    let state = RightClickState.shared
                    state.busy = false
                    state.ticked = []
                    if !problems.isEmpty { AppModel.shared.tell("Some Didn't Change", problems.prefix(10).joined(separator: "\n")) }
                    AppModel.shared.showNotice("\(on ? "Turned on" : "Turned off") \(changing.count - problems.count). Finder shows it after it restarts or the next time you sign in.")
                    state.load()
                }
            }
        }
        if on { go(); return }
        AppModel.shared.ask(DialogRequest(title: "Turn Off \(plural(changing.count, "Entry", "Entries"))?",
                                          message: "They leave Finder's right-click menu. Finder extensions are switched off by macOS; your Quick Actions move into Backups/Right-Click Menus. Turn On puts them back.",
                                          confirm: "Turn Off") { go() })
    }
}

struct RightClickMenuView: View {
    @ObservedObject var state = RightClickState.shared
    @Environment(\.theme) private var theme

    var body: some View {
        let shown = state.visible
        let ticked = state.tickedEntries
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Right-Click Menu Cleanup", subtitle: "What apps and you add to Finder's right-click menu: Finder extensions and Quick Actions. Turn off the ones you never use; nothing is deleted, and each one can be turned back on.")
            HStack(spacing: 12) {
                Button("Show Entries for Everyone") { state.showEveryone.toggle() }.kcButton(state.showEveryone ? .accent : .secondary)
                    .accessibilityAddTraits(state.showEveryone ? .isSelected : [])
                    .help("Also list Apple's extensions and the Quick Actions installed for every account (they aren't changed here)")
                Spacer()
                Button("Open Backups") {
                    try? FileManager.default.createDirectory(atPath: RightClickMenu.backups, withIntermediateDirectories: true)
                    NSWorkspace.shared.open(URL(fileURLWithPath: RightClickMenu.backups))
                }.kcButton(.secondary)
                Button("Refresh") { state.load() }.kcButton(.secondary)
            }
            HStack(spacing: 0) {
                Text("").frame(width: 30)
                Text("Name").frame(maxWidth: .infinity, alignment: .leading)
                Text("Entry Name").frame(maxWidth: .infinity, alignment: .leading)
                Text("Type").frame(width: 140, alignment: .leading)
                Text("From").frame(width: 140, alignment: .leading)
                Text("On").frame(width: 50, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                if !state.loaded {
                    Caption("Reading Finder's right-click menu…").padding(20)
                } else if shown.isEmpty {
                    Caption("No right-click entries of yours were found. Show Entries for Everyone lists Apple's and the ones installed for everyone.").padding(20)
                }
                ForEach(Array(shown.enumerated()), id: \.element.id) { index, e in
                    HStack(spacing: 0) {
                        Toggle(e.name, isOn: Binding(get: { state.ticked.contains(e.id) },
                                                     set: { on in if on { state.ticked.insert(e.id) } else { state.ticked.remove(e.id) } }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().disabled(!e.canChange).frame(width: 30, alignment: .leading)
                        Text(e.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                        Text(e.entryName).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).truncationMode(.middle)
                            .frame(maxWidth: .infinity, alignment: .leading)
                        Text(e.kind.rawValue).font(theme.body(12)).foregroundStyle(theme.text).frame(width: 140, alignment: .leading)
                        Text(e.from).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).frame(width: 140, alignment: .leading)
                        Text(e.on ? "Yes" : "No").font(theme.body(12)).foregroundStyle(e.on ? theme.text : theme.muted).frame(width: 50, alignment: .leading)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(e.key + (e.canChange ? "" : "\nApple's own or installed for everyone: it isn't changed here."))
                    .accessibilityElement(children: .combine)
                    .contextMenu {
                        if e.canChange {
                            if e.on { Button("Turn Off") { state.set([e], on: false) } } else { Button("Turn On") { state.set([e], on: true) } }
                        }
                        Button("Copy Name") {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(e.name, forType: .string)
                        }
                        Button("Copy Entry Name") {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(e.entryName, forType: .string)
                        }
                    }
                }
            }
            HStack(spacing: 12) {
                Button("Turn On") { state.set(ticked, on: true) }.kcButton(.secondary).disabled(!ticked.contains { !$0.on } || state.busy)
                Button("Turn Off") { state.set(ticked, on: false) }.kcButton(.primary).disabled(!ticked.contains { $0.on } || state.busy)   // main last
                Spacer()
                let mine = state.entries.filter(\.canChange)
                Caption(state.busy ? "Changing…" : "\(plural(mine.count, "entry", "entries")) of yours, \(mine.filter { !$0.on }.count) off"
                        + (ticked.isEmpty ? "" : " · \(ticked.count) ticked"))
            }
        }
        .padding(28)
        .onAppear { if !state.loaded { state.load() } }
    }
}
