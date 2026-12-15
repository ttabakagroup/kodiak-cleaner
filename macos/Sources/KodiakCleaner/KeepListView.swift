import KodiakCore
import SwiftUI

/// Keep List windows (Ted, 2026-12-06; the Windows edition's KeepListWindow, KeepReviewWindow and KeepListWatch, and the
/// Linux edition's ui/keep_list.py). Rules in KodiakCore/KeepList.swift.
@MainActor
final class KeepListState: ObservableObject {
    static let shared = KeepListState()
    @Published var keep = KeepList.load()
    @Published var triggers: [Trigger] = []
    @Published var loaded = false
    @Published var busy = false
    @Published var review: [KeepList.TurnedOff] = []
    var lastLook: Date?

    /// Screenshots only: sample rows instead of this Mac's launch agents.
    var sample: [KeepList.Candidate]?

    var items: [KeepList.Candidate] { sample ?? KeepList.candidates(triggers) }

    func load(then: (() -> Void)? = nil) {
        Task.detached(priority: .userInitiated) {
            let found = Triggers.list(includeSystem: true, includeApple: false)
            await MainActor.run {
                let state = KeepListState.shared
                state.triggers = found
                state.keep = KeepList.load()
                if !state.keep.observe(KeepList.candidates(found), now: Date()).isEmpty { state.keep.save() }
                state.loaded = true
                then?()
            }
        }
    }

    func setKept(_ c: KeepList.Candidate, _ on: Bool) {
        keep.keep(c, on, now: Date())
        keep.save()
    }

    func keepAllOn() {
        let added = keep.keepAllOn(items, now: Date())
        keep.save()
        AppModel.shared.showNotice(added > 0 ? "Added \(added) to your Keep List." : "Everything that's on is already kept.")
    }

    /// Turns candidates on or off in the background (never deleted), records each, then reads everything again.
    func apply(_ chosen: [KeepList.Candidate], on: Bool, why: String, then: (() -> Void)? = nil) {
        guard !chosen.isEmpty, !busy else { return }
        busy = true
        let start = self.keep
        let triggers = self.triggers
        Task.detached(priority: .userInitiated) {
            var keep = start
            let problems = keep.set(chosen, on: on, why: why, triggers: triggers, now: Date())
            keep.save()
            await MainActor.run {
                let state = KeepListState.shared
                state.keep = keep
                state.busy = false
                if !problems.isEmpty { AppModel.shared.tell("Some Didn't Change", problems.prefix(10).joined(separator: "\n")) }
                AppModel.shared.showNotice("\(on ? "Turned on" : "Turned off") \(chosen.count - problems.count).")
                AppModel.shared.loadTriggers()
                state.load(then: then)
            }
        }
    }

    func askTurnOff(_ chosen: [KeepList.Candidate], why: String = KeepList.whyNotKept) {
        guard !chosen.isEmpty else { return }
        var names = chosen.prefix(20).map { "• " + $0.name }.joined(separator: "\n")
        if chosen.count > 20 { names += "\n…and \(chosen.count - 20) more" }
        AppModel.shared.ask(DialogRequest(title: "Turn Off \(chosen.count) \(chosen.count == 1 ? "Item" : "Items")?",
                                          message: "These stop starting with this Mac:\n\(names)\n\nNothing is deleted. Each one is backed up and can be turned back on here or in Triggers History.",
                                          confirm: "Turn Off") {
            KeepListState.shared.apply(chosen, on: false, why: why)
        })
    }

    /// At most every 6 hours (rides the Tools That Are Due timer): notes what turned itself back on and shows the review when
    /// something is due.
    func look() {
        if let lastLook, Date().timeIntervalSince(lastLook) < 6 * 3600 { return }
        lastLook = Date()
        guard !KeepList.load().turnedOff.isEmpty else { return }
        load {
            let state = KeepListState.shared
            let model = AppModel.shared
            guard state.keep.mayAsk(now: Date()), model.sheet == nil, model.dialog == nil else { return }
            state.review = state.keep.toReview(now: Date())
            model.sheet = .keepReview
        }
    }
}

struct KeepListView: View {
    @ObservedObject var state = KeepListState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let items = state.items
        let off = state.keep.toTurnOff(items)
        VStack(alignment: .leading, spacing: 12) {
            Text("Keep List").font(theme.display(22)).foregroundStyle(theme.text)
            Text("Tick what should start with this Mac. Turn Off What's Not Kept turns every other launch agent off in one click. Nothing is deleted: each one is backed up, listed in Triggers History and can be turned back on. Launch daemons and Apple's own are always kept, so they aren't listed.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Button("Keep Everything That's On") { state.keepAllOn() }.kcButton(.secondary).disabled(!state.loaded)
            HStack(spacing: 10) {
                Caption("Ask About Turned-Off Items")
                Spacer(minLength: 0)
                Segmented(options: KeepList.reviewChoices.map { ("\($0)", KeepList.reviewLabel($0)) },
                          selection: Binding(get: { "\(state.keep.reviewDays)" },
                                             set: { state.keep.reviewDays = Int($0) ?? KeepList.defaultReviewDays; state.keep.save() }))
                    .fixedSize()
            }
            HStack(spacing: 0) {
                Text("Keep").frame(width: 50, alignment: .leading)
                Text("Name").frame(width: 220, alignment: .leading)
                Text("For").frame(width: 90, alignment: .leading)
                Text("Starts Now").frame(width: 90, alignment: .leading)
                Text("Last Change").frame(maxWidth: .infinity, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                if !state.loaded {
                    Caption("Looking for what starts with this Mac…").padding(20)
                } else if items.isEmpty {
                    Caption("Nothing of yours starts by itself. Launch daemons and Apple's own are always kept.").padding(20)
                }
                ForEach(Array(items.enumerated()), id: \.element.id) { index, c in
                    let kept = state.keep.isKept(c)
                    HStack(spacing: 0) {
                        Toggle(c.name, isOn: Binding(get: { kept }, set: { state.setKept(c, $0) }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 50, alignment: .leading)
                        Text(c.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(width: 220, alignment: .leading)
                        Text(c.kind == Trigger.Kind.userAgent.rawValue ? "You" : "All Users").font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 90, alignment: .leading)
                        Text(c.on ? "Yes" : "No").font(theme.body(12)).foregroundStyle(c.on ? theme.text : theme.muted).frame(width: 90, alignment: .leading)
                        Text(state.keep.latest(c.id).map(KeepList.describe) ?? "").font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(c.program)
                    .accessibilityElement(children: .combine)
                    .contextMenu {
                        if !c.on { Button("Turn On") { state.apply([c], on: true, why: KeepList.whyYou) } }
                        if c.on { Button("Turn Off") { state.askTurnOff([c], why: KeepList.whyYou) } }
                        if kept { Button("Don't Keep") { state.setKept(c, false) } } else { Button("Keep") { state.setKept(c, true) } }
                    }
                }
            }
            .frame(minHeight: 240)
            HStack(spacing: 10) {
                Caption(state.busy ? "Changing…" : "\(items.filter { state.keep.isKept($0) }.count) kept · \(off.count) on and not kept")
                Spacer()
                Button("Close") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Turn Off What's Not Kept (\(off.count))") { state.askTurnOff(off) }
                    .kcButton(.primary).disabled(off.isEmpty || state.busy)
            }
        }
        .padding(24)
        .frame(width: 900, height: 600)
        .background(theme.bg)
        .onAppear { if state.sample == nil { state.load() } }
    }
}

struct KeepReviewView: View {
    @ObservedObject var state = KeepListState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var ticked: Set<String> = []

    var body: some View {
        let records = state.review
        VStack(alignment: .leading, spacing: 12) {
            Text("Turn Any Back On?").font(theme.display(22)).foregroundStyle(theme.text)
            Text(KeepList.reviewIntro(days: state.keep.reviewDays, count: records.count)).font(theme.body(13)).foregroundStyle(theme.text)
                .fixedSize(horizontal: false, vertical: true)
            Caption("A tick means it should start with this Mac. Anything left unticked stays off (or is turned off again).")
            ListBox {
                ForEach(Array(records.enumerated()), id: \.element.id) { index, r in
                    HStack(spacing: 10) {
                        Toggle(r.name, isOn: Binding(get: { ticked.contains(r.id) },
                                                     set: { if $0 { ticked.insert(r.id) } else { ticked.remove(r.id) } }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden()
                        Text(r.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(width: 220, alignment: .leading)
                        Text(KeepList.describe(r)).font(theme.body(12)).foregroundStyle(theme.muted).frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(r.program)
                }
                if records.isEmpty { Caption("Nothing to look at.").padding(20) }
            }
            .frame(minHeight: 180)
            HStack(spacing: 10) {
                Button("Open Keep List") { model.sheet = .keepList }.kcButton(.secondary)
                Spacer()
                Button("Ask Me Later") {
                    state.keep.askLater(now: Date())
                    state.keep.save()
                    model.sheet = nil
                }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Done") { done(records) }.kcButton(.primary).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 760, height: 460)
        .background(theme.bg)
        .onAppear { ticked = Set(records.filter(\.cameBack).map(\.id)) }
    }

    private func done(_ records: [KeepList.TurnedOff]) {
        let now = Date()
        let items = Dictionary(state.items.map { ($0.id, $0) }, uniquingKeysWith: { a, _ in a })
        var turnOn: [KeepList.Candidate] = [], turnOff: [KeepList.Candidate] = []
        for r in records {
            guard let c = items[r.id] else { continue }
            if ticked.contains(r.id) {
                if c.on { state.keep.keep(c, true, now: now) } else { turnOn.append(c) }
            } else if c.on {
                state.keep.keep(c, false, now: now)
                turnOff.append(c)
            }
        }
        state.keep.markReviewed(records.map(\.id), now: now)
        state.keep.save()
        model.sheet = nil
        state.apply(turnOn, on: true, why: KeepList.whyYou) {
            KeepListState.shared.apply(turnOff, on: false, why: KeepList.whyNotKept)
        }
        if turnOn.isEmpty { state.apply(turnOff, on: false, why: KeepList.whyNotKept) }
    }
}

extension AppModel {
    /// Full Tune-Up (Ted, 2026-12-06, as Windows and Linux): every recommended step after one question.
    func fullTuneUp(_ results: [CheckResult]) {
        let trash = ToolViews.fixes(results).contains(.emptyTrash)
        let setUp = KeepList.load().isSetUp
        ask(DialogRequest(title: "Run a Full Tune-Up?",
                          message: "Kodiak Cleaner will:\n" + ToolViews.tuneUpText(trashSuggested: trash, keepListSetUp: setUp),
                          confirm: "Run Full Tune-Up") {
            ToolReport.save("Check My Mac", "Full Tune-Up", Checkup.reportLines(results, done: [ToolViews.tuneUpText(trashSuggested: trash, keepListSetUp: setUp).replacingOccurrences(of: "\n", with: "; ")]))
            let clean = {
                var chosen = self.chosenTargets()
                if trash, let t = self.targets.first(where: { $0.id == "macos.trash" }), !chosen.contains(where: { $0.id == t.id }) { chosen.append(t) }
                guard !chosen.isEmpty else { self.tell("Nothing Ticked", "Tick at least one item on the Cleaner first."); return }
                self.checkupResults = []
                self.page = .cleaner
                self.analyzeTargets(chosen) {
                    if self.bigCleaningStops(chosen) { return }
                    self.cleanTargets(chosen)
                }
            }
            guard setUp else { clean(); return }
            let state = KeepListState.shared
            state.load {
                let off = state.keep.toTurnOff(state.items)
                if off.isEmpty { clean() } else { state.apply(off, on: false, why: KeepList.whyNotKept) { clean() } }
            }
        })
    }
}
