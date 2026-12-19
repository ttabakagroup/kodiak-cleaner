import AppKit
import KodiakCore
import SwiftUI
import UserNotifications

/// Startup Guard (Ted, 2026-12-18/19; the Windows edition's StartupGuard and Linux's ui/startup_guard.py), used by Choose What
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

    static func confirmText(_ programs: [StartupGuard.Program]) -> String {
        let one = programs.count == 1
        let they = one ? "it" : "they", them = one ? "it" : "them", s = one ? "s" : ""
        var names = programs.prefix(15).map { "• \($0.name): \($0.now.count) place\($0.now.count == 1 ? "" : "s") now" }.joined(separator: "\n")
        if programs.count > 15 { names += "\n…and \(programs.count - 15) more" }
        return "\(StartupGuard.guardQuestion(programs))\n\n\(names)\n\nEvery place \(they) start\(s) from is turned off now, and Startup Guard turns \(them) off again each time you log in if \(they) come\(s) back. Nothing is deleted.\n\nTip: if the program has its own \"Open at Login\" setting, turning that off too is the gentlest fix. Untick Startup Guard to undo this."
    }

    /// Asks, then has Startup Guard keep the programs off (Choose What Starts and the Triggers page's menus). Both ways, never
    /// removing or closing anything (Ted, 2026-12-19: "simplify it as much as possible").
    func stop(_ programs: [StartupGuard.Program]) {
        guard !programs.isEmpty, !busy else { return }
        AppModel.shared.ask(DialogRequest(title: "Turn On Startup Guard?", message: Self.confirmText(programs),
                                          confirm: "Turn On Startup Guard") {
            let state = ComebackState.shared
            state.busy = true
            let executable = Self.executable
            Task.detached(priority: .userInitiated) {
                let problems = StartupGuard.block(programs, way: .both, remove: false, close: false, executable: executable)
                await MainActor.run {
                    let state = ComebackState.shared
                    state.busy = false
                    state.ticked = []
                    if !problems.isEmpty { AppModel.shared.tell("Some Didn't Change", problems.prefix(10).joined(separator: "\n")) }
                    AppModel.shared.showNotice("Startup Guard is on for \(programs.count == 1 ? programs[0].name : "\(programs.count) programs").", kind: .good)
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
        AppModel.shared.ask(DialogRequest(title: "Turn Off Startup Guard?",
                                          message: "Startup Guard stops watching \(who) and the entries turned off are turned back on. Removed entries can be put back from History.",
                                          confirm: "Turn Off Startup Guard") {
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

    /// The Triggers page's Turn On Startup Guard: the programs of these entries, with every place each starts from.
    func stop(triggers: [Trigger]) {
        let keys = Set(triggers.map { StartupGuard.key($0) })
        guard !keys.isEmpty else { return }
        Task.detached(priority: .userInitiated) {
            let blocks = StartupGuard.Blocks.load()
            let programs = StartupGuard.readPrograms().filter { p in p.places.contains { keys.contains($0.key) } && p.cameBackBefore && blocks.find(p.groupKey) == nil }
            await MainActor.run {
                if programs.isEmpty {
                    AppModel.shared.tell("Startup Guard", "Startup Guard is offered once a program turns itself back on after being turned off or removed. Turn it off first; if it comes back, Startup Guard can keep it off.")
                } else { ComebackState.shared.stop(programs) }
            }
        }
    }

    func status(_ p: StartupGuard.Program) -> String {
        if let b = blocks.find(p.groupKey) { return "Startup Guard On" + (b.timesStopped > 0 ? " (Stopped \(b.timesStopped)x)" : "") }
        return p.startsNow ? "Starts by Itself" : (p.now.isEmpty ? "Not Starting Now" : "Turned Off")
    }

    var guardText: String {
        guard blocks.needsGuard else { return "Startup Guard is off: it turns on when you tick it for a program that came back." }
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
