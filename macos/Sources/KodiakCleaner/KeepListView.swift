import KodiakCore
import SwiftUI

/// Choose What Starts windows (Ted, 2026-12-06 Keep List, 2026-12-19 Choose What Starts; the Windows edition's KeepListWindow,
/// KeepReviewWindow and KeepListWatch, and the Linux edition's ui/keep_list.py): Allowed and Startup Guard per launch agent.
/// Rules in KodiakCore/KeepList.swift and StartupGuard.swift.
@MainActor
final class KeepListState: ObservableObject {
    static let shared = KeepListState()
    @Published var keep = KeepList.load()
    @Published var triggers: [Trigger] = []
    @Published var loaded = false
    @Published var busy = false
    @Published var review: [KeepList.TurnedOff] = []
    /// Choose What Starts (Ted, 2026-12-19): programs grouped with every place they start from, and which program each row is.
    @Published var programs: [StartupGuard.Program] = []
    @Published var groupOf: [String: String] = [:]
    /// Who signed each program (Ted, 2026-12-20), read in the background when the list loads.
    @Published var publisherInfo: [String: Publishers.Info] = [:]
    var lastLook: Date?

    /// Screenshots only: sample rows instead of this Mac's launch agents.
    var sample: [KeepList.Candidate]?

    var items: [KeepList.Candidate] { sample ?? KeepList.candidates(triggers, publishers: publisherInfo) }

    func load(then: (() -> Void)? = nil) {
        Task.detached(priority: .userInitiated) {
            let found = Triggers.list(includeSystem: true, includeApple: false)
            let programs = StartupGuard.group(found, history: Triggers.history())
            var byPlace: [String: String] = [:]
            for g in programs { for p in g.now where byPlace[p.key] == nil { byPlace[p.key] = g.groupKey } }
            var groupOf: [String: String] = [:]
            for t in found { if let c = KeepList.candidate(t), let g = byPlace[StartupGuard.key(t)] { groupOf[c.id] = g } }
            let info = Dictionary(found.filter { KeepList.candidate($0) != nil }.map { ($0.program, Publishers.of($0.program)) },
                                  uniquingKeysWith: { a, _ in a })
            await MainActor.run {
                let state = KeepListState.shared
                state.publisherInfo = info
                state.triggers = found
                state.programs = programs
                state.groupOf = groupOf
                ComebackState.shared.blocks = StartupGuard.Blocks.load()
                state.keep = KeepList.load()
                if !state.keep.observe(KeepList.candidates(found, publishers: info), now: Date()).isEmpty { state.keep.save() }
                state.loaded = true
                then?()
            }
        }
    }

    func setKept(_ c: KeepList.Candidate, _ on: Bool) {
        keep.keep(c, on, now: Date())
        keep.save()
    }

    func program(_ c: KeepList.Candidate) -> StartupGuard.Program? {
        guard let g = groupOf[c.id] else { return nil }
        return programs.first { $0.groupKey == g }
    }

    /// Allowed on: Startup Guard comes off and, if it was turned off, it's turned back on. Off: it just leaves the list.
    func setAllowed(_ chosen: [KeepList.Candidate], _ on: Bool) {
        guard !chosen.isEmpty else { return }
        for c in chosen { keep.keep(c, on, now: Date()) }
        keep.save()
        guard on else { return }
        let blocks = ComebackState.shared.blocks
        let never = Dictionary(chosen.compactMap(program).filter { blocks.find($0.groupKey) != nil }.map { ($0.groupKey, $0) }, uniquingKeysWith: { a, _ in a })
        let off = chosen.filter { !$0.on }
        if !never.isEmpty {
            let executable = ComebackState.executable
            let list = Array(never.values)
            Task.detached(priority: .userInitiated) {
                let problems = StartupGuard.unblock(list, executable: executable)
                await MainActor.run {
                    if !problems.isEmpty { AppModel.shared.tell("Some Didn't Change", problems.prefix(10).joined(separator: "\n")) }
                    KeepListState.shared.apply(off, on: true, why: KeepList.whyYou)
                    if off.isEmpty { KeepListState.shared.load() }
                }
            }
        } else if !off.isEmpty {
            apply(off, on: true, why: KeepList.whyYou)
        }
    }

    /// Startup Guard on: asks, then stops each program everywhere it starts from. Off: lets it start again.
    func setNever(_ chosen: [StartupGuard.Program], _ on: Bool) {
        let blocks = ComebackState.shared.blocks
        let list = chosen.filter { (blocks.find($0.groupKey) != nil) != on }
        guard !list.isEmpty else { return }
        if on {
            let keys = Set(list.map(\.groupKey))
            for c in items where keys.contains(groupOf[c.id] ?? "") && keep.isKept(c) { keep.keep(c, false, now: Date()) }
            keep.save()
            ComebackState.shared.stop(list)
        } else {
            ComebackState.shared.letStart(list)
        }
    }

    /// Allow This Publisher (Ted, 2026-12-20): everything the publisher signed may start, now and when it's new.
    func allowPublishers(_ chosen: [String], _ on: Bool) {
        let list = Array(Set(chosen.filter { !$0.isEmpty }))
        guard !list.isEmpty else {
            AppModel.shared.tell("No Publisher", "These programs aren't signed, so there's no publisher to allow. Tick Allowed for each one instead.")
            return
        }
        for p in list where keep.allowPublisher(p, on, now: Date()) {
            ActivityLog.log("Choose What Starts", "\(on ? "Allowed publisher" : "No longer allowed publisher") '\(p)'")
        }
        keep.save()
    }

    func keepAllOn() {
        let never = Set(ComebackState.shared.blocks.programs.map(\.groupKey))
        let added = keep.keepAllOn(items.filter { !never.contains(groupOf[$0.id] ?? "") }, now: Date())
        keep.save()
        AppModel.shared.showNotice(added > 0 ? "Allowed \(added) more." : "Everything that's on is already allowed.")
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
    @ObservedObject var guardState = ComebackState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    private func status(_ c: KeepList.Candidate) -> String {
        if let p = state.program(c), let b = guardState.blocks.find(p.groupKey) {
            return "Startup Guard On" + (b.timesStopped > 0 ? " (Stopped \(b.timesStopped)x)" : "")
        }
        if c.isKodiak { return "Kodiak App, Always Allowed" }
        return c.on ? "Starts by Itself" : "Turned Off"
    }

    private func byPublisher(_ c: KeepList.Candidate) -> Bool { c.isKodiak || state.keep.isAllowedPublisher(c.publisher) }

    private func hover(_ c: KeepList.Candidate) -> String {
        let publisher = c.publisher.isEmpty ? "" : "\nPublisher: \(c.publisher)"
        guard let p = state.program(c) else { return c.program + publisher }
        return p.places.map { "\($0.location): \($0.name) (\($0.present && $0.on ? "starts now" : $0.present ? "turned off" : "gone"))" }.joined(separator: "\n") + publisher
    }

    var body: some View {
        let items = state.items
        let off = state.keep.toTurnOff(items)
        let blocks = guardState.blocks
        // Programs with no launch agent row (gone from startup, or only daemons and cron jobs) show while Startup Guard watches them,
        // so it can be turned off.
        let covered = Set(state.groupOf.values)
        let gone = state.programs.filter { !covered.contains($0.groupKey) && blocks.find($0.groupKey) != nil }
        VStack(alignment: .leading, spacing: 12) {
            Text("Choose What Starts").font(theme.display(22)).foregroundStyle(theme.text)
            Text("Tick Allowed for what should start with this Mac. Turn Off the Rest turns off everything else that's on. A program that turns itself back on after being turned off can get Startup Guard, which turns it off again whenever it comes back. Nothing is deleted, and every change can be undone here. Launch daemons and Apple's own always start, so they aren't listed.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            HStack(spacing: 12) {
                Button("Allow Everything That's On") { state.keepAllOn() }.kcButton(.secondary).disabled(!state.loaded)
                Button(off.isEmpty ? "Turn Off the Rest" : "Turn Off the Rest (\(off.count))") { state.askTurnOff(off) }   // main button last, as Windows
                    .kcButton(.primary).disabled(off.isEmpty || state.busy)
                    .help("Turns off every launch agent that's on and isn't ticked Allowed. Asks first.")
                Caption(state.busy || guardState.busy ? "Changing…"
                        : "\(items.filter { state.keep.isKept($0) }.count) allowed · \(off.count) not allowed and still on" + (blocks.programs.isEmpty ? "" : " · \(blocks.programs.count) with Startup Guard"))
                Spacer()
            }
            AdvancedSection {
                // Same switch as Settings > General (one job, one owner, Ted 2026-12-26).
                SwitchRow(title: "Tell Me About New Startup Programs",
                          help: "A pop-up lists a program that added itself to startup. Programs Startup Guard keeps off don't ask. Also in Settings.",
                          isOn: Binding(get: { AppModel.shared.settings.notifyNewStartup }, set: { AppModel.shared.settings.notifyNewStartup = $0 }))
                SwitchRow(title: "Tell Me When Startup Guard Stops Something",
                          help: "A notification names the program that put itself back. Every stop is also in the report.",
                          isOn: Binding(get: { guardState.blocks.tell }, set: { guardState.blocks.tell = $0; guardState.saveChoices() }))
                VStack(alignment: .leading, spacing: 6) {
                    Text("Ask About Turned-Off Items After").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    Caption("After this long, a pop-up asks whether anything Turn Off the Rest turned off should start again, and about anything that turned itself back on.")
                    Segmented(options: KeepList.reviewChoices.map { ("\($0)", KeepList.reviewLabel($0)) },
                              selection: Binding(get: { "\(state.keep.reviewDays)" },
                                                 set: { state.keep.reviewDays = Int($0) ?? KeepList.defaultReviewDays; state.keep.save() }))
                        .fixedSize()
                }
                VStack(alignment: .leading, spacing: 6) {
                    Text("Allowed Publishers").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    Caption("Everything signed by these publishers may start with this Mac and never asks when it's new. Kodiak apps are always allowed. To add one, right-click a program and choose Allow This Publisher.")
                    if state.keep.allowedPublishers.isEmpty { Caption("No publishers are allowed yet.") }
                    ForEach(state.keep.allowedPublishers, id: \.self) { p in
                        HStack {
                            Text(p).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1)
                            Spacer()
                            Button("Remove") { state.allowPublishers([p], false) }.kcButton(.secondary).accessibilityLabel("Remove \(p)")
                        }
                    }
                }
                Caption(guardState.guardText)
            }
            HStack(spacing: 0) {
                Text("Name").frame(width: 220, alignment: .leading)
                Text("For").frame(width: 90, alignment: .leading)
                Text("Publisher").frame(width: 150, alignment: .leading)
                Text("Status").frame(width: 170, alignment: .leading)
                Text("Came Back").frame(width: 80, alignment: .leading)
                Text("Last Change").frame(maxWidth: .infinity, alignment: .leading)
                Text("Allowed").frame(width: 70)
                Text("Startup Guard").frame(width: 110)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted).padding(.horizontal, 12)
            ListBox {
                if !state.loaded {
                    Caption("Looking for what starts with this Mac…").padding(20)
                } else if items.isEmpty && gone.isEmpty {
                    Caption("Nothing of yours starts by itself. Launch daemons and Apple's own always start.").padding(20)
                }
                ForEach(Array(items.enumerated()), id: \.element.id) { index, c in
                    let p = state.program(c)
                    let never = p.map { blocks.find($0.groupKey) != nil } ?? false
                    let kept = !never && state.keep.isKept(c)
                    let locked = byPublisher(c)
                    HStack(spacing: 0) {
                        Text(c.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(width: 220, alignment: .leading)
                        Text(c.kind == Trigger.Kind.userAgent.rawValue ? "You" : "All Users").font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 90, alignment: .leading)
                        Text(c.publisher.isEmpty ? (c.isKodiak ? "Kodiak" : "Unknown") : c.publisher).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).frame(width: 150, alignment: .leading)
                        Text(status(c)).font(theme.body(12)).foregroundStyle(c.on ? theme.text : theme.muted).lineLimit(1).frame(width: 170, alignment: .leading)
                        Text(p?.cameBackText ?? "").font(theme.body(12)).foregroundStyle(theme.text).frame(width: 80, alignment: .leading)
                        Text(state.keep.latest(c.id).map(KeepList.describe) ?? "").font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1)
                            .frame(maxWidth: .infinity, alignment: .leading)
                        Toggle("Allowed: \(c.name)", isOn: Binding(get: { kept }, set: { state.setAllowed([c], $0) }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 70).disabled(locked)
                            .help(c.isKodiak ? "A Kodiak app: always allowed."
                                  : locked ? "Allowed because \(c.publisher) is an allowed publisher. Remove it under Advanced to choose one by one."
                                  : "Allowed: it may start with this Mac.")
                        let canGuard = p.map { never || $0.cameBackBefore || state.keep.latest(c.id)?.cameBack == true } ?? false
                        Toggle("Startup Guard: \(c.name)", isOn: Binding(get: { never }, set: { v in if let p { state.setNever([p], v) } }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 110).disabled(!canGuard)
                            .help(canGuard ? "Startup Guard: turned off everywhere it starts from, and again each time you log in if it comes back."
                                  : "Startup Guard is offered once a program turns itself back on after being turned off or removed.")
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background(index % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(hover(c))
                    .accessibilityElement(children: .contain)
                    .contextMenu {
                        Button("Allow to Start") { state.setAllowed([c], true) }
                        Button("Allow This Publisher") { state.allowPublishers([c.publisher], true) }
                        if state.keep.isAllowedPublisher(c.publisher) { Button("Stop Allowing This Publisher") { state.allowPublishers([c.publisher], false) } }
                        Divider()
                        if let p, !never, p.cameBackBefore || state.keep.latest(c.id)?.cameBack == true {
                            Button("Turn On Startup Guard") { state.setNever([p], true) }
                        }
                        if let p, never { Button("Turn Off Startup Guard") { state.setNever([p], false) } }
                        Divider()
                        if !c.on { Button("Turn On") { state.apply([c], on: true, why: KeepList.whyYou) } }
                        if c.on { Button("Turn Off") { state.askTurnOff([c], why: KeepList.whyYou) } }
                    }
                }
                ForEach(Array(gone.enumerated()), id: \.element.groupKey) { index, p in
                    let never = blocks.find(p.groupKey) != nil
                    HStack(spacing: 0) {
                        Text(p.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).frame(width: 220, alignment: .leading)
                        Text("").frame(width: 90)
                        Text("").frame(width: 150)
                        Text(never ? "Startup Guard On" : p.now.isEmpty ? "Not in Startup Now" : "Starts by Itself").font(theme.body(12)).foregroundStyle(theme.muted).frame(width: 170, alignment: .leading)
                        Text(p.cameBackText).font(theme.body(12)).foregroundStyle(theme.text).frame(width: 80, alignment: .leading)
                        Spacer(minLength: 0).frame(maxWidth: .infinity)
                        Toggle("Allowed: \(p.name)", isOn: .constant(false)).toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 70).disabled(true)
                        Toggle("Startup Guard: \(p.name)", isOn: Binding(get: { never }, set: { state.setNever([p], $0) }))
                            .toggleStyle(KCCheckboxStyle()).labelsHidden().frame(width: 110)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 6)
                    .background((items.count + index) % 2 == 1 ? theme.rowAlt : Color.clear)
                    .help(p.places.map { "\($0.location): \($0.name) (\($0.present && $0.on ? "starts now" : $0.present ? "turned off" : "gone"))" }.joined(separator: "\n"))
                }
            }
            .frame(minHeight: 240)
            HStack(spacing: 12) {
                Caption("Not ticked Allowed: it stays as it is until you click Turn Off the Rest.")
                Spacer()
                Button("Login Items") { openLink(AppModel.loginItemsURL) }.kcButton(.secondary)
                    .help("Apps added in System Settings' Login Items can only be turned off there")
                OpenReportsButton(tool: "Startup")
                Button("Close") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
            }
        }
        .padding(24)
        .frame(width: 1180, height: 700)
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
            HStack(spacing: 12) {
                Button("Open Choose What Starts") { model.sheet = .keepList }.kcButton(.secondary)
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
