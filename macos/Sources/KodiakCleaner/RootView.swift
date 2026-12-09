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
        content
            .environment(\.theme, theme)
            .tint(theme.accent)
            .environment(\.motion, model.settings.animations && !reduceMotion && !Motion.still)
            .transaction { if !model.settings.animations { $0.animation = nil } }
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
                if model.showDonationBanner && !model.plan.isSupporter {
                    DonationBanner().padding(.horizontal, 28).padding(.top, 16)
                }
                content.frame(maxWidth: .infinity, maxHeight: .infinity)
                    .enterMotion(page: true)
                    .id(model.page)
                if let notice = model.notice { NoticeBar(text: notice) }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(theme.bg)
        }
        .background(theme.bg)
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
                case .cleanEverything: CleanEverythingView()
                case .dueTools: DueToolsView()
                case .keepList: KeepListView()
                case .keepReview: KeepReviewView()
                case .usbHistory: UsbHistoryView()
                case .unusualUse: UnusualUseView()
                case .runningTasks: RunningTasksView()
                case .serviceOptions: ServiceOptionsView()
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
        case .triggers: TriggersView()
        case .wiper: WiperView()
        case .disk: DiskAnalyzerView()
        case .duplicates: DuplicatesView()
        case .empty: EmptyFoldersView()
        case .large: LargeFilesView()
        case .hash: HashCheckerView()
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
