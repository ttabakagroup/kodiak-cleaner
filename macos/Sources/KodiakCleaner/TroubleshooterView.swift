import AppKit
import KodiakCore
import SwiftUI

/// Troubleshooter (as Windows 0.9.80 and Linux 0.8.55, Ted 2026-12-23): pick what's happening, press Find the Cause, and it says
/// whether the trouble is sleep and power, the network, a driver or the hardware, with the entries behind each cause, whether
/// the Mac really goes to sleep, and a timeline. Logic in KodiakCore/Troubleshooter.swift. Nothing is changed.
@MainActor
final class TroubleshooterState: ObservableObject {
    static let shared = TroubleshooterState()
    @Published var result: Troubleshooter.Result?
    @Published var reading = false
    @Published var headline = "The answer shows here after Find the Cause." { didSet { if headline != oldValue { Announcer.say(headline) } } }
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
        Task.detached(priority: .userInitiated) {
            let result = Troubleshooter.run(since: since, symptom: symptom)
            await MainActor.run {
                let state = TroubleshooterState.shared
                state.result = result
                state.headline = result.headline
                ActivityLog.log("Troubleshooter", "Read \(result.signs.count) log entries, \(result.findings.filter { $0.score >= 10 }.count) likely causes")
                ToolReport.save("Troubleshooter", "Find the Cause", Troubleshooter.reportLines(result, routine: routine))
                state.reading = false
            }
        }
    }

    static func key(_ s: Troubleshooter.Sign) -> String { "\(s.when.timeIntervalSince1970)|\(s.kind.rawValue)|\(s.detail)" }
}

struct TroubleshooterView: View {
    @ObservedObject var state = TroubleshooterState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    private var scanLook: ScanButtonLook.Look { theme.scanLook }
    static let views = [("events", "What Happened"), ("causes", "Likely Causes"), ("sleep", "Does It Really Sleep?"), ("timeline", "Timeline")]
    static let icons: [Troubleshooter.Area: String] = [.sleep: "moon.zzz", .network: "wifi", .drivers: "display", .hardware: "internaldrive",
                                                       .system: "gearshape", .programs: "app.badge"]

    private var watching: Bool { model.settings.troubleshootWatch > 0 }

    var body: some View {
        PageScroll {
            // Simple or Advanced (Ted, 2026-12-23): Simple says what happened in plain words with the likely causes; Advanced adds
            // what to try, the log entries behind each event, the timeline and the settings.
            SimpleHeader(title: "Troubleshooter", subtitle: "Turning off by itself, won't sleep, dropping off the network, crashing or restarting? One click reads macOS's own logs and tells you whether it's power and sleep, the network, a driver or the hardware, with the entries behind it. Nothing is changed.",
                         key: "troubleshoot", simple: $state.simple)
            // Top: what's happening and the short answer. Under a divider: the big red Find the Cause in the middle, like a Scan
            // Now (Ted, 2026-12-23 21:35Z), as Windows; the results show below it, Simple or Advanced.
            Card {
                Text("What's Happening?").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                HStack(spacing: 12) {
                    Segmented(options: Troubleshooter.symptoms, selection: $model.settings.troubleshootSymptom)
                    Spacer(minLength: 0)
                    OpenReportsButton(tool: "Troubleshooter", help: "Every Find the Cause saves a report here")
                }
                Text(state.headline).font(theme.display(16)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                Divider().padding(.vertical, 8)
                VStack(spacing: 10) {
                    Button { state.find() } label: {
                        VStack(spacing: 6) {
                            Image(systemName: "magnifyingglass").font(.system(size: 28, weight: .semibold))
                            Text("Find the Cause").font(theme.body(14, weight: .semibold)).multilineTextAlignment(.center)
                        }
                        .foregroundStyle(theme.dangerFg)
                        .frame(width: 116, height: 116)
                        .background(GlassFace(look: scanLook))
                        .padding(6)
                        .background(GlassOutline(look: scanLook))
                        .contentShape(Circle())
                    }
                    .buttonStyle(BigRoundPress())
                    .disabled(state.reading)
                    .opacity(state.reading ? 0.55 : 1)
                    .help("Reads macOS's logs and works out the likely cause. Saves a report.")
                    .accessibilityLabel("Find the Cause")
                    Caption("Reads macOS's own logs. Nothing is changed.")
                    ProgressView().controlSize(.small).opacity(state.reading ? 1 : 0)
                }
                .frame(maxWidth: .infinity)
            }
            HStack {
                Text("What the Logs Show").font(theme.display(17)).foregroundStyle(theme.text)
                Spacer()
                Segmented(options: state.simple ? Array(Self.views.prefix(3)) : Self.views, selection: $state.view)
            }
            switch state.view {
            case "causes": causes
            case "sleep": sleepCard
            case "timeline": timeline
            default: events
            }
            if !state.simple {
                Card(title: "Settings") {
                PickerRow(title: "Watch from Now", help: "Testing sleep or a drop that comes and goes? Press this, leave the Mac alone (or wait for the problem), then press Find the Cause: it reads only what happened since.") {
                    Button(watching ? "Stop Watching" : "Watch from Now") {
                        model.settings.troubleshootWatch = watching ? 0 : Date().timeIntervalSince1970
                        ActivityLog.log("Troubleshooter", watching ? "Watching from now" : "Stopped watching")
                        if watching { state.headline = "Watching from now. Come back after the problem happens (or after the Mac should have slept) and press Find the Cause." }
                    }.kcButton()
                }
                if watching {
                    Caption("Watching since \(Date(timeIntervalSince1970: model.settings.troubleshootWatch).formatted(date: .abbreviated, time: .shortened)).")
                }
                PickerRow(title: "Look Back", help: "How many days of macOS's logs to read when not watching. Fewer days point more clearly at a problem that just started. macOS keeps its power log for only a few days.") {
                    Segmented(options: Troubleshooter.days.map { ("\($0)", $0 == 1 ? "1 Day" : "\($0) Days") },
                              selection: Binding(get: { "\(model.settings.troubleshootDays)" }, set: { model.settings.troubleshootDays = Int($0) ?? 7 }))
                }
                SwitchRow(title: "Show Routine Entries", help: "Sleeps, wakes, starts and connections in the timeline, beside the problems.", isOn: $model.settings.troubleshootRoutine)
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
            let found = Troubleshooter.events(r.signs, r.sleep)
            Text(Troubleshooter.eventsSummary(found, span: span)).font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text)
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
            }
        } else {
            Caption("Each event macOS's logs show (crashes, sudden shutdowns, drops, graphics restarts) shows here after Find the Cause.")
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
            }
        } else {
            Caption(state.result == nil ? "Likely causes show here after Find the Cause." : "Nothing pointed to a cause in the chosen days.")
        }
    }

    private var sleepCard: some View {
        Card {
            HStack(spacing: 10) {
                Image(systemName: "moon.zzz").foregroundStyle(theme.accent)
                Text("Does It Really Sleep?").font(theme.display(17)).foregroundStyle(theme.text)
            }
            Text(state.result?.sleep.verdict ?? "The answer shows here after Find the Cause.").font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            if let facts = state.result?.sleep.facts, !facts.isEmpty {
                Text(facts.joined(separator: "\n")).font(theme.body(13)).foregroundStyle(theme.muted).textSelection(.enabled).fixedSize(horizontal: false, vertical: true)
            }
        }
    }

    private var timeline: some View {
        let shown = (state.result?.signs ?? []).filter { model.settings.troubleshootRoutine || !$0.routine }
        return KCTable(columns: [("When", 170), ("Area", 120), ("What", 170), ("Details", 0), ("Source", 130)],
                       rows: shown.map { s in (TroubleshooterState.key(s), [s.whenText, s.areaText, s.what, s.detail, s.source]) },
                       empty: state.result == nil ? "Crashes, drops, graphics and hardware errors from macOS's logs show here after Find the Cause. Turn on Show Routine Entries in Advanced to see sleeps, wakes and starts too."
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

/// The pressed look of the big round button: a slight shrink, as Windows.
/// Glass with a gradient outline (Ted, 2026-12-23 22:43Z): the face lighter at the top with a sheen across it (KodiakCore
/// ScanButtonLook, as Windows and Linux).
struct GlassFace: View {
    let look: ScanButtonLook.Look
    var body: some View {
        ZStack(alignment: .top) {
            Circle().fill(LinearGradient(stops: [.init(color: Theme.color(look.face[0]), location: 0), .init(color: Theme.color(look.face[1]), location: 0.55),
                                                 .init(color: Theme.color(look.face[2]), location: 1)], startPoint: .top, endPoint: .bottom))
            Ellipse().fill(LinearGradient(colors: [Theme.color(look.sheen[0]), Theme.color(look.sheen[1])], startPoint: .top, endPoint: .bottom))
                .frame(width: 76, height: 46).padding(.top, 4)
        }
    }
}

/// The outline: a halo, the gradient ring, and a gap of the card's color between the ring and the face.
struct GlassOutline: View {
    let look: ScanButtonLook.Look
    @Environment(\.theme) private var theme
    var body: some View {
        ZStack {
            Circle().fill(Theme.color(look.halo)).padding(-4)
            Circle().fill(LinearGradient(stops: [.init(color: Theme.color(look.ring[0]), location: 0), .init(color: Theme.color(look.ring[1]), location: 0.3),
                                                 .init(color: Theme.color(look.ring[2]), location: 0.6), .init(color: Theme.color(look.ring[3]), location: 1)],
                                         startPoint: .topLeading, endPoint: .bottomTrailing))
            Circle().fill(theme.surface).padding(3)
        }
    }
}

struct BigRoundPress: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.scaleEffect(configuration.isPressed ? 0.96 : 1)
    }
}
