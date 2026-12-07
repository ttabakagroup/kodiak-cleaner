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
    @Published var order = "cpu"
    @Published var paused = false
    @Published var selected: Int32?
    @Published var memory: (used: Int64, total: Int64) = (0, 0)
    private var timer: Timer?
    private var reading = false

    func start() {
        refresh()
        timer?.invalidate()
        timer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { _ in
            Task { @MainActor in TaskManagerState.shared.refresh() }
        }
    }

    func stop() {
        timer?.invalidate()
        timer = nil
    }

    func refresh() {
        guard !paused, !reading else { return }
        reading = true
        Task.detached(priority: .utility) {
            let list = Processes.snapshot()
            let memory = Processes.memoryTotals()
            await MainActor.run {
                let state = TaskManagerState.shared
                state.list = list
                state.memory = memory
                state.reading = false
            }
        }
    }

    var visible: [RunningProcess] {
        let me = getuid()
        return Processes.sorted(list.filter { (!mineOnly || $0.uid == me) && Processes.matches($0, search) }, by: order)
    }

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
            PageHeader(title: "Task Manager", subtitle: "The programs running now and how much of the processor and memory each one uses. End Task asks a program to quit; Force End stops it at once.")
            HStack(spacing: 8) {
                Chip(text: String(format: "Processor %.0f%%", Processes.totalCPU(state.list)), icon: "cpu")
                Chip(text: "Memory \(formatBytes(state.memory.used)) of \(formatBytes(state.memory.total))", icon: "memorychip")
                Chip(text: plural(state.list.count, "process", "processes"))
            }
            HStack(spacing: 10) {
                SearchField(text: $state.search, focusRequest: model.findRequest)
                Toggle("My Programs Only", isOn: $state.mineOnly).toggleStyle(KCCheckboxStyle())
                Picker("Sort By", selection: $state.order) {
                    ForEach(TaskManagerState.orders, id: \.0) { key, label in Text(label).tag(key) }
                }
                .font(theme.body(13)).fixedSize()
                Spacer()
                Toggle("Pause", isOn: $state.paused).toggleStyle(KCCheckboxStyle()).help("Stops updating the numbers so the list holds still")
            }
            HStack(spacing: 0) {
                Text("Name").frame(maxWidth: .infinity, alignment: .leading).padding(.leading, 32)
                Text("Process ID").frame(width: 90, alignment: .leading)
                Text("User").frame(width: 100, alignment: .leading)
                Text("Processor").frame(width: 90, alignment: .trailing)
                Text("Memory").frame(width: 100, alignment: .trailing)
                Text("Priority").frame(width: 110, alignment: .leading).padding(.leading, 16)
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
            HStack(spacing: 10) {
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
            Text(String(p.pid)).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 90, alignment: .leading)
            Text(p.user).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).frame(width: 100, alignment: .leading)
            Text(String(format: "%.1f%%", p.cpu)).font(theme.body(12)).foregroundStyle(theme.text).monospacedDigit().frame(width: 90, alignment: .trailing)
            Text(formatBytes(p.memory)).font(theme.body(12)).foregroundStyle(theme.text).monospacedDigit().frame(width: 100, alignment: .trailing)
            Text(Processes.priorityLabel(p.nice)).font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 110, alignment: .leading).padding(.leading, 16)
        }
        .padding(.horizontal, 12).padding(.vertical, 5)
        .background(selected ? theme.accentTint : alternate ? theme.rowAlt : Color.clear)
        .contentShape(Rectangle())
        .onTapGesture { state.selected = p.pid }
        .help(p.path)
        .accessibilityElement(children: .combine)
        .accessibilityAddTraits(selected ? .isSelected : [])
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
