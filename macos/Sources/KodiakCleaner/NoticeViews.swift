import AppKit
import KodiakCore
import SwiftUI

/// The sign in front of a notice (Windows 0.9.64, Ted 2026-12-10): good news is a green circle with a white checkmark, an
/// update or progress line a plain info sign, and only a real problem the warning sign.
struct NoticeBadge: View {
    var kind: NoticeKind
    var size: CGFloat = 18
    @Environment(\.theme) private var theme

    var body: some View {
        switch kind {
        case .good:
            ZStack {
                Circle().fill(theme.goodBadge)
                Image(systemName: "checkmark").font(.system(size: size * 0.5, weight: .bold)).foregroundStyle(theme.onGoodBadge)
            }
            .frame(width: size, height: size)
            .accessibilityLabel("Good")
        case .info:
            Image(systemName: "info.circle.fill").font(.system(size: size * 0.9)).foregroundStyle(theme.accentText)
                .frame(width: size, height: size).accessibilityLabel("Notice")
        case .warning:
            Image(systemName: "exclamationmark.triangle.fill").font(.system(size: size * 0.85)).foregroundStyle(theme.warnText)
                .frame(width: size, height: size).accessibilityLabel("Warning")
        }
    }
}

/// The notice bar at the top of the page, under the update banner, as on Windows. It hides by itself after the time chosen in
/// Settings > General > Notifications (2 minutes unless changed); Dismiss hides it now.
struct NoticeBar: View {
    var text: String
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(spacing: 10) {
            NoticeBadge(kind: model.noticeKind)
            Text(text).font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 8)
            if text.contains("almost full") {
                Button("Open the Cleaner") { model.page = .cleaner; model.notice = nil }.kcButton(.secondary)
            }
            Button("Dismiss") { model.notice = nil }.kcButton(.link).padding(.leading, 6)
        }
        .padding(.horizontal, 14).padding(.vertical, 8)
        .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.accentTint))
        .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.line, lineWidth: 1))
        .accessibilityElement(children: .contain)
        .autoHide(restart: model.noticeID) { model.notice = nil }
    }
}

/// Hides a dismissible bar after Settings > General > Notifications' time. The time counts only while the bar can be seen:
/// not while the pointer is over it, the window is hidden or minimized, or mayHide is false (an update downloading).
/// A new restart value starts the count again.
struct AutoHide<Key: Equatable>: ViewModifier {
    var restart: Key
    var mayHide: Bool
    /// False for a pop-up of its own (the menu bar answer), which counts whether or not the main window shows.
    var followsWindow = true
    var hide: () -> Void
    @EnvironmentObject var model: AppModel
    @State private var countdown = NoticeCountdown()
    @State private var hovering = false

    func body(content: Content) -> some View {
        content
            .onHover { hovering = $0 }
            .onChange(of: restart) { _, _ in countdown.restart() }
            .task(id: restart) {
                countdown.restart()
                while !Task.isCancelled {
                    try? await Task.sleep(for: .seconds(1))
                    if Task.isCancelled { return }
                    if countdown.tick(1, paused: paused, hideAfter: model.settings.noticeSeconds) {
                        hide()
                        return
                    }
                }
            }
    }

    private var paused: Bool {
        hovering || !mayHide || (followsWindow && !NSApp.windows.contains { $0.canBecomeMain && $0.isVisible && !$0.isMiniaturized })
    }
}

extension View {
    func autoHide<Key: Equatable>(restart: Key, mayHide: Bool = true, followsWindow: Bool = true, hide: @escaping () -> Void) -> some View {
        modifier(AutoHide(restart: restart, mayHide: mayHide, followsWindow: followsWindow, hide: hide))
    }
}

/// Settings > General > Notifications > Change (Ted 2026-12-10: a pop-up rather than a switch): how long notices stay and
/// which kinds show by themselves. Answers to something you asked for always show.
struct NotificationsView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var seconds = Notices.defaultSeconds
    @State private var good = true
    @State private var info = true
    @State private var warnings = true

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 12) {
                Image(systemName: "bell.badge").font(.system(size: 26)).foregroundStyle(theme.accentText).accessibilityHidden(true)
                Text("Notifications").font(theme.display(22)).foregroundStyle(theme.text)
            }
            Text("Notices that can be closed hide by themselves after the time you pick. The time counts only while you can see them, and stops while the pointer is over one.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            Text("Hide Notices After").font(theme.display(16)).foregroundStyle(theme.text)
            Segmented(options: Notices.hideChoices.map { (String($0.seconds), $0.label) },
                      selection: Binding(get: { String(seconds) }, set: { seconds = Int($0) ?? Notices.defaultSeconds }))
            Text("What to Tell You About").font(theme.display(16)).foregroundStyle(theme.text).padding(.top, 4)
            Caption("Answers to something you asked for, like Check for Updates, always show.")
            row(.good, "Good News", "Finished jobs and \u{201C}You have the latest version\u{201D}, with a green checkmark.", $good)
            row(.info, "Updates and Progress", "An update to download, a download that's ready, and what ran in the background.", $info)
            row(.warning, "Warnings", "A drive that's almost full, unusual use and drive problems.", $warnings)
            HStack(spacing: 10) {
                Button("Use Recommended") {
                    let d = NoticeChoices()
                    seconds = d.seconds; good = d.good; info = d.info; warnings = d.warnings
                }.kcButton(.secondary)
                Spacer()
                Button("Cancel") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Save") { save() }.kcButton(.primary).keyboardShortcut(.defaultAction)
            }
            .padding(.top, 6)
        }
        .padding(24)
        .frame(width: 620)
        .background(theme.bg)
        .onAppear {
            let c = model.settings.notices
            seconds = c.seconds; good = c.good; info = c.info; warnings = c.warnings
        }
    }

    private func row(_ kind: NoticeKind, _ title: String, _ help: String, _ on: Binding<Bool>) -> some View {
        HStack(alignment: .top, spacing: 12) {
            NoticeBadge(kind: kind, size: 20).padding(.top, 2)
            SwitchRow(title: title, help: help, isOn: on)
        }
    }

    private func save() {
        model.settings.noticeSeconds = Notices.normalize(seconds)
        model.settings.noticeGood = good
        model.settings.noticeInfo = info
        model.settings.noticeWarnings = warnings
        ActivityLog.log("Settings", "Notifications: " + Notices.summary(model.settings.notices))
        model.sheet = nil
    }
}

/// The answer to the menu bar menu's Check for Updates (Windows 0.9.64's TrayNoticeWindow, Ted 2026-12-10: "a pop-up appears with
/// the green check mark"): a small panel under the menu bar, top right, with "You're Up to Date" and the green checkmark, an update on
/// its way with the info sign, or a problem with the warning sign. Kodiak Cleaner's own pop-up, so it shows even when notifications
/// are off; it hides by itself after Settings > General > Notifications' time. One at a time: a newer answer replaces it.
@MainActor
enum MenuBarAnswer {
    private static var panel: NSPanel?
    private static var shown = 0

    static func show(_ kind: NoticeKind, _ text: String) {
        ActivityLog.log("Notifications", "Menu bar pop-up (\(kind.rawValue)): \(text)")
        shown += 1
        let root = Themed {
            MenuBarAnswerView(kind: kind, text: text, id: shown) { close() }
        }
        .environmentObject(AppModel.shared)
        let hosting = NSHostingView(rootView: root)
        let size = hosting.fittingSize
        let p = panel ?? NSPanel(contentRect: NSRect(origin: .zero, size: size), styleMask: [.borderless, .nonactivatingPanel],
                                 backing: .buffered, defer: false)
        p.isFloatingPanel = true
        p.level = .floating
        p.hidesOnDeactivate = false
        p.isOpaque = false
        p.backgroundColor = .clear
        p.hasShadow = true
        p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        p.contentView = hosting
        p.setContentSize(size)
        if let area = NSScreen.main?.visibleFrame {
            p.setFrameOrigin(NSPoint(x: area.maxX - size.width - 16, y: area.maxY - size.height - 12))
        }
        p.orderFrontRegardless()
        panel = p
    }

    static func close() {
        panel?.orderOut(nil)
        panel = nil
    }
}

struct MenuBarAnswerView: View {
    var kind: NoticeKind
    var text: String
    var id: Int
    var close: () -> Void
    @Environment(\.theme) private var theme

    var body: some View {
        HStack(alignment: .top, spacing: 14) {
            NoticeBadge(kind: kind, size: 32)
            VStack(alignment: .leading, spacing: 4) {
                Text(TrayUpdate.resultTitle(kind)).font(theme.display(17)).foregroundStyle(theme.text)
                Text(text).font(theme.body(13)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true)
                HStack {
                    Spacer()
                    Button("OK") { close() }.kcButton(.primary).keyboardShortcut(.defaultAction)
                }
                .padding(.top, 8)
            }
        }
        .padding(.horizontal, 20).padding(.vertical, 16)
        .frame(width: 400)
        .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
        .overlay(RoundedRectangle(cornerRadius: theme.radiusCard).strokeBorder(theme.controlBorder, lineWidth: 1))
        .accessibilityElement(children: .contain)
        .accessibilityLabel(TrayUpdate.resultTitle(kind) + ". " + text)
        .autoHide(restart: id, followsWindow: false) { close() }
    }
}
