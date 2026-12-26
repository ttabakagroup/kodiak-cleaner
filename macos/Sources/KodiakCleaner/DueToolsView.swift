import AppKit
import KodiakCore
import SwiftUI

// Tools That Are Due (Ted, 2026-12-06; the Windows edition's DueToolsWindow and DueToolsWatch, and the Linux edition's):
// the hourly look, running the due tools, and the pop-up. Rules in KodiakCore/DueTools.swift.

extension AppModel {
    /// Check My Mac, from its page or as a due tool. Only reads.
    /// report: save a report (Check Again on the page), not for the check when the page opens or as a due tool.
    func runCheckup(report: Bool = false) {
        guard !checkupRunning else { return }
        checkupRunning = true
        let history = settings.cleanerHistory
        Task.detached(priority: .userInitiated) {
            let found = AppModel.checkup(history: history)
            let gains = YourResults.collect(startupOn: AppModel.startupCount())
            DueTools.record("checkup")
            await MainActor.run {
                AppModel.shared.checkupGains = gains
                AppModel.shared.checkupResults = found
                AppModel.shared.checkupAt = Date()
                AppModel.shared.checkupRunning = false
                if report { ToolReport.save("Check My Mac", "Check My Mac", Checkup.reportLines(found)) }
            }
        }
    }

    /// Runs the tools in turn (each only reads); each records its run when it finishes.
    func runDueTools(_ keys: [String]) {
        for key in keys {
            switch key {
            case "checkup": runCheckup()
            case "drivehealth": DriveHealthState.shared.scan()
            default: break
            }
        }
    }

    /// The watched tools that aren't hidden from the sidebar.
    var watchedDueTools: Set<String> { Set(DueTools.all.map(\.key)).subtracting(hiddenTools) }

    /// Looks once: runs the due tools by themselves (when that's on) or shows the pop-up. Returns what was due.
    @discardableResult
    func lookForDueTools(includeNew: Bool = false, fromSettings: Bool = false) -> [DueTools.DueNow] {
        if !fromSettings { KeepListState.shared.look() }   // the Keep List review rides this timer (at most every 6 hours)
        DueTools.startTracking()
        let due = DueTools.find(settings, runs: DueTools.loadRuns(), includeNew: includeNew).filter { watchedDueTools.contains($0.tool.key) }
        guard !due.isEmpty else { return due }
        // Game Mode: Tools That Are Due wait while a game plays (the next look runs them).
        if !fromSettings, let game = GameModeWatch.playing {
            ActivityLog.log("Game Mode", "Tools That Are Due wait while \(game) plays.")
            return due
        }
        if settings.dueAutoRun && !fromSettings {
            let names = due.map(\.tool.name)
            runDueTools(due.map(\.tool.key))
            showNotice(DueTools.ranNotice(names), kind: .good, asked: false, topic: .dueTools)
        } else if fromSettings || (DueTools.mayAsk(settings) && sheet == nil && dialog == nil) {
            settings.dueQuietUntil = Date().timeIntervalSince1970 + DueTools.quietAfterAsking
            dueList = due
            sheet = .dueTools
        }
        return due
    }

    /// First look a minute after start, then every hour while Kodiak Cleaner is open.
    func startDueWatch() {
        DispatchQueue.main.asyncAfter(deadline: .now() + 60) {
            AppModel.shared.lookForDueTools()
            AppModel.shared.dueTimer = Timer.scheduledTimer(withTimeInterval: 3600, repeats: true) { _ in
                Task { @MainActor in AppModel.shared.lookForDueTools() }
            }
        }
    }
}

struct DueToolsView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var ticked: Set<String> = []
    @State private var auto = false

    var body: some View {
        let due = model.dueList
        VStack(alignment: .leading, spacing: 12) {
            Label("\(due.count) \(due.count == 1 ? "Tool Is" : "Tools Are") Due", systemImage: "clock")
                .font(theme.display(22)).foregroundStyle(theme.text)
            Text(DueTools.message).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Caption("Each one only reads and makes its report; nothing is fixed, cleaned or removed. They run in the background, so you can keep working.")
            ScrollView {
                VStack(spacing: 6) {
                    ForEach(due, id: \.tool.key) { item in row(item) }
                }
                .padding(8)
            }
            .frame(minHeight: 180)
            .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
            LabeledCheckbox(title: "Run Them Automatically, Without Asking", isOn: $auto)
            HStack(spacing: 12) {
                Button("Change Reminders") { close { model.settingsPage = .tools; model.page = .settings } }.kcButton(.secondary)
                Spacer()
                Button("Remind Me Tomorrow") { close {} }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button { run(due.map(\.tool.key).filter { ticked.contains($0) }) } label: { Label("Run Now", systemImage: "play.fill") }
                    .kcButton(.primary).keyboardShortcut(.defaultAction).disabled(ticked.isEmpty)
            }
        }
        .padding(24)
        .frame(width: 640, height: 480)
        .background(theme.bg)
        .onAppear {
            ticked = Set(due.map(\.tool.key))
            auto = model.settings.dueAutoRun
        }
    }

    private func row(_ item: DueTools.DueNow) -> some View {
        let key = item.tool.key
        let on = ticked.contains(key)
        return HStack(alignment: .top, spacing: 10) {
            Toggle(item.tool.name, isOn: Binding(get: { on }, set: { if $0 { ticked.insert(key) } else { ticked.remove(key) } }))
                .toggleStyle(KCCheckboxStyle()).labelsHidden()
            VStack(alignment: .leading, spacing: 2) {
                Text(item.tool.name).font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text)
                Text("\(DueTools.describe(item.lastRun)) · should run every \(item.days) days").font(theme.body(12)).foregroundStyle(theme.warnText)
                Text("\(item.tool.action). \(item.tool.why)").font(theme.body(12)).foregroundStyle(theme.muted)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 0)
            Button("Open") { open(key) }.kcButton(.secondary)
        }
        .padding(10)
        .background(RoundedRectangle(cornerRadius: 8).fill(on ? theme.surfaceAlt : Color.clear))
        .contentShape(Rectangle())
        .onTapGesture { if on { ticked.remove(key) } else { ticked.insert(key) } }
        .contextMenu {
            Button("Run \(item.tool.name) Now") { run([key]) }
            Button("Open \(item.tool.name)") { open(key) }
            Divider()
            Button("Select Only This One") { ticked = [key] }
            Button("Select All") { ticked = Set(model.dueList.map(\.tool.key)) }
            Button("Untick All") { ticked = [] }
            Button("Invert Selection") { ticked = Set(model.dueList.map(\.tool.key)).subtracting(ticked) }
        }
    }

    private func close(_ then: @escaping () -> Void) {
        model.settings.dueAutoRun = auto
        model.sheet = nil
        then()
    }

    private func run(_ keys: [String]) {
        guard !keys.isEmpty else { return }
        let names = model.dueList.filter { keys.contains($0.tool.key) }.map(\.tool.name)
        close {
            model.runDueTools(keys)
            model.showNotice("Running \(DueTools.join(names)). Open each one to see what was found.")
        }
    }

    private func open(_ key: String) {
        close { if let page = Page(rawValue: key) { model.page = page } }
    }
}

/// Settings > Tools > Reminders for Tools That Are Due.
struct DueToolsCard: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let runs = DueTools.loadRuns()
        Card(title: "Reminders for Tools That Are Due", subtitle: "Some tools work best when they run every so often: Check My Mac and Drive Health keep their reports and history up to date. Each run only reads; nothing is fixed, cleaned or removed.") {
            SwitchRow(title: "Remind Me When Tools Are Due", help: "A pop-up lists the tools that haven't run within their period, at most once a day, with Run Now.",
                      isOn: $model.settings.dueRemind)
            SwitchRow(title: "Run Them Automatically", help: "Tools that are due run by themselves in the background instead, and a notice says what ran.",
                      isOn: $model.settings.dueAutoRun)
            PickerRow(title: "See What's Due Now", help: "Lists the tools that are due now, with Run Now.") {
                Button("Check Now") {
                    if model.lookForDueTools(includeNew: true, fromSettings: true).isEmpty {
                        model.showNotice("Nothing is due. Every watched tool has run within its period.")
                    }
                }
                .kcButton(.secondary)
            }
            Text("Tools and How Often They Run").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            ForEach(DueTools.all, id: \.key) { tool in
                HStack(spacing: 14) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(tool.name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                        Caption("\(tool.action). \(DueTools.describe(runs.lastRuns[tool.key].map { Date(timeIntervalSince1970: $0) })).")
                        if let note = DueTools.ownScheduleNote(tool, model.settings) {
                            HStack(spacing: 4) {
                                Caption(note)
                                Button("Open \(tool.name)") { if let page = Page(rawValue: tool.key) { model.page = page } }.kcButton(.link)
                            }
                        }
                    }
                    Spacer()
                    Picker("How Often \(tool.name) Should Run", selection: Binding(
                        get: { DueTools.days(for: tool, in: model.settings) },
                        set: { model.settings.dueDays[tool.key] = $0 })) {
                        ForEach([0] + DueTools.dayChoices, id: \.self) { Text(DueTools.periodLabel($0)).tag($0) }
                    }
                    .labelsHidden().fixedSize()
                    .disabled(DueTools.ownScheduleNote(tool, model.settings) != nil)
                }
                .contentShape(Rectangle())
                .contextMenu {
                    Button("Run Now") { model.runDueTools([tool.key]) }
                    Button("Open \(tool.name)") { if let page = Page(rawValue: tool.key) { model.page = page } }
                    Button("Don't Watch") { model.settings.dueDays[tool.key] = 0 }
                }
                .subSetting(arrow: false)
            }
        }
    }
}
