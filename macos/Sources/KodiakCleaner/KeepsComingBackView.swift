import AppKit
import KodiakCore
import SwiftUI
import UserNotifications

/// Never Start (Ted, 2026-12-18/19; the Windows edition's StartupGuard and Linux's ui/startup_guard.py), used by Choose What
/// Starts (KeepListView) and the Triggers page's menus: turns a program off everywhere it starts from now, and Startup Guard turns
/// it off again at every login. Rules in KodiakCore/StartupGuard.swift.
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
        return "\(names)\n\n\(how)\(what)\(closing)\n\nTip: if the program has its own \"Open at Login\" setting, turning that off too is the gentlest fix. Untick Never Start to undo this."
    }

    /// Asks, then blocks (the window's button and the Triggers page's menus).
    func stop(_ programs: [StartupGuard.Program]) {
        guard !programs.isEmpty, !busy else { return }
        let b = StartupGuard.Blocks.load()
        let (way, remove, close) = (b.nextWay, b.nextRemove, b.nextClose)
        let title = programs.count == 1 ? "Never Let This Program Start?" : "Never Let These \(programs.count) Programs Start?"
        AppModel.shared.ask(DialogRequest(title: title, message: Self.confirmText(programs, way: way, remove: remove, close: close),
                                          confirm: "Never Start", danger: remove) {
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
                    AppModel.shared.showNotice("\(programs.count == 1 ? programs[0].name : "\(programs.count) programs") will never start by \(programs.count == 1 ? "itself" : "themselves").", kind: .good)
                    state.load()
                    KeepListState.shared.load()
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
                    KeepListState.shared.load()
                    AppModel.shared.loadTriggers()
                }
            }
        })
    }

    /// The Triggers page's Never Start: the programs of these entries, with every place each starts from.
    func stop(triggers: [Trigger]) {
        let keys = Set(triggers.map { StartupGuard.key($0) })
        guard !keys.isEmpty else { return }
        Task.detached(priority: .userInitiated) {
            let programs = StartupGuard.readPrograms().filter { $0.places.contains { keys.contains($0.key) } }
            await MainActor.run { ComebackState.shared.stop(programs) }
        }
    }

    func status(_ p: StartupGuard.Program) -> String {
        if let b = blocks.find(p.groupKey) { return "Never Starts" + (b.timesStopped > 0 ? " (Back \(b.timesStopped)x)" : "") }
        return p.startsNow ? "Starts by Itself" : (p.now.isEmpty ? "Not Starting Now" : "Turned Off")
    }

    var guardText: String {
        guard blocks.needsGuard else { return "Startup Guard is off: it turns on when something is set to Never Start." }
        let last = blocks.guardLastRan > 0
            ? "Last ran \(Date(timeIntervalSince1970: blocks.guardLastRan).formatted(date: .abbreviated, time: .shortened)): \(blocks.guardLastResult)"
            : "It hasn't run yet; it will at your next login."
        return "Startup Guard is on: it checks when you log in and again three minutes later. " + last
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
