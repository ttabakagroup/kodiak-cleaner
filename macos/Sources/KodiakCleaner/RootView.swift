import AppKit
import KodiakCore
import SwiftUI

/// Applies the chosen theme for the current light or dark look.
struct Themed<Content: View>: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @ViewBuilder var content: Content

    var body: some View {
        let theme = model.theme(dark: colorScheme == .dark)
        // The title bar stands apart from the page in every mode (Ted, 2026-12-19): a step darker (lighter on near-black) and a line.
        VStack(spacing: 0) {
            Rectangle().fill(theme.line).frame(height: 1)
            content
        }
            // Window Style (Windows 0.9.78): the window's fill, over macOS's frosted material for the glass styles, reaching up
            // under the title bar so it's frosted too.
            .background(WindowBackground().ignoresSafeArea())
            .background(TitleBarColor(hex: theme.titleBarHex, glass: theme.isGlass))
            .environment(\.theme, theme)
            .tint(theme.accent)
            .environment(\.motion, motionOn)
            .transaction { if !motionOn { $0.animation = nil } }
    }

    /// Animations on, unless Follow System Animation Effects is on and Reduce Motion is (or a screenshot run). Also hands the
    /// Animation Speed to Motion.
    private var motionOn: Bool {
        Motion.speed = AnimationSpeed.factor(model.settings.animationSpeed)
        return model.settings.animations && !(model.settings.followSystemAnimations && reduceMotion) && !Motion.still
    }
}

/// The window's background in the Window Style: its fill, and for the glass styles macOS's own material behind it (Glass Backdrop:
/// Mica is the soft window-background material, Acrylic the more see-through HUD material).
struct WindowBackground: View {
    @Environment(\.theme) private var theme

    var body: some View {
        ZStack {
            if theme.isGlass { FrostedMaterial(acrylic: theme.glassBackdrop == "acrylic") }
            Rectangle().fill(theme.windowFill)
        }
    }
}

struct FrostedMaterial: NSViewRepresentable {
    let acrylic: Bool

    func makeNSView(context: Context) -> NSVisualEffectView {
        let view = NSVisualEffectView()
        view.blendingMode = .behindWindow
        view.state = .active
        return view
    }

    func updateNSView(_ view: NSVisualEffectView, context: Context) {
        view.material = acrylic ? .hudWindow : .underWindowBackground
    }
}

/// Colors the window's title bar: the window is drawn under a transparent title bar, in the title bar shade. With a glass style the
/// window is see-through and its content (the frosted background) reaches under the title bar.
struct TitleBarColor: NSViewRepresentable {
    let hex: String
    var glass = false

    func makeNSView(context: Context) -> NSView { NSView() }

    func updateNSView(_ view: NSView, context: Context) {
        let c = Themes.parse(hex)
        let color = NSColor(srgbRed: c.r / 255, green: c.g / 255, blue: c.b / 255, alpha: 1)
        DispatchQueue.main.async {
            guard let window = view.window else { return }
            window.titlebarAppearsTransparent = true
            window.isOpaque = !glass
            window.backgroundColor = glass ? .clear : color
            if glass { window.styleMask.insert(.fullSizeContentView) } else { window.styleMask.remove(.fullSizeContentView) }
        }
    }
}

struct RootView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.openWindow) private var openWindow

    var body: some View {
        Themed { MainLayout() }
            .frame(minWidth: 940, minHeight: 620)
            .onAppear {
                model.openMainWindow = { openWindow(id: "main") }
                model.startup()
                // The window is about to be on screen: the loading screen goes just after (Windows 0.9.75).
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { LoadingSplash.shared.done() }
            }
            .onChange(of: model.settings.mode) { model.applyAppearance() }
    }
}

struct MainLayout: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(spacing: 0) {
            Sidebar()
            Rectangle().fill(theme.line).frame(width: 1)
            VStack(spacing: 0) {
                // Safe Mode (Ted 2026-12-20, as Windows 0.9.78): why, what's paused, Restart Normally.
                if SafeMode.active {
                    SafeModeBar().padding(.horizontal, theme.pagePadding).padding(.top, 12)
                }
                // Kodiak Cleaner's own update (Windows 0.9.61).
                if model.showUpdateBanner {
                    UpdateBannerView().padding(.horizontal, theme.pagePadding).padding(.top, 12)
                        .autoHide(restart: model.updateStage, mayHide: !model.updateDownloading && model.updateStage != .checking,
                                  kind: model.updateNoticeKind) {
                            model.updateDismissed = true
                        }
                }
                // Notices sit under the update banner and hide by themselves (Windows 0.9.64).
                if let notice = model.notice {
                    NoticeBar(text: notice).padding(.horizontal, theme.pagePadding).padding(.top, 12)
                }
                if model.showDonationBanner && !model.plan.isSupporter {
                    DonationBanner().padding(.horizontal, 28).padding(.top, 16)
                        .autoHide(restart: 0) { model.showDonationBanner = false }
                }
                content.frame(maxWidth: .infinity, maxHeight: .infinity)
                    .enterMotion(page: true)
                    .id(model.page)
                // Along the bottom of the page (Windows 0.9.59, Ted 2026-12-10).
                if model.settings.showTimeGuide && !TaskGuide.forPage(model.page.rawValue).isEmpty {
                    TimeGuideBar(page: model.page)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        // Settings > Appearance > Size > Large grows everything with the window (Windows 0.9.61).
        .background(GeometryReader { g in
            Color.clear
                .onAppear { model.followWindowSize(g.size) }
                .onChange(of: g.size) { _, size in model.followWindowSize(size) }
        })
        // A pop-up shows over the window, or over the sheet that's open (macOS can't stack two sheets on one view).
        .sheet(item: Binding(get: { model.sheet == nil ? model.dialog : nil }, set: { model.dialog = $0 })) { request in
            Themed { DialogView(request: request).popMotion() }.environmentObject(model)
        }
        .sheet(item: $model.sheet) { sheet in
            Themed {
                switch sheet {
                case .beta: BetaNoticeView()
                case .whatsNew(let previous): ChangesView(previous: previous).onDisappear { model.whatsNewClosed() }
                case .changelog: ChangesView(previous: nil)
                case .triggersHistory: TriggersHistoryView()
                case .donation: DonationView()
                case .typedCheck(let check): TypedCheckView(check: check)
                case .report(let kind): ReportView(kind: kind)
                case .errorOffer(let title, let message, let ids): ErrorOfferView(title: title, message: message, ids: ids)
                case .errorReports: ErrorReportsView()
                case .addColor: AccentPickerView()
                case .safeMode: SafeModeView()
                case .errorReport(let text, let summary): ReportView(kind: UsageReport.error, fixedText: text, fixedSummary: summary)
                case .cleanEverything: CleanEverythingView()
                case .dueTools: DueToolsView()
                case .keepList: KeepListView()
                case .keepReview: KeepReviewView()
                case .newStartup: NewStartupView()
                case .usbHistory: UsbHistoryView()
                case .unusualUse: UnusualUseView()
                case .runningTasks: RunningTasksView()
                case .serviceOptions: ServiceOptionsView()
                case .notifications: NotificationsView()
                case .cleaningReports: CleaningReportsView()
                case .kodiakLock(let request): LockView(request: request)
                }
            }
            .environmentObject(model)
            .sheet(item: Binding(get: { model.sheet != nil ? model.dialog : nil }, set: { model.dialog = $0 })) { request in
                Themed { DialogView(request: request).popMotion() }.environmentObject(model)
            }
        }
    }

    @ViewBuilder private var content: some View {
        switch model.page {
        case .home: HomeView()
        case .checkup: CheckupView()
        case .rename: MassRenameView()
        case .taskmanager: TaskManagerView()
        case .updatehistory: UpdateHistoryView()
        case .drivehealth: DriveHealthView()
        case .fonts: FontsView()
        case .hosts: HostsFileView()
        case .privacyswitches: PrivacySwitchesView()
        case .rightclick: RightClickMenuView()
        case .programupdates: ProgramUpdatesView()
        case .virtualdrives: VirtualDrivesView()
        case .archives: ArchivesView()
        case .usbwriter: UsbWriterView()
        case .integrity: IntegrityCheckView()
        case .resources: ResourceWatchView()
        case .extensions: ExtensionsView()
        case .cleaner: CleanerView()
        case .schedule: SchedulesView()
        case .startup: TriggersView(startup: true)
        case .triggers: TriggersView()
        case .wiper: WiperView()
        case .disk: DiskAnalyzerView()
        case .duplicates: DuplicatesView()
        case .empty: EmptyFoldersView()
        case .large: LargeFilesView()
        case .hash: HashCheckerView()
        case .boottimer: BootTimerView()
        case .crashwake: CrashWakeView()
        case .troubleshoot: TroubleshooterView()
        case .shredder: ShredderView()
        case .movepc: MovePcView()
        case .network: NetworkRepairView()
        case .programs: ProgramsView()
        case .sysinfo: SystemInfoView()
        case .settings: SettingsView()
        case .about: AboutView()
        }
    }
}

struct SidebarLabelStyle: LabelStyle {
    func makeBody(configuration: Configuration) -> some View {
        HStack(spacing: 10) {
            configuration.icon.frame(width: 18)
            configuration.title
        }
    }
}

/// Time Guide (Windows 0.9.57.3, Ted 2026-12-09): a line along the bottom of each tool page (Ted 2026-12-10, was the top) with
/// how long its jobs usually take and this Mac's average, one equal-width column per job so they sit evenly spaced; while one
/// runs, what it's doing now; after a run, how it compared. Settings > Tools > Time Guide.
struct TimeGuideBar: View {
    let page: Page
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    static let shown = 4

    var body: some View {
        TimelineView(.periodic(from: .now, by: 1)) { context in
            let rules = TaskGuide.forPage(page.rawValue)
            let running = RunningTasks.current().filter { $0.page == page }
            HStack(alignment: .top, spacing: 10) {
                Image(systemName: "stopwatch").font(.system(size: 14)).foregroundStyle(theme.accentText)
                VStack(alignment: .leading, spacing: 3) {
                    if let task = running.first, let rule = task.rule {
                        Text("Now: \(task.title). \(rule.explain)").font(theme.body(12, weight: .semibold)).foregroundStyle(theme.text)
                            .fixedSize(horizontal: false, vertical: true)
                        Caption(TaskGuide.timesText(rule) + " · " + OpenTo.elapsed(context.date.timeIntervalSince(RunningTasks.started(task))))
                    } else {
                        HStack(alignment: .top, spacing: 24) {
                            ForEach(Array(items(rules).enumerated()), id: \.offset) { index, text in
                                Text(text).font(theme.body(12)).foregroundStyle(theme.muted)
                                    .fixedSize(horizontal: false, vertical: true)
                                    .frame(maxWidth: .infinity, alignment: .leading)
                                    .help(index == Self.shown ? rules.dropFirst(Self.shown).map { "\($0.name): \($0.estimate)" }.joined(separator: "\n") : "")
                            }
                        }
                        if let last = RunningTasks.lastResults[page] {
                            Caption("Last run (\(last.when.formatted(date: .omitted, time: .shortened))): \(last.title). \(last.compare).")
                        }
                    }
                }
                Spacer(minLength: 0)
                // The X hides it (Windows 0.9.61): Settings > Tools > Time Guide turns it back on.
                Button { model.hideTimeGuide() } label: { Image(systemName: "xmark").font(.system(size: 11, weight: .semibold)) }
                    .buttonStyle(.plain).foregroundStyle(theme.muted)
                    .help("Hide the Time Guide (turn it back on in Settings > Tools)")
                    .accessibilityLabel("Hide the Time Guide")
            }
            .padding(.horizontal, theme.pagePadding).padding(.vertical, 8)
            .background(theme.surface)
            .overlay(alignment: .top) { Rectangle().fill(theme.line).frame(height: 1) }
        }
    }

    /// One text per job shown, plus "and N more" when there are more than fit.
    private func items(_ rules: [TaskGuide.Rule]) -> [String] {
        var parts = rules.prefix(Self.shown).map { rule -> String in
            var text = "\(rule.name): \(rule.estimate)"
            if let mine = StepTimes.shared.summary(rule.key) {
                text += mine.runs == 1 ? " · Yours: \(StepTime.said(mine.last)) last time"
                                       : " · Yours: \(StepTime.said(mine.average)) on average (\(mine.runs) runs)"
            }
            return text
        }
        if rules.count > Self.shown { parts.append("and \(rules.count - Self.shown) more") }
        return parts
    }
}
