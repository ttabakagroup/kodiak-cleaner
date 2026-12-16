import Foundation
import IOKit.ps
import KodiakCore
import SwiftUI

/// Ready Tools on the Mac (the Windows edition 0.9.63, Ted 2026-12-10); the rules are KodiakCore/ReadyTools.swift.
/// SwiftUI draws a page at once; what makes a tool wait is reading its list, so this reads the lists of the likely tools
/// ahead, one at a time, into the same shared page states the pages show (a page's .onAppear then has nothing to do).
/// 4 seconds after start, then whenever the window opens again. Resting the pointer on a sidebar tool for 180 ms gets it
/// ready. Once a minute a list nobody has opened for Unused Tools Give Back Memory's minutes lets go (only plain reads with
/// nothing ticked or running; Hosts File, USB Writer, Drive Wiper and Triggers keep theirs). Optimized Mode reads every
/// tool's list and can read them again on a schedule, never while one is working or the Mac is on battery.
@MainActor
final class ReadyToolsRunner: ObservableObject {
    static let shared = ReadyToolsRunner()
    @Published private(set) var summary = ""

    private struct Entry {
        let loaded: @MainActor () -> Bool
        let load: @MainActor () -> Void
        /// Not reading, not working, nothing ticked: letting go of the list loses nothing.
        let idle: @MainActor () -> Bool
        let free: (@MainActor () -> Void)?
    }

    private let entries: [String: Entry] = [
        "programs": Entry(loaded: { ProgramsState.shared.loaded }, load: { ProgramsState.shared.load() },
                          idle: { let s = ProgramsState.shared; return !s.working && s.ticked.isEmpty && !s.showLeftovers && !s.showHistory },
                          free: { let s = ProgramsState.shared; s.apps = []; s.sizes = [:]; s.loaded = false }),
        "fonts": Entry(loaded: { FontsState.shared.loaded }, load: { FontsState.shared.load() },
                       idle: { FontsState.shared.ticked.isEmpty },
                       free: { let s = FontsState.shared; s.fonts = []; s.loaded = false }),
        "extensions": Entry(loaded: { ExtensionsState.shared.loaded }, load: { ExtensionsState.shared.load() },
                            idle: { !ExtensionsState.shared.working },
                            free: { let s = ExtensionsState.shared; s.found = []; s.loaded = false }),
        "rightclick": Entry(loaded: { RightClickState.shared.loaded }, load: { RightClickState.shared.load() },
                            idle: { let s = RightClickState.shared; return !s.busy && s.ticked.isEmpty },
                            free: { let s = RightClickState.shared; s.entries = []; s.loaded = false }),
        "privacyswitches": Entry(loaded: { PrivacySwitchesState.shared.loaded }, load: { PrivacySwitchesState.shared.load() },
                                 idle: { !PrivacySwitchesState.shared.busy },
                                 free: { let s = PrivacySwitchesState.shared; s.on = []; s.loaded = false }),
        "virtualdrives": Entry(loaded: { VirtualDrivesState.shared.loaded }, load: { VirtualDrivesState.shared.load() },
                               idle: { let s = VirtualDrivesState.shared; return !s.busy && s.ticked.isEmpty },
                               free: { let s = VirtualDrivesState.shared; s.items = []; s.loaded = false }),
        "updatehistory": Entry(loaded: { UpdateHistoryState.shared.loaded }, load: { UpdateHistoryState.shared.load() },
                               idle: { true },
                               free: { let s = UpdateHistoryState.shared; s.entries = []; s.loaded = false }),
        "boottimer": Entry(loaded: { BootTimerState.shared.loaded }, load: { BootTimerState.shared.load() }, idle: { true },
                           free: { let s = BootTimerState.shared; s.started = []; s.loaded = false }),
        "crashwake": Entry(loaded: { CrashWakeState.shared.loaded }, load: { CrashWakeState.shared.load() }, idle: { !CrashWakeState.shared.reading },
                           free: { let s = CrashWakeState.shared; s.events = []; s.awake = []; s.loaded = false }),
        "network": Entry(loaded: { NetworkRepairState.shared.loaded }, load: { NetworkRepairState.shared.load() },
                         idle: { let s = NetworkRepairState.shared; return !s.reading && !s.repairing },
                         free: { let s = NetworkRepairState.shared; s.found = []; s.loaded = false }),
        // These hold edits, a chosen drive or a job, so they're got ready but never let go.
        "hosts": Entry(loaded: { HostsFileState.shared.loaded }, load: { HostsFileState.shared.load() }, idle: { !HostsFileState.shared.busy }, free: nil),
        "usbwriter": Entry(loaded: { UsbWriterState.shared.loaded }, load: { UsbWriterState.shared.load() }, idle: { !UsbWriterState.shared.busy }, free: nil),
        "wiper": Entry(loaded: { WiperModel.shared.loaded }, load: { WiperModel.shared.refresh() }, idle: { !WiperModel.shared.busy }, free: nil),
        "triggers": Entry(loaded: { AppModel.shared.triggersLoaded }, load: { AppModel.shared.loadTriggers() }, idle: { true }, free: nil),
        "startup": Entry(loaded: { AppModel.shared.triggersLoaded }, load: { AppModel.shared.loadTriggers() }, idle: { true }, free: nil),
    ]

    private var started = false
    private var startedAt = Date()
    private var queue: [String] = []
    private var pumping = false
    private var lastUsed: [String: Double] = [:]
    private var lastRead: [String: Double] = [:]
    private var uses: [String: Double] = [:]
    private var saveWork: DispatchWorkItem?
    private var hoverWork: DispatchWorkItem?
    private var logged = false

    private var model: AppModel { AppModel.shared }
    private var settings: AppSettings { model.settings }

    func start() {
        guard !started else { return }
        started = true
        startedAt = Date()
        uses = settings.pageUses
        DispatchQueue.main.asyncAfter(deadline: .now() + 4) { self.planNow() }
        Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { _ in Task { @MainActor in ReadyToolsRunner.shared.tick() } }
        refreshSummary()
    }

    private var shown: [String] { Page.tools.map(\.rawValue).filter { !model.hiddenTools.contains($0) } }

    var likely: [String] {
        ReadyTools.predict(openTo: model.openToKey, lastPage: settings.lastPage, uses: uses, favorites: model.favoriteKeys, available: shown)
    }

    /// Called when the settings change or the window opens again.
    func planNow() {
        guard started else { return }
        let plan = ReadyTools.plan(optimized: settings.optimizedMode, readyAhead: settings.readyAhead, likely: likely, available: shown)
        for key in plan where entries[key] != nil && ReadyTools.readsLists(key, optimized: settings.optimizedMode) { enqueue(key) }
        refreshSummary()
    }

    func settingsChanged() { planNow() }

    func hovered(_ page: Page, _ inside: Bool) {
        hoverWork?.cancel()
        guard inside, started, settings.readyAhead || settings.optimizedMode,
              ReadyTools.readsLists(page.rawValue, optimized: settings.optimizedMode) else { return }
        let work = DispatchWorkItem { [weak self] in self?.enqueue(page.rawValue, first: true) }
        hoverWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.18, execute: work)
    }

    func visited(_ page: Page) {
        guard Page.tools.contains(page) else { return }
        lastUsed[page.rawValue] = Date().timeIntervalSince1970
        ReadyTools.count(&uses, page.rawValue)
        saveWork?.cancel()   // saved 20 s after the last visit, not on every click
        let work = DispatchWorkItem { [weak self] in
            guard let self else { return }
            self.model.settings.pageUses = self.uses
        }
        saveWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 20, execute: work)
        DispatchQueue.main.asyncAfter(deadline: .now() + 1) { self.refreshSummary() }
    }

    private func enqueue(_ key: String, first: Bool = false) {
        guard let entry = entries[key], !entry.loaded() else { return }
        queue.removeAll { $0 == key }
        if first { queue.insert(key, at: 0) } else { queue.append(key) }
        pump()
    }

    /// One list at a time, each waited for (up to 20 s) before the next.
    private func pump() {
        guard !pumping else { return }
        pumping = true
        Task { @MainActor in
            while !queue.isEmpty {
                let key = queue.removeFirst()
                guard let entry = entries[key], !entry.loaded(), model.page.rawValue != key else { continue }
                entry.load()
                lastRead[key] = Date().timeIntervalSince1970
                var waited = 0
                while !entry.loaded() && waited < 80 {
                    try? await Task.sleep(nanoseconds: 250_000_000)
                    waited += 1
                }
                refreshSummary()
            }
            pumping = false
            if !logged {
                logged = true
                ActivityLog.log("Ready Tools", String(format: "Ready %.1f s after starting to get them ready: %@", Date().timeIntervalSince(startedAt) - 4, summary))
            }
        }
    }

    private func tick() {
        let now = Date().timeIntervalSince1970
        let likelyKeys = Set(likely)
        var freed: [String] = []
        for (key, entry) in entries.sorted(by: { $0.key < $1.key }) where entry.loaded() {
            let isOpen = model.page.rawValue == key
            let busy = !entry.idle()
            if let free = entry.free,
               ReadyTools.shouldFree(lastUsed: lastUsed[key] ?? lastRead[key] ?? now, now: now, freeAfterMinutes: settings.readyFreeAfterMinutes,
                                     optimized: settings.optimizedMode, isLikely: likelyKeys.contains(key), isOpen: isOpen, isBusy: busy) {
                free()
                freed.append(Page(rawValue: key)?.title ?? key)
            } else if entry.free != nil,
                      ReadyTools.refreshDue(lastRead: lastRead[key] ?? now, now: now, refreshMinutes: settings.readyRefreshMinutes,
                                            optimized: settings.optimizedMode, isOpen: isOpen, isBusy: busy), !Self.onBattery {
                entry.free?()
                enqueue(key)
            }
        }
        if !freed.isEmpty {
            ActivityLog.log("Ready Tools", "Let go of tools not used for \(settings.readyFreeAfterMinutes) minutes: \(freed.joined(separator: ", ")).")
            refreshSummary()
        }
    }

    private func refreshSummary() {
        let order = likely
        let ready = entries.filter { $0.value.loaded() && shown.contains($0.key) }.map(\.key)
            .sorted { (order.firstIndex(of: $0) ?? order.count, Page(rawValue: $0)?.title ?? $0) < (order.firstIndex(of: $1) ?? order.count, Page(rawValue: $1)?.title ?? $1) }
        let text = ReadyTools.summary(ready.map { Page(rawValue: $0)?.title ?? $0 }, optimized: settings.optimizedMode, readyAhead: settings.readyAhead)
        if text != summary { summary = text }
    }

    static var onBattery: Bool {
        guard let info = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
              let type = IOPSGetProvidingPowerSourceType(info)?.takeUnretainedValue() as String? else { return false }
        return type == kIOPSBatteryPowerValue
    }
}
