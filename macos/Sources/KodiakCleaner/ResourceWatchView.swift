import AppKit
import KodiakCore
import SwiftUI

/// The one recorder: every 5 seconds while Watch is on and Kodiak Cleaner is open, a snapshot is added to the hour's rows;
/// finished hours are written at once and the hour so far every minute and when it stops. Logic in KodiakCore/ResourceWatch.swift.
@MainActor
final class ResourceRecorder: ObservableObject {
    static let shared = ResourceRecorder()
    @Published private(set) var running = false
    private var timer: Timer?
    private var accumulator = ResourceWatch.Accumulator()
    private var lastWrite = Date()
    private var sampling = false

    func start() {
        guard !running else { return }
        running = true
        accumulator = ResourceWatch.Accumulator()
        ResourceWatch.prune(keepDays: AppModel.shared.settings.resourceKeepDays)
        sample()
        timer = Timer.scheduledTimer(withTimeInterval: ResourceWatch.interval, repeats: true) { _ in
            Task { @MainActor in ResourceRecorder.shared.sample() }
        }
    }

    func stop() {
        timer?.invalidate()
        timer = nil
        running = false
        flush()
    }

    func flush() {
        let rows = accumulator.current
        if !rows.isEmpty { ResourceWatch.writeRows(rows) }
    }

    var inProgress: [ResourceWatch.Row] { accumulator.current }

    private func sample() {
        guard running, !sampling else { return }
        sampling = true
        Task.detached(priority: .background) {
            let samples = ResourceWatch.samples(Processes.snapshot())
            let used = Processes.memoryTotals().used
            await MainActor.run { ResourceRecorder.shared.add(samples, used) }
        }
    }

    private func add(_ samples: [ResourceWatch.Sample], _ used: Int64) {
        sampling = false
        guard running else { return }
        let now = Date()
        accumulator.add(samples, now: now.timeIntervalSince1970, usedMemory: used)
        let finished = accumulator.takeFinished(now: now.timeIntervalSince1970)
        if !finished.isEmpty {
            ResourceWatch.writeRows(finished)
            ResourceWatch.prune(keepDays: AppModel.shared.settings.resourceKeepDays)
        }
        if now.timeIntervalSince(lastWrite) > 60 {
            flush()
            lastWrite = now
        }
    }
}

@MainActor
final class ResourceWatchState: ObservableObject {
    static let shared = ResourceWatchState()
    @Published var period = "day"
    @Published var order = "cpu"
    @Published var found: [String: ResourceWatch.Summary] = [:]
    @Published var loaded = false
    /// Look Into It (Is This Normal?): the program to highlight in the list.
    @Published var highlight: String?

    func refresh() {
        let seconds = ResourceWatch.periods.first { $0.0 == period }?.2 ?? 86400
        let extra = ResourceRecorder.shared.inProgress
        Task.detached(priority: .userInitiated) {
            let found = ResourceWatch.summarize(seconds, extra: extra)
            await MainActor.run {
                ResourceWatchState.shared.found = found
                ResourceWatchState.shared.loaded = true
            }
        }
    }
}

struct ResourceWatchView: View {
    @ObservedObject var state = ResourceWatchState.shared
    @ObservedObject var recorder = ResourceRecorder.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let programs = ResourceWatch.busiest(state.found, order: state.order)
        let total = state.found[ResourceWatch.total]
        VStack(alignment: .leading, spacing: 12) {
            PageHeader(title: "Resource Watch", subtitle: "Which programs used the most processor time and memory, so you can find what slows this Mac down. It watches only while Kodiak Cleaner is open.")
            Card(title: "Watching") {
                SwitchRow(title: "Watch While Kodiak Cleaner Is Open", help: "Notes every 5 seconds how much each program uses. Nothing leaves this Mac.",
                          isOn: Binding(get: { model.settings.resourceWatch }, set: { on in
                              model.settings.resourceWatch = on
                              if on { recorder.start() } else { recorder.stop() }
                              state.refresh()
                          }))
                HStack(spacing: 10) {
                    Text("Keep History").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    Segmented(options: ResourceWatch.keepChoices.map { (String($0), "\($0) Days") },
                              selection: Binding(get: { String(model.settings.resourceKeepDays) },
                                                 set: { model.settings.resourceKeepDays = Int($0) ?? 30 }))
                    Spacer()
                    Button("Clear History") { clear() }.kcButton(.danger)
                }
            }
            // Is This Normal? (Windows 0.9.53): the pop-up about programs using more than they usually do (UnusualUseView.swift).
            Card(title: "Unusual Use") {
                SwitchRow(title: "Warn Me About Unusual Use",
                          help: "Half a minute after Kodiak Cleaner starts and every hour after, asks about programs using far more than in the two weeks before, like a driver writing 30 GB an hour.",
                          isOn: $model.settings.resourceUnusual)
                HStack(spacing: 10) {
                    Caption("That's Normal remembers a program's level, so it's only asked about again if it climbs well past it.")
                    Spacer()
                    Button("Forget What's Normal") { forget() }.kcButton(.secondary)
                    Button("Check Now") { checkNow() }.kcButton(.primary)
                }
            }
            HStack(spacing: 10) {
                tile("Processor Time", total.map { ResourceWatch.durationText($0.cpuSeconds) } ?? "None")
                tile("Busiest Moment", total.map { String(format: "%.0f%%", $0.cpuPeak) } ?? "None")
                tile("Most Memory in Use", total.map { formatBytes($0.memoryPeak) } ?? "None")
                tile("Programs Seen", programs.count.formatted())
            }
            HStack(spacing: 10) {
                Segmented(options: ResourceWatch.periods.map { ($0.0, $0.1) }, selection: Binding(get: { state.period }, set: { state.period = $0; state.refresh() }))
                Spacer()
                Text("Sort By").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Segmented(options: [("memory", "Most Memory"), ("cpu", "Processor Time")], selection: $state.order)
                Button("Refresh") { state.refresh() }.kcButton(.secondary)
            }
            HStack(spacing: 0) {
                Text("Program").frame(maxWidth: .infinity, alignment: .leading).padding(.leading, 32)
                Text("Processor Time").frame(width: 120, alignment: .trailing)
                Text("Busiest").frame(width: 80, alignment: .trailing)
                Text("Most Memory").frame(width: 110, alignment: .trailing)
                Text("Hours Seen").frame(width: 100, alignment: .trailing)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                ForEach(Array(programs.enumerated()), id: \.element.0) { index, item in
                    row(item.0, item.1, alternate: index % 2 == 1)
                }
                if programs.isEmpty {
                    Caption(!state.loaded ? "Reading the history…" : recorder.running ? "Watching. The first numbers show within a minute."
                            : "Nothing recorded for this time yet. Turn on Watch While Kodiak Cleaner Is Open and leave it open for a while.")
                        .padding(20)
                }
            }
            Caption((recorder.running ? "Watching now. " : "Not watching. ")
                    + "Busiest is the most of the whole processor a program used at one time. Processor Time adds up every core, so it can be more than the time that passed.")
        }
        .padding(28)
        .onAppear {
            if model.settings.resourceWatch, !recorder.running { recorder.start() }
            state.refresh()
        }
    }

    private func tile(_ title: String, _ value: String) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title).font(theme.body(12)).foregroundStyle(theme.muted)
            Text(value).font(theme.body(18, weight: .semibold)).foregroundStyle(theme.text)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(14)
        .background(RoundedRectangle(cornerRadius: 12).fill(theme.surface))
        .accessibilityElement(children: .combine)
    }

    private func row(_ program: String, _ entry: ResourceWatch.Summary, alternate: Bool) -> some View {
        HStack(spacing: 0) {
            Group {
                if program.hasSuffix(".app") {
                    Image(nsImage: NSWorkspace.shared.icon(forFile: program)).resizable()
                } else {
                    Image(systemName: "gearshape").resizable().scaledToFit().foregroundStyle(theme.muted)
                }
            }
            .frame(width: 18, height: 18).padding(.trailing, 14).accessibilityHidden(true)
            Text(entry.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
            Text(ResourceWatch.durationText(entry.cpuSeconds)).font(theme.body(12)).monospacedDigit().foregroundStyle(theme.text).frame(width: 120, alignment: .trailing)
            Text(String(format: "%.0f%%", entry.cpuPeak)).font(theme.body(12)).monospacedDigit().foregroundStyle(theme.text).frame(width: 80, alignment: .trailing)
            Text(formatBytes(entry.memoryPeak)).font(theme.body(12)).monospacedDigit().foregroundStyle(theme.text).frame(width: 110, alignment: .trailing)
            Text(entry.hours.formatted()).font(theme.body(12)).monospacedDigit().foregroundStyle(theme.muted).frame(width: 100, alignment: .trailing)
        }
        .padding(.horizontal, 12).padding(.vertical, 6)
        .background(state.highlight == program ? theme.accentTint : alternate ? theme.rowAlt : Color.clear)
        .contentShape(Rectangle())
        .onTapGesture { state.highlight = program }
        .help(program)
        .accessibilityElement(children: .combine)
        .contextMenu {
            Button("Copy Program Path") {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(program, forType: .string)
            }
            Button("Open Task Manager") { model.page = .taskmanager }
            if program.hasPrefix("/") { Button("Show in Finder") { model.reveal(program) } }
        }
    }

    private func checkNow() {
        guard model.settings.resourceWatch else {
            model.tell("Is This Normal?", "Turn on Watch While Kodiak Cleaner Is Open first: the check compares each program with the history Resource Watch keeps.")
            return
        }
        UnusualUseWatch.shared.check(showAll: true)
    }

    private func forget() {
        model.ask(DialogRequest(title: "Forget What's Normal?", message: "Forget every program you marked as normal? Each will be compared with its own history again.",
                                confirm: "Forget What's Normal") {
            UnusualUseWatch.shared.forget()
        })
    }

    private func clear() {
        model.ask(DialogRequest(title: "Clear History?", message: "Delete everything Resource Watch has recorded so far? It starts over.",
                                confirm: "Clear History", danger: true) {
            let wasRunning = recorder.running
            recorder.stop()
            ResourceWatch.clear()
            if wasRunning { recorder.start() }
            state.refresh()
        })
    }
}
