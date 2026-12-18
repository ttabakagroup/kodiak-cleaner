import AppKit
import KodiakCore
import SwiftUI
import UserNotifications

/// Keep Programs Off (Ted, 2026-12-18; the Windows edition's StartupComebackWindow and Linux's ui/startup_guard.py). Programs
/// grouped with every place they start from, now and before; Keep It Off at Startup turns them off now and Startup Guard turns them
/// off again at every login. Rules in KodiakCore/StartupGuard.swift.
@MainActor
final class ComebackState: ObservableObject {
    static let shared = ComebackState()
    @Published var programs: [StartupGuard.Program] = []
    @Published var blocks = StartupGuard.Blocks.load()
    @Published var ticked: Set<String> = []
    @Published var loaded = false
    @Published var busy = false

    static var executable: String { Bundle.main.executablePath ?? "" }

    var shown: [StartupGuard.Program] {
        programs.filter { !blocks.onlyComingBack || $0.keepsComingBack || blocks.find($0.groupKey) != nil || ticked.contains($0.groupKey) }
    }

    func load() {
        loaded = false
        Task.detached(priority: .userInitiated) {
            let found = StartupGuard.readPrograms()
            await MainActor.run {
                let state = ComebackState.shared
                state.programs = found
                state.blocks = StartupGuard.Blocks.load()
                state.ticked = state.ticked.filter { key in found.contains { $0.groupKey == key } }
                state.loaded = true
            }
        }
    }

    func saveChoices() { blocks.save() }

    static func confirmText(_ programs: [StartupGuard.Program], way: StartupGuard.Way, remove: Bool, close: Bool) -> String {
        let one = programs.count == 1
        let they = one ? "it" : "they", them = one ? "it" : "them", themselves = one ? "itself" : "themselves", s = one ? "s" : ""
        var names = programs.prefix(15).map { "• \($0.name): \($0.now.count) place\($0.now.count == 1 ? "" : "s") now" }.joined(separator: "\n")
        if programs.count > 15 { names += "\n…and \(programs.count - 15) more" }
        let how = way == .turnOff
            ? "Every place \(they) start\(s) from is turned off. Startup Guard won't watch \(them)."
            : "Every place \(they) start\(s) from is turned off now, and Startup Guard turns \(them) off again at every login if \(they) put\(s) \(themselves) back."
        let what = remove
            ? " \(one ? "Its" : "Their") entries are removed instead (each backed up first, so you can put \(them) back from History)."
            : " Nothing is deleted."
        let closing = close ? " If \(they) start\(s) anyway, Startup Guard closes \(them)." : ""
        return "\(names)\n\n\(how)\(what)\(closing)\n\nTip: if the program has its own \"Open at Login\" setting, turning that off too is the gentlest fix. Let It Start Again undoes this."
    }

    /// Asks, then blocks (the window's button and the Triggers page's menus).
    func stop(_ programs: [StartupGuard.Program]) {
        guard !programs.isEmpty, !busy else { return }
        let b = StartupGuard.Blocks.load()
        let (way, remove, close) = (b.nextWay, b.nextRemove, b.nextClose)
        let title = programs.count == 1 ? "Keep This Program From Starting by Itself?" : "Keep These \(programs.count) Programs From Starting by Themselves?"
        AppModel.shared.ask(DialogRequest(title: title, message: Self.confirmText(programs, way: way, remove: remove, close: close),
                                          confirm: "Keep It Off at Startup", danger: remove) {
            let state = ComebackState.shared
            state.busy = true
            let executable = Self.executable
            Task.detached(priority: .userInitiated) {
                let problems = StartupGuard.block(programs, way: way, remove: remove, close: close, executable: executable)
                await MainActor.run {
                    let state = ComebackState.shared
                    state.busy = false
                    state.ticked = []
                    if !problems.isEmpty { AppModel.shared.tell("Some Didn't Change", problems.prefix(10).joined(separator: "\n")) }
                    AppModel.shared.showNotice("Kept \(programs.count == 1 ? programs[0].name : "\(programs.count) programs") off at startup.", kind: .good)
                    state.load()
                    AppModel.shared.loadTriggers()
                }
            }
        })
    }

    func letStart(_ programs: [StartupGuard.Program]) {
        let chosen = programs.filter { blocks.find($0.groupKey) != nil }
        guard !chosen.isEmpty, !busy else { return }
        let who = chosen.count == 1 ? chosen[0].name : "these \(chosen.count) programs"
        AppModel.shared.ask(DialogRequest(title: "Let It Start Again?",
                                          message: "Startup Guard stops watching \(who) and the entries turned off are turned back on. Removed entries can be put back from History.",
                                          confirm: "Let It Start Again") {
            let state = ComebackState.shared
            state.busy = true
            let executable = Self.executable
            Task.detached(priority: .userInitiated) {
                let problems = StartupGuard.unblock(chosen, executable: executable)
                await MainActor.run {
                    let state = ComebackState.shared
                    state.busy = false
                    if !problems.isEmpty { AppModel.shared.tell("Some Didn't Change", problems.prefix(10).joined(separator: "\n")) }
                    state.load()
                    AppModel.shared.loadTriggers()
                }
            }
        })
    }

    /// The Triggers page's Keep It Off at Startup: the programs of these entries, with every place each starts from.
    func stop(triggers: [Trigger]) {
        let keys = Set(triggers.map { StartupGuard.key($0) })
        guard !keys.isEmpty else { return }
        Task.detached(priority: .userInitiated) {
            let programs = StartupGuard.readPrograms().filter { $0.places.contains { keys.contains($0.key) } }
            await MainActor.run { ComebackState.shared.stop(programs) }
        }
    }

    func status(_ p: StartupGuard.Program) -> String {
        if let b = blocks.find(p.groupKey) { return "Kept Off, \(b.way.text)" + (b.timesStopped > 0 ? " (Back \(b.timesStopped)x)" : "") }
        return p.startsNow ? "Starts by Itself" : (p.now.isEmpty ? "Not Starting Now" : "Turned Off")
    }

    var guardText: String {
        guard blocks.needsGuard else { return "Startup Guard is off: it turns on when you stop a program with it." }
        let last = blocks.guardLastRan > 0
            ? "Last ran \(Date(timeIntervalSince1970: blocks.guardLastRan).formatted(date: .abbreviated, time: .shortened)): \(blocks.guardLastResult)"
            : "It hasn't run yet; it will at your next login."
        return "Startup Guard is on: it checks when you log in and again three minutes later. " + last
    }
}

struct KeepsComingBackView: View {
    @ObservedObject var state = ComebackState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let shown = state.shown
        let picked = shown.filter { state.ticked.contains($0.groupKey) }
        VStack(alignment: .leading, spacing: 12) {
            Text("Keep Programs Off").font(theme.display(22)).foregroundStyle(theme.text)
            Text("Programs that start by themselves, now or before, with every place each one starts from. A program here turned itself back on after it was turned off, or starts from more than one place. Tick the ones you don't want and click Keep It Off at Startup: every place is turned off now, and Startup Guard checks at each login and turns them off again if they turn themselves back on.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            HStack(spacing: 10) {
                Button(picked.isEmpty ? "Keep It Off at Startup" : "Keep It Off at Startup (\(picked.count))") { state.stop(picked) }
                    .kcButton(.primary).disabled(picked.isEmpty || state.busy)
                    .help("Turns off every place the ticked programs start from, and Startup Guard keeps them off")
                Button("Let It Start Again") { state.letStart(picked) }.kcButton(.secondary)
                    .disabled(!picked.contains { state.blocks.find($0.groupKey) != nil } || state.busy)
                    .help("Startup Guard stops watching the ticked programs and their entries are turned back on")
                Caption("\(state.programs.filter(\.keepsComingBack).count) came back or start more than one way · \(state.blocks.programs.count) kept")
                Spacer()
                SwitchRow(title: "Only Programs That Came Back",
                          isOn: Binding(get: { state.blocks.onlyComingBack }, set: { state.blocks.onlyComingBack = $0; state.saveChoices() }))
                    .fixedSize()
            }
            AdvancedSection {
                VStack(alignment: .leading, spacing: 6) {
                    Text("Stop It").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    Caption("Both ways is recommended. Keep It Turned Off turns its entries off. Startup Guard runs when you log in and turns the program off again wherever it put itself back.")
                    Segmented(options: StartupGuard.Way.allCases.map { ($0.rawValue, $0.label) },
                              selection: Binding(get: { state.blocks.nextWay.rawValue },
                                                 set: { state.blocks.nextWay = StartupGuard.Way(rawValue: $0) ?? .both; state.saveChoices() }))
                        .fixedSize()
                }
                SwitchRow(title: "Close It If It Starts Anyway",
                          help: "When Startup Guard runs and finds the program already open, it closes it. Leave off for programs you open yourself right after logging in.",
                          isOn: Binding(get: { state.blocks.nextClose }, set: { state.blocks.nextClose = $0; state.saveChoices() }))
                SwitchRow(title: "Remove Its Entries Instead of Turning Them Off",
                          help: "Deletes your own launch agents and cron lines (each backed up first; put them back from History). Others are only turned off.",
                          isOn: Binding(get: { state.blocks.nextRemove }, set: { state.blocks.nextRemove = $0; state.saveChoices() }))
                SwitchRow(title: "Tell Me When Startup Guard Stops Something",
                          help: "A notification names the program that put itself back. Every stop is also in the report.",
                          isOn: Binding(get: { state.blocks.tell }, set: { state.blocks.tell = $0; state.saveChoices() }))
            }
            HStack(spacing: 0) {
                Toggle("Select Everything Shown", isOn: Binding(
                    get: { !shown.isEmpty && shown.allSatisfy { state.ticked.contains($0.groupKey) } },
                    set: { on in if on { state.ticked.formUnion(shown.map(\.groupKey)) } else { state.ticked.subtract(shown.map(\.groupKey)) } }))
                    .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 48)
                Text("Program").frame(width: 200, alignment: .leading)
                Text("Starts From").frame(maxWidth: .infinity, alignment: .leading)
                Text("Came Back").frame(width: 90, alignment: .leading)
                Text("Status").frame(width: 200, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted)
            ListBox {
                if !state.loaded {
                    Caption("Looking for what starts by itself, now and before…").padding(20)
                } else if shown.isEmpty {
                    Caption("Nothing has come back. Turn off Only Programs That Came Back to see every program.").padding(20)
                }
                ForEach(Array(shown.enumerated()), id: \.element.groupKey) { index, p in
                    HStack(spacing: 0) {
                        Toggle(p.name, isOn: Binding(get: { state.ticked.contains(p.groupKey) },
                                                     set: { if $0 { state.ticked.insert(p.groupKey) } else { state.ticked.remove(p.groupKey) } }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 48)
                        Text(p.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(width: 200, alignment: .leading)
                        Text(p.placesText).font(theme.body(12)).foregroundStyle(theme.text).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                        Text(p.cameBackText).font(theme.body(12)).foregroundStyle(theme.text).frame(width: 90, alignment: .leading)
                        Text(state.status(p)).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).frame(width: 200, alignment: .leading)
                    }
                    .padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(p.places.map { "\($0.location): \($0.name) (\($0.present && $0.on ? "starts now" : $0.present ? "turned off" : "gone"))" }.joined(separator: "\n"))
                    .accessibilityElement(children: .combine)
                    .contextMenu {
                        Button("Keep It Off at Startup") { state.stop(picked.contains { $0.groupKey == p.groupKey } ? picked : [p]) }
                        if state.blocks.find(p.groupKey) != nil { Button("Let It Start Again") { state.letStart([p]) } }
                    }
                }
            }
            .frame(minHeight: 220)
            HStack(spacing: 10) {
                Caption(state.busy ? "Changing…" : state.guardText)
                Spacer()
                Button("Login Items") { openLink(AppModel.loginItemsURL) }.kcButton(.secondary)
                    .help("Apps added in System Settings' Login Items can only be turned off there")
                OpenReportsButton(tool: "Startup")
                Button("Close") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
            }
        }
        .padding(24)
        .frame(width: 1060, height: 660)
        .background(theme.bg)
        .onAppear { state.load() }
    }
}

/// `KodiakCleaner --startup-guard`, what the login agent runs: no window. Looks now and again three minutes later.
enum StartupGuardHeadless {
    static func wants(_ arguments: [String]) -> Bool { arguments.contains(StartupGuard.flag) }

    static func run() -> Int32 {
        for look in 0..<2 {
            if look > 0 { sleep(StartupGuard.secondLookSeconds) }
            if let text = StartupGuard.enforce(signIn: true) { notify(text) }
        }
        return 0
    }

    /// The Tell Me When Startup Guard Stops Something switch decides (enforce returns nil when it's off).
    static func notify(_ text: String) {
        guard Bundle.main.bundleIdentifier != nil else { print(text); return }
        let done = DispatchSemaphore(value: 0)
        let center = UNUserNotificationCenter.current()
        center.requestAuthorization(options: [.alert]) { granted, _ in
            guard granted else { done.signal(); return }
            let content = UNMutableNotificationContent()
            content.title = "Startup Guard"
            content.body = text
            center.add(UNNotificationRequest(identifier: "startup-guard-\(UUID().uuidString)", content: content, trigger: nil)) { _ in done.signal() }
        }
        _ = done.wait(timeout: .now() + 10)
    }
}
