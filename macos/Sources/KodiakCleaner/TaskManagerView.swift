import AppKit
import KodiakCore
import SwiftUI

/// Task Manager (as the Windows and Linux editions): the programs running now, updated every two seconds while the page is
/// open. Logic in KodiakCore/Processes.swift.
@MainActor
final class TaskManagerState: ObservableObject {
    static let shared = TaskManagerState()
    static let orders = [("cpu", "Processor"), ("memory", "Memory"), ("name", "Name"), ("pid", "Process ID")]   // A to Z by label
    @Published var list: [RunningProcess] = []
    @Published var search = ""
    @Published var mineOnly = true
    // Remembered between starts (missing-settings audit, Ted 2026-12-19, as Windows and Linux): Sort By, Update Speed and the
    // columns shown.
    @Published var order = TaskManagerState.savedOrder() { didSet { AppModel.shared.rememberSort("taskmanager", order) } }
    @Published var speed = UpdateSpeed.normalize(AppModel.shared.settings.choice("taskmanager.speed", "normal")) {
        didSet { AppModel.shared.remember("taskmanager.speed", speed) }
    }
    @Published var hidden = Set(AppModel.shared.settings.choice("taskmanager.hidden", "").split(separator: ",").map(String.init)
        .filter { TaskManagerState.hideable.contains($0) }) {
        didSet { AppModel.shared.remember("taskmanager.hidden", hidden.sorted().joined(separator: ",")) }
    }
    /// Columns that can be hidden: every one but Name, A to Z.
    static let hideable = ["Disk", "Memory", "Priority", "Process ID", "Processor", "User"]
    static func savedOrder() -> String {
        let fallback = "cpu"
        let saved = AppModel.shared.settings.sort("taskmanager", fallback)
        return orders.contains { $0.0 == saved } ? saved : "cpu"
    }
    func shows(_ column: String) -> Bool { !hidden.contains(column) }
    private var samples = 0
    @Published var paused = false
    @Published var selected: Int32?
    @Published var memory: (used: Int64, total: Int64) = (0, 0)
    /// The tile that's on (Windows 0.9.53): only the processes using it now, busiest first. nil: every process.
    @Published var tile: String?
    /// Bytes a second each process reads and writes, the whole Mac's disk and network bytes a second, and open connections.
    @Published var diskRates: [Int32: Double] = [:]
    @Published var diskTotal = 0.0
    @Published var netRate = 0.0
    @Published var links: [Int32: Int] = [:]
    private var lastList: [RunningProcess] = []
    private var lastNet: Int64 = 0
    private var lastTime: Date?
    private var timer: Timer?
    private var reading = false

    func start() {
        refresh()
        timer?.invalidate()
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { _ in
            Task { @MainActor in TaskManagerState.shared.refresh(fromTimer: true) }
        }
    }

    func stop() {
        timer?.invalidate()
        timer = nil
    }

    func refresh(fromTimer: Bool = false) {
        guard !paused, !reading else { return }
        if fromTimer {
            // Update Speed: reads one tick in N (Every 2 Seconds: one in two); Paused shows only the first.
            let every = UpdateSpeed.oneIn(speed)
            samples += 1
            if every == 0 || (every > 1 && samples % every != 0) { return }
        }
        reading = true
        let wantLinks = tile == "net"
        Task.detached(priority: .utility) {
            let list = Processes.snapshot()
            let memory = Processes.memoryTotals()
            let net = Processes.networkBytes()
            let links = wantLinks ? Processes.connections() : [:]
            await MainActor.run {
                let state = TaskManagerState.shared
                let now = Date()
                let seconds = state.lastTime.map { now.timeIntervalSince($0) } ?? 0
                state.diskRates = Processes.diskRates(state.lastList, list, seconds: seconds)
                state.diskTotal = state.diskRates.values.reduce(0, +)
                state.netRate = seconds > 0 && state.lastNet > 0 ? Double(max(0, net - state.lastNet)) / seconds : 0
                state.lastList = list
                state.lastNet = net
                state.lastTime = now
                state.list = list
                state.memory = memory
                state.links = links
                state.reading = false
            }
        }
    }

    func toggle(_ key: String) {
        tile = tile == key ? nil : key
        if tile == "net" { refresh() }
    }

    /// With a tile on, only what uses it now (Memory lists everything).
    func busy(_ p: RunningProcess) -> Bool {
        switch tile {
        case "cpu": return p.cpu > 0
        case "disk": return (diskRates[p.pid] ?? 0) > 0
        case "net": return (links[p.pid] ?? 0) > 0
        default: return true
        }
    }

    var visible: [RunningProcess] {
        let me = getuid()
        let shown = list.filter { (!mineOnly || $0.uid == me) && Processes.matches($0, search) && busy($0) }
        switch tile {
        case "disk": return shown.sorted { (diskRates[$0.pid] ?? 0, $1.name) > (diskRates[$1.pid] ?? 0, $0.name) }
        case "net": return shown.sorted { (links[$0.pid] ?? 0, $1.name.lowercased()) > (links[$1.pid] ?? 0, $0.name.lowercased()) }
        case let key?: return Processes.sorted(shown, by: key)
        default: return Processes.sorted(shown, by: order)
        }
    }

    static let tiles = [("cpu", "Processor"), ("memory", "Memory"), ("disk", "Disk"), ("gpu", "Graphics"), ("net", "Network")]
    static let focusWords = ["cpu": "using the processor now, busiest first", "memory": "by memory, most first",
                             "disk": "reading or writing the disk now, busiest first",
                             "net": "with network connections open, busiest first"]

    func end(_ p: RunningProcess, force: Bool) {
        let model = AppModel.shared
        if let problem = Processes.whyNotEnd(p) {
            model.tell("Can't End This Program", problem)
            return
        }
        model.ask(DialogRequest(title: force ? "Force End \(p.name)?" : "End \(p.name)?",
                                message: force ? "It stops at once, without saving anything that's open in it."
                                    : "It's asked to quit, like choosing Quit. It may ask you to save first.",
                                confirm: force ? "Force End" : "End Task", danger: true, delete: false) {
            if let failed = Processes.end(p, force: force) {
                model.tell("It Didn't End", failed)
            } else {
                self.refresh()
            }
        })
    }

    func setPriority(_ p: RunningProcess, _ nice: Int32) {
        if let failed = Processes.setPriority(p, nice) {
            AppModel.shared.tell("Priority Not Changed", failed)
        } else {
            refresh()
        }
    }
}

struct TaskManagerView: View {
    @ObservedObject var state = TaskManagerState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let shown = state.visible
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Running Programs", subtitle: "The programs running now and how much each one uses. Click a tile to list what uses it most. End Task asks a program to quit; Force End stops it at once. Numbers update every 2 seconds; Update Speed changes that.")
            HStack(spacing: 10) {
                ForEach(TaskManagerState.tiles, id: \.0) { key, title in tile(key, title) }
            }
            HStack(spacing: 10) {
                SearchField(text: $state.search, focusRequest: model.findRequest)
                Toggle("My Programs Only", isOn: $state.mineOnly).toggleStyle(KCCheckboxStyle())
                Picker("Sort By", selection: $state.order) {
                    ForEach(TaskManagerState.orders, id: \.0) { key, label in Text(label).tag(key) }
                }
                .font(theme.body(13)).fixedSize().disabled(state.tile != nil)
                Spacer()
                Picker("Update Speed", selection: $state.speed) {
                    ForEach(UpdateSpeed.choices, id: \.0) { Text($0.1).tag($0.0) }
                }
                .font(theme.body(13)).fixedSize()
                Menu("Columns") {
                    ForEach(TaskManagerState.hideable, id: \.self) { column in
                        Toggle(column, isOn: Binding(get: { state.shows(column) }, set: { on in
                            if on { state.hidden.remove(column) } else { state.hidden.insert(column) }
                        }))
                    }
                }
                .menuStyle(.button).kcButton(.secondary).fixedSize().help("Choose which columns show")
                Toggle("Pause", isOn: $state.paused).toggleStyle(KCCheckboxStyle()).help("Stops updating the numbers so the list holds still")
                Chip(text: plural(state.list.count, "process", "processes"))
            }
            if let key = state.tile {
                Caption("\(shown.count) of \(plural(state.list.count, "process", "processes")), \(TaskManagerState.focusWords[key] ?? "")\(state.search.isEmpty ? "" : ", that match the search"). Click the tile again to show them all.")
            }
            HStack(spacing: 0) {
                Text("Name").frame(maxWidth: .infinity, alignment: .leading).padding(.leading, 32)
                if state.shows("Process ID") { Text("Process ID").frame(width: 90, alignment: .leading) }
                if state.shows("User") { Text("User").frame(width: 100, alignment: .leading) }
                if state.shows("Processor") { Text("Processor").frame(width: 90, alignment: .trailing) }
                if state.shows("Memory") { Text("Memory").frame(width: 100, alignment: .trailing) }
                if state.shows("Disk") { Text("Disk").frame(width: 100, alignment: .trailing) }
                if state.shows("Priority") { Text("Priority").frame(width: 110, alignment: .leading).padding(.leading, 16) }
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                ForEach(Array(shown.enumerated()), id: \.element.id) { index, p in
                    row(p, alternate: index % 2 == 1)
                }
                if shown.isEmpty {
                    Caption(state.list.isEmpty ? "Reading the programs running now…" : "No programs match.").padding(20)
                }
            }
            HStack(spacing: 12) {
                let chosen = shown.first { $0.pid == state.selected }
                Button("End Task") { if let chosen { state.end(chosen, force: false) } }.kcButton(.danger).disabled(chosen == nil)
                Button("Force End") { if let chosen { state.end(chosen, force: true) } }.kcButton(.secondary).disabled(chosen == nil)
                Button("Show in Finder") { if let chosen { model.reveal(chosen.appPath ?? chosen.path) } }.kcButton(.secondary)
                    .disabled(chosen == nil || !(chosen?.path.hasPrefix("/") ?? false))
                Spacer()
                Caption("Programs that belong to another user or keep your Mac running can't be ended here.")
            }
        }
        .padding(28)
        .onAppear { state.start() }
        .onDisappear { state.stop() }
    }

    private func tileValue(_ key: String) -> String {
        switch key {
        case "cpu": return String(format: "%.0f%%", Processes.totalCPU(state.list))
        case "memory": return state.memory.total > 0 ? String(format: "%.0f%% of %@", 100 * Double(state.memory.used) / Double(state.memory.total), formatBytes(state.memory.total)) : "…"
        case "disk": return formatBytes(Int64(state.diskTotal)) + "/s"
        case "net": return formatBytes(Int64(state.netRate)) + "/s"
        default: return "Not Available"
        }
    }

    /// A summary tile that's also a toggle (Windows 0.9.53). Graphics can't be measured per program on a Mac.
    private func tile(_ key: String, _ title: String) -> some View {
        let on = state.tile == key
        let available = key != "gpu"
        return Button { state.toggle(key) } label: {
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(theme.body(12)).foregroundStyle(theme.muted)
                Text(tileValue(key)).font(theme.body(16, weight: .semibold)).foregroundStyle(theme.text).monospacedDigit().lineLimit(1)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(12)
            .background(RoundedRectangle(cornerRadius: 12).fill(on ? theme.accentTint : theme.surface))
            .overlay(RoundedRectangle(cornerRadius: 12).stroke(on ? theme.accent : theme.line, lineWidth: on ? 2 : 1))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .disabled(!available)
        .opacity(available ? 1 : 0.55)
        .help(available ? "List the processes \(TaskManagerState.focusWords[key]?.components(separatedBy: ",").first ?? ""). Click again to show them all."
              : "macOS doesn't say how much of the graphics processor each program uses without an administrator.")
        .accessibilityLabel(title)
        .accessibilityValue(tileValue(key))
        .accessibilityAddTraits(on ? .isSelected : [])
    }

    private func row(_ p: RunningProcess, alternate: Bool) -> some View {
        let selected = state.selected == p.pid
        let canEnd = Processes.whyNotEnd(p) == nil
        return HStack(spacing: 0) {
            Group {
                if let app = p.appPath {
                    Image(nsImage: NSWorkspace.shared.icon(forFile: app)).resizable()
                } else {
                    Image(systemName: "gearshape").resizable().scaledToFit().foregroundStyle(theme.muted)
                }
            }
            .frame(width: 18, height: 18).padding(.trailing, 14).accessibilityHidden(true)
            Text(p.name).font(theme.body(13, weight: selected ? .semibold : .regular)).foregroundStyle(theme.text).lineLimit(1)
                .frame(maxWidth: .infinity, alignment: .leading)
            if state.shows("Process ID") {
                Text(String(p.pid)).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 90, alignment: .leading)
            }
            if state.shows("User") {
                Text(p.user).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).frame(width: 100, alignment: .leading)
            }
            if state.shows("Processor") {
                Text(String(format: "%.1f%%", p.cpu)).font(theme.body(12)).foregroundStyle(theme.text).monospacedDigit().frame(width: 90, alignment: .trailing)
            }
            if state.shows("Memory") {
                Text(formatBytes(p.memory)).font(theme.body(12)).foregroundStyle(theme.text).monospacedDigit().frame(width: 100, alignment: .trailing)
            }
            if state.shows("Disk") {
                Text(state.diskRates[p.pid].map { formatBytes(Int64($0)) + "/s" } ?? "").font(theme.body(12)).foregroundStyle(theme.text)
                    .monospacedDigit().frame(width: 100, alignment: .trailing)
            }
            if state.shows("Priority") {
                Text(Processes.priorityLabel(p.nice)).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 110, alignment: .leading).padding(.leading, 16)
            }
        }
        .padding(.horizontal, 12).padding(.vertical, 5)
        .background(selected ? theme.accentTint : alternate ? theme.rowAlt : Color.clear)
        .contentShape(Rectangle())
        .onTapGesture { state.selected = p.pid }
        .help(p.path)
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(selected ? .isSelected : [])
        .accessibilityAction { state.selected = p.pid }
        .contextMenu {
            Button("End Task") { state.end(p, force: false) }.disabled(!canEnd)
            Button("Force End") { state.end(p, force: true) }.disabled(!canEnd)
            Button("Show in Finder") { model.reveal(p.appPath ?? p.path) }.disabled(!p.path.hasPrefix("/"))
            Divider()
            ForEach(Processes.priorities, id: \.0) { label, nice in
                Button("Priority: \(label)") { state.setPriority(p, nice) }.disabled(!canEnd || nice < p.nice)
            }
            Divider()
            Button("Copy Path") {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(p.path, forType: .string)
            }
        }
    }
}
