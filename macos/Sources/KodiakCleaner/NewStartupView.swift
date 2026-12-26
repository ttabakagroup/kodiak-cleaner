import KodiakCore
import SwiftUI

/// New Startup Programs (Ted, 2026-12-20; the Windows edition's NewStartupWindow and NewStartupWatch, the Linux edition's
/// ui/new_startup.py): a pop-up for launch agents that are new since the last look, with Allow, Allow This Publisher, Turn Off
/// or Delete for each. Kodiak apps, agents allowed before and agents from an allowed publisher never ask. Looks a minute after
/// Kodiak Cleaner starts and every 10 minutes. Rules in KodiakCore/Publishers.swift.
@MainActor
final class NewStartupState: ObservableObject {
    static let shared = NewStartupState()
    @Published var items: [KeepList.Candidate] = []
    @Published var choice: [String: String] = [:]
    var triggers: [Trigger] = []
    var timer: Timer?

    func start() {
        DispatchQueue.main.asyncAfter(deadline: .now() + 60) { NewStartupState.shared.look() }
        timer = Timer.scheduledTimer(withTimeInterval: 600, repeats: true) { _ in Task { @MainActor in NewStartupState.shared.look() } }
    }

    func look() {
        guard AppModel.shared.settings.notifyNewStartup else { return }
        Task.detached(priority: .utility) {
            let found = Triggers.list(includeSystem: true, includeApple: false)
            let programs = Dictionary(found.map { ($0.program, Publishers.of($0.program)) }, uniquingKeysWith: { a, _ in a })
            let fresh = NewStartup.fresh(KeepList.candidates(found, publishers: programs))
            guard !fresh.isEmpty else { return }
            let keep = KeepList.load()
            // One job, one owner (Ted 2026-12-26): a program Startup Guard keeps off is Startup Guard's, so it never asks here.
            let guarded = StartupGuard.blockedKeys(found, StartupGuard.Blocks.load())
            let guardedIds = Set(found.filter { guarded.contains(StartupGuard.key($0)) }.map { $0.program })
            var ask: [KeepList.Candidate] = []
            for c in fresh {
                if guardedIds.contains(c.program) {
                    ActivityLog.log("Triggers", "New in startup, left to Startup Guard: \(c.name)")
                } else if let why = NewStartup.allowedWithoutAsking(c, keep: keep) {
                    ActivityLog.log("Triggers", "New in startup, allowed without asking (\(why)): \(c.name)")
                } else {
                    ask.append(c)
                }
            }
            guard !ask.isEmpty else { return }
            ActivityLog.log("Triggers", "New in startup: " + ask.map(\.name).joined(separator: ", "))
            await MainActor.run {
                let state = NewStartupState.shared
                state.triggers = found
                for c in ask where !state.items.contains(where: { $0.id == c.id }) {
                    state.items.append(c)
                    state.choice[c.id] = NewStartup.allow
                }
                let open = {
                    let model = AppModel.shared
                    if model.sheet == nil && model.dialog == nil && !NewStartupState.shared.items.isEmpty { model.sheet = .newStartup }
                }
                // Game Mode: the question waits until the game ends.
                if !GameModeWatch.hold("new startup", open) { open() }
            }
        }
    }

    func allowAll() {
        var keep = KeepList.load()
        for c in items { keep.keep(c, true, now: Date()) }
        keep.save()
        ActivityLog.log("Choose What Starts", "Allowed from the new startup pop-up: " + items.map(\.name).joined(separator: ", "))
        finish()
    }

    func apply() {
        var keep = KeepList.load()
        let now = Date()
        var off: [KeepList.Candidate] = [], delete: [Trigger] = []
        for c in items {
            switch choice[c.id] ?? NewStartup.allow {
            case NewStartup.allowPublisher:
                if keep.allowPublisher(c.publisher, true, now: now) { ActivityLog.log("Choose What Starts", "Allowed publisher '\(c.publisher)'") }
            case NewStartup.turnOff: off.append(c)
            case NewStartup.delete: if let t = triggers.first(where: { KeepList.candidate($0)?.id == c.id }) { delete.append(t) }
            default: keep.keep(c, true, now: now)
            }
        }
        var problems = off.isEmpty ? [] : keep.set(off, on: false, why: KeepList.whyYou, triggers: triggers, now: now)
        keep.save()
        if !delete.isEmpty {
            let errors = Triggers.change(delete, to: .removed)
            problems += delete.compactMap { t in errors[t.id].map { "\(t.name): \($0)" } }
        }
        if !off.isEmpty || !delete.isEmpty {
            ActivityLog.log("Triggers", "From the new startup pop-up: \(off.count) to turn off, \(delete.count) to delete, \(problems.count) couldn't be changed.")
        }
        finish()
        let model = AppModel.shared
        if !problems.isEmpty { model.tell("Some Didn't Change", problems.prefix(10).joined(separator: "\n")) }
        else if !off.isEmpty || !delete.isEmpty { model.showNotice("Done: \(off.count) turned off, \(delete.count) deleted.") }
        model.loadTriggers()
    }

    func finish() {
        items = []
        choice = [:]
        AppModel.shared.sheet = nil
    }
}

struct NewStartupView: View {
    @ObservedObject var state = NewStartupState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(state.items.count == 1 ? "A New Startup Program" : "\(state.items.count) New Startup Programs")
                .font(theme.display(22)).foregroundStyle(theme.text)
            Text("These now start when you log in. Allow lets it start; Allow This Publisher also lets everything from the same publisher start without asking. Turn Off can be undone on the Triggers page; Delete is backed up first and can be put back from Triggers History. Kodiak apps are always allowed.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            ListBox {
                ForEach(Array(state.items.enumerated()), id: \.element.id) { index, c in
                    HStack(spacing: 12) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(c.name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).lineLimit(1)
                            Caption(c.publisher.isEmpty ? "Publisher: Unknown (not signed)" : "Publisher: \(c.publisher)")
                            Text(c.program).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).truncationMode(.middle)
                        }
                        Spacer()
                        Picker(c.name, selection: Binding(get: { state.choice[c.id] ?? NewStartup.allow }, set: { state.choice[c.id] = $0 })) {
                            ForEach(NewStartup.actions(c), id: \.self) { Text($0).tag($0) }
                        }
                        .labelsHidden().frame(width: 200)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 8)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                }
            }
            .frame(minHeight: 200)
            HStack(spacing: 12) {
                Button("Open Triggers") { state.finish(); model.page = .triggers }.kcButton(.secondary)
                Spacer()
                Button("Allow All") { state.allowAll() }.kcButton(.secondary).help("Lets every one of these start when you log in.")
                Button("Apply") { state.apply() }.kcButton(.primary).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 780, height: 460)
        .background(theme.bg)
        .onExitCommand { state.finish() }
    }
}
