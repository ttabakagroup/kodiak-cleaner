import AppKit
import KodiakCore
import SwiftUI

/// Programs (Ted, 2026-12-06, as the Windows and Linux editions): the apps on this Mac, Uninstall to the Trash, the files they left
/// behind, and History with Put Back. Logic in KodiakCore/Programs.swift.
@MainActor
final class ProgramsState: ObservableObject {
    static let shared = ProgramsState()
    @Published var apps: [MacApp] = []
    @Published var sizes: [String: Int64] = [:]
    @Published var ticked: Set<String> = []
    @Published var search = ""
    @Published var loaded = false
    @Published var working = false
    @Published var leftovers: [Leftover] = []
    @Published var leftoverTicked: Set<String> = []
    @Published var showLeftovers = false
    @Published var showHistory = false
    @Published var history: [Programs.HistoryEntry] = []

    func load() {
        working = true
        Task.detached(priority: .userInitiated) {
            let apps = Programs.scan()
            await MainActor.run {
                let state = ProgramsState.shared
                state.apps = apps
                state.ticked = state.ticked.filter { path in apps.contains { $0.path == path } }
                state.loaded = true
                state.working = false
                state.history = Programs.history()
            }
            for app in apps {
                let size = Programs.size(app.path)
                await MainActor.run { ProgramsState.shared.sizes[app.path] = size }
            }
        }
    }

    var visible: [MacApp] {
        let query = search.trimmingCharacters(in: .whitespaces).lowercased()
        return apps.filter { query.isEmpty || "\($0.name) \($0.bundleID) \($0.source)".lowercased().contains(query) }
    }

    func uninstall() {
        let chosen = apps.filter { ticked.contains($0.path) }
        let apple = chosen.filter { !$0.canRemove }
        let removable = chosen.filter(\.canRemove)
        let model = AppModel.shared
        if removable.isEmpty {
            model.tell("Nothing to Uninstall", apple.isEmpty ? "Tick at least one app first." : "Apple's own apps come with macOS and stay.")
            return
        }
        let names = removable.prefix(5).map(\.name).joined(separator: ", ") + (removable.count > 5 ? " and \(removable.count - 5) more" : "")
        model.ask(DialogRequest(title: "Uninstall \(plural(removable.count, "App"))?",
                                message: "\(names) go to the Trash. Quit them first. Afterwards Kodiak Cleaner shows the files they left in your Library, and History can put an app back while it's still in the Trash.",
                                confirm: "Uninstall", danger: true) {
            self.working = true
            Task.detached(priority: .userInitiated) {
                let failed = Programs.uninstall(removable)
                let remaining = Programs.scan()
                let gone = removable.filter { failed[$0.path] == nil }
                let left = Programs.leftovers(removed: gone, remaining: remaining)
                await MainActor.run {
                    let state = ProgramsState.shared
                    state.working = false
                    state.apps = remaining
                    state.ticked = []
                    state.history = Programs.history()
                    if !failed.isEmpty {
                        let lines = failed.sorted { $0.key < $1.key }.map { "\((($0.key as NSString).lastPathComponent as NSString).deletingPathExtension): \($0.value)" }
                        // One pop-up at a time: with leftovers to show, the apps that stayed are named in the notice instead.
                        if left.isEmpty { model.tell("Some Apps Stayed", lines.joined(separator: "\n")) } else { model.showNotice(lines.joined(separator: " ")) }
                    }
                    if !left.isEmpty {
                        state.leftovers = left
                        state.leftoverTicked = Set(left.map(\.path))
                        state.showLeftovers = true
                    }
                }
            }
        })
    }
}

struct ProgramsView: View {
    @ObservedObject var state = ProgramsState.shared
    @EnvironmentObject var model: AppModel
    @StateObject private var drag = TickDrag()
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Programs", subtitle: "The apps on this Mac. Uninstall moves an app to the Trash, then shows the files it left in your Library.")
            HStack(spacing: 12) {
                SearchField(text: $state.search, focusRequest: model.findRequest)
                Spacer()
                Button("Changes Made Here") { state.history = Programs.history(); state.showHistory = true }.kcButton(.secondary)
                    .help("Every app uninstalled here, with Put Back")
                Button("Refresh") { state.load() }.kcButton(.secondary).disabled(state.working)
            }
            HStack(spacing: 0) {
                Color.clear.frame(width: 40, height: 1)
                Text("Name").frame(maxWidth: .infinity, alignment: .leading)
                Text("Version").frame(width: 110, alignment: .leading)
                Text("Source").frame(width: 100, alignment: .leading)
                Text("Size").frame(width: 90, alignment: .trailing).padding(.trailing, 36)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted)
            ListBox {
                ForEach(Array(state.visible.enumerated()), id: \.element.id) { index, app in
                    row(app, alternate: index % 2 == 1)
                        .tickDragRow(app.path, drag: drag, isTicked: { state.ticked.contains($0) }, apply: tick)
                }
                if state.visible.isEmpty {
                    Caption(state.working ? "Reading the apps on this Mac…" : state.search.isEmpty ? "No apps found." : "No apps match.").padding(20)
                }
            }
            .tickDragOutline(drag, theme: theme)
            TickFooter(text: "\(plural(state.ticked.count, "app")) ticked") {
                Button("Uninstall") { state.uninstall() }.kcButton(.danger).disabled(state.ticked.isEmpty || state.working)
            }
        }
        .padding(28)
        .onAppear { if !state.loaded { state.load() } }
        .sheet(isPresented: $state.showLeftovers) { Themed { LeftoversView() }.environmentObject(model) }
        .sheet(isPresented: $state.showHistory) { Themed { ProgramsHistoryView() }.environmentObject(model) }
    }

    private func tick(_ ids: [String], _ on: Bool) {
        let allowed = ids.filter { id in state.apps.first { $0.path == id }?.canRemove ?? false }
        if on { state.ticked.formUnion(allowed) } else { state.ticked.subtract(ids) }
    }

    private func row(_ app: MacApp, alternate: Bool) -> some View {
        let ticked = state.ticked.contains(app.path)
        return HStack(spacing: 10) {
            Toggle(app.name, isOn: Binding(get: { ticked }, set: { tick([app.path], $0) })).toggleStyle(KCCheckboxStyle()).labelsHidden()
                .disabled(!app.canRemove)
            Image(nsImage: NSWorkspace.shared.icon(forFile: app.path)).resizable().frame(width: 22, height: 22).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 1) {
                Text(app.name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).lineLimit(1)
                Text(Paths.display((app.path as NSString).deletingLastPathComponent)).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            Text(app.version).font(theme.body(12)).foregroundStyle(theme.text).lineLimit(1).frame(width: 110, alignment: .leading)
            Text(app.source).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 100, alignment: .leading)
            Text(state.sizes[app.path].map(formatBytes) ?? "…").font(theme.body(13)).foregroundStyle(theme.text).monospacedDigit()
                .frame(width: 90, alignment: .trailing)
            Button { model.reveal(app.path) } label: { Image(systemName: "magnifyingglass.circle") }
                .buttonStyle(.plain).foregroundStyle(theme.muted).help("Show in Finder").accessibilityLabel("Show \(app.name) in Finder")
        }
        .padding(.horizontal, 12).padding(.vertical, 6)
        .background(alternate ? theme.rowAlt : Color.clear)
        .contentShape(Rectangle())
        .onTapGesture { if app.canRemove { tick([app.path], !ticked) } }
        // Right-click, as the Windows edition's Programs (Ted, 2026-12-06).
        .contextMenu {
            Button("Uninstall") {
                if !state.ticked.contains(app.path) { state.ticked = [app.path] }
                state.uninstall()
            }
            .disabled(!app.canRemove || state.working)
            Button("Show in Finder") { model.reveal(app.path) }
            Divider()
            Button("Copy Name") { copyPath(app.name) }
            Button("Copy Bundle ID") { copyPath(app.bundleID) }.disabled(app.bundleID.isEmpty)
        }
        .help(app.canRemove ? "\(app.name) \(app.version)\n\(app.bundleID)" : "Apple's own apps come with macOS and stay.")
    }
}

/// The files the uninstalled apps left in your Library, all ticked; Move to Trash or Keep Them.
struct LeftoversView: View {
    @ObservedObject var state = ProgramsState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let bytes = state.leftovers.filter { state.leftoverTicked.contains($0.path) }.reduce(Int64(0)) { $0 + $1.size }
        VStack(alignment: .leading, spacing: 12) {
            Text("Files Left Behind").font(theme.display(22)).foregroundStyle(theme.text)
            Caption("These are in your Library and named after the apps you uninstalled. Nothing another app still uses is listed. They go to the Trash, so you can put them back.")
            ListBox {
                ForEach(Array(state.leftovers.enumerated()), id: \.element.id) { index, item in
                    TickRow(id: item.path, ticked: state.leftoverTicked.contains(item.path),
                            title: (item.path as NSString).lastPathComponent, detail: "\(item.app) · \(Paths.display((item.path as NSString).deletingLastPathComponent))",
                            trailing: formatBytes(item.size), alternate: index % 2 == 1) { on in
                        if on { state.leftoverTicked.insert(item.path) } else { state.leftoverTicked.remove(item.path) }
                    }
                }
            }
            .frame(minHeight: 260)
            HStack(spacing: 12) {
                Text("\(plural(state.leftoverTicked.count, "item")) ticked (\(formatBytes(bytes)))").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Spacer()
                Button("Keep Them") { state.showLeftovers = false }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Move to Trash") {
                    let paths = Array(state.leftoverTicked)
                    state.showLeftovers = false
                    Task.detached(priority: .userInitiated) {
                        let (moved, failed) = FileTools.moveToTrash(paths)
                        await MainActor.run {
                            model.showNotice("\(plural(moved, "leftover")) moved to the Trash\(failed.isEmpty ? "" : "; \(failed.count) stayed").")
                        }
                    }
                }
                .kcButton(.danger).disabled(state.leftoverTicked.isEmpty)
            }
        }
        .padding(24)
        .frame(width: 680, height: 520)
        .background(theme.bg)
    }
}

/// Every app uninstalled here, newest first, with Put Back while it's still in the Trash.
struct ProgramsHistoryView: View {
    @ObservedObject var state = ProgramsState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("Changes Made Here").font(theme.display(22)).foregroundStyle(theme.text)
            Caption("Every app Kodiak Cleaner uninstalled, newest first. Put Back moves it from the Trash to where it was.")
            ListBox {
                ForEach(state.history) { entry in
                    HStack(spacing: 10) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text("\(entry.name) \(entry.version)").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                            Caption("\(Date(timeIntervalSince1970: entry.date).formatted(date: .abbreviated, time: .shortened)) · \(Paths.display(entry.path))")
                        }
                        Spacer()
                        if entry.restored {
                            Chip(text: "Put Back", icon: "arrow.uturn.backward")
                        } else {
                            Button("Put Back") {
                                if let problem = Programs.putBack(entry) {
                                    state.showHistory = false
                                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { model.tell("Couldn't Put It Back", problem) }
                                } else {
                                    state.history = Programs.history()
                                    state.load()
                                }
                            }
                            .kcButton(.secondary)
                        }
                    }
                    .padding(10)
                    .overlay(alignment: .bottom) { Rectangle().fill(theme.rowLine).frame(height: 1) }
                }
                if state.history.isEmpty { Caption("No apps uninstalled yet.").padding(20) }
            }
            .frame(minHeight: 260)
            HStack {
                Spacer()
                Button("Close") { state.showHistory = false }.kcButton(.primary).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 620, height: 480)
        .background(theme.bg)
    }
}
