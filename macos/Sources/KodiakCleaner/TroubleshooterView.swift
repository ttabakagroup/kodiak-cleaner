import AppKit
import KodiakCore
import SwiftUI

/// Troubleshooter (as Windows 0.9.80 and Linux 0.8.55, Ted 2026-12-23): pick what's happening, press Scan Now, and it says
/// whether the trouble is sleep and power, the network, a driver or the hardware, with the entries behind each cause, whether
/// the Mac really goes to sleep, and a timeline. Logic in KodiakCore/Troubleshooter.swift. Nothing is changed.
@MainActor
final class TroubleshooterState: ObservableObject {
    static let shared = TroubleshooterState()
    @Published var result: Troubleshooter.Result?
    /// The last scan before dismissals; `result` is it without what's dismissed.
    @Published var raw: Troubleshooter.Result?
    @Published var reading = false
    /// How far the scan is, 0 to 100 (the ring around Scan Now, Ted 2026-12-24 04:18Z).
    @Published var percent = 0
    @Published var headline = "Pick what's happening, then press Scan Now." { didSet { if headline != oldValue { Announcer.say(headline) } } }
    @Published var view = "events"
    @Published var simple = true { didSet { if simple && view == "timeline" { view = "events" } } }

    init() { simple = AppModel.shared.startsSimple("troubleshoot") }
    @Published var selection = Set<String>()

    func find() {
        guard !reading else { return }
        reading = true
        headline = "Reading macOS's logs…"
        let s = AppModel.shared.settings
        let days = Troubleshooter.days.contains(s.troubleshootDays) ? s.troubleshootDays : 7
        let watch = s.troubleshootWatch
        let since = watch > 0 && watch <= Date().timeIntervalSince1970 ? Date(timeIntervalSince1970: watch) : Date().addingTimeInterval(-Double(days) * 86400)
        let symptom = s.troubleshootSymptom
        let routine = s.troubleshootRoutine
        percent = 0
        Task.detached(priority: .userInitiated) {
            let result = Troubleshooter.run(since: since, symptom: symptom, step: { p in
                Task { @MainActor in
                    let state = TroubleshooterState.shared
                    if state.reading { state.percent = max(state.percent, p) }
                }
            })
            await MainActor.run {
                let state = TroubleshooterState.shared
                state.percent = 100
                state.raw = result
                state.present()
                ActivityLog.log("Troubleshooter", "Read \(result.signs.count) log entries, \(result.findings.filter { $0.score >= 10 }.count) likely causes")
                ToolReport.save("Troubleshooter", "Scan Now", Troubleshooter.reportLines(result, routine: routine))
                state.reading = false
            }
        }
    }

    // Dismissed (Ted, 2026-12-24: hide what's fixed or already known; dismiss a long-standing event for good).

    var dismissed: [Troubleshooter.Dismissal] { Troubleshooter.parseDismissed(AppModel.shared.settings.troubleshootDismissed) }

    /// Shows the last scan without what's dismissed (again after each Dismiss or Show Again).
    func present() {
        guard let raw else { return }
        let shown = Troubleshooter.withoutDismissed(raw, dismissed)
        result = shown
        headline = shown.headline
    }

    func save(_ list: [Troubleshooter.Dismissal]) {
        AppModel.shared.settings.troubleshootDismissed = Troubleshooter.formatDismissed(list)
        present()
    }

    func dismiss(_ d: Troubleshooter.Dismissal) {
        save(Troubleshooter.addDismissal(dismissed, d))
        ActivityLog.log("Troubleshooter", "\(d.always ? "Never show again" : "Hidden for now"): \(d.name)")
    }

    func showAgain(_ d: Troubleshooter.Dismissal) {
        save(dismissed.filter { $0 != d })
        ActivityLog.log("Troubleshooter", "Showing again: \(d.name)")
    }

    func showAllAgain() {
        let all = dismissed
        guard !all.isEmpty else { return }
        ActivityLog.log("Troubleshooter", "Showing \(all.count) dismissed items again")
        save([])
    }

    static func key(_ s: Troubleshooter.Sign) -> String { "\(s.when.timeIntervalSince1970)|\(s.kind.rawValue)|\(s.detail)" }
}

struct TroubleshooterView: View {
    @ObservedObject var state = TroubleshooterState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    static let views = [("events", "What Happened"), ("causes", "Likely Causes"), ("sleep", "Does It Really Sleep?"), ("timeline", "Timeline")]
    static let icons: [Troubleshooter.Area: String] = [.sleep: "moon.zzz", .network: "wifi", .drivers: "display", .hardware: "internaldrive",
                                                       .system: "gearshape", .programs: "app.badge"]

    private var watching: Bool { model.settings.troubleshootWatch > 0 }

    var body: some View {
        PageScroll {
            // Simple or Advanced (Ted, 2026-12-23): Simple says what happened in plain words with the likely causes; Advanced adds
            // what to try, the log entries behind each event, the timeline and the settings.
            SimpleHeader(title: "Troubleshooter", subtitle: "Finds out why your Mac turns off, won't sleep, drops the network or crashes. Reads macOS's own logs and changes nothing.",
                         key: "troubleshoot", simple: $state.simple)
            // One centered column with even spacing (Ted, 2026-12-23 23:02Z: "center things better ... think like a designer"), as
            // Windows: what's happening, the short answer, a divider, the big Scan Now and its progress. Open Reports is in Settings.
            Card {
                VStack(spacing: 12) {
                Text("What's Happening?").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Segmented(options: Troubleshooter.symptoms, selection: $model.settings.troubleshootSymptom).fixedSize()
                Text(state.result != nil && state.simple ? Troubleshooter.shortHeadline(state.headline) : state.headline)
                    .font(theme.display(16)).foregroundStyle(theme.text).multilineTextAlignment(.center)
                    .frame(maxWidth: 720).fixedSize(horizontal: false, vertical: true).padding(.top, 4)
                Divider().frame(width: 360).padding(.vertical, 8)
                // The shared big glass Scan Now (ScanNowButton.swift): drawn magnifier, gradient outline, filling ring and percentage.
                ScanNowButton(help: "Reads macOS's logs and works out the likely cause. Saves a report.", busy: state.reading,
                              percent: state.percent) { state.find() }
                // Fewer tools to hunt for (audit 2026-12-24, as Windows and Linux): the tools a problem leads to, one click from here.
                HStack(spacing: 12) {
                    Caption("Look Closer:")
                    Button("Crash and Wake History") { model.page = .crashwake }.kcButton(.link)
                        .help("Every crash, sudden shutdown and wake, with what woke the Mac.")
                    Button("Integrity Check") { model.page = .integrity }.kcButton(.link).help("Checks the system's own files.")
                    Button("Network Repair") { model.page = .network }.kcButton(.link).help("Fixes a connection that stopped working.")
                }
                .padding(.top, 4)
                }
                .frame(maxWidth: .infinity)
            }
            // Nothing shows below the button until Scan Now has run (Ted, 2026-12-23 23:01Z: "organize this and simplify"); Simple
            // shows one list, What Happened, and the tabs are in Advanced.
            if state.result != nil {
            if !state.simple {
            HStack {
                Text("What the Logs Show").font(theme.display(17)).foregroundStyle(theme.text)
                Spacer()
                Segmented(options: Self.views, selection: $state.view)
            }
            }
            switch state.simple ? "events" : state.view {
            case "causes": causes
            case "sleep": sleepCard
            case "timeline": timeline
            default: events
            }
            }
            if !state.simple {
                dismissedCard
                Card(title: "Settings") {
                PickerRow(title: "Watch from Now", help: "Testing sleep or a drop that comes and goes? Press this, leave the Mac alone (or wait for the problem), then press Scan Now: it reads only what happened since.") {
                    Button(watching ? "Stop Watching" : "Watch from Now") {
                        model.settings.troubleshootWatch = watching ? 0 : Date().timeIntervalSince1970
                        ActivityLog.log("Troubleshooter", watching ? "Watching from now" : "Stopped watching")
                        if watching { state.headline = "Watching from now. Come back after the problem happens (or after the Mac should have slept) and press Scan Now." }
                    }.kcButton()
                }
                if watching {
                    Caption("Watching since \(Date(timeIntervalSince1970: model.settings.troubleshootWatch).formatted(date: .abbreviated, time: .shortened)).")
                }
                PickerRow(title: "Look Back", help: "How many days of macOS's logs to read when not watching. Fewer days point more clearly at a problem that just started. macOS keeps its power log for only a few days. Crash and Wake History uses the same choice.") {
                    Segmented(options: Troubleshooter.days.map { ("\($0)", $0 == 1 ? "1 Day" : "\($0) Days") },
                              selection: Binding(get: { "\(model.settings.troubleshootDays)" }, set: { model.settings.troubleshootDays = Int($0) ?? 7 }))
                }
                SwitchRow(title: "Show Routine Entries", help: "Sleeps, wakes, starts and connections in the timeline, beside the problems.", isOn: $model.settings.troubleshootRoutine)
                PickerRow(title: "Reports", help: "Every Scan Now saves a report you can open later or send to whoever helps you.") {
                    OpenReportsButton(tool: "Troubleshooter", help: "Every Scan Now saves a report here")
                }
                PickerRow(title: "Copy Results", help: "The answer, each cause with its evidence and the timeline as plain text, to paste into a message to whoever helps you.") {
                    Button("Copy Results") {
                        guard let r = state.result else { return }
                        NSPasteboard.general.clearContents()
                        NSPasteboard.general.setString(Troubleshooter.reportLines(r, routine: model.settings.troubleshootRoutine).joined(separator: "\n"), forType: .string)
                    }.kcButton().disabled(state.result == nil)
                }
                }
            }
        }
    }

    private var span: String {
        watching ? "the time you've been watching" : (model.settings.troubleshootDays == 1 ? "the last day" : "the last \(Troubleshooter.days.contains(model.settings.troubleshootDays) ? model.settings.troubleshootDays : 7) days")
    }

    /// What Happened (Ted, 2026-12-23): each event with a red (serious) or yellow (warning) mark, what happened and the likely
    /// causes; Advanced adds what to try and the log entries. The mark always comes with the word, never color alone.
    @ViewBuilder private var events: some View {
        if let r = state.result {
            let every = Troubleshooter.events(r.signs, r.sleep)
            let dismissed = state.dismissed
            let found = every.filter { !Troubleshooter.isDismissed($0, dismissed) }
            let hidden = every.count - found.count + (state.raw?.findings.count ?? 0) - r.findings.count
            Text(Troubleshooter.eventsSummary(found, span: span)).font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text)
            if hidden > 0 {
                Caption(hidden == 1 ? "1 dismissed item is hidden. Advanced lists it with Show Again." : "\(hidden) dismissed items are hidden. Advanced lists them with Show Again.")
            }
            if found.isEmpty { Caption("Nothing serious: no crashes, sudden shutdowns or drops in \(span).") }
            ForEach(found) { e in
                Card {
                    HStack(alignment: .top, spacing: 14) {
                        ZStack {
                            Circle().fill(e.isSerious ? theme.dangerBg : theme.hazardYellow).frame(width: 28, height: 28)
                            Text("!").font(theme.display(17)).foregroundStyle(e.isSerious ? theme.dangerFg : theme.hazardBlack)
                        }
                        .accessibilityLabel(e.levelText)
                        VStack(alignment: .leading, spacing: 6) {
                            HStack(spacing: 8) {
                                Text(e.title).font(theme.display(17)).foregroundStyle(theme.text)
                                Chip(text: e.levelText)
                                Chip(text: e.areaText)
                                Spacer(minLength: 0)
                                Text(e.whenText).font(theme.body(12)).foregroundStyle(theme.muted)
                                dismissMenu { always in Troubleshooter.hideEvent(e, always: always) }
                            }
                            Text(e.happened).font(theme.body(13)).foregroundStyle(theme.text).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
                            Text("Likely Causes").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                            Text(e.causesText).font(theme.body(13)).foregroundStyle(theme.text).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
                            if !state.simple {
                                Text("What to Try").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                                Text(e.toTryText).font(theme.body(13)).foregroundStyle(theme.text).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
                                Text("What the Logs Show").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                                Text(e.detailsText).font(theme.body(12)).foregroundStyle(theme.muted).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
                            }
                        }
                    }
                }
                .contextMenu { dismissItems { always in Troubleshooter.hideEvent(e, always: always) } }
            }
        } else {
            Caption("Each event macOS's logs show (crashes, sudden shutdowns, drops, graphics restarts) shows here after Scan Now.")
        }
    }

    @ViewBuilder private var causes: some View {
        if let r = state.result, !r.findings.isEmpty {
            ForEach(Array(r.findings.enumerated()), id: \.offset) { _, f in
                Card {
                    HStack(spacing: 10) {
                        Image(systemName: Self.icons[f.area] ?? "questionmark.circle").foregroundStyle(theme.accent)
                        Text(f.areaText).font(theme.display(17)).foregroundStyle(theme.text)
                        if f.score >= 10 { Chip(text: "Likely") }
                        Spacer(minLength: 0)
                        if !f.toolKey.isEmpty, let page = Page(rawValue: f.toolKey) {
                            Button("Open \(f.toolName)") { model.page = page }.kcButton()
                        }
                        dismissMenu { always in Troubleshooter.hideFinding(f, always: always) }
                    }
                    Text(f.headline).font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                    if !f.evidence.isEmpty {
                        Caption("What the Logs Show")
                        Text(f.evidence.map { "• " + $0 }.joined(separator: "\n")).font(theme.body(13)).foregroundStyle(theme.text).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
                    }
                    if !f.toTry.isEmpty {
                        Caption("What to Try")
                        Text(f.toTry.map { "• " + $0 }.joined(separator: "\n")).font(theme.body(13)).foregroundStyle(theme.text).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
                    }
                }
                .contextMenu { dismissItems { always in Troubleshooter.hideFinding(f, always: always) } }
            }
        } else {
            Caption(state.result == nil ? "Likely causes show here after Scan Now." : "Nothing pointed to a cause in the chosen days.")
        }
    }

    /// Dismiss (Ted, 2026-12-24): Hide for Now (until it happens again) or Never Show Again, from the button or a right-click.
    @ViewBuilder private func dismissItems(_ make: @escaping (Bool) -> Troubleshooter.Dismissal) -> some View {
        Button("Hide for Now") { state.dismiss(make(false)) }
        Button("Never Show Again") { state.dismiss(make(true)) }
    }

    private func dismissMenu(_ make: @escaping (Bool) -> Troubleshooter.Dismissal) -> some View {
        Menu("Dismiss") { dismissItems(make) }
            .menuStyle(.button).fixedSize()
            .help("Hide this for now, or never show it again")
    }

    /// Dismissed (Advanced): what was hidden, each with Show Again.
    private var dismissedCard: some View {
        let all = Array(state.dismissed.reversed())
        return Card {
            HStack {
                Text("Dismissed").font(theme.display(17)).foregroundStyle(theme.text)
                Spacer()
                Button("Show All Again") { state.showAllAgain() }.kcButton().disabled(all.isEmpty)
            }
            Caption("Events and likely causes you hid. Hide for Now brings one back when it happens again; Never Show Again keeps it hidden until you show it again here.")
            if all.isEmpty { Caption("Nothing Dismissed. Use Dismiss on an event or a likely cause to hide it.") }
            ForEach(all) { d in
                HStack(spacing: 10) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(d.name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                        Caption("\(d.kindText) · \(d.howText)")
                    }
                    Spacer(minLength: 0)
                    Button("Show Again") { state.showAgain(d) }.kcButton()
                }
            }
        }
    }

    private var sleepCard: some View {
        Card {
            HStack(spacing: 10) {
                Image(systemName: "moon.zzz").foregroundStyle(theme.accent)
                Text("Does It Really Sleep?").font(theme.display(17)).foregroundStyle(theme.text)
            }
            Text(state.result?.sleep.verdict ?? "The answer shows here after Scan Now.").font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            if let facts = state.result?.sleep.facts, !facts.isEmpty {
                Text(facts.joined(separator: "\n")).font(theme.body(13)).foregroundStyle(theme.muted).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
            }
        }
    }

    private var timeline: some View {
        let shown = (state.result?.signs ?? []).filter { model.settings.troubleshootRoutine || !$0.routine }
        return KCTable(columns: [("When", 170), ("Area", 120), ("What", 170), ("Details", 0), ("Source", 130)],
                       rows: shown.map { s in (TroubleshooterState.key(s), [s.whenText, s.areaText, s.what, s.detail, s.source]) },
                       empty: state.result == nil ? "Crashes, drops, graphics and hardware errors from macOS's logs show here after Scan Now. Turn on Show Routine Entries in Advanced to see sleeps, wakes and starts too."
                           : "Nothing in the chosen days. Turn on Show Routine Entries to see sleeps, wakes and starts.",
                       selection: $state.selection,
                       menu: { keys in
                           let chosen = shown.filter { keys.contains(TroubleshooterState.key($0)) }
                           return [("Copy Details", true, {
                               NSPasteboard.general.clearContents()
                               NSPasteboard.general.setString(chosen.map { "\($0.whenText), \($0.areaText), \($0.what): \($0.detail) (\($0.source))" }.joined(separator: "\n"), forType: .string)
                           })]
                       })
            .frame(minHeight: 260, maxHeight: 460)
    }
}

