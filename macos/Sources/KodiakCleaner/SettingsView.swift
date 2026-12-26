import AppKit
import KodiakCore
import SwiftUI

/// Settings, with its own sidebar: General, Cleaning, Triggers, Tools, Appearance, Supporter, Contact and Feedback, then
/// Protect (Application, Guards and Lock, Undo Center), then Help
/// (Changelog, Privacy Policy, Terms of Use), and Developer last in development builds.
struct SettingsView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    private var entries: [(SettingsPage?, String, String)] {
        var list: [(SettingsPage?, String, String)] = [
            // The same pages, names and headings as Windows' Settings (polish audit, Ted 2026-12-22): no heading over the first
            // group, then Personalize, Protect and Help. Triggers and Changelog are the Mac's own (Windows has no Triggers and
            // shows its changelog in About).
            (.general, "General", "gearshape"),
            (.cleaning, "Cleaning", "sparkles"),
            (.tools, "Tools", "sidebar.left"),
            (.triggers, "Triggers", "bolt.horizontal.circle"),
            (.updates, "Updates", "arrow.down.circle"),
            (.advanced, "Advanced", "slider.horizontal.3"),
            (nil, "Personalize", ""),
            (.appearance, "Appearance", "paintpalette"),
            (.supporter, "Supporter", "heart"),
            (nil, "Protect", ""),
            (.application, "Backups", "folder"),
            (.guards, "Guards and Lock", "lock.shield"),
            (.undo, "Undo Center", "arrow.uturn.backward.circle"),
            (nil, "Help", ""),
            (.changelog, "Changelog", "clock.arrow.circlepath"),
            (.feedback, "Contact and Feedback", "envelope"),
            (.privacy, "Privacy Policy", "hand.raised"),
            (.terms, "Terms of Use", "doc.text"),
        ]
        if AppInfo.hasDeveloperTools { list.append((.developer, "Developer", "hammer")) }
        guard model.settings.settingsSort == "a-z" else { return list }
        // A to Z sorts the pages under each heading; the headings keep their place.
        var sorted: [(SettingsPage?, String, String)] = []
        var group: [(SettingsPage?, String, String)] = []
        for entry in list {
            if entry.0 == nil {
                sorted += group.sorted { $0.1.localizedCaseInsensitiveCompare($1.1) == .orderedAscending }
                group = []
                sorted.append(entry)
            } else {
                group.append(entry)
            }
        }
        return sorted + group.sorted { $0.1.localizedCaseInsensitiveCompare($1.1) == .orderedAscending }
    }

    /// Sort By (Ted, 2026-10-23, as in the Windows edition): Default keeps General first; A to Z sorts each heading's pages.
    static let sorts = [("default", "Default"), ("a-z", "A to Z")]

    /// The search box's words ("" when empty); typing opens the first page with a match when the open one has none.
    private var query: Binding<String> {
        Binding(get: { model.settingsFilter ?? "" }, set: { text in
            model.settingsFilter = text.isEmpty ? nil : text
            let results = model.settingsResults(text)
            let pages = (results.matches + results.similar + results.recent + results.mostChanged).map(\.page)
            if !SettingsFilter.words(text).isEmpty, let first = pages.first, !pages.contains(model.settingsPage.rawValue),
               let page = SettingsPage(rawValue: first) {
                model.settingsPage = page
            }
        })
    }

    private var searching: Bool { !SettingsFilter.words(model.settingsFilter ?? "").isEmpty }

    var body: some View {
        HStack(spacing: 0) {
            ScrollView(.vertical) { nav }
            .frame(width: 210 * max(1, theme.scale))
            .background(theme.surfaceAlt)
            Rectangle().fill(theme.line).frame(width: 1)
            ScrollViewReader { proxy in
                PageScroll {
                    page
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Copyright © \(String(Calendar.current.component(.year, from: Date()))) TED TABAKA.")
                        Text("Free and open source under the MIT License.")
                    }
                    .font(theme.body(11)).foregroundStyle(theme.muted).padding(.top, 10)
                }
                .environment(\.settingsFocus, model.settingsFocus)
                .environment(\.settingsShown, shown)
                .environment(\.settingsFilterNote, shown == nil ? nil : SettingsFilterNote(words: model.settingsFilter ?? "",
                                                                                                 showAll: { model.settingsUnfiltered = true }))
                .environment(\.settingsChanged, { title in model.noteSettingChanged(title) })
                // Search Settings: scroll to what it found, mark it for a moment, then let it go.
                .onChange(of: model.settingsFocus) { reveal(proxy) }
                .onAppear { reveal(proxy) }
            }
        }
    }

    /// The search box, Sort By, the search's sections (Recent, Most Changed, Exact Matches, Similar Settings, each with its
    /// title, as the Windows edition), then the pages (hidden while searching).
    private var nav: some View {
        let results = model.settingsResults(model.settingsFilter ?? "")
        let sections = [("Recent", results.recent), ("Most Changed", results.mostChanged),
                        ("Exact Matches", results.matches), ("Similar Settings", results.similar)].filter { !$0.1.isEmpty }
        return VStack(alignment: .leading, spacing: 3) {
                SearchField(prompt: "Search settings", text: query, width: nil) {
                    if let first = (results.recent + results.mostChanged + results.matches + results.similar).first {
                        model.openSettingResult(first)
                    }
                }
                .padding(.bottom, 6)
                .accessibilityLabel("Search Settings")
                Menu {
                    ForEach(SettingsView.sorts, id: \.0) { key, label in
                        Button {
                            model.settings.settingsSort = key
                        } label: {
                            if model.settings.settingsSort == key { Label(label, systemImage: "checkmark") } else { Text(label) }
                        }
                    }
                } label: {
                    Text("Sort By: \(SettingsView.sorts.first { $0.0 == model.settings.settingsSort }?.1 ?? "Default")")
                }
                .menuStyle(.button)
                .kcButton(.secondary)
                .fixedSize()
                .padding(.bottom, 4)
                ForEach(Array(sections.enumerated()), id: \.offset) { index, section in
                    if index > 0 { Rectangle().fill(theme.line).frame(height: 1).padding(.vertical, 4) }
                    Text(section.0).font(theme.body(11, weight: .semibold)).foregroundStyle(theme.muted)
                        .padding(.leading, 10).padding(.top, 6)
                    ForEach(section.1, id: \.key) { entry in resultButton(entry) }
                }
                if searching && sections.isEmpty {
                    Caption("No settings match.").padding(.leading, 10)
                }
                if !searching && !sections.isEmpty { Rectangle().fill(theme.line).frame(height: 1).padding(.vertical, 4) }
                if !searching {
                    ForEach(Array(entries.enumerated()), id: \.offset) { _, entry in
                        if let page = entry.0 {
                            Button { model.settingsFilter = nil; model.settingsPage = page } label: { Label(entry.1, systemImage: entry.2).labelStyle(SidebarLabelStyle()) }
                                .kcButton(.nav(selected: model.settingsPage == page))
                                .accessibilityAddTraits(model.settingsPage == page ? .isSelected : [])
                        } else {
                            Text(entry.1).font(theme.body(11, weight: .semibold)).foregroundStyle(theme.muted)
                                .padding(.leading, 10).padding(.top, 10)
                        }
                    }
                }
                // Use Defaults (Ted 2026-12-19, as Windows and Linux): always in sight; it deletes nothing.
                if !searching {
                    Button { useDefaults(model) } label: { Label("Use Defaults", systemImage: "arrow.counterclockwise").labelStyle(SidebarLabelStyle()) }
                        .kcButton(.nav(selected: false))
                        .help("Put every setting back to its default. Nothing is deleted.")
                        .padding(.top, 12)
                }
                Spacer()
            }
            .padding(.horizontal, 12).padding(.vertical, 18)
    }

    private func resultButton(_ entry: SettingsSearch.Entry) -> some View {
        let place = entry.pageTitle + (entry.card.isEmpty || entry.card == entry.title ? "" : " \u{203A} " + entry.card)
        return Button { model.openSettingResult(entry) } label: {
            VStack(alignment: .leading, spacing: 1) {
                Text(entry.title).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1)
                Text(place).font(theme.body(10)).foregroundStyle(theme.muted).lineLimit(1)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .kcButton(.nav(selected: false))
        .help("\(entry.title) (\(place))")
        .accessibilityLabel("\(entry.title), \(place)")
    }

    /// While Search Settings filters the page: the cards and switches it keeps (nil = the whole page).
    private var shown: Set<String>? {
        guard let words = model.settingsFilter, !model.settingsUnfiltered else { return nil }
        let name = entries.first { $0.0 == model.settingsPage }?.1 ?? ""
        return SettingsIndex.shown(words, page: model.settingsPage, name: name, related: model.settings.searchShowSimilar)
    }

    private func reveal(_ proxy: ScrollViewProxy) {
        guard let focus = model.settingsFocus else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
            withAnimation(model.settings.animations ? Motion.rise : nil) { proxy.scrollTo("setting-" + focus, anchor: .center) }
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.8) {
            if model.settingsFocus == focus { model.settingsFocus = nil }
        }
    }

    @ViewBuilder private var page: some View {
        switch model.settingsPage {
        case .general: GeneralSettings()
        case .cleaning: CleaningSettings()
        case .triggers: TriggersSettings()
        case .tools: ToolsSettings()
        case .updates: UpdatesSettings()
        case .appearance: AppearanceSettings()
        case .supporter: SupporterSettings()
        case .feedback: FeedbackSettings()
        case .application: ApplicationSettings(advanced: false)
        case .advanced: ApplicationSettings(advanced: true)
        case .guards: GuardsSettings()
        case .undo: UndoView(embedded: true)
        case .changelog:
            PageHeader(title: "Changelog", subtitle: "Every change, newest first.")
            MarkdownView(text: Changelog.text())
        case .privacy:
            PageHeader(title: "Privacy Policy", subtitle: "What Kodiak Cleaner does with your data: nothing leaves this Mac.")
            MarkdownView(text: Resources.text("PRIVACY.md"))
        case .terms:
            PageHeader(title: "Terms of Use", subtitle: "The rules for using Kodiak Cleaner.")
            MarkdownView(text: Resources.text("terms-of-use.md"))
        case .developer: DeveloperSettings()
        }
    }
}

private struct GeneralSettings: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        PageHeader(title: "General", subtitle: "How Kodiak Cleaner opens, what it tells you, and the menu bar.")
        // Settings tidy (Windows 0.9.57): cards by what a person wants to do, A to Z, rows A to Z in each card. Files and
        // backups are on Application; Open Tools In and Tools That Are Due on Tools.
        Card(title: "Full Disk Access", subtitle: "macOS keeps Safari, Mail and the Trash private. To clean them, allow Kodiak Cleaner under Full Disk Access in Privacy & Security, then open Kodiak Cleaner again. Everything else works without it.") {
            HStack(spacing: 10) {
                Label(model.hasFullDiskAccess ? "Allowed" : "Not Allowed",
                      systemImage: model.hasFullDiskAccess ? "checkmark.circle.fill" : "lock.fill")
                    .font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Spacer()
                Button("Open Privacy Settings") { openLink(AppModel.fullDiskAccessURL) }.kcButton(.secondary)
            }
        }
        // Game Mode (Ted 2026-12-20, as Windows' General > Game Mode): one switch, the details as sub-settings.
        Card(title: "Game Mode", subtitle: "While you play a game, or anything else fills the screen, Kodiak Cleaner stays out of the way. Pop-ups wait until you're done, and scheduled cleanings, Drive Health scans and Tools That Are Due wait too.") {
            SwitchRow(title: "Game Mode", help: "Holds pop-ups and scheduled work while a game is in front. A scheduled run waits up to 4 hours, then it's skipped until next time.",
                      isOn: $model.settings.gameMode)
            Group {
                SwitchRow(title: "Full-Screen Programs Count as Games", help: "Any app filling a whole screen, such as a film or a slide show, counts too.",
                          isOn: $model.settings.gameModeFullScreen)
                    .subSetting()
                SwitchRow(title: "Games Installed by Game Stores", help: "Apps from Steam, Epic Games, GOG and other game stores, and apps the App Store lists under Games, count even in a window.",
                          isOn: $model.settings.gameModeStores)
                    .subSetting()
                list("Always Count as Games", help: "Apps that always count as games, even in a window. Type * for any letters.", names: $model.settings.gameModeAlways)
                list("Never Count as Games", help: "Apps that never count, even full screen, such as a video call you want pop-ups during.", names: $model.settings.gameModeNever)
            }
            .disabled(!model.settings.gameMode)
        }
        Card(title: "Menu Bar", subtitle: "Kodiak Cleaner's icon in the menu bar. Click it for Open Kodiak Cleaner, Show Running Tasks, Run Cleaner Now, Check for Updates and Quit.") {
            SwitchRow(title: "Always Show the Menu Bar Icon", help: "Keep the icon in the menu bar the whole time Kodiak Cleaner is running.",
                      isOn: $model.settings.showMenuBarIcon)
            SwitchRow(title: "Close to the Menu Bar", help: "Closing the window keeps Kodiak Cleaner running in the menu bar. Click its icon and choose Open Kodiak Cleaner to bring the window back, or Quit Kodiak Cleaner to close it for good.",
                      isOn: $model.settings.closeToMenuBar)
            SwitchRow(title: "Minimize to the Menu Bar", help: "Minimizing hides Kodiak Cleaner in the menu bar instead of the Dock. Click its icon and choose Open Kodiak Cleaner to bring it back.",
                      isOn: $model.settings.minimizeToMenuBar)
        }
        Card(title: "Opening Kodiak Cleaner", subtitle: "Where Kodiak Cleaner opens, and whether it starts when you log in.") {
            PickerRow(title: "Open To", help: "The page Kodiak Cleaner shows when it starts and each time you open it again from the menu bar. Last Page Used picks up where you left off.") {
                Picker("Open To", selection: Binding(get: { model.openToKey }, set: { model.settings.openTo = $0 })) {
                    Text("Last Page Used").tag(OpenTo.lastPage)
                    ForEach(Page.tools.sorted { $0.title < $1.title }, id: \.self) { Text($0.title).tag($0.rawValue) }
                }.labelsHidden().frame(width: 200)
            }
            SwitchRow(title: "Show Running Tasks First", help: "When you open Kodiak Cleaner from the menu bar while something is still running, like a scan, a clean or a wipe, a Running Tasks window lists each one with its progress and a button to its page. When nothing is running, it opens to the page above.",
                      isOn: $model.settings.showRunningTasksFirst)
                .subSetting() // settings audit (Windows 0.9.74): it changes what Open To does while something runs
            SwitchRow(title: "Start Kodiak Cleaner When You Log In", help: "Kodiak Cleaner starts by itself when you log in and waits in the menu bar, with nothing on screen. Click its icon to open it. Turned on for you when you turn on Close to the Menu Bar; turn it off here if you'd rather start it yourself.",
                      isOn: $model.settings.startInMenuBar)
        }
        Card(title: "Pop-Ups and Alerts", subtitle: "What Kodiak Cleaner may tell you about. The low space alert checks every 10 minutes while Kodiak Cleaner is open.") {
            // A pop-up for which notices show and how long they stay (Ted 2026-12-10, Windows 0.9.64); the switch turns every
            // notification off in one touch (Ted 2026-12-14, Windows 0.9.75), Choose picks them one by one.
            PickerRow(title: "Notifications", help: Notices.summary(model.settings.notices)) {
                HStack(spacing: 16) {
                    Button { model.sheet = .notifications } label: { Label("Choose", systemImage: "pencil") }.kcButton(.secondary)
                    Toggle("Show Notifications", isOn: Binding(get: { model.settings.noticesOn }, set: { on in
                        model.settings.noticesOn = on
                        ActivityLog.log("Settings", "Notifications: " + Notices.summary(model.settings.notices))
                    }))
                    .toggleStyle(KCSwitchStyle()).labelsHidden()
                }
            }
            // Greyed out until Kodiak Cleaner has started 10 times; Supporters have it off for good.
            SwitchRow(title: "Remind Me to Support Kodiak Cleaner at Startup",
                      help: Donation.settingsCaption(launchCount: model.settings.launchCount, isSupporter: model.plan.isSupporter),
                      isOn: Binding(get: { model.settings.showDonationPrompt },
                                    set: { on in
                                        let isSupporter = model.plan.isSupporter
                                        model.settings.setDonationPrompt(on, isSupporter: isSupporter)
                                    }))
                .disabled(!model.canOptOutOfDonation || model.plan.isSupporter)
            if AppInfo.channel != "stable" {
                SwitchRow(title: "Show the Beta Notice at Startup", help: "Reminds you this is test software each time it opens.",
                          isOn: $model.settings.showBetaNotice)
            }
            SwitchRow(title: "Show What's New After Updates", help: "Opens the list of changes the first time a new version starts.",
                      isOn: $model.settings.showWhatsNew)
            SwitchRow(title: "Tell Me About New Startup Programs", help: "If a program has added itself to startup, a pop-up lists it so you can allow it, allow its publisher, turn it off or delete it. Kodiak apps, programs from an allowed publisher and programs Startup Guard keeps off don't ask. Also in Triggers › Choose What Starts.",
                      isOn: $model.settings.notifyNewStartup)
            PickerRow(title: "Warn Me When a Drive Is Almost Full", help: "If a drive drops below the amount you pick here, a notification says so once; click it to open the Cleaner. A small drive is warned about when less than a fifth of it is free.") {
                Picker("Warn Me When a Drive Is Almost Full", selection: Binding(get: { LowSpace.normalize(model.settings.lowSpaceGB) },
                                                                                set: { model.settings.lowSpaceGB = $0 })) {
                    Text("Off").tag(0)
                    ForEach(LowSpace.choicesGB, id: \.self) { Text("Under \($0) GB Free").tag($0) }
                }.labelsHidden().frame(width: 200)
            }
        }
        // Running Tasks (Ted 2026-12-16, as Windows 0.9.76): quitting during a task asks Pause and Resume Later, Cancel Task and
        // Close or Keep Running (CloseGuard); details under the switch.
        Card(title: "Running Tasks", subtitle: "What happens when you quit Kodiak Cleaner while a tool is still scanning, checking or cleaning.") {
            SwitchRow(title: "Ask Before Closing During a Task", help: "Kodiak Cleaner doesn't quit in the middle of a task. It asks first: Pause and Resume Later saves where a scan or check is and carries on the next time it opens, Cancel Task and Close stops it cleanly, and Keep Running leaves it open. Tasks that are changing things, like cleaning or wiping, can't be paused.",
                      isOn: $model.settings.askBeforeClosingTask)
            PickerRow(title: "Without Asking", help: "Used while Ask Before Closing During a Task is off: what quitting during a task does. A task that can't be paused is stopped.") {
                Picker("Without Asking", selection: $model.settings.closeTaskChoice) {
                    ForEach(ClosePrompt.choices, id: \.0) { Text($0.1).tag($0.0) }
                }.labelsHidden().frame(width: 200)
            }
            .subSetting()
            .disabled(model.settings.askBeforeClosingTask)
            PickerRow(title: "Keep Paused Tasks For", help: "A paused task not resumed by then is forgotten, since what it was scanning has likely changed.") {
                Picker("Keep Paused Tasks For", selection: Binding(get: { PausedTasks.normalizeKeep(model.settings.pausedKeepDays) },
                                                                  set: { model.settings.pausedKeepDays = $0 })) {
                    ForEach(PausedTasks.keepDayChoices, id: \.self) { Text(PausedTasks.keepLabel($0)).tag($0) }
                }.labelsHidden().frame(width: 200)
            }
            SwitchRow(title: "Resume Paused Tasks Right Away", help: "Paused tasks start again as soon as the window opens. When off, Kodiak Cleaner asks first: Resume, Not Now or Forget Them.",
                      isOn: $model.settings.resumePausedRightAway)
        }
        Card(title: "Settings Search", subtitle: "What the search box above the Settings pages lists, each in its own section: Recent, Most Changed, Exact Matches, then Similar Settings.") {
            PickerRow(title: "Clear Search History", help: "Forgets which settings you opened from the search and which you change most, so Recent and Most Changed start empty.") {
                Button("Clear") {
                    model.settings.searchRecent = []
                    model.settings.searchChanged = [:]
                    model.showNotice("Search history cleared. Recent and Most Changed start empty.")
                }
                .kcButton(.secondary)
            }
            SwitchRow(title: "Find Similar Settings", help: "Also lists settings found through words with a related meaning, under Similar Settings. Off searches for the exact words you type only.",
                      isOn: $model.settings.searchShowSimilar)
            SwitchRow(title: "Show Most Changed Settings", help: "Lists the settings you change most, under Most Changed at the top. Counted only on this Mac, in the settings file.",
                      isOn: $model.settings.searchShowMostChanged)
            SwitchRow(title: "Show Recent Settings", help: "Lists the last settings you opened from the search, under Recent at the top.",
                      isOn: $model.settings.searchShowRecent)
        }
        // Window (Windows 0.9.69, Ted 2026-12-11): macOS moves the window itself during a drag, so it settles when you let go.
        Card(title: "Window", subtitle: "How Kodiak Cleaner's window behaves when you drag it or its edges.") {
            SwitchRow(title: "Snap the Window to Screen Edges", help: "When you drag the window or one of its edges close to the edge of the screen, it snaps right onto it when you let go, so it doesn't end up under the menu bar or Dock or on another screen by accident. Hold Shift while letting go to leave it where it is.",
                      isOn: $model.settings.snapToEdges)
            Group {
                PickerRow(title: "Snap Distance", help: "How close an edge must come before it snaps. Medium is a short nudge; Small only snaps when you are almost there.") {
                    Picker("Snap Distance", selection: $model.settings.snapDistance) {
                        ForEach(WindowSnap.distances, id: \.points) { Text($0.label).tag($0.points) }
                    }.labelsHidden().frame(width: 200)
                }
                .subSetting()
                PickerRow(title: "Moving to Another Screen", help: "With more than one screen, the window is pulled back onto its screen unless you pushed it past the edge. Push Well Past the Edge is the usual choice. Only While Holding Shift keeps the window on its screen unless you hold Shift.") {
                    Picker("Moving to Another Screen", selection: $model.settings.snapHold) {
                        ForEach(SnapHold.allCases) { Text($0.label).tag($0) }
                    }.labelsHidden().frame(width: 200)
                }
                .subSetting()
            }
            .disabled(!model.settings.snapToEdges)
        }
    }

    @ViewBuilder
    private func list(_ title: String, help: String, names: Binding<[String]>) -> some View {
        PickerRow(title: title, help: help) {
            Button("Add Program") {
                let panel = NSOpenPanel()
                panel.canChooseFiles = true
                panel.canChooseDirectories = false
                panel.allowsMultipleSelection = true
                panel.directoryURL = URL(fileURLWithPath: "/Applications")
                panel.prompt = "Add"
                guard panel.runModal() == .OK else { return }
                names.wrappedValue = GameMode.clean(names.wrappedValue + panel.urls.map(\.lastPathComponent))
            }.kcButton(.secondary)
        }
        .subSetting()
        if names.wrappedValue.isEmpty {
            Caption("No programs yet.").subSetting()
        }
        ForEach(names.wrappedValue, id: \.self) { name in
            HStack(spacing: 10) {
                Text(name).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).truncationMode(.middle)
                Spacer()
                Button("Remove") { names.wrappedValue.removeAll { $0 == name } }.kcButton(.secondary)
            }
            .subSetting()
        }
    }
}

/// Application (Windows 0.9.57's Settings > Backups): where Kodiak Cleaner keeps its files, your settings, and Reset.
/// Use Defaults and Reset All Settings: every setting back to its default, nothing deleted.
@MainActor
private func useDefaults(_ model: AppModel) {
    model.ask(DialogRequest(title: "Use the Default Settings?",
                            message: "Every setting goes back to its default, and the start count for the support reminder starts again. Nothing is deleted: your backups, reports, logs, supporter code, scheduled cleanings, cleaning history, Triggers History and Your Own Folders stay.",
                            confirm: "Use Defaults", danger: false) {
        model.settings = model.settings.reset()
        model.applyAppearance()
    })
}

/// Backups (key .application) and Advanced (Safe Mode, Reset to Default), split as Windows' Settings (polish audit, 2026-12-22).
private struct ApplicationSettings: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    let advanced: Bool

    var body: some View {
        if advanced {
            PageHeader(title: "Advanced", subtitle: "Options for people who know what they need, and Reset to Default.")
            backgroundCard
            safeModeCard
            resetCard
        } else {
            PageHeader(title: "Backups", subtitle: "Your settings, backups, logs and reports, and how long they're kept.")
            backupsCard
            settingsCard
        }
    }
    // Background Work (audit 2026-12-24, as Windows Settings > Advanced > Background Work): one switch for all of it.
    private var backgroundCard: some View {
        Card(title: "Background Work", subtitle: "Everything Kodiak Cleaner does while it's closed: opening when you sign in, scheduled cleanings, Drive Health scans and Startup Guard.") {
            // Everything on a Timer (one job, one owner, Ted 2026-12-26, as Windows): each timer stays with its tool; this lists them, A to Z.
            Text("Everything on a Timer").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            Caption("What runs by itself, and where to change it. Each one is set in its own tool.")
            ForEach(TimedJobs.read(model.settings, schedules: Schedules.load(), guarded: StartupGuard.Blocks.load().programs.count), id: \.name) { job in
                HStack(spacing: 10) {
                    Text(job.name).font(theme.body(13)).foregroundStyle(theme.text)
                    Spacer()
                    Caption(job.state)
                    Button(job.openLabel) { if job.owner == "Choose What Starts" { model.sheet = .keepList } else if let page = Page(rawValue: job.page) { model.page = page } }.kcButton(.link)
                }
            }
            Divider()
            SwitchRow(title: "Pause All Background Work", help: "Turns all of it off in one step and keeps each of your choices, so turning this off again puts everything back as it was.",
                      isOn: Binding(get: { model.settings.pauseBackground }, set: { on in
                          model.settings.pauseBackground = on
                          DispatchQueue.global(qos: .userInitiated).async { if on { BackgroundPause.pause() } else { BackgroundPause.resume() } }
                      }))
        }
    }


    private var backupsCard: some View {
        // Open Folder beside the title, where they're kept underneath (as Windows, Ted 2026-12-14).
        Card(title: "Backups, Logs and Reports", subtitle: "Settings, backups and history stay in your own Library folder.",
             titleButton: ("Open Folder", { model.openFolder(Paths.data) })) {
            PickerRow(title: "Keep Backups For", help: "How long settings, Hosts File, Network Repair, Triggers and other backups are kept. Older ones are deleted when Kodiak Cleaner starts; the newest of each kind always stays. Forever keeps them all.") {
                Picker("Keep Backups For", selection: Binding(get: { BackupRetention.normalize(model.settings.keepBackupsDays) }, set: { days in
                    guard days != model.settings.keepBackupsDays else { return }
                    if days == BackupRetention.forever { model.settings.keepBackupsDays = days; return }
                    model.ask(DialogRequest(title: "Keep Backups For",
                                            message: "Delete backups older than \(BackupRetention.label(days).lowercased())? The newest backup of each kind always stays.",
                                            confirm: "Delete Older Backups", danger: true,
                                            caution: "Undo Center can't put back what a deleted backup held.") {
                        model.settings.keepBackupsDays = days
                    })
                })) {
                    ForEach(BackupRetention.choices, id: \.self) { Text(BackupRetention.label($0)).tag($0) }
                }.labelsHidden().frame(width: 200)
            }
            PickerRow(title: "Keep Reports and Logs For", help: "How long Kodiak Cleaner keeps each tool's reports (Open Reports on each tool) and the record of each cleaning (Cleaner, Cleaning Reports). Older ones are deleted when Kodiak Cleaner starts and when the next one is saved; nothing is kept longer than 90 days. The monthly activity log isn't affected.") {
                Picker("Keep Reports and Logs For", selection: Binding(get: { ReportRetention.normalize(model.settings.keepReportsDays) },
                                                                      set: { model.settings.keepReportsDays = $0 })) {
                    ForEach(ReportRetention.choices, id: \.self) { Text(ReportRetention.label($0)).tag($0) }
                }.labelsHidden().frame(width: 200)
            }
            PickerRow(title: "Where They're Kept", help: Paths.display(Paths.data)) {
                HStack(spacing: 12) {
                    if !model.settings.dataFolder.isEmpty {
                        Button("Use Default") { moveData(to: Paths.appSupport) }.kcButton(.secondary)
                            .help(Paths.display(Paths.appSupport))
                    }
                    Button("Change…") {
                        let panel = NSOpenPanel()
                        panel.canChooseDirectories = true
                        panel.canChooseFiles = false
                        panel.canCreateDirectories = true
                        panel.prompt = "Choose"
                        if panel.runModal() == .OK, let url = panel.url { moveData(to: url.path + "/Kodiak Cleaner") }
                    }
                    .kcButton(.secondary).help("Move them to another folder, such as another drive")
                }
            }
        }
    }

    // Safe Mode (Ted, 2026-12-20, as Windows 0.9.78 Settings > Advanced and Linux 0.8.52): one touch to restart with the risky settings
    // paused, the Start in Safe Mode switch, and Safe Mode by itself after start-up crashes. Rules in KodiakCore/SafeMode.swift.
    private var safeModeCard: some View {
        Card(title: "Safe Start", subtitle: "Kodiak Cleaner's own Safe Start, not the Mac's Safe Mode. It pauses the settings that draw effects or run in the background, such as Window Style, Animations, Game Mode and Resource Watch, so you can find what makes Kodiak Cleaner close unexpectedly. Your settings are kept, and the ones changed just before a problem are named first.") {
            HStack(spacing: 12) {
                if SafeMode.active {
                    Button("Restart Normally") { SafeModeApp.restartNormally(model) }.kcButton(.primary)
                } else {
                    Button("Restart with Safe Start") { SafeModeApp.restartInSafeMode() }.kcButton(.primary)
                }
                Button("Paused Settings") { model.sheet = .safeMode }.kcButton(.secondary)
                    .disabled(!SafeMode.active)
            }
            SwitchRow(title: "Always Use Safe Start", help: "Every start uses Safe Start until you turn this off or press Restart Normally. Takes effect the next time Kodiak Cleaner starts.",
                      isOn: $model.settings.startInSafeMode)
            SwitchRow(title: "Use Safe Start After Crashes", help: "When Kodiak Cleaner closes unexpectedly while starting two times in a row, the next start uses Safe Start by itself. After any other unexpected close it asks first.",
                      isOn: $model.settings.safeModeAfterCrashes)
        }
    }

    private var settingsCard: some View {
        Card(title: "Your Settings", subtitle: "All settings are saved in one file in your own Library folder.") {
            PickerRow(title: "Back Up Settings", help: "Saves a copy of your settings in Backups. Restore Settings puts the newest one back; your current settings are backed up first.") {
                HStack(spacing: 12) {
                    Button("Restore Settings") {
                        guard let newest = AppSettings.newestBackup() else {
                            model.tell("No Settings Backup Yet", "Use Back Up Settings first.")
                            return
                        }
                        model.ask(DialogRequest(title: "Restore Settings?",
                                                message: "Your settings go back to the backup \((newest as NSString).lastPathComponent). Your current settings are backed up first.",
                                                confirm: "Restore", danger: false) {
                            _ = try? model.settings.backUp()
                            var restored = AppSettings.load(from: newest)
                            restored.supporterCode = restored.supporterCode.isEmpty ? model.settings.supporterCode : restored.supporterCode
                            model.settings = restored
                        })
                    }
                    .kcButton(.secondary)
                    Button("Back Up Settings") {
                        do {
                            let path = try model.settings.backUp()
                            model.tell("Settings Backed Up", "Saved as \((path as NSString).lastPathComponent) in \(Paths.display(AppSettings.backupsFolder)).")
                        } catch {
                            model.tell("Settings Weren't Backed Up", "\(error.localizedDescription)")
                        }
                    }
                    .kcButton(.secondary)
                }
            }
            fileRow("Settings File", Paths.appSupport)
        }
    }

    private var resetCard: some View {
        Card(title: "Reset to Default", subtitle: "Puts every setting back to how it was at first. Nothing is deleted: your supporter code, history, backups and Your Own Folders stay. Use Defaults at the bottom of the Settings list does the same.") {
            Button("Reset All Settings") { useDefaults(model) }
            .kcButton(.danger)
        }
    }

    /// Where They're Kept: moves Backups, Logs, Reports and the other data folders, then uses the new place.
    private func moveData(to target: String) {
        let current = Paths.data
        let why = DataFolder.moveRefusal(from: current, to: target)
        guard why.isEmpty else { model.tell("Can't Move Them There", why); return }
        model.ask(DialogRequest(title: "Move Backups, Logs and Reports?",
                                message: "Everything in \(Paths.display(current)) that Kodiak Cleaner keeps (backups, logs and reports) moves to \(Paths.display(target)). Nothing is deleted. Close other tools that are running first.",
                                confirm: "Move") {
            Task.detached(priority: .userInitiated) {
                let result = DataFolder.moveAll(from: current, to: target, only: Paths.dataFolders)
                await MainActor.run {
                    model.settings.dataFolder = Paths.real(target) == Paths.real(Paths.appSupport) ? "" : target
                    ActivityLog.log("Settings", "Moved backups, logs and reports to \(target) (\(result.moved) files).")
                    if result.stayed > 0 { model.tell("Some Files Stayed", "\(result.stayed) files couldn't be moved and are still in \(Paths.display(current)).") }
                }
            }
        })
    }

    private func fileRow(_ title: String, _ path: String, button: Bool = true) -> some View {
        HStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Caption(Paths.display(path))
            }
            Spacer()
            if button { Button("Show in Finder") { model.openFolder(path) }.kcButton(.secondary) }
        }
    }

}


private struct CleaningSettings: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var newSite = ""
    @State private var newPattern = ""

    private func addSite() {
        guard let site = CookieKeep.normalize(newSite) else {
            model.tell("That Isn't a Site Name", "Type a site such as google.com or https://www.google.com.")
            return
        }
        newSite = ""
        model.settings.cookiesToKeep = CookieKeep.clean(model.settings.cookiesToKeep + [site])
    }

    var body: some View {
        PageHeader(title: "Cleaning", subtitle: "How the Cleaner works, what it keeps, and how it keeps you safe.")
        // Settings tidy (Windows 0.9.57): cards by job, A to Z; When a Cleaning Is Big sits under the safeguard in Safety.
        Card(title: "Automatic Cleaning", subtitle: "Cleanings that run without opening a window.") {
            SwitchRow(title: "Clean When You Sign In", help: "Cleans the Cleaner's ticked items each time you sign in to your Mac.",
                      isOn: Binding(get: { Schedules.cleanAtSignIn },
                                    set: { on in
                                        if let problem = Schedules.setCleanAtSignIn(on, executable: Bundle.main.executablePath ?? "") {
                                            model.showNotice(problem)
                                        }
                                        model.objectWillChange.send()
                                    }))
        }
        Card(title: "Cookies to Keep", subtitle: "Sites you stay signed in to when the Cleaner clears browser cookies. Every other site's cookies are removed; these sites and their subdomains keep theirs. Safari's cookies can't be cleared one site at a time, so Safari's Cookies item is skipped while this list has sites.") {
            HStack(spacing: 10) {
                TextField("Site to Keep", text: $newSite, prompt: Text("example.com")).kcField().frame(maxWidth: 320)
                    .onSubmit(addSite)
                Button("Add Site", action: addSite).kcButton(.secondary)
            }
            if model.settings.cookiesToKeep.isEmpty {
                Caption("No sites yet. Browser cookies are cleared for every site.")
            }
            ForEach(model.settings.cookiesToKeep, id: \.self) { site in
                HStack(spacing: 10) {
                    Text(site).font(theme.body(13)).foregroundStyle(theme.text)
                    Spacer()
                    Button("Remove") { model.settings.cookiesToKeep.removeAll { $0 == site } }.kcButton(.secondary)
                        .help("Stop keeping \(site)'s cookies")
                }
            }
        }
        Card(title: "Keep Recent Files", subtitle: "Files the Cleaner leaves alone because something may still be using them, or you may still want them back.") {
            PickerRow(title: "Keep Recent Files For", help: "How new a file must be for the switches below to keep it.") {
                Picker("Keep Recent Files For", selection: Binding(get: { KeepRecent.normalize(model.settings.keepRecentDays) },
                                                                  set: { model.settings.keepRecentDays = $0 })) {
                    ForEach(KeepRecent.choices, id: \.self) { Text(KeepRecent.label($0)).tag($0) }
                }.labelsHidden().frame(width: 140)
            }
            .disabled(!model.settings.keepRecentTempFiles && !model.settings.keepRecentTrashFiles)
            SwitchRow(title: "Keep Recent Temp Files", help: "Temporary files and logs newer than Keep Recent Files For stay. Apps that are running may still need them.",
                      isOn: $model.settings.keepRecentTempFiles)
            SwitchRow(title: "Keep Recent Trash Files", help: "Things you moved to the Trash more recently than Keep Recent Files For stay there, in case you want them back.",
                      isOn: $model.settings.keepRecentTrashFiles)
        }
        Card(title: "Safety", subtitle: "Checks before anything is removed.") {
            SwitchRow(title: "Ask Before Cleaning", help: "Shows what will be removed and waits for you to agree.",
                      isOn: $model.settings.confirmBeforeCleaning)
            PickerRow(title: "Big Cleaning Safeguard", help: "A cleaning is big when it would remove more than the size you pick, or much more than your usual cleaning (3 times as much and at least 500 MB more, once there are 3 cleanings to compare). Off turns the safeguard off.") {
                Picker("Big Cleaning Safeguard", selection: $model.settings.bigCleaningGB) {
                    Text("Off").tag(0)
                    ForEach(BigCleaning.sizeChoices, id: \.self) { Text("Over \($0) GB").tag($0) }
                }.labelsHidden().frame(width: 140)
            }
            // Three wide choices don't fit beside the text, so they sit under it, set in with it.
            VStack(alignment: .leading, spacing: 6) {
                Text("When a Cleaning Is Big").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Caption("Back Up the Files First saves every file in one ZIP in Backups/Big Cleanings, kept for 7 days. Cleanings without a window can't ask, so Ask Me First stops them and sends a notification.")
                Segmented(options: BigCleaning.actions, selection: $model.settings.bigCleaningAction)
            }
            .subSetting()
            .disabled(model.settings.bigCleaningGB == 0)
            SwitchRow(title: "Skip Programs That Are Open", help: "Leaves a browser or app alone while it's running, so nothing breaks.",
                      isOn: $model.settings.skipOpenPrograms)
        }
        Card(title: "What Kodiak Cleaner Touches", subtitle: "Only files in your own home folder and your own temporary folder. Nothing on the rest of the Mac, and never anything that needs your administrator password. Links are removed, never followed.") {
            EmptyView()
        }
        // Your Own Folders (missing-settings audit, Ted 2026-12-19, as Windows and Linux).
        Card(title: "Your Own Folders", subtitle: "Add folders for the Cleaner to empty, or folders it must never touch.") {
            PickerRow(title: "Also Clean", help: "Each folder becomes its own Cleaner item. It empties the folder and the folders inside it, or only the files matching the pattern you type first. Folders must be inside your home folder.") {
                HStack(spacing: 8) {
                    TextField("Files to Clean", text: $newPattern, prompt: Text("Every file, or e.g. *.log")).kcField().frame(width: 200)
                    Button("Add Folder") {
                        guard let path = pickFolder() else { return }
                        let why = OwnFolders.refusal(path)
                        guard why.isEmpty else { model.tell("Can't Clean That Folder", why); return }
                        let pattern = newPattern.trimmingCharacters(in: .whitespaces)
                        model.settings.alsoClean = OwnFolders.adding(OwnFolder(path: path, pattern: pattern.isEmpty ? "*" : pattern), to: model.settings.alsoClean)
                        newPattern = ""
                    }.kcButton(.secondary)
                }
            }
            if model.settings.alsoClean.isEmpty {
                Caption("No folders yet. Add one and it shows in the Cleaner, under Your Own Folders, ticked.")
            }
            ForEach(model.settings.alsoClean, id: \.self) { folder in
                HStack(spacing: 10) {
                    Text("\(Paths.display(folder.path))  (\(OwnFolders.shownPattern(folder.pattern)))").font(theme.body(13)).foregroundStyle(theme.text)
                        .lineLimit(1).truncationMode(.middle)
                    Spacer()
                    Button("Remove") { model.settings.alsoClean.removeAll { $0 == folder } }.kcButton(.secondary)
                        .help("Stop cleaning this folder")
                }
            }
            PickerRow(title: "Never Clean", help: "Nothing in these folders is deleted by any Cleaner item, even ones that would normally reach them.") {
                Button("Add Folder") {
                    guard let path = pickFolder() else { return }
                    if !model.settings.neverClean.contains(path) { model.settings.neverClean.append(path) }
                }.kcButton(.secondary)
            }
            if model.settings.neverClean.isEmpty {
                Caption("No folders yet. Nothing in a folder listed here is ever deleted by the Cleaner.")
            }
            ForEach(model.settings.neverClean, id: \.self) { path in
                HStack(spacing: 10) {
                    Text(Paths.display(path)).font(theme.body(13)).foregroundStyle(theme.text).lineLimit(1).truncationMode(.middle)
                    Spacer()
                    Button("Remove") { model.settings.neverClean.removeAll { $0 == path } }.kcButton(.secondary)
                        .help("Let the Cleaner clean here again")
                }
            }
            Caption("Use Defaults keeps both lists.")
        }
    }

    private func pickFolder() -> String? {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = false
        panel.directoryURL = URL(fileURLWithPath: Paths.home)
        panel.prompt = "Choose"
        return panel.runModal() == .OK ? panel.url?.path : nil
    }
}

private struct TriggersSettings: View {
    @EnvironmentObject var model: AppModel

    var body: some View {
        PageHeader(title: "Triggers", subtitle: "How the Triggers page lists and changes entries.")
        Card(title: "Changes and Backups", subtitle: "Every change is recorded in Triggers History with a copy of the file first, and History can put it back. Launch agents for all users are turned off just for you. Launch daemons ask for your administrator password through macOS's own prompt, and Kodiak Cleaner never sees it.") {
            Caption("History is kept in \(Paths.display(Paths.triggersHistory))")
        }
        Card(title: "What to Show", subtitle: "Which entries the Triggers page lists.") {
            SwitchRow(title: "Hide Protected Items", help: "Hides Apple's own launch agents and daemons, which are part of macOS.",
                      isOn: $model.settings.hideProtected)
            SwitchRow(title: "Show System Triggers", help: "Includes launch agents and daemons that run for all users, and the system's shell files.",
                      isOn: $model.settings.showSystemTriggers)
        }
    }
}

/// Which tools show in the sidebar (Ted, 2026-12-06, as Settings > Tools in the Windows edition 0.9.42).
private struct ToolsSettings: View {
    @EnvironmentObject var model: AppModel

    var body: some View {
        PageHeader(title: "Tools", subtitle: "How tools open, when they remind you, and the sidebar: grouping and which tools show.")
        ReadyToolsSettings()
        DueToolsCard()
        // Lists and Tables (missing-settings audit, as Windows and Linux): each list's sort kept between starts.
        Card(title: "Lists and Tables", subtitle: "How lists such as Task Manager are shown.") {
            SwitchRow(title: "Remember How Lists Are Sorted", help: "Each list opens sorted the way you left it. Off, lists start in their usual order.",
                      isOn: Binding(get: { model.settings.rememberSorts }, set: { on in
                          model.settings.rememberSorts = on
                          if !on { model.settings.sorts = [:] }
                      }))
        }
        Card(title: "Simple and Advanced Views", subtitle: "Drive Health, Drive Wiper, Duplicate Finder, Mass Rename, USB Writer and Resource Watch's Hidden Activity have a Simple view that does the usual job in one click, and an Advanced view with every setting.") {
            PickerRow(title: "Open Tools In", help: "Recommended opens them in Simple; Last Used opens each one the way you left it (a tool you haven't opened yet starts in Simple).") {
                Segmented(options: ToolViews.openInChoices,
                          selection: Binding(get: { ToolViews.normalizeOpenIn(model.settings.openToolsIn) }, set: { model.settings.openToolsIn = $0 }))
                    .fixedSize()
            }
        }
        // Time Guide (Windows 0.9.57.3, Ted 2026-12-09): how long each tool usually takes, before, during and after a run.
        Card(title: "Time Guide", subtitle: "While a tool runs, the line at the bottom of its page says what it's doing now and how long that usually takes. Kodiak Cleaner also times each job on this Mac, so it can show your own average and, after a run, whether it was faster or slower than usual. The times stay on this Mac in Logs/Step Times.csv.") {
            SwitchRow(title: "Show How Long Tools Take", help: "A line at the bottom of each tool page with how long its jobs usually take, your average and how the last run compared. The X at the end of that line hides it; turn it back on here.",
                      isOn: $model.settings.showTimeGuide)
            PickerRow(title: "Your Step Times", help: "Every finished job with its date and how long it took, to compare over time in a spreadsheet.") {
                Button("Open Step Times") {
                    let path = StepTimes.defaultPath
                    if FileManager.default.fileExists(atPath: path) { NSWorkspace.shared.open(URL(fileURLWithPath: path)) }
                    else { model.showNotice("No step times yet. Run any tool once and its jobs are timed.") }
                }.kcButton(.secondary)
            }
        }
        // Sidebar (Ted 2026-12-16): Group the Tools and the tool switches in one card, last on the page, as on Windows and Linux.
        Card(title: "Sidebar", subtitle: "Which tools the sidebar shows, and how they're listed.") {
            SwitchRow(title: "Group the Tools", help: "Shows the tools under headings by job, such as Drives and Speed and Startup. Off lists them A to Z.",
                      isOn: $model.settings.groupTools)
            SwitchRow(title: "Keep Less-Used Tools Under More Tools", help: "A shorter sidebar: tools like Fonts, Boot Timer and Hash Checker sit under More Tools at the bottom, folded until you open it. Off lists every tool together.",
                      isOn: $model.settings.shortSidebar)
            Divider()
            Text("Tools Shown in the Sidebar").font(.headline)
            Caption(shownText)
            ForEach(Page.tools.sorted { $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedAscending }, id: \.self) { page in
                SwitchRow(title: page.title, help: ToolGroups.group(for: page.rawValue),
                          isOn: Binding(get: { !model.hiddenTools.contains(page.rawValue) }, set: { model.setToolHidden(page, !$0, notify: false) }))
            }
            Button("Show Every Tool") { model.settings.hiddenTools = [] }.kcButton(.secondary).disabled(model.settings.hiddenTools.isEmpty)
        }
    }

    private var shownText: String {
        let hidden = model.hiddenTools.intersection(Page.tools.map(\.rawValue)).count
        let total = Page.tools.count
        return hidden == 0 ? "All \(total) tools are shown. Right-click a tool in the sidebar to hide it."
                           : "\(total - hidden) of \(total) tools are shown."
    }
}

/// Ready Tools (the Windows edition 0.9.63, Ted 2026-12-10): same rows and words as Windows and Linux.
private struct ReadyToolsSettings: View {
    @EnvironmentObject var model: AppModel
    @ObservedObject private var ready = ReadyToolsRunner.shared
    @Environment(\.theme) private var theme

    var body: some View {
        Card(title: "Ready Tools", subtitle: "A tool that's ready opens at once, with its list already read, like Task Manager's list of programs. A few seconds after Kodiak Cleaner starts, it gets the tools you're likely to open next ready in the background, one at a time. Resting the pointer on a tool in the sidebar gets it ready before you click.") {
            Text(ready.summary).font(theme.body(12, weight: .semibold)).foregroundStyle(theme.text)
            SwitchRow(title: "Optimized Mode", help: "Gets every tool ready when Kodiak Cleaner starts and keeps it ready, so each one opens instantly. Uses more memory while Kodiak Cleaner is open.",
                      isOn: $model.settings.optimizedMode)
            PickerRow(title: "Read the Lists Again", help: "Reads the lists of tools you aren't looking at again on a schedule, so they stay current. Never while a tool is working or the Mac is on battery.") {
                Picker("Read the Lists Again", selection: Binding(get: { ReadyTools.normalize(model.settings.readyRefreshMinutes, ReadyTools.refreshChoices, fallback: ReadyTools.defaultRefresh) },
                                                                  set: { model.settings.readyRefreshMinutes = $0 })) {
                    ForEach(ReadyTools.refreshChoices, id: \.self) { Text($0.label).tag($0.minutes) }
                }.labelsHidden().frame(width: 170)
            }
            .subSetting()
            .disabled(!model.settings.optimizedMode)
            SwitchRow(title: "Ready the Tools You Use Most", help: "Up to six: the page Kodiak Cleaner opens to, the tools you open most lately, then your Favorites. Optimized Mode covers every tool.",
                      isOn: $model.settings.readyAhead)
                .disabled(model.settings.optimizedMode)
            PickerRow(title: "Unused Tools Give Back Memory", help: "A tool you haven't opened for this long lets go of its list. Your likely tools stay ready, and anything a tool is still doing or holding for you stays. Optimized Mode keeps every tool.") {
                Picker("Unused Tools Give Back Memory", selection: Binding(get: { ReadyTools.normalize(model.settings.readyFreeAfterMinutes, ReadyTools.freeAfterChoices, fallback: ReadyTools.defaultFreeAfter) },
                                                                           set: { model.settings.readyFreeAfterMinutes = $0 })) {
                    ForEach(ReadyTools.freeAfterChoices, id: \.self) { Text($0.label).tag($0.minutes) }
                }.labelsHidden().frame(width: 170)
            }
            .disabled(model.settings.optimizedMode)
        }
    }
}

private struct AppearanceSettings: View {
    /// 0-23 as 12 AM to 11 PM, as the Windows and Linux editions show the Night Light hours.
    static func hourLabel(_ hour: Int) -> String { "\(hour % 12 == 0 ? 12 : hour % 12) \(hour < 12 ? "AM" : "PM")" }

    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    /// The largest scheme tile text panel, so every panel is drawn that size (Ted, 0.8.16).
    @State private var schemeLabelSize = CGSize.zero
    @State private var textSize = 100.0

    var body: some View {
        PageHeader(title: "Appearance", subtitle: "Colors, danger warnings, light or dark, motion, size, text size and window style.")
        Card(title: "Accent Color", subtitle: "Recolors buttons, switches, links and highlights. The first swatch keeps the color scheme's own accent, macOS follows the accent color in System Settings, and + adds any color you like (right-click one of yours to remove it).") {
            HStack(spacing: 12) {
                let scheme = model.scheme
                let current = Themes.effectiveAccent(scheme, model.settings.accent)
                ForEach(Themes.accentNames(scheme, custom: model.settings.customAccents), id: \.self) { name in
                    swatch(name, scheme: scheme, chosen: current == name)
                }
                // The + at the end (Windows 0.9.78, Ted 2026-12-20): adds a swatch of any color.
                Button { model.sheet = .addColor } label: {
                    ZStack {
                        Circle().fill(theme.surface).frame(width: 30, height: 30)
                        Circle().strokeBorder(theme.controlBorder, style: StrokeStyle(lineWidth: 1, dash: [3, 2])).frame(width: 30, height: 30)
                        Image(systemName: "plus").font(.system(size: 12, weight: .semibold)).foregroundStyle(theme.text)
                    }
                    .frame(width: 40, height: 40)
                }
                .buttonStyle(TileStyle(radius: 20))
                .help("Add a Color")
                .accessibilityLabel("Add a Color")
            }
            // Liquid Glass Accent (Windows 0.9.78, Ted 2026-12-20): "available in any color, just a toggle to enable it".
            SwitchRow(title: "Liquid Glass Accent", help: "Buttons, switches, chips and card edges become clear, pearly glass tinted with your accent color, whichever color it is. Works with every Window Style; text stays easy to read.",
                      isOn: $model.settings.liquidAccent)
        }
        Card(title: "Color Scheme", subtitle: "The colors of every page and window. Honey is free; Classic, Glacier and Lagoon come with a Supporter code.") {
            // Two tiles to a line (Ted, 0.8.15).
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10, alignment: .top), count: 2),
                      alignment: .leading, spacing: 10) {
                ForEach(Themes.schemeOrder, id: \.self) { key in schemeTile(key) }
            }
            .onPreferenceChange(SchemeLabelSizeKey.self) { schemeLabelSize = $0 }
            // Ted's reasons for each color scheme, as in the Windows edition.
            Rectangle().fill(theme.line).frame(height: 1).padding(.vertical, 6)
            Text("Why These Colors").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            ForEach(Array(Themes.schemeOrder.enumerated()), id: \.element) { number, key in
                Text("\(Text("\(number + 1). \(Themes.schemeNames[key]!)").bold()) \(Themes.schemeReasons[key]!)")
                    .font(theme.body(12)).foregroundStyle(theme.muted)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        Card(title: "Danger Warnings", subtitle: "How loudly Kodiak Cleaner marks steps that delete or erase things.") {
            SwitchRow(title: "Strong Danger Warnings",
                      help: "Makes risky steps stand out (on at first): Clean Everything turns red, Advanced Cleaning gets a red frame, and danger warnings and questions before deleting get black-and-yellow stripes. Drive Wiper's Entire Drive always shows them, because it erases whole drives.",
                      isOn: $model.settings.strongDangerWarnings)
        }
        Card(title: "Light, Medium or Dark", subtitle: "Match Device follows the appearance set in macOS. Medium sits in between: softer mid-tone colors with light text, for when Light feels too bright and Dark too dark.") {
            Segmented(options: [("system", "Match Device"), ("light", "Light"), ("medium", "Medium"), ("dark", "Dark")], selection: $model.settings.mode)
        }
        Card(title: "Motion", subtitle: "Movement on screen: pages sliding in, switches gliding and progress that moves.") {
            SwitchRow(title: "Animations", help: "Fades and slides between pages. Turn off for a calmer, faster feel.",
                      isOn: $model.settings.animations)
            Group {
                PickerRow(title: "Animation Speed", help: "How quickly things move. Medium is the usual speed.") {
                    Picker("Animation Speed", selection: $model.settings.animationSpeed) {
                        ForEach(AnimationSpeed.choices, id: \.self) { Text(AnimationSpeed.label($0)).tag($0) }
                    }.labelsHidden().frame(width: 200)
                }
                .subSetting()
                SwitchRow(title: "Follow System Animation Effects",
                          help: "When Reduce Motion is on in System Settings > Accessibility > Display, Kodiak Cleaner's animations stay off too.",
                          isOn: $model.settings.followSystemAnimations)
                    .subSetting()
            }
            .disabled(!model.settings.animations)
        }
        // Night Light (Windows 0.9.78, Ted 2026-12-19): a blue-light filter over Light, Medium or Dark that keeps the scheme.
        Card(title: "Night Light", subtitle: "Cuts the blue light from every color in Kodiak Cleaner, like a warm bulb, to go easier on your eyes in the evening. It works over Light, Medium or Dark and keeps your color scheme and accent color, and text stays as readable as before.") {
            SwitchRow(title: "Night Light", help: "Warmer colors with less blue light. macOS Night Shift warms the whole screen; this one warms only Kodiak Cleaner.",
                      isOn: $model.settings.nightLight)
            Group {
                PickerRow(title: "Warmth", help: "Gentle takes off a little blue light, Warm (the usual choice) about a third, Warmest about half.") {
                    Picker("Warmth", selection: $model.settings.nightLightWarmth) {
                        ForEach(Themes.nightLightLevels, id: \.0) { Text($0.1).tag($0.0) }
                    }.labelsHidden().frame(width: 200)
                }
                .subSetting()
                SwitchRow(title: "Only at Night", help: "Turns Night Light on and off by itself at the times below. Off keeps it on all the time.",
                          isOn: $model.settings.nightLightOnlyAtNight)
                    .subSetting()
                PickerRow(title: "From and To", help: "9 PM to 7 AM at first.") {
                    HStack(spacing: 10) {
                        Picker("Night Light From", selection: $model.settings.nightLightFrom) {
                            ForEach(0..<24, id: \.self) { Text(Self.hourLabel($0)).tag($0) }
                        }.labelsHidden().frame(width: 110)
                        Text("to")
                        Picker("Night Light To", selection: $model.settings.nightLightTo) {
                            ForEach(0..<24, id: \.self) { Text(Self.hourLabel($0)).tag($0) }
                        }.labelsHidden().frame(width: 110)
                    }
                }
                .subSetting()
                .disabled(!model.settings.nightLightOnlyAtNight)
            }
            .disabled(!model.settings.nightLight)
        }
        // Size (Windows 0.9.61, Ted 2026-12-10): Compact for small screens, Medium as laid out, Large grows with the window.
        Card(title: "Size", subtitle: "How much room Kodiak Cleaner takes. Medium suits most screens.") {
            Segmented(options: AppSize.sizes, selection: Binding(get: { AppSize.parse(model.settings.appSize) }, set: { model.settings.appSize = $0 }))
                .fixedSize()
            Caption(AppSize.help[AppSize.parse(model.settings.appSize)] ?? "")
        }
        Card(title: "Text Size", subtitle: "Makes every word in Kodiak Cleaner bigger or smaller, from 80% to 200%.") {
            HStack(spacing: 14) {
                Slider(value: $textSize, in: 80...200, step: 10) { editing in
                    if !editing { model.settings.textSize = Int(textSize) }
                }
                .frame(maxWidth: 360)
                .accessibilityLabel("Text Size")
                .accessibilityValue("\(Int(textSize)) percent")
                Text("\(Int(textSize))%").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).frame(width: 52, alignment: .leading)
                Button("Default Size") {
                    textSize = 100
                    model.settings.textSize = 100
                }
                .kcButton(.secondary).disabled(model.settings.textSize == 100 && textSize == 100)
            }
            .onAppear { textSize = Double(model.settings.textSize) }
        }
        // Window Style (Windows 0.9.78, Ted 2026-12-19, from Kodiak Snap): one tap on a tile; Glass Backdrop is the detail under it.
        Card(title: "Window Style", subtitle: "How the windows, sidebar and cards are drawn. The glass styles let your desktop show softly through frosted panels; Liquid Glass adds rounder corners, bright edges and a soft light that follows the pointer. Text stays easy to read in every style.") {
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 140), spacing: 10, alignment: .top)], alignment: .leading, spacing: 10) {
                ForEach(WindowLooks.styles, id: \.key) { style in windowStyleTile(style.key, style.name, style.about) }
            }
            Caption(model.plan.isSupporter && NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency
                    ? "The glass styles are off while Reduce Transparency is on in System Settings > Accessibility > Display. Until then Gradient Glass shows as Gradient, and Glass and Liquid Glass as Solid."
                    : "Glass, Gradient Glass and Liquid Glass come with a Supporter code.")
            PickerRow(title: "Glass Backdrop", help: "What shows through the glass styles. Mica (the usual choice) is soft and tinted by your wallpaper; Acrylic blurs whatever is behind the window.") {
                Picker("Glass Backdrop", selection: $model.settings.glassBackdrop) {
                    ForEach(WindowLooks.backdrops, id: \.key) { Text($0.name).tag($0.key) }
                }.labelsHidden().frame(width: 200)
            }
            .subSetting()
            .disabled(!theme.isGlass)
        }
    }

    private func windowStyleTile(_ key: String, _ name: String, _ about: String) -> some View {
        let reduce = NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency
        let locked = WindowLooks.isGlass(key) && (!model.plan.isSupporter || reduce)
        let chosen = model.settings.windowStyle == key && !locked
        let paint = WindowLooks.paint(key, theme.tokens)
        let glass = WindowLooks.isGlass(key)
        return Button {
            if locked {
                if model.plan.isSupporter {
                    model.tell("Reduce Transparency Is On", "The glass styles need Reduce Transparency off, in System Settings > Accessibility > Display.")
                } else {
                    model.tell("The Glass Styles Are for Supporters", "Glass, Gradient Glass and Liquid Glass are a thank-you for supporters. Enter a supporter code under Supporter to unlock them.")
                }
            } else {
                model.settings.windowStyle = key
            }
        } label: {
            VStack(alignment: .leading, spacing: 4) {
                // The picture: what's behind (an accent blend for the glass styles, like a desktop), the window and a card on it.
                ZStack(alignment: .topLeading) {
                    RoundedRectangle(cornerRadius: 8).fill(glass
                        ? AnyShapeStyle(LinearGradient(colors: [theme.accent, theme.primary], startPoint: .topLeading, endPoint: .bottomTrailing))
                        : AnyShapeStyle(theme.bg))
                    UnevenRoundedRectangle(topLeadingRadius: 6).fill(Theme.fill(paint.window)).padding(.top, 8).padding(.leading, 8)
                    RoundedRectangle(cornerRadius: key == "liquid-glass" ? 12 : 6).fill(Theme.fill(paint.card))
                        .overlay(RoundedRectangle(cornerRadius: key == "liquid-glass" ? 12 : 6).strokeBorder(Theme.color(paint.cardBorder), lineWidth: 1))
                        .padding(.top, 18).padding(.leading, 18).padding(.trailing, 14)
                }
                .frame(height: 64)
                .clipShape(RoundedRectangle(cornerRadius: 8))
                .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(theme.line, lineWidth: 1))
                Text(name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text).padding(.top, 4)
                Caption(about)
                if locked { Chip(text: model.plan.isSupporter ? "Reduce Transparency" : "Supporter", icon: "lock.fill") }
            }
            .padding(10)
            .frame(maxWidth: .infinity, alignment: .topLeading)
            .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.surface))
            .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(chosen ? theme.accent : theme.controlBorder, lineWidth: chosen ? 2 : 1))
            .opacity(locked ? 0.7 : 1)
        }
        .buttonStyle(TileStyle(radius: theme.radius))
        .accessibilityLabel("\(name) window style\(locked ? ", locked" : "")")
        .accessibilityAddTraits(chosen ? .isSelected : [])
    }

    private func schemeTile(_ key: String) -> some View {
        let chosen = model.scheme == key
        let locked = Themes.supporterSchemes.contains(key) && !model.plan.isSupporter
        return Button {
            if locked {
                let name = Themes.schemeNames[key]!
                model.tell("\(name) Is a Supporter Theme", "\(name) is a thank-you for supporters. Enter a supporter code under Supporter to unlock it.")
            } else {
                model.settings.scheme = key
            }
        } label: {
            // The whole tile is a soft blend of the scheme's primary, secondary and tertiary colors (Ted, 0.8.16). The text
            // sits on a frosted surface panel that hugs it, so it stays readable on every color.
            VStack(alignment: .leading, spacing: 6) {
                Text(Themes.schemeNames[key]!).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                Caption(Themes.schemeBlurbs[key]!)
                if locked { Chip(text: "Supporter Theme", icon: "lock.fill") }
            }
            // Every panel is as wide and tall as the largest one.
            .fixedSize()
            .background(GeometryReader { Color.clear.preference(key: SchemeLabelSizeKey.self, value: $0.size) })
            .frame(minWidth: schemeLabelSize.width, minHeight: schemeLabelSize.height, alignment: .topLeading)
            .padding(.horizontal, 10)
            .padding(.vertical, 6)
            .background(RoundedRectangle(cornerRadius: 8).fill(theme.surface.opacity(0.9)))
            .padding(12)
            .frame(maxWidth: .infinity, alignment: .leading)
            .frame(minHeight: 96, alignment: .topLeading)
            .background(RoundedRectangle(cornerRadius: theme.radius).fill(LinearGradient(
                colors: Themes.schemePreview(key, dark: theme.dark, medium: theme.medium).map { Theme.color($0) }, startPoint: .leading, endPoint: .trailing)))
            .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(chosen ? theme.accent : theme.controlBorder, lineWidth: chosen ? 2 : 1))
        }
        .buttonStyle(TileStyle(radius: theme.radius))
        .accessibilityLabel("\(Themes.schemeNames[key]!) color scheme\(locked ? ", Supporter theme" : "")")
        .accessibilityAddTraits(chosen ? .isSelected : [])
    }

    private func swatch(_ name: String, scheme: String, chosen: Bool) -> some View {
        let own = Themes.schemeSwatch[scheme]
        let title = CustomAccents.isCustom(name) ? "Your Color \(name)" : name.isEmpty ? (own != nil ? "Theme Accent (\(own!))" : "Theme Accent") : name
        let hex = Themes.swatchColor(name, scheme: scheme, dark: theme.dark, systemAccentColor: model.systemAccent, medium: theme.medium)
        let color = Theme.color(hex)
        // The mark on a swatch uses whichever of the surface or text color stands out more on it.
        let mark = Themes.contrast(theme.tokens["surface"]!, hex) >= Themes.contrast(theme.tokens["text"]!, hex) ? theme.surface : theme.text
        return Button { model.settings.accent = name } label: {
            ZStack {
                Circle().fill(color).frame(width: 30, height: 30)
                Circle().strokeBorder(theme.controlBorder, lineWidth: 1).frame(width: 30, height: 30)
                if chosen {
                    Circle().strokeBorder(theme.text, lineWidth: 2).frame(width: 38, height: 38)
                    Image(systemName: "checkmark").font(.system(size: 12, weight: .bold)).foregroundStyle(mark)
                }
                if name == Themes.systemAccent && !chosen {
                    Image(systemName: "apple.logo").font(.system(size: 11)).foregroundStyle(mark)
                }
            }
            .frame(width: 40, height: 40)
        }
        .buttonStyle(TileStyle(radius: 20))
        .help(title)
        .accessibilityLabel(title)
        .accessibilityAddTraits(chosen ? .isSelected : [])
        .contextMenu {
            // Right-click one of your own colors: Remove This Color (the scheme's own accent takes over if it was in use).
            if CustomAccents.isCustom(name) {
                Button("Remove This Color") {
                    let (colors, accent) = CustomAccents.remove(model.settings.customAccents, name, current: model.settings.accent)
                    model.settings.customAccents = colors
                    model.settings.accent = accent
                }
            }
        }
    }
}

/// Collects the largest scheme tile text panel.
private struct SchemeLabelSizeKey: PreferenceKey {
    static var defaultValue = CGSize.zero
    static func reduce(value: inout CGSize, nextValue: () -> CGSize) {
        let next = nextValue()
        value = CGSize(width: max(value.width, next.width), height: max(value.height, next.height))
    }
}

private struct TileStyle: ButtonStyle {
    var radius: CGFloat
    func makeBody(configuration: Configuration) -> some View { TileBody(configuration: configuration, radius: radius) }
}

private struct TileBody: View {
    let configuration: ButtonStyleConfiguration
    let radius: CGFloat
    @Environment(\.isFocused) private var focused

    var body: some View {
        configuration.label
            .overlay(FocusRing(radius: radius, shown: focused))
            .opacity(configuration.isPressed ? 0.85 : 1)
            .contentShape(Rectangle())
            .focusEffectDisabled()
    }
}

private struct SupporterSettings: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var code = ""
    @State private var status = ""

    var body: some View {
        PageHeader(title: "Supporter", subtitle: "Free has everything that matters. Supporter is a thank-you.")
        if Supporter.publicKey.isTest { Chip(text: "Test Signing Key in Use", icon: "hammer") }
        HStack(alignment: .top, spacing: 14) {
            Card(title: "Free") {
                Text("Free Forever").font(theme.body(13, weight: .medium)).foregroundStyle(theme.accentText)
                ForEach(["Every cleaning feature", "Every Triggers feature", "Update checks that say when a new version is out",
                         "The Honey color scheme", "All accent colors"], id: \.self) {
                    Label($0, systemImage: "checkmark").foregroundStyle(theme.text)
                }
            }
            Card(title: "Supporter") {
                Text("One-time thank-you. Yours to keep.").font(theme.body(13, weight: .medium)).foregroundStyle(theme.accentText)
                ForEach(["Everything in Free", "Updates that download and install inside the app", "The Classic, Glacier and Lagoon color schemes", "A Supporter Badge (you can hide it)",
                         "The support link and support reminder hidden"], id: \.self) {
                    Label($0, systemImage: "checkmark").foregroundStyle(theme.text)
                }
            }
        }
        if !model.plan.isSupporter {
            Card(title: "Support Kodiak Cleaner", subtitle: "Supporting is optional. Every cleaning feature works without it. A one-time $20 unlocks updates inside the app and the Supporter color schemes; your code arrives by email. One supporter code covers up to 10 of your computers. Need more? Use the contact form at kodiakcleaner.app/contact/.") {
                Button("Support on Ko-fi ♥") { openLink(AppInfo.kofiURL) }.kcButton(.secondary)
            }
        }
        Card(title: "Supporter Code", subtitle: "Codes are checked on this Mac; nothing is sent anywhere. The same code works in the Windows and Linux editions.") {
            if model.plan.isSupporter {
                Label("Thank you\(model.plan.supporterName.map { ", \($0)" } ?? "")! Supporter perks are on.", systemImage: "heart.fill")
                    .foregroundStyle(theme.text)
            }
            TextField("Supporter Code", text: $code, prompt: Text("e.g. eyJpZCI6Ij…")).kcField()
            HStack(spacing: 12) {
                Button("Apply Code") {
                    let (result, _) = Supporter.verify(code)
                    if result == .valid {
                        model.settings.supporterCode = code.filter { !$0.isWhitespace }
                        code = ""
                        status = Supporter.messages[.valid]!
                    } else {
                        status = Supporter.messages[result]!
                    }
                }
                .kcButton(.primary)
                if model.plan.license != nil {
                    Button("Remove Code") {
                        model.ask(DialogRequest(title: "Remove Supporter Code?",
                                                message: "Remove your supporter code from this Mac? You can enter it again at any time.",
                                                confirm: "Remove", danger: true) {
                            model.settings.supporterCode = ""
                            status = "Your supporter code was removed from this Mac."
                        })
                    }
                    .kcButton(.secondary)
                }
            }
            if !status.isEmpty { Text(status).font(theme.body(13)).foregroundStyle(theme.text) }
            SwitchRow(title: "Show Supporter Badge", help: "Shows the badge in the sidebar.", isOn: $model.settings.showBadge)
        }
    }
}

private struct UpdatesSettings: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        PageHeader(title: "Updates", subtitle: "Get new versions of Kodiak Cleaner from kodiakcleaner.app.")
        Card(title: "Updates", subtitle: "Kodiak Cleaner only goes online when you click Check for Updates, or as often as you pick when Check for Updates Automatically is on. It reads one small file from kodiakcleaner.app; downloads are checked against their SHA-256 and Ted's signature before they're used.") {
            HStack(spacing: 14) {
                Caption(model.updateStatus.isEmpty ? "You have \(AppInfo.versionName)." : model.updateStatus)
                Spacer()
                UpdateButtonView()   // follows every download and animates while it runs (Windows 0.9.61)
            }
            SwitchRow(title: "Check for Updates Automatically", help: "Looks when Kodiak Cleaner starts, or while it's open, and tells you when a new version is out.",
                      isOn: $model.settings.checkUpdatesAutomatically)
            PickerRow(title: "How Often to Check", help: "On Startup checks each time Kodiak Cleaner starts. The others check at start or while it's open, once that long has passed since the last check.") {
                Picker("How Often to Check", selection: Binding(get: { UpdateEvery.normalize(model.settings.updateEvery) },
                                                               set: { model.settings.updateEvery = $0 })) {
                    ForEach(UpdateEvery.choices, id: \.0) { Text($0.1).tag($0.0) }
                }.labelsHidden().frame(width: 180)
            }
            .subSetting()
            .disabled(!model.settings.checkUpdatesAutomatically)
            if !model.installsUpdatesInApp {
                // A Supporter perk (Ted 2026-12-25, as Windows): the chip, the reason and a way to the Supporter page.
                HStack(alignment: .center, spacing: 10) {
                    Chip(text: UpdatePerk.chip, icon: "lock.fill")
                    Caption(UpdatePerk.freeNote(AppInfo.name))
                    Spacer(minLength: 8)
                    Button("Become a Supporter") { model.showSettings(.supporter) }.kcButton(.secondary)
                }
            }
        }
    }
}

private struct FeedbackSettings: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var status = ""
    @State private var errorStatus = ""

    var body: some View {
        PageHeader(title: "Contact and Feedback", subtitle: "Questions, bugs and ideas go straight to Ted.")
        VStack(alignment: .leading, spacing: 12) {
            if AppInfo.channel == "beta" {
                Text("You're using a beta. Your reports shape the next release.").foregroundStyle(theme.accentText)
            } else if AppInfo.channel == "dev" {
                Chip(text: "Internal Test Build")
            }
            Text("Tell us what's working, what isn't, and what you'd like next. Missing a feature you'd like? Let us know and we'll look into it.")
                .font(theme.body(13)).foregroundStyle(theme.text)
            HStack(spacing: 12) {
                // As Windows: only Send Feedback is filled; Report a Problem (was Report a Bug, 2026-12-10) also copies a short report.
                Button("Send Feedback") { openLink(Feedback.link(kind: "feedback")) }.kcButton(.primary)
                Button("Report a Problem") { status = model.reportProblem() }.kcButton(.secondary)
                    .help("Copies a short problem report (version, macOS and recent errors, never your files or name) and opens the contact form. Paste it in and press Send Message.")
                Button("Request a Feature") { openLink(Feedback.link(kind: "idea")) }.kcButton(.secondary)
                Button("Security") { openLink(Feedback.link(kind: "security")) }.kcButton(.secondary)
            }
            Caption("Each button opens the contact form on the Kodiak Cleaner website in your browser, with the topic and version already filled in. Report a Problem also copies a short report to paste in. Nothing is sent until you send it there.")
            if !status.isEmpty { Text(status).font(theme.body(13)).foregroundStyle(theme.text) }
        }
        Card(title: "Details for Your Report", subtitle: "Report a Problem copies these for you, with the recent errors from the activity log. They never include your files, folders, name or anything that was found.") {
            Text(Feedback.details()).font(.system(size: 12, design: .monospaced)).foregroundStyle(theme.text).textSelection(.enabled)
                .padding(10).frame(maxWidth: .infinity, alignment: .leading)
                .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.surfaceAlt))
            Button("Copy Details") {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(Feedback.details(), forType: .string)
            }
            .kcButton(.secondary)
        }
        // Error Reports (Ted, 2026-12-20, as Windows 0.9.78 and Linux 0.8.52): recorded errors, ready to save as a ZIP, copy or send.
        Card(title: "Error Reports") {
            let count = ErrorLog.loadAll().count
            Text(count == 0 ? "No errors recorded. If something goes wrong inside Kodiak Cleaner or one of its tools, it's saved here so you can send Ted a report."
                 : count == 1 ? "One error recorded on this Mac." : "\(count) errors recorded on this Mac.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Caption("A report holds only what's needed to fix the error, never your files, folder names, user name or computer name. Save as ZIP makes a file you can attach to an email or the Contact Us form.")
            HStack(spacing: 12) {
                Button("Save Error Report as ZIP") {
                    let all = ErrorLog.loadAll()
                    errorStatus = all.isEmpty ? "No errors recorded, so there's nothing to save." : ErrorReports.saveZip(all)
                }
                .kcButton(.secondary)
                .help("Saves a report of every recorded error as a ZIP on your Desktop and shows it.")
                Button("Open Error Reports") { model.sheet = .errorReports }.kcButton(.secondary)
                    .help("Lists every recorded error, with Copy, Save as ZIP, Send and Delete.")
            }
            if !errorStatus.isEmpty { Caption(errorStatus) }
        }
        Card(title: "Rate Kodiak Cleaner") {
            Text("★★★★★").foregroundStyle(theme.accentText).accessibilityLabel("Five stars")
            Caption("If Kodiak Cleaner has earned it, please star it on GitHub. There's no store listing yet.")
            HStack(spacing: 12) {
                Button("Star on GitHub") { openLink(AppInfo.projectURL) }.kcButton(.secondary)
                Caption("Before leaving a negative review, please contact us first so we can address any issues and meet your needs.")
            }
        }
        // Send a Report Directly (Ted, 2026-12-11, as Windows 0.9.67 and Linux 0.8.46): opt-in, every word shown before Send.
        Card(title: "Send a Report Directly") {
            Text("Want to help shape Kodiak Cleaner? Send Ted a usage report (which tools you use and how often) or a log report (the errors it logged) straight from here. You see every word before it goes, and it never includes your files, folders, name or anything that was found.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Caption("Each button opens the whole report first. Nothing is sent until you press Send, and nothing is ever sent on its own.")
            HStack(spacing: 12) {
                Button("Send Usage Report") { model.sheet = .report(UsageReport.usage) }.kcButton(.secondary)
                    .help("Shows a report of which pages and tools you use and how often, with your version and macOS, and sends it to Ted when you press Send.")
                Button("Send Log Report") { model.sheet = .report(UsageReport.log) }.kcButton(.secondary)
                    .help("Shows the recent errors from the activity log (and, under Advanced, this month's whole log) and sends them to Ted when you press Send.")
            }
        }
    }
}

private struct DeveloperSettings: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        PageHeader(title: "Developer", subtitle: "Test tools for development builds.")
        Card(title: "Developer Mode", subtitle: "Preview Kodiak Cleaner as each plan. Only development builds have this page.") {
            Segmented(options: [("free", "Free"), ("supporter", "Supporter")], selection: $model.settings.preview)
            Text("Preview Name").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            TextField("Preview Name", text: $model.settings.previewName, prompt: Text("e.g. Jane Doe")).kcField()
        }
        Card(title: "Status") {
            row("Full Disk Access", model.hasFullDiskAccess ? "Allowed" : "Not allowed")
            row("Installed As", AppInfo.build.packaged ? "App" : "Source folder")
            row("Perks Active", model.plan.isSupporter ? "Classic, Glacier, Lagoon, badge, support link and support reminder hidden" : "None")
            row("Preview", model.settings.preview.capitalized)
            row("Signing Key", Supporter.publicKey.isTest ? "Test key" : "Ted's key")
            row("Starts Counted", "\(model.settings.launchCount)")
            row("Supporter Code", model.plan.license.map { "Valid (\($0.id))" } ?? "None")
            Button("Reset Supporter Testing") {
                model.settings.preview = "free"
                model.settings.previewName = ""
                model.settings.supporterCode = ""
            }
            .kcButton(.secondary)
        }
    }

    private func row(_ title: String, _ value: String) -> some View {
        HStack {
            Text(title).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
            Spacer()
            Text(value).font(theme.body(13)).foregroundStyle(theme.muted)
        }
    }
}
