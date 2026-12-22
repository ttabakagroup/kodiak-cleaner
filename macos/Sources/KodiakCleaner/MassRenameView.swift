import AppKit
import KodiakCore
import SwiftUI

/// Mass Rename (as the Windows and Linux editions): many files renamed by a pattern with a live preview, and Undo Last Rename.
/// Logic in KodiakCore/MassRename.swift.
@MainActor
final class MassRenameState: ObservableObject {
    static let shared = MassRenameState()
    @Published var folder: String = {
        let pictures = Paths.home + "/Pictures"
        return FileManager.default.fileExists(atPath: pictures) ? pictures : Paths.home
    }()
    @Published var filter = ""
    @Published var deep = false
    @Published var rules = MassRename.Rules() { didSet { replan() } }
    @Published var files: [MassRename.File] = []
    @Published var existing: [String: Set<String>] = [:]
    @Published var skipped: Set<String> = [] { didSet { replan() } }
    @Published var plan: [MassRename.PlanItem] = []
    @Published var working = false
    @Published var status = "Choose a folder and select Load Files. Nothing is renamed until you select Rename, and every new name is shown here first."
    @Published var canUndo = FileManager.default.fileExists(atPath: MassRename.journalPath)
    /// Simple (the Windows edition's one-click audit): Number Them, Name by Date Taken or Tidy the Names. Advanced starts from
    /// the same rules.
    @Published var simple = true { didSet { if simple { filter = ""; deep = false; usePreset(preset) } } }
    @Published var preset = "number"
    @Published var baseName = "" { didSet { if simple { usePreset(preset) } } }
    private var takenRead = false

    init() {
        simple = AppModel.shared.startsSimple("rename")
        if simple { rules = ToolViews.renameRules(preset) }
    }

    func usePreset(_ value: String) {
        preset = value
        rules = ToolViews.renameRules(value, baseName: baseName)
    }

    static let presetHelp = [
        // The Windows edition's wording (0.9.50).
        "number": "Holiday 001, Holiday 002 and so on, in name order. Left empty, the folder's name is used.",
        "taken": "2026-07-04 001: a photo's date taken, or the date it was changed when it has none.",
        "tidy": "my_holiday.trip.jpg becomes My Holiday Trip.jpg: underscores and dots in the name become spaces, and each word starts with a capital.",
    ]

    var ready: Int { plan.filter { $0.state == .ready }.count }
    var problems: Int { plan.filter { $0.state == .problem }.count }

    func replan() {
        guard !files.isEmpty else { plan = []; return }
        if MassRename.usesTaken(rules.pattern), !takenRead { readTaken(); return }
        plan = MassRename.plan(files, rules, existing: existing, skipped: skipped)
    }

    private func readTaken() {
        takenRead = true
        let list = files
        status = "Reading the dates the pictures were taken…"
        Task.detached(priority: .userInitiated) {
            let read = list.map { file -> MassRename.File in
                var copy = file
                copy.taken = MassRename.dateTaken(file.path)
                return copy
            }
            await MainActor.run {
                let state = MassRenameState.shared
                state.files = read
                state.status = "\(plural(read.count, "file")) loaded."
                state.replan()
            }
        }
    }

    func choose() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = false
        panel.directoryURL = URL(fileURLWithPath: folder)
        panel.prompt = "Choose"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        if let problem = MassRename.folderProblem(url.path) {
            AppModel.shared.tell("Choose Another Folder", problem)
            return
        }
        folder = url.path
        load()
    }

    func load(then message: String? = nil) {
        if let problem = MassRename.folderProblem(folder) {
            AppModel.shared.tell("Choose Another Folder", problem)
            return
        }
        working = true
        status = "Reading \(Paths.display(folder))…"
        let (root, deep, patterns) = (folder, deep, MassRename.filterPatterns(filter))
        Task.detached(priority: .userInitiated) {
            let found = MassRename.collect(root, deep: deep, patterns: patterns)
            await MainActor.run {
                let state = MassRenameState.shared
                state.working = false
                state.takenRead = false
                state.existing = found.existing
                state.files = found.files
                state.skipped = []
                state.canUndo = FileManager.default.fileExists(atPath: MassRename.journalPath)
                state.status = message ?? (found.files.isEmpty ? "No files here match. Change Files Like or choose another folder."
                                           : "\(plural(found.files.count, "file")) loaded. Untick any to leave them as they are.")
            }
        }
    }

    func rename() {
        let moves = plan.filter { $0.state == .ready }.map { MassRename.Move(from: $0.file.path, to: $0.newPath) }
        guard !moves.isEmpty else { return }
        let extra = problems > 0 ? " \(plural(problems, "file")) with a problem keep their names." : ""
        AppModel.shared.ask(DialogRequest(title: "Rename \(plural(moves.count, "File"))?",
                                          message: "\(plural(moves.count, "file")) get their new names.\(extra) Undo Last Rename can put the old names back.",
                                          confirm: "Rename", danger: false) {
            self.run("Renamed", pattern: self.rules.pattern) { MassRename.rename(moves, journal: MassRename.journalPath) }
        })
    }

    func undo() {
        guard let journal = MassRename.loadJournal(), !journal.moves.isEmpty else {
            canUndo = false
            AppModel.shared.tell("Nothing to Undo", "There's no rename to undo.")
            return
        }
        let when = journal.when.formatted(date: .abbreviated, time: .shortened)
        AppModel.shared.ask(DialogRequest(title: "Undo Last Rename?",
                                          message: "Put back the old names of \(plural(journal.moves.count, "file")) renamed \(when)? Files renamed again or removed since then are left alone.",
                                          confirm: "Undo", danger: false) {
            self.run("Put back the names of", pattern: nil) { MassRename.undo(journal, path: MassRename.journalPath) }
        })
    }

    /// pattern is nil for Undo Last Rename. Every run saves a report in Reports/Mass Rename (Ted 2026-12-16).
    private func run(_ verb: String, pattern: String?, _ work: @escaping @Sendable () -> MassRename.Outcome) {
        working = true
        status = "Renaming…"
        Task.detached(priority: .userInitiated) {
            let outcome = work()
            ToolReport.save("Mass Rename", pattern == nil ? "Undo Last Rename" : "Rename Files", MassRename.reportLines(outcome, pattern: pattern))
            await MainActor.run {
                let state = MassRenameState.shared
                var text = "\(verb) \(plural(outcome.done.count, "file"))."
                if !outcome.failed.isEmpty {
                    text += " \(plural(outcome.failed.count, "file")) kept their names."
                    AppModel.shared.tell("Some Files Kept Their Names",
                                         outcome.failed.prefix(12).map { "\(($0.path as NSString).lastPathComponent): \($0.reason)" }.joined(separator: "\n"))
                }
                state.load(then: text)
            }
        }
    }
}

struct MassRenameView: View {
    @ObservedObject var state = MassRenameState.shared
    @EnvironmentObject var model: AppModel
    @StateObject private var drag = TickDrag()
    @Environment(\.theme) private var theme

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            SimpleHeader(title: "Mass Rename", subtitle: "Rename many files at once by a pattern. Every new name is shown first, and Undo Last Rename puts the old names back.",
                         key: "rename", simple: $state.simple)
            HStack(spacing: 12) {
                Text("Folder").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Text(Paths.display(state.folder)).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).truncationMode(.middle)
                    .frame(maxWidth: .infinity, alignment: .leading)
                Button("Choose Folder…") { state.choose() }.kcButton(.secondary).disabled(state.working)
                if !state.simple {
                    Text("Files Like").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                    TextField("All Files", text: $state.filter).textFieldStyle(.roundedBorder).frame(width: 110)
                        .accessibilityLabel("Files Like").onSubmit { state.load() }
                    LabeledCheckbox(title: "Include Subfolders", isOn: $state.deep)
                }
                Button("Load Files") { state.load() }.kcButton(.primary).disabled(state.working)
            }
            if state.simple { simpleCard } else { rulesCard }
            Caption(state.status)
            HStack(spacing: 0) {
                Color.clear.frame(width: 40, height: 1)
                Text("Current Name").frame(maxWidth: .infinity, alignment: .leading)
                Text("New Name").frame(maxWidth: .infinity, alignment: .leading)
                Text("Status").frame(width: 200, alignment: .leading)
            }
            .font(theme.body(12, weight: .semibold)).foregroundStyle(theme.muted)
            ListBox {
                ForEach(Array(state.plan.enumerated()), id: \.element.id) { index, item in
                    row(item, alternate: index % 2 == 1)
                        .tickDragRow(item.file.path, drag: drag, isTicked: { !state.skipped.contains($0) }, apply: tick)
                }
                if state.plan.isEmpty {
                    Caption(state.working ? "Reading the folder…" : state.files.isEmpty ? "Load Files to see the new names here." : "Nothing to show.").padding(20)
                }
            }
            .tickDragOutline(drag, theme: theme)
            HStack(spacing: 12) {
                Button("Undo Last Rename") { state.undo() }.kcButton(.secondary).disabled(state.working || !state.canUndo)
                OpenReportsButton(tool: "Mass Rename", help: "Every rename and undo saves a report here")
                Spacer()
                Text("\(plural(state.ready, "file")) ready to rename" + (state.problems > 0 ? ", \(state.problems) with a problem" : ""))
                    .font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                // The filled main button last on the right, as Windows (speed and design audit, 2026-12-22).
                Button("Rename") { state.rename() }.kcButton(.primary).disabled(state.working || state.ready == 0)
            }
        }
        .padding(28)
        .onAppear { state.canUndo = FileManager.default.fileExists(atPath: MassRename.journalPath) }
    }

    private var simpleCard: some View {
        Card(title: "What to Do") {
            VStack(spacing: 8) {
                ForEach(ToolViews.presets, id: \.0) { option in
                    ChoiceCard(title: option.1, caption: MassRenameState.presetHelp[option.0] ?? "", picked: state.preset == option.0,
                               pick: { state.usePreset(option.0) }) {
                        if option.0 == "number" {
                            TextField("Name, like Holiday", text: $state.baseName).textFieldStyle(.roundedBorder)
                                .frame(maxWidth: 320).accessibilityLabel("New Name")
                        }
                    }
                }
            }
        }
    }

    private var rulesCard: some View {
        Card(title: "Rules") {
            HStack(spacing: 10) {
                Text("Pattern").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                TextField("{name}", text: $state.rules.pattern).textFieldStyle(.roundedBorder).accessibilityLabel("Pattern")
                    .help(MassRename.tokens.map { "\($0.0)  \($0.1)" }.joined(separator: "\n"))
                Menu("Examples") {
                    ForEach(MassRename.examples, id: \.0) { name, pattern in Button(name) { state.rules.pattern = pattern } }
                }
                .fixedSize()
            }
            Caption("Tokens: " + MassRename.tokens.map(\.0).joined(separator: ", ") + ". Hover over the pattern to see what each one becomes.")
            HStack(spacing: 10) {
                Text("Find").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                TextField("", text: $state.rules.find).textFieldStyle(.roundedBorder).accessibilityLabel("Find")
                Text("Replace With").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                TextField("", text: $state.rules.replace).textFieldStyle(.roundedBorder).accessibilityLabel("Replace With")
                LabeledCheckbox(title: "Match Case", isOn: $state.rules.matchCase)
                LabeledCheckbox(title: "Regular Expression", isOn: $state.rules.useRegex)
            }
            HStack(spacing: 14) {
                picker("Letter Case", MassRename.cases, $state.rules.letterCase)
                picker("Extension", MassRename.extensions, $state.rules.extensionRule)
                TextField("jpg", text: $state.rules.newExtension).textFieldStyle(.roundedBorder).frame(width: 70)
                    .disabled(state.rules.extensionRule != "changeto").accessibilityLabel("New Extension")
                LabeledCheckbox(title: "Tidy Spaces", isOn: $state.rules.tidySpaces)
                Spacer()
            }
            HStack(spacing: 14) {
                stepper("Start At", $state.rules.start, -999_999...999_999)
                stepper("Count By", $state.rules.step, -1000...1000)
                stepper("Digits", $state.rules.digits, 1...12)
                picker("Number in Order Of", MassRename.orders, $state.rules.order)
                Spacer()
                Button("Reset Rules") { state.rules = MassRename.Rules() }.kcButton(.secondary)
            }
        }
    }

    private func picker(_ title: String, _ options: [(String, String)], _ selection: Binding<String>) -> some View {
        Picker(title, selection: selection) {
            ForEach(options, id: \.0) { key, label in Text(label).tag(key) }
        }
        .font(theme.body(13)).fixedSize()
    }

    private func stepper(_ title: String, _ value: Binding<Int>, _ range: ClosedRange<Int>) -> some View {
        HStack(spacing: 6) {
            Text(title).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            TextField("", value: value, format: .number).textFieldStyle(.roundedBorder).frame(width: 64).accessibilityLabel(title)
            Stepper(title, value: value, in: range).labelsHidden()
        }
    }

    private func tick(_ ids: [String], _ on: Bool) {
        if on { state.skipped.subtract(ids) } else { state.skipped.formUnion(ids) }
    }

    private func color(_ s: MassRename.State) -> Color {
        switch s {
        case .ready: return theme.text
        case .problem: return theme.danger
        default: return theme.muted
        }
    }

    private func row(_ item: MassRename.PlanItem, alternate: Bool) -> some View {
        let ticked = !state.skipped.contains(item.file.path)
        return HStack(spacing: 10) {
            Toggle(item.file.name, isOn: Binding(get: { ticked }, set: { tick([item.file.path], $0) })).toggleStyle(KCCheckboxStyle()).labelsHidden()
            Text(item.file.name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).truncationMode(.middle)
                .frame(maxWidth: .infinity, alignment: .leading)
            Text(item.newName).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).lineLimit(1).truncationMode(.middle)
                .frame(maxWidth: .infinity, alignment: .leading)
            Label(item.note.isEmpty ? item.state.rawValue : item.note,
                  systemImage: item.state == .ready ? "checkmark.circle" : item.state == .problem ? "exclamationmark.triangle" : "minus.circle")
                .font(theme.body(12)).foregroundStyle(color(item.state)).lineLimit(1)
                .frame(width: 200, alignment: .leading)
        }
        .padding(.horizontal, 12).padding(.vertical, 6)
        .background(alternate ? theme.rowAlt : Color.clear)
        .contentShape(Rectangle())
        .onTapGesture { tick([item.file.path], !ticked) }
        .help(item.file.path)
        .contextMenu { Button("Show in Finder") { model.reveal(item.file.path) } }
    }
}
