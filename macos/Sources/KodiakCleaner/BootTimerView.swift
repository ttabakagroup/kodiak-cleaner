import AppKit
import KodiakCore
import SwiftUI

/// Boot Timer (as the Windows and Linux editions; Mac port Ted 2026-12-15): how long the Mac took to reach the login window and
/// the desktop, recent starts, and the programs that started with it. macOS keeps no per-step boot log for apps, so times come
/// from kern.boottime and when loginwindow and the Dock started. Logic in KodiakCore/BootTimer.swift.
@MainActor
final class BootTimerState: ObservableObject {
    static let shared = BootTimerState()
    @Published var times: BootTimer.Times?
    @Published var started: [BootTimer.Started] = []
    @Published var history: [BootTimer.Entry] = []
    @Published var loaded = false
    @Published var includeYours = true
    @Published var selection = Set<String>()

    func load() {
        loaded = true
        Task.detached(priority: .userInitiated) {
            let (times, started) = BootTimer.read()
            let history = times.map { BootTimer.remember($0) } ?? BootTimer.loadHistory()
            await MainActor.run {
                let s = BootTimerState.shared
                s.times = times
                s.started = started
                s.history = history
            }
        }
    }
}

struct BootTimerView: View {
    @ObservedObject var state = BootTimerState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        PageScroll {
            PageHeader(title: "Boot Timer", subtitle: "How long this Mac took to start, and which programs started with it. macOS keeps the start time by itself.")
            HStack(alignment: .top, spacing: 14) {
                Card(title: "Last Start") {
                    if let t = state.times {
                        line("Started", t.boot.formatted(date: .abbreviated, time: .shortened))
                        line("Login Window Ready", BootTimer.secondsText(t.loginWindow))
                        line("Desktop Ready", BootTimer.secondsText(t.desktop), bold: true)
                        Caption("Desktop Ready counts from the power button to your desktop, including the time you took to type your password.")
                    } else {
                        Caption(state.loaded ? "macOS didn't say when this Mac started. Try Refresh in a minute." : "Reading how the last start went…")
                    }
                }
                Card(title: "Recent Starts") {
                    if state.history.isEmpty { Caption("Each start is kept here once Boot Timer has seen it.") }
                    ForEach(Array(state.history.prefix(8).enumerated()), id: \.offset) { _, e in
                        line(Date(timeIntervalSince1970: e.boot).formatted(date: .abbreviated, time: .shortened), BootTimer.secondsText(e.loginWindow))
                    }
                    let sentence = BootTimer.trend(state.history)
                    if !sentence.isEmpty { Caption(sentence) }
                }
                .frame(width: 320)
            }
            HStack(spacing: 12) {
                Text("Started With the Mac").font(theme.display(17)).foregroundStyle(theme.text)
                Spacer()
                LabeledSwitch(title: "Include Your Programs", isOn: $state.includeYours)
                Button("Open Triggers") { model.page = .triggers }.kcButton(.secondary).help("Turn off a program you don't need on the Triggers page")
                Button("Refresh") { state.load() }.kcButton(.secondary)
            }
            let shown = state.started.filter { state.includeYours || !$0.yours }
            KCTable(columns: [("Program", 0), ("Started After", 130), ("Type", 100)],
                    rows: shown.map { s in ("\(s.yours ? "Yours" : "System")|\(s.name)", [s.name, BootTimer.secondsText(s.seconds), s.yours ? "Yours" : "System"]) },
                    empty: state.loaded ? "No programs started in the first 3 minutes are still running." : "Reading how the last start went…",
                    selection: $state.selection,
                    menu: { keys in
                        [("Copy Name", true, {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(keys.map { String($0.split(separator: "|", maxSplits: 1).last ?? "") }.joined(separator: "\n"), forType: .string)
                        }), ("Open Triggers", true, { model.page = .triggers })]
                    })
                .frame(minHeight: 220, maxHeight: 420)
            Caption("Programs listed started in the first 3 minutes and are still running. Programs start side by side; a login item you don't need is best turned off on the Triggers page.")
        }
        .onAppear { if !state.loaded { state.load() } }
    }

    private func line(_ left: String, _ right: String, bold: Bool = false) -> some View {
        HStack {
            Text(left).font(theme.body(13)).foregroundStyle(theme.text)
            Spacer()
            Text(right).font(theme.body(13, weight: bold ? .semibold : .regular)).foregroundStyle(theme.text)
        }
    }
}
