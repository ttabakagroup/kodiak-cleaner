import AppKit
import KodiakCore
import SwiftUI

/// Crash and Wake History (as Windows 0.9.76 and Linux 0.8.50, Ted 2026-12-15): kernel panics, sudden shutdowns and program
/// crashes, when the Mac slept and what woke it, and what keeps it awake now. Logic in KodiakCore/CrashHistory.swift.
@MainActor
final class CrashWakeState: ObservableObject {
    static let shared = CrashWakeState()
    @Published var events: [CrashHistory.Event] = []
    @Published var awake: [CrashHistory.Assertion] = []
    @Published var timers: [String] = []
    @Published var loaded = false
    @Published var reading = false
    @Published var status = "" { didSet { if status != oldValue { Announcer.say(status) } } }  // read aloud (WCAG 4.1.3)
    @Published var view = "crashes"
    @Published var selection = Set<String>()
    /// The three reads done, for the filling percentage on Check Now (Ted, 2026-12-24, as Windows and Linux).
    @Published var percent = 0

    /// report: save a report (Check Now, a new look-back), not for the read when the page opens.
    func load(report: Bool = false) {
        guard !reading else { return }
        reading = true
        percent = 0
        status = "Reading the logs…"
        let days = AppModel.shared.settings.troubleshootDays
        Task.detached(priority: .userInitiated) {
            let events = CrashHistory.read(days: days)
            await MainActor.run { CrashWakeState.shared.percent = 33 }
            let awake = CrashHistory.assertions()
            await MainActor.run { CrashWakeState.shared.percent = 67 }
            let timers = CrashHistory.wakeTimers()
            await MainActor.run {
                let s = CrashWakeState.shared
                s.events = events.sorted { $0.when > $1.when }
                s.awake = awake
                s.timers = timers
                s.status = CrashHistory.summary(events)
                if report {
                    ToolReport.save("Troubleshooter", "Crash and Wake Check Now",
                                    CrashHistory.reportLines("\(s.status) (last \(days) days)", events: s.events, awake: awake, timers: timers))
                }
                s.loaded = true
                s.reading = false
            }
        }
    }

    func shown(programs: Bool) -> [CrashHistory.Event] {
        switch view {
        case "sleep": return events.filter { $0.what == CrashHistory.sleep || $0.what == CrashHistory.wake }
        default: return events.filter { $0.what == CrashHistory.crash || $0.what == CrashHistory.shutdown || (programs && $0.what == CrashHistory.program) }
        }
    }

    static func key(_ e: CrashHistory.Event) -> String { "\(e.when.timeIntervalSince1970)|\(e.what)|\(e.cause)" }
}

struct CrashWakeView: View {
    @ObservedObject var state = CrashWakeState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    static let views = [("crashes", "Crashes"), ("sleep", "Sleep and Wake"), ("awake", "Keeping It Awake")]

    var body: some View {
        PageScroll {
            PageHeader(title: "Crash and Wake History", subtitle: "Kernel panics, sudden shutdowns and program crashes, when the Mac slept and what woke it, and what keeps it awake now. Each crash says what to try.")
            // Laid out as the Troubleshooter (Ted, 2026-12-24, as Windows and Linux): the question, the short answer and the big Check
            // Now, centered. Nothing shows below until a check has run; Open Reports is in Advanced.
            ScanCard(question: "What Happened?",
                     headline: state.status.isEmpty ? "Press Check Now to read the Mac's crashes, sudden shutdowns, sleeps and wakes." : state.status,
                     button: ScanNowButton(label: "Check Now", help: "Reads macOS's logs for crashes, sudden shutdowns, sleeps and wakes. Saves a report.",
                                           busy: state.reading, percent: state.percent) { state.load(report: true) })
            // One job, one owner (Ted, 2026-12-26): finding the cause is the Troubleshooter's job; this page shows what happened.
            HStack(spacing: 4) {
                Spacer()
                Caption("Want to know why it happened?")
                Button("Find the Cause in the Troubleshooter") { model.page = .troubleshoot }.kcButton(.link)
                Spacer()
            }
            if state.loaded || state.reading {
            HStack {
                Text("What Happened").font(theme.display(17)).foregroundStyle(theme.text)
                Spacer()
                Segmented(options: Self.views, selection: $state.view)
            }
            if state.view == "awake" {
                KCTable(columns: [("Who", 200), ("Keeps", 120), ("Why", 0)],
                        rows: state.awake.map { a in ("\(a.who)|\(a.keeps)", [a.who, a.keeps, a.why]) },
                        empty: state.loaded ? "Nothing is keeping the Mac awake right now." : "What keeps the Mac awake shows here.",
                        selection: $state.selection)
                    .frame(minHeight: 220, maxHeight: 380)
            } else {
                let shown = state.shown(programs: model.settings.crashShowPrograms)
                KCTable(columns: [("What", 140), ("When", 170), ("Cause", 0), ("What to Try", 240)],
                        rows: shown.map { e in (CrashWakeState.key(e), [e.what, e.when.formatted(date: .abbreviated, time: .shortened), e.cause, e.whatToTry]) },
                        empty: !state.loaded ? (state.reading ? "Reading the logs…" : "Check Now reads macOS's logs.")
                            : state.view == "sleep" ? "No sleeps or wakes in these days." : "No crashes or sudden shutdowns in these days.",
                        selection: $state.selection,
                        menu: { keys in
                            let chosen = shown.filter { keys.contains(CrashWakeState.key($0)) }
                            return [("Copy Details", true, {
                                NSPasteboard.general.clearContents()
                                NSPasteboard.general.setString(chosen.map { "\($0.what), \($0.when.formatted()): \($0.cause) \($0.whatToTry) (\($0.source))" }.joined(separator: "\n"), forType: .string)
                            })]
                        })
                    .frame(minHeight: 220, maxHeight: 380)
            }
            }
            AdvancedSection {
                PickerRow(title: "Look Back", help: "How many days of macOS's logs to read. macOS keeps its power log for only a few days. The Troubleshooter uses the same choice.") {
                    Segmented(options: CrashHistory.days.map { ("\($0)", $0 == 1 ? "1 Day" : "\($0) Days") },
                              selection: Binding(get: { "\(model.settings.troubleshootDays)" }, set: { model.settings.troubleshootDays = Int($0) ?? 7; state.load(report: true) }))
                }
                SwitchRow(title: "Show Program Crashes", help: "Apps that crashed, beside macOS's own crashes.", isOn: $model.settings.crashShowPrograms)
                Text("Wake Timers").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Caption("Times set to wake the Mac or turn it on (System Settings > Energy, or an app). A Mac's devices can't be stopped from waking it one by one; turn off Wake for Network Access in System Settings > Energy instead.")
                KCTable(columns: [("Timer", 0)], rows: state.timers.enumerated().map { ("\($0.offset)", [$0.element]) },
                        empty: "Timers set to wake the Mac show here.", selection: .constant([]))
                    .frame(minHeight: 70, maxHeight: 140)
                PickerRow(title: "Reports", help: "Every Check Now saves a report you can open later.") {
                    OpenReportsButton(tool: "Troubleshooter", help: "Every check saves a report here, with the Troubleshooter's")
                }
            }
        }
        // Opening a tool doesn't scan; only its button does (Ted, 2026-12-23 22:43Z, as Windows).
    }
}
