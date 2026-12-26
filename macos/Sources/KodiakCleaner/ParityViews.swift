import AppKit
import KodiakCore
import SwiftUI

/// A search box with a clear X (shown while there's text) and Esc to clear, as in every Windows and Linux search box.
/// `focusRequest` going up moves the keyboard into it (Cmd+F, Cmd+K).
struct SearchField: View {
    var prompt = "Search"
    @Binding var text: String
    var focusRequest = 0
    var width: CGFloat? = 220
    var onSubmit: () -> Void = {}
    @FocusState private var focused: Bool
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(spacing: 6) {
            Image(systemName: "magnifyingglass").foregroundStyle(theme.muted).accessibilityHidden(true)
            TextField(prompt, text: $text, prompt: Text(prompt))
                .textFieldStyle(.plain).foregroundStyle(theme.text).font(theme.body(13))
                .focused($focused)
                .onSubmit(onSubmit)
                .onExitCommand { text = "" }
            if !text.isEmpty {
                Button { text = ""; focused = true } label: {
                    Image(systemName: "xmark.circle.fill").foregroundStyle(theme.muted)
                }
                .buttonStyle(.plain)
                .help("Clear")
                .accessibilityLabel("Clear the Search")
            }
        }
        .padding(.horizontal, 10).padding(.vertical, 6)
        .frame(width: width)
        .frame(maxWidth: width == nil ? .infinity : nil)
        .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.surface))
        .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(focused ? theme.focusRing : theme.controlBorder, lineWidth: 1))
        .onChange(of: focusRequest) { focused = true }
    }
}

// MARK: Sidebar

/// Logo, Find a Tool, Favorites, Tools under their headings (Group the Tools) or A to Z, then System Information, Settings
/// and About (Ted, 2026-12-06, as the Windows edition 0.9.42 and Linux). Right-click a page to pin it or hide it.
struct Sidebar: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @Environment(\.motion) private var motion
    /// The 3 pt accent bar beside the open tool glides from the old tool to the new one (Windows 0.9.52).
    @Namespace private var bar

    private var query: String { model.toolSearch.trimmingCharacters(in: .whitespaces) }

    private var matches: [Page] {
        Page.tools.filter { !model.hiddenTools.contains($0.rawValue) && ToolGroups.matches(key: $0.rawValue, title: $0.title, query: query) }
            .sorted { $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedAscending }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Button { model.page = .home } label: {
                HStack(spacing: 10) {
                    LogoView(size: 40)
                    // One line, as Windows and Linux (audit 2026-12-15: it wrapped onto two).
                    HStack(spacing: 5) {
                        Text("Kodiak").foregroundStyle(theme.brand1)
                        Text("Cleaner").foregroundStyle(theme.brand2)
                    }
                    .font(theme.display(21))
                    .lineLimit(1)
                    .minimumScaleFactor(0.75)
                }
            }
            .buttonStyle(.plain)
            .focusEffectDisabled()
            .accessibilityLabel("Kodiak Cleaner, Getting Started")
            .padding(.bottom, 10)

            SearchField(prompt: "Find a Tool (⌘K)", text: $model.toolSearch, focusRequest: model.findToolRequest, width: nil) {
                if let first = matches.first { open(first) } else if !query.isEmpty { searchSettings() }
            }
            .help("Find a Tool (⌘K)")
            .padding(.bottom, 6)

            ScrollView {
                VStack(alignment: .leading, spacing: 4) {
                    if !query.isEmpty {
                        ForEach(matches, id: \.self) { item($0) }
                        if matches.isEmpty {
                            Caption("No tools match. Hidden tools can be turned back on in Settings > Tools.").padding(.leading, 10)
                            // Search Settings (Windows 0.9.52): look for the words in Settings instead.
                            Button("Search Settings for \u{201C}\(query)\u{201D}") { searchSettings() }
                                .kcButton(.link).padding(.leading, 10).padding(.top, 4)
                        }
                    } else {
                        let favorites = model.favoriteKeys.compactMap(Page.init(rawValue:))
                        if !favorites.isEmpty {
                            heading("Favorites", top: 2)
                            ForEach(favorites, id: \.self) { item($0) }
                        }
                        let all = model.toolKeys
                        let more = model.settings.shortSidebar ? all.filter(ToolGroups.inMore) : []
                        let tools = all.filter { !more.contains($0) }
                        if !tools.isEmpty {
                            heading("Tools", top: 12)
                            toolList(tools)
                        }
                        // More Tools (audit 2026-12-24, as Windows and Linux): folded at first, open while one of its tools shows.
                        if !more.isEmpty {
                            Button {
                                model.settings.moreToolsOpen.toggle()
                            } label: {
                                HStack(spacing: 4) {
                                    Image(systemName: model.settings.moreToolsOpen || more.contains(model.page.rawValue) ? "chevron.down" : "chevron.right")
                                        .font(.system(size: 9, weight: .semibold))
                                    Text("More Tools (\(more.count))").font(theme.body(11, weight: .semibold))
                                }
                                .foregroundStyle(theme.muted)
                                .frame(minHeight: 24)
                                .contentShape(Rectangle())
                            }
                            .buttonStyle(.plain)
                            .padding(.leading, 10).padding(.top, 12)
                            .help("Show or hide the tools most people use now and then")
                            if model.settings.moreToolsOpen || more.contains(model.page.rawValue) { toolList(more) }
                        }
                    }
                }
            }
            .scrollIndicators(.never)
            Spacer(minLength: 0)
            if model.plan.isSupporter && model.settings.showBadge {
                Chip(text: model.plan.badgeText, icon: "heart.fill").padding(.leading, 10).padding(.bottom, 6)
            }
            Rectangle().fill(theme.line).frame(height: 1).padding(.vertical, 6)
            item(.sysinfo, menu: false)
            item(.settings, menu: false)
            item(.about, menu: false)
            HStack {
                Text(AppInfo.versionName).font(theme.body(11)).foregroundStyle(theme.muted)
                Spacer()
                Button { Sidebar.fitToScreen() } label: { Image(systemName: "arrow.up.left.and.arrow.down.right") }
                    .buttonStyle(.plain).foregroundStyle(theme.muted)
                    .help("Fit the window to this screen: the size every tool was laid out for, or the whole screen when it's small")
                    .accessibilityLabel("Fit Window to Screen")
            }
            .padding(.leading, 10).padding(.top, 6)
        }
        .padding(.horizontal, 14)
        .padding(.top, 20)
        .padding(.bottom, 14)
        .frame(width: 220 * max(1, theme.scale))
        .frame(maxHeight: .infinity)
        .background(Rectangle().fill(theme.sidebarFill))
        // The highlight cross-fades and the bar glides when another tool opens.
        .animation(motion ? Motion.sidebar : nil, value: model.page)
    }

    /// Fit to Screen (as the Windows and Linux editions): the comfortable size centered, or the whole visible screen.
    static func fitToScreen() {
        guard let window = NSApp.keyWindow ?? NSApp.windows.first(where: \.isVisible), let screen = window.screen ?? NSScreen.main else { return }
        let area = screen.visibleFrame
        let (w, h, fill) = WindowFit.fit(areaWidth: area.width, areaHeight: area.height, scale: Double(AppModel.shared.settings.textSize) / 100)
        let frame = fill ? area : NSRect(x: area.midX - w / 2, y: area.midY - h / 2, width: w, height: h)
        window.setFrame(frame, display: true, animate: AppModel.shared.settings.animations)
    }

    @ViewBuilder private func toolList(_ tools: [String]) -> some View {
        if model.settings.groupTools {
            ForEach(ToolGroups.grouped(tools), id: \.group) { group in
                Text(group.group).font(theme.body(11)).foregroundStyle(theme.muted)
                    .padding(.leading, 10).padding(.top, 6)
                    .accessibilityAddTraits(.isHeader)
                ForEach(group.keys.compactMap(Page.init(rawValue:)), id: \.self) { item($0) }
            }
        } else {
            ForEach(tools.compactMap(Page.init(rawValue:)), id: \.self) { item($0) }
        }
    }

    private func heading(_ title: String, top: CGFloat) -> some View {
        Text(title).font(theme.body(11, weight: .semibold)).foregroundStyle(theme.muted)
            .padding(.leading, 10).padding(.top, top)
            .accessibilityAddTraits(.isHeader)
    }

    private func searchSettings() {
        let words = query
        model.toolSearch = ""
        model.searchSettings(words)
    }

    private func open(_ page: Page) {
        model.page = page
        model.toolSearch = ""
    }

    private func item(_ page: Page, menu: Bool = true) -> some View {
        Button { open(page) } label: {
            Label(page.title, systemImage: page.icon).labelStyle(SidebarLabelStyle())
        }
        .kcButton(.nav(selected: model.page == page))
        .onHover { ReadyToolsRunner.shared.hovered(page, $0) }   // Ready Tools: resting on a tool gets it ready
        .overlay(alignment: .leading) {
            if model.page == page {
                Capsule().fill(theme.accent).frame(width: 3, height: 18)
                    .matchedGeometryEffect(id: "bar", in: bar)
                    .allowsHitTesting(false)
            }
        }
        .accessibilityAddTraits(model.page == page ? .isSelected : [])
        .contextMenu {
            if menu {
                if model.isFavorite(page) {
                    Button("Remove from Favorites") { model.setFavorite(page, false) }
                } else {
                    Button("Add to Favorites") { model.setFavorite(page, true) }
                }
                Button("Hide from Sidebar") { model.setToolHidden(page, true) }
            }
        }
    }
}

// MARK: Check My Mac

struct CheckupView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    private var results: [CheckResult] { model.checkupResults }
    private var checkedAt: Date? { model.checkupAt }
    private var checking: Bool { model.checkupRunning }

    var body: some View {
        PageScroll {
            PageHeader(title: "Check My Mac", subtitle: "A quick look at what keeps this Mac fast and healthy. Checking changes nothing; Fix What It Can acts only after you say yes.")
            // Laid out as the Troubleshooter (Ted, 2026-12-24, as Windows and Linux): the question, the short answer and the big Check
            // Now, centered. The results and Full Tune-Up show after a check; Open Reports and Fix What It Can are in Advanced.
            ScanCard(question: "Is Your Mac in Good Shape?",
                     headline: checking ? "Checking…" : results.isEmpty
                        ? "Press Check Now to look over your Mac. Nothing is changed until you pick a fix." : Checkup.summary(results),
                     button: ScanNowButton(label: results.isEmpty ? "Check Now" : "Check Again",
                                           help: "Looks over free space, cleaning, startup items, the Trash, restarts and the battery. Changes nothing.",
                                           busy: checking, percent: nil) { model.runCheckup(report: true) },
                     middle: {
                         if let checkedAt, !checking {
                             Caption("Checked at \(checkedAt.formatted(date: .omitted, time: .shortened)). Nothing was changed.")
                         }
                     }, under: { EmptyView() })
            if !results.isEmpty {
                HStack(spacing: 12) {
                    Spacer(minLength: 0)
                    Button { model.fullTuneUp(results) } label: { Label("Full Tune-Up", systemImage: "star.fill") }
                        .kcButton(.primary).disabled(checking)
                }
                ForEach(results) { result in card(result) }
                // Your Results So Far (audit 2026-12-24, as Windows and Linux): what really changed on this Mac, measured.
                if !model.checkupGains.isEmpty {
                    Card(title: "Your Results So Far") {
                        ForEach(model.checkupGains) { line in
                            VStack(alignment: .leading, spacing: 2) {
                                Text(line.title).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                                Text(line.detail).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                            }
                        }
                        Caption("Measured on this Mac: every cleaning's record, the startup programs at your first check, and the starts Boot Timer saw.")
                    }
                }
                AdvancedSection {
                    HStack(spacing: 12) {
                        OpenReportsButton(tool: "Check My Mac", help: "Every check, fix and tune-up you start saves a report here")
                        Button { model.fixWhatItCan(ToolViews.fixes(results)) } label: { Label("Fix What It Can", systemImage: "checkmark") }
                            .kcButton(.secondary).disabled(checking || ToolViews.fixes(results).isEmpty)
                        Spacer(minLength: 0)
                    }
                }
            }
        }
    }

    private func card(_ result: CheckResult) -> some View {
        let (icon, color, word): (String, Color, String) = switch result.level {
        case .warning: ("exclamationmark.octagon.fill", theme.danger, "Needs Attention")
        case .notice: ("exclamationmark.triangle.fill", theme.warnText, "Suggestion")
        case .good: ("checkmark.circle.fill", theme.success, "Good")
        }
        let page = Page(rawValue: result.actionPage)
        return HStack(alignment: .center, spacing: 14) {
            Image(systemName: icon).font(.system(size: 22)).foregroundStyle(color).accessibilityLabel(word)
            VStack(alignment: .leading, spacing: 3) {
                Text(result.title).font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text)
                Text(result.detail).font(theme.body(13)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 10)
            if let page, !result.actionLabel.isEmpty, !model.hiddenTools.contains(page.rawValue) || page == .sysinfo {
                Button(result.actionLabel) { model.page = page }.kcButton(.secondary)
            }
        }
        .padding(16)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
        .overlay(RoundedRectangle(cornerRadius: theme.radiusCard)
            .strokeBorder(result.level == .warning ? theme.dangerBorder : theme.line, lineWidth: 1))
        .accessibilityElement(children: .combine)
    }

}

// MARK: Undo Center

/// Shown in Settings > Undo Center (under Protect, as the Windows edition's 0.9.42).
struct UndoView: View {
    var embedded = false
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var statuses: [String: String] = [:]

    /// Every way to undo what Kodiak Cleaner changed, A to Z.
    private var places: [(title: String, about: String, folder: String, noun: String, button: String, action: () -> Void)] {
        [
            ("Big Cleanings", "When Big Cleaning Safeguard backs up a big cleaning first, its files are in one ZIP here for 7 days. Open the ZIP to copy a file back.",
             BigCleaning.backupsFolder, "backup", "Open Big Cleanings Folder", {
                 try? FileManager.default.createDirectory(atPath: BigCleaning.backupsFolder, withIntermediateDirectories: true)
                 NSWorkspace.shared.open(URL(fileURLWithPath: BigCleaning.backupsFolder))
             }),
            ("Hosts File", "A copy of /etc/hosts is kept before Hosts File changes it, so the last one can be put back.",
             HostsFile.backupsFolder, "backup", "Restore Last Backup", {
                 model.page = .hosts
                 HostsFileState.shared.load()
                 HostsFileState.shared.restoreLast()
             }),
            ("Mass Rename", "The last rename Mass Rename did, so the old names can be put back.",
             MassRename.journalPath, "file", "Undo Last Rename", {
                 model.page = .rename
                 MassRenameState.shared.undo()
             }),
            ("Programs", "Every app Kodiak Cleaner uninstalled. Put Back moves it from the Trash to where it was.",
             Programs.historyFile, "app", "Open Changes Made Here", {
                 ProgramsState.shared.history = Programs.history()
                 model.page = .programs
                 ProgramsState.shared.showHistory = true
             }),
            ("Trash", "Files you moved to the Trash can be put back from it until it's emptied. Cleaning the Trash empties it for good.",
             Paths.home + "/.Trash", "item", "Open the Trash", { openLink(URL(fileURLWithPath: Paths.home + "/.Trash")) }),
            ("Triggers", "Every launch agent, daemon, cron job or shell file Kodiak Cleaner turned off or removed, with a backup copy. Restore puts it back.",
             Paths.triggersHistory, "backup", "Open Triggers History", {
                 model.loadTriggers()
                 model.sheet = .triggersHistory
             }),
        ]
    }

    var body: some View {
        if embedded { content } else { PageScroll { content } }
    }

    private var content: some View {
        VStack(alignment: .leading, spacing: 16) {
            PageHeader(title: "Undo Center", subtitle: "Every way to put back what Kodiak Cleaner changed, in one place, with how many backups each holds.")
            ForEach(places, id: \.title) { place in
                Card(title: place.title, subtitle: place.about) {
                    HStack(spacing: 10) {
                        Text(statuses[place.title] ?? "Counting…").font(theme.body(13)).foregroundStyle(theme.text)
                        Spacer()
                        Button(place.button, action: place.action).kcButton(.secondary)
                    }
                }
            }
            Caption("Files the Cleaner removes are deleted, not moved to the Trash, so they can't be brought back here.")
        }
        .onAppear(perform: count)
    }

    private func count() {
        let list = places.map { ($0.title, $0.folder, $0.noun) }
        Task.detached(priority: .utility) {
            var found: [String: String] = [:]
            for (title, folder, noun) in list {
                if folder == MassRename.journalPath {
                    let moves = MassRename.loadJournal()?.moves.count ?? 0
                    found[title] = moves > 0 ? "\(moves) \(moves == 1 ? "file" : "files") renamed last time." : "Nothing saved yet."
                } else if folder == Programs.historyFile {
                    let entries = Programs.history().filter { !$0.restored }
                    found[title] = UndoPlaces.describe(count: entries.count, newest: entries.first.map { Date(timeIntervalSince1970: $0.date) }, noun: noun)
                } else {
                    found[title] = FS.isDenied(folder) ? "Needs Full Disk Access to count." : UndoPlaces.status(folder, noun: noun)
                }
            }
            let counted = found
            await MainActor.run { statuses = counted }
        }
    }
}

// MARK: System Information

struct SystemInfoView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var sections: [SystemInfo.Section] = []

    var body: some View {
        PageScroll {
            PageHeader(title: "System Information", subtitle: "A quick look at this Mac. Nothing leaves it, and no names or serial numbers are read.")
            HStack(spacing: 12) {
                Button("Copy All") {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(SystemInfo.asText(sections), forType: .string)
                    model.showNotice("System Information copied.")
                }
                .kcButton(.secondary).disabled(sections.isEmpty)
                Button("Refresh") { load() }.kcButton(.secondary)
            }
            if sections.isEmpty { Caption("Reading this Mac's details…") }
            ForEach(sections, id: \.title) { section in
                Card(title: section.title) {
                    ForEach(Array(section.rows.enumerated()), id: \.offset) { _, row in
                        HStack(alignment: .top, spacing: 12) {
                            Text(row.0).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).frame(width: 150, alignment: .leading)
                            Text(row.1).font(theme.body(13)).foregroundStyle(theme.text).textSelection(.enabled)
                            Spacer(minLength: 0)
                        }
                        .accessibilityElement(children: .combine)
                    }
                }
            }
        }
        .onAppear { if sections.isEmpty { load() } }
    }

    private func load() {
        Task.detached(priority: .userInitiated) {
            let found = SystemInfo.sections()
            await MainActor.run { sections = found }
        }
    }
}

// MARK: Clean Everything

/// Every Cleaner item on this Mac in one list: the recommended ones ticked, the ones with a caution left out with the reason.
/// The ticks are saved for next time (Ted, 2026-12-06; the Windows edition's Clean Everything window).
struct CleanEverythingView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var ticked: Set<String> = []
    private var targets: [CleanTarget] {
        Cleaner.ordered(model.targets, mode: "az", selected: [], history: [:], sizes: [:])
    }

    var body: some View {
        let leftOut = Cleaner.everythingLeftOut(model.targets)
        VStack(alignment: .leading, spacing: 12) {
            Text("Clean Everything").font(theme.display(22)).foregroundStyle(theme.text)
            Caption("Every item Kodiak Cleaner can clean on this Mac. The recommended ones are ticked; the ones that can sign you out or remove something you may want are left out, with the reason. Your ticks are kept for next time.")
            HStack(spacing: 10) {
                Text("\(ticked.count) of \(targets.count) Ticked").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Spacer()
                Button("Use Recommended") { ticked = Set(Cleaner.everythingRecommended(model.targets)) }.kcButton(.secondary)
            }
            ScrollView {
                LazyVStack(spacing: 0) {
                    ForEach(targets) { target in
                        let on = ticked.contains(target.id)
                        HStack(alignment: .top, spacing: 10) {
                            Toggle(target.name, isOn: Binding(get: { on }, set: { tick(target, $0) }))
                                .toggleStyle(KCCheckboxStyle()).labelsHidden()
                            VStack(alignment: .leading, spacing: 2) {
                                Text("\(target.group): \(target.name)").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                                if let why = leftOut[target.id] {
                                    Text("Why It's Left Out: \(why)").font(theme.body(12)).foregroundStyle(theme.warnText)
                                        .fixedSize(horizontal: false, vertical: true)
                                }
                            }
                            Spacer(minLength: 0)
                        }
                        .padding(.horizontal, 12).padding(.vertical, 8)
                        .contentShape(Rectangle())
                        .onTapGesture { tick(target, !on) }
                        .overlay(alignment: .bottom) { Rectangle().fill(theme.rowLine).frame(height: 1) }
                    }
                }
            }
            .frame(minHeight: 320)
            .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
            HStack(spacing: 12) {
                Spacer()
                Button("Cancel") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Clean Everything") {
                    let ids = targets.map(\.id).filter { ticked.contains($0) }
                    model.settings.cleanEverything = ids
                    model.sheet = nil
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { model.cleanEverything(ids) }
                }
                .kcButton(.danger).disabled(ticked.isEmpty)
            }
        }
        .padding(24)
        .frame(width: 680, height: 600)
        .background(theme.bg)
        .onAppear { ticked = Set(Cleaner.everythingChosen(model.targets, saved: model.settings.cleanEverything)) }
    }

    private func tick(_ target: CleanTarget, _ on: Bool) {
        if on && !target.warning.isEmpty {
            model.ask(DialogRequest(title: "\(target.name)?", message: target.warning, confirm: "Tick It", danger: true, delete: false) {
                ticked.insert(target.id)
            })
        } else if on {
            ticked.insert(target.id)
        } else {
            ticked.remove(target.id)
        }
    }
}
