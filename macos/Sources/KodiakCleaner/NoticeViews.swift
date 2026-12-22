import AppKit
import KodiakCore
import SwiftUI
import UserNotifications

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
        HStack(spacing: 12) {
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
        .autoHide(restart: model.noticeID, kind: model.noticeKind) { model.notice = nil }
    }
}

/// Hides a notice after Settings > General > Notifications' time (every notice, Ted 2026-12-11). The time runs from when the
/// notice appears, also while Kodiak Cleaner is minimized or in the menu bar (Ted, 2026-12-11: "I want it to disappear after the
/// default two-minute interval"). It waits only while the pointer moved onto the notice in the last 15 seconds (someone is
/// reading it) or mayHide is false (an update downloading). A new restart value starts the count again. kind is for Keep
/// Warnings Until I Close Them; with Clear Notices When the Window Closes or Minimizes on (the default), it goes as the window
/// does (AppModel.noticesAway).
struct AutoHide<Key: Equatable>: ViewModifier {
    var restart: Key
    var mayHide: Bool
    var kind: NoticeKind = .info
    /// False for a pop-up of its own (the menu bar answer), which isn't cleared when the main window goes away.
    var followsWindow = true
    var hide: () -> Void
    @EnvironmentObject var model: AppModel
    @State private var countdown = NoticeCountdown()
    @State private var hovering = false
    @State private var pointerMoved = Date.distantPast
    /// A pointer left resting on a notice holds it only this long after it last moved (same as Windows and Linux).
    static var pointerRest: TimeInterval { 15 }

    func body(content: Content) -> some View {
        content
            .onHover { hovering = $0; if $0 { pointerMoved = Date() } }
            .onContinuousHover { if case .active = $0 { pointerMoved = Date() } }
            .onChange(of: restart) { _, _ in countdown.restart() }
            .onChange(of: model.noticesAway) { _, _ in if mayHide && followsWindow { hide() } }
            .task(id: restart) {
                countdown.restart()
                while !Task.isCancelled {
                    try? await Task.sleep(for: .seconds(1))
                    if Task.isCancelled { return }
                    if countdown.tick(1, paused: paused, hideAfter: model.settings.notices.secondsFor(kind)) {
                        hide()
                        return
                    }
                }
            }
    }

    private var paused: Bool {
        (hovering && Date().timeIntervalSince(pointerMoved) < Self.pointerRest) || !mayHide
    }
}

extension View {
    func autoHide<Key: Equatable>(restart: Key, mayHide: Bool = true, kind: NoticeKind = .info, followsWindow: Bool = true,
                                  hide: @escaping () -> Void) -> some View {
        modifier(AutoHide(restart: restart, mayHide: mayHide, kind: kind, followsWindow: followsWindow, hide: hide))
    }
}

/// macOS decides how long its own notifications stay; one still showing after the Notifications time is taken down (every notice
/// follows the time, Ted 2026-12-11).
@MainActor
enum SystemNotices {
    static func takeDownLater(_ id: String, kind: NoticeKind) {
        let seconds = AppModel.shared.settings.notices.secondsFor(kind)
        guard seconds > 0 else { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + .seconds(seconds)) {
            UNUserNotificationCenter.current().removeDeliveredNotifications(withIdentifiers: [id])
        }
    }
}

/// Settings > General > Notifications > Choose (Ted 2026-12-10: a pop-up rather than a switch; 2026-12-14, Windows 0.9.75: Show
/// Notifications on top in one touch, a switch per kind of notification, and How Long Notices Stay under Advanced). Answers to
/// something you asked for always show. Nothing changes until Save.
struct NotificationsView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var seconds = Notices.defaultSeconds
    @State private var on = true
    @State private var off: Set<NoticeTopic> = []
    @State private var keepWarnings = false
    @State private var clearWhenAway = true
    @State private var advanced = false

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 12) {
                Image(systemName: "bell.badge").font(.system(size: 26)).foregroundStyle(theme.accentText).accessibilityHidden(true)
                Text("Notifications").font(theme.display(22)).foregroundStyle(theme.text)
            }
            Text("Notices show along the top of the window, or by the menu bar when Kodiak Cleaner is hidden there. Turn them all off with one switch, or pick which ones you want.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    SwitchRow(title: "Show Notifications",
                              help: on ? "Kodiak Cleaner tells you about the kinds switched on below. Turn this off to stop every notification in one go."
                                       : "Off: Kodiak Cleaner shows no notifications by itself. Answers to something you click, like Check for Updates, still show.",
                              isOn: $on)
                    Text("Which Notifications").font(theme.display(16)).foregroundStyle(theme.text).padding(.top, 4)
                    Caption("Turn off the ones you don't want. Answers to something you just clicked, like Check for Updates, always show.")
                    VStack(alignment: .leading, spacing: 10) {
                        ForEach(Notices.topics, id: \.topic) { t in
                            HStack(alignment: .top, spacing: 12) {
                                NoticeBadge(kind: t.badge, size: 20).padding(.top, 2)
                                SwitchRow(title: t.label, help: t.caption,
                                          isOn: Binding(get: { !off.contains(t.topic) },
                                                        set: { if $0 { off.remove(t.topic) } else { off.insert(t.topic) } }))
                            }
                        }
                    }
                    .disabled(!on).opacity(on ? 1 : 0.55)
                    Button { advanced.toggle() } label: {
                        Label("Advanced: How Long Notices Stay", systemImage: advanced ? "chevron.up" : "chevron.down")
                    }
                    .kcButton(.secondary).padding(.top, 4).accessibilityLabel("Advanced Settings")
                    if advanced { timing }
                }
                .padding(.trailing, 12)
            }
            .frame(maxHeight: 560)
            HStack(spacing: 12) {
                Button("Use Recommended") { show(NoticeChoices()) }.kcButton(.secondary)
                Spacer()
                Button("Cancel") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button("Save") { save() }.kcButton(.primary).keyboardShortcut(.defaultAction)
            }
            .padding(.top, 6)
        }
        .padding(24)
        .frame(width: 680)
        .background(theme.bg)
        .onAppear {
            show(model.settings.notices)
            advanced = model.settings.noticesAdvanced
        }
    }

    private var timing: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("How Long Notices Stay").font(theme.display(16)).foregroundStyle(theme.text)
            Caption("Every notice counts: the bar along the top, the update banner, the line under Check for Updates and the pop-ups by the menu bar.")
            // A drop-down: 10 seconds to 1 hour plus the two that never hide by themselves are too many for segments (Ted, 2026-12-11).
            HStack(alignment: .top, spacing: 24) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Hide Notices After").font(theme.display(14)).foregroundStyle(theme.text)
                    Caption("A notice hides by itself after this long on screen, as if you'd clicked Dismiss: 10 seconds to 1 hour, 2 minutes recommended. The time keeps running while Kodiak Cleaner is in the menu bar; it only waits while you're pointing at the notice. Never Hide Them keeps a notice until you close it, even after a restart.")
                }
                Spacer(minLength: 0)
                Picker("Hide Notices After", selection: $seconds) {
                    ForEach(Notices.hideChoices, id: \.seconds) { Text($0.label).tag($0.seconds) }
                }
                .labelsHidden().frame(width: 260)
            }
            SwitchRow(title: "Keep Warnings Until I Close Them",
                      help: "Warnings, like a drive that's almost full, stay until you close them; good news and updates still hide by themselves.",
                      isOn: $keepWarnings)
            SwitchRow(title: "Clear Notices When the Window Closes or Minimizes",
                      help: "Notices still showing are dismissed when you close Kodiak Cleaner to the menu bar or minimize it, so it comes back clean. Recommended. Off: they keep counting down and may still be there when you come back.",
                      isOn: $clearWhenAway)
        }
    }

    private func show(_ c: NoticeChoices) {
        seconds = c.seconds; on = c.on; off = c.off
        keepWarnings = c.keepWarnings; clearWhenAway = c.clearWhenAway
    }

    private func save() {
        model.settings.noticeSeconds = Notices.normalize(seconds)
        model.settings.noticesOn = on
        model.settings.noticesOff = Notices.saveOff(off)
        model.settings.noticeKeepWarnings = keepWarnings
        model.settings.noticeClearWhenAway = clearWhenAway
        model.settings.noticesAdvanced = advanced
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
        Announcer.say(text)  // the pop-up never takes focus (WCAG 4.1.3)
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
        .autoHide(restart: id, kind: kind, followsWindow: false) { close() }
    }
}
