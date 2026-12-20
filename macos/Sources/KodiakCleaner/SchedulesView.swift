import AppKit
import KodiakCore
import SwiftUI

/// `KodiakCleaner --run-schedule <id>` and `KodiakCleaner --clean-now [--sign-in]`: cleaning without a window, for the launch
/// agents Scheduled Cleaning and Clean When You Sign In make. Each item is printed as it's cleaned.
enum Headless {
    static func wants(_ arguments: [String]) -> Bool {
        arguments.contains("--run-schedule") || arguments.contains("--clean-now")
    }

    static func run(_ arguments: [String]) -> Int32 {
        var settings = AppSettings.load()
        settings.applyToCore()   // Cookies to Keep, Your Own Folders, Keep Recent and where the data folder is
        Schedules.notify = { DriveHealthHeadless.notify($0, title: "Big Cleaning Stopped", topic: .cleaningSafety) }
        guard let lock = takeLock() else { print("Another cleaning is running."); return 0 }
        defer { close(lock) }
        let running: Set<String>? = settings.skipOpenPrograms ? MainActor.assumeIsolated { AppModel.runningPrograms() } : nil
        if let index = arguments.firstIndex(of: "--run-schedule") {
            let id = index + 1 < arguments.count ? arguments[index + 1] : ""
            var list = Schedules.load()
            guard let at = list.firstIndex(where: { $0.id == id }) else {
                Schedules.apply(list, executable: Bundle.main.executablePath ?? "")   // removes the agent of a deleted schedule
                print("That schedule no longer exists.")
                return 1
            }
            let schedule = list[at]
            guard Schedules.isDue(schedule) else { return 0 }
            print("\(schedule.name): looking at \(schedule.items.count) items.")
            let result = Schedules.runClean(schedule.items, settings: &settings, running: running) { print("  " + $0) }
            settings.save()
            list = Schedules.load()
            if let i = list.firstIndex(where: { $0.id == id }) {
                list[i].lastRun = Date().timeIntervalSince1970
                list[i].lastFreed = result.freed
                Schedules.save(list)
            }
            print("\(schedule.name): \(result.sentence)")
            return 0
        }
        if arguments.contains("--sign-in") { sleep(60) }   // let the Mac finish starting up first
        let result = Schedules.runClean(Schedules.savedSelection(settings), settings: &settings, running: running,
                                        source: arguments.contains("--sign-in") ? "Clean When You Sign In" : "Command Line") { print("  " + $0) }
        settings.save()
        print(result.sentence)
        return 0
    }

    /// One unattended cleaning at a time.
    private static func takeLock() -> Int32? {
        try? FileManager.default.createDirectory(atPath: Paths.appSupport, withIntermediateDirectories: true)
        let fd = open(Paths.appSupport + "/cleaning.lock", O_CREAT | O_RDWR, 0o600)
        guard fd >= 0 else { return nil }
        if flock(fd, LOCK_EX | LOCK_NB) != 0 { close(fd); return nil }
        return fd
    }
}

@MainActor
final class SchedulesState: ObservableObject {
    static let shared = SchedulesState()
    @Published var list: [Schedule] = Schedules.load()
    @Published var editing: Schedule?
    @Published var running: String?

    static var executable: String { Bundle.main.executablePath ?? "" }

    func save(_ schedule: Schedule) {
        if let i = list.firstIndex(where: { $0.id == schedule.id }) { list[i] = schedule } else { list.append(schedule) }
        commit()
    }

    func delete(_ schedule: Schedule) {
        list.removeAll { $0.id == schedule.id }
        commit()
    }

    func commit() {
        list.sort { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
        Schedules.save(list)
        if let problem = Schedules.apply(list, executable: SchedulesState.executable) {
            AppModel.shared.tell("Couldn't Set Up the Schedule", problem)
        }
    }

    func runNow(_ schedule: Schedule) {
        running = schedule.id
        let model = AppModel.shared
        var settings = model.settings
        let ids = schedule.items
        let running = settings.skipOpenPrograms ? AppModel.runningPrograms() : nil
        Task.detached(priority: .userInitiated) {
            let result = Schedules.runClean(ids, settings: &settings, running: running)
            let history = settings.cleanerHistory
            await MainActor.run {
                let state = SchedulesState.shared
                state.running = nil
                model.settings.cleanerHistory = history
                if let i = state.list.firstIndex(where: { $0.id == schedule.id }) {
                    state.list[i].lastRun = Date().timeIntervalSince1970
                    state.list[i].lastFreed = result.freed
                    Schedules.save(state.list)
                }
                model.showNotice("\(schedule.name): \(result.sentence)")
            }
        }
    }
}

struct SchedulesView: View {
    @ObservedObject var state = SchedulesState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        PageScroll {
            PageHeader(title: "Scheduled Cleaning", subtitle: "Clean chosen items on the days and at the time you pick, without opening Kodiak Cleaner.")
            HStack {
                Button("New Schedule") {
                    var fresh = Schedule(name: "")
                    fresh.items = Schedules.savedSelection(model.settings)
                    fresh.days = ["Sun"]
                    state.editing = fresh
                }
                .kcButton(.primary)
                Spacer()
            }
            if state.list.isEmpty {
                Card(title: "No Schedules Yet", subtitle: "A schedule cleans the items you pick on the days you pick, even while Kodiak Cleaner is closed. Advanced Cleaning items never run on a schedule. A Mac that's asleep at that time cleans when it wakes; one that's off waits for the next time.") {
                    EmptyView()
                }
            }
            ForEach(state.list) { schedule in card(schedule) }
            Caption("Each schedule is a launch agent in your Library (it shows on the Triggers page as app.kodiakcleaner.schedule). If you delete Kodiak Cleaner, its schedules remove themselves.")
        }
        .sheet(item: $state.editing) { schedule in Themed { ScheduleEditor(schedule: schedule) }.environmentObject(model) }
        .onAppear { state.list = Schedules.load() }
    }

    private func card(_ schedule: Schedule) -> some View {
        Card(title: schedule.name, subtitle: Schedules.describe(schedule)) {
            HStack(alignment: .center, spacing: 12) {
                VStack(alignment: .leading, spacing: 2) {
                    Caption(plural(schedule.items.count, "item") + (schedule.enabled ? Schedules.nextRun(schedule).map {
                        ". Next: \($0.formatted(date: .abbreviated, time: .shortened))."
                    } ?? "." : ". Turned off."))
                    if schedule.lastRun > 0 {
                        Caption("Last ran \(Date(timeIntervalSince1970: schedule.lastRun).formatted(date: .abbreviated, time: .shortened)), \(formatBytes(schedule.lastFreed)) freed.")
                    }
                }
                Spacer()
                Toggle("On", isOn: Binding(get: { schedule.enabled }, set: { on in
                    var changed = schedule
                    changed.enabled = on
                    state.save(changed)
                }))
                .toggleStyle(KCSwitchStyle()).labelsHidden().accessibilityLabel("\(schedule.name) On")
                Button(state.running == schedule.id ? "Cleaning…" : "Run Now") { state.runNow(schedule) }
                    .kcButton(.secondary).disabled(state.running != nil)
                Button("Edit") { state.editing = schedule }.kcButton(.secondary)
                Button("Delete") {
                    model.ask(DialogRequest(title: "Delete \(schedule.name)?", message: "The schedule stops and is removed. Nothing is cleaned.",
                                            confirm: "Delete", danger: true) { state.delete(schedule) })
                }
                .kcButton(.danger)
            }
        }
    }
}

/// New Schedule and Edit: name, weekly days or a day of the month, the time, and the items.
struct ScheduleEditor: View {
    @State var schedule: Schedule
    @ObservedObject var state = SchedulesState.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var time = Date()

    private var targets: [CleanTarget] { Cleaner.ordered(model.targets.filter(Schedules.schedulable), mode: "az") }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(state.list.contains { $0.id == schedule.id } ? "Edit Schedule" : "New Schedule").font(theme.display(22)).foregroundStyle(theme.text)
            TextField("Name", text: $schedule.name, prompt: Text("e.g. Weekly Cleanup")).kcField().frame(maxWidth: 320)
            Segmented(options: [("weekly", "Weekly"), ("monthly", "Monthly")],
                      selection: Binding(get: { schedule.monthly ? "monthly" : "weekly" }, set: { choice in
                          if choice == "monthly" { schedule.dayOfMonth = schedule.monthly ? schedule.dayOfMonth : 1 } else { schedule.dayOfMonth = 0 }
                      }))
            if schedule.monthly {
                HStack(spacing: 8) {
                    Caption("Day:")
                    Picker("Day", selection: $schedule.dayOfMonth) {
                        ForEach(1...31, id: \.self) { Text(Schedules.ordinal($0)).tag($0) }
                        Text("Last Day").tag(Schedules.lastDay)
                    }
                    .labelsHidden().frame(width: 120)
                }
            } else {
                HStack(spacing: 6) {
                    ForEach(Schedules.weekdays, id: \.self) { day in
                        let on = schedule.days.contains(day)
                        Button(day) {
                            if on { schedule.days.removeAll { $0 == day } } else { schedule.days.append(day) }
                        }
                        .kcButton(on ? .primary : .secondary)
                        .accessibilityAddTraits(on ? .isSelected : [])
                    }
                }
            }
            HStack(spacing: 8) {
                Caption("Time:")
                DatePicker("Time", selection: $time, displayedComponents: .hourAndMinute).labelsHidden()
                    .onChange(of: time) {
                        let parts = Calendar.current.dateComponents([.hour, .minute], from: time)
                        schedule.time = String(format: "%02d:%02d", parts.hour ?? 9, parts.minute ?? 0)
                    }
            }
            HStack {
                Text("\(schedule.items.count) of \(targets.count) Items").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Spacer()
                Button("Use the Cleaner's Ticks") { schedule.items = Schedules.savedSelection(model.settings) }.kcButton(.secondary)
            }
            ListBox {
                ForEach(Array(targets.enumerated()), id: \.element.id) { index, target in
                    TickRow(id: target.id, ticked: schedule.items.contains(target.id), title: "\(target.group): \(target.name)",
                            detail: target.description, trailing: "", alternate: index % 2 == 1) { on in
                        if on { if !schedule.items.contains(target.id) { schedule.items.append(target.id) } } else { schedule.items.removeAll { $0 == target.id } }
                    }
                }
            }
            .frame(minHeight: 220)
            let problems = Schedules.problems(schedule)
            HStack(spacing: 12) {
                if let first = problems.first { Caption(first) }
                Spacer()
                Button("Cancel") { state.editing = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Save") {
                    schedule.name = schedule.name.trimmingCharacters(in: .whitespaces)
                    state.save(schedule)
                    state.editing = nil
                }
                .kcButton(.primary).disabled(!problems.isEmpty)
            }
        }
        .padding(24)
        .frame(width: 640, height: 640)
        .background(theme.bg)
        .onAppear {
            if let (h, m) = Schedules.clock(schedule.time),
               let date = Calendar.current.date(bySettingHour: h, minute: m, second: 0, of: Date()) { time = date }
        }
    }
}
