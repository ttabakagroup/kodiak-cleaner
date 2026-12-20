import AppKit
import KodiakCore
import SwiftUI
import UserNotifications

/// Is This Normal? (Ted, 2026-12-07; the Windows edition 0.9.53's UnusualUseWatch and UnusualUseWindow, and Linux's
/// ui/unusual_use.py). Half a minute after Kodiak Cleaner starts and every hour after, while Resource Watch and Warn Me About
/// Unusual Use are on, Resource Watch's history is checked for programs using more than they usually do
/// (KodiakCore/ResourceTrends.swift). Any it finds show in the pop-up when the window is open, or as a notification while
/// Kodiak Cleaner waits in the menu bar. Each program is asked about once a day.
@MainActor
final class UnusualUseWatch: ObservableObject {
    static let shared = UnusualUseWatch()
    static let explain = "Resource Watch compares each program's last day with the two weeks before it. A sudden jump can be an update, a new game or a backup, or a driver bug, a hidden task or malware. That's Normal remembers this level, so you're only asked again if it climbs well past it."
    @Published var found: [ResourceTrends.Trend] = []
    private var timer: Timer?
    private var checking = false

    func start() {
        DispatchQueue.main.asyncAfter(deadline: .now() + 30) {
            UnusualUseWatch.shared.check()
            UnusualUseWatch.shared.timer = Timer.scheduledTimer(withTimeInterval: 3600, repeats: true) { _ in
                Task { @MainActor in UnusualUseWatch.shared.check() }
            }
        }
    }

    private var windowShown: Bool {
        NSApp.windows.contains { $0.canBecomeMain && $0.isVisible && !$0.isMiniaturized }
    }

    /// showAll: Check Now (also lists programs already asked about today, and says so when nothing changed).
    func check(showAll: Bool = false) {
        let model = AppModel.shared
        let s = model.settings
        guard !checking, s.resourceWatch, showAll || s.resourceUnusual else { return }
        if !showAll, GameModeWatch.playing != nil { return }   // Game Mode: a game uses lots on purpose
        checking = true
        let (normal, asked, trusted) = (s.resourceNormal, s.resourceAsked, s.resourceTrusted)
        Task.detached(priority: .utility) {
            let found = ResourceTrends.check(normal: normal, asked: asked, trusted: trusted, showAll: showAll,
                                             now: Date().timeIntervalSince1970)
            await MainActor.run { UnusualUseWatch.shared.done(found, showAll: showAll) }
        }
    }

    private func done(_ list: [ResourceTrends.Trend], showAll: Bool) {
        checking = false
        let model = AppModel.shared
        guard !list.isEmpty else {
            if showAll { model.tell("Is This Normal?", "Every program Resource Watch has seen is using about what it usually does.") }
            return
        }
        model.settings.resourceAsked = ResourceTrends.markAsked(model.settings.resourceAsked, list, now: Date().timeIntervalSince1970)
        found = list
        if showAll || windowShown {
            ask()
        } else {
            notify(list.count == 1 ? "\(list[0].name) is using more than usual" : "\(list.count) programs are using more than usual")
        }
    }

    /// Shows the pop-up with what was found (also from the notification).
    func ask() {
        guard !found.isEmpty else { return }
        let model = AppModel.shared
        if model.sheet == nil { model.sheet = .unusualUse }
    }

    private func notify(_ text: String) {
        guard Bundle.main.bundleIdentifier != nil, AppModel.shared.settings.notices.shows(.resourceWatch) else { return }
        let center = UNUserNotificationCenter.current()
        center.requestAuthorization(options: [.alert]) { granted, _ in
            guard granted else { return }
            let content = UNMutableNotificationContent()
            content.title = "Is This Normal?"
            content.body = text + ". Is this normal? Click to see."
            let id = "unusual-use-\(UUID().uuidString)"
            center.add(UNNotificationRequest(identifier: id, content: content, trigger: nil))
            Task { @MainActor in SystemNotices.takeDownLater(id, kind: .warning) }
        }
    }

    // MARK: Answers

    func markNormal(_ trend: ResourceTrends.Trend) {
        let model = AppModel.shared
        var accepted = ResourceTrends.Accepted.parse(model.settings.resourceNormal)
        accepted.accept(trend)
        model.settings.resourceNormal = accepted.entries
        answered(trend)
    }

    func trust(_ trend: ResourceTrends.Trend) {
        let model = AppModel.shared
        if !model.settings.resourceTrusted.contains(trend.program) {
            model.settings.resourceTrusted = (model.settings.resourceTrusted + [trend.program]).sorted()
        }
        answered(trend)
    }

    private func answered(_ trend: ResourceTrends.Trend) {
        found.removeAll { $0.program == trend.program }
        if found.isEmpty { AppModel.shared.sheet = nil }
    }

    /// Settings' Forget What's Normal: every program is compared with its own history again.
    func forget() {
        let model = AppModel.shared
        model.settings.resourceNormal = []
        model.settings.resourceAsked = []
    }
}

struct UnusualUseView: View {
    @ObservedObject var watch = UnusualUseWatch.shared
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let list = watch.found
        VStack(alignment: .leading, spacing: 12) {
            Label("Is This Normal?", systemImage: "questionmark.circle.fill")
                .font(theme.display(22)).foregroundStyle(theme.accentText)
            Text(list.count == 1 ? "\(list[0].name) is using more of this Mac than it usually does."
                 : "\(list.count) programs are using more of this Mac than they usually do.")
                .font(theme.body(14)).foregroundStyle(theme.text)
            Caption(UnusualUseWatch.explain)
            ScrollView {
                VStack(spacing: 0) {
                    ForEach(Array(list.enumerated()), id: \.element.id) { index, trend in
                        if index > 0 { Divider() }
                        row(trend)
                    }
                }
                .padding(8)
            }
            .frame(minHeight: 200)
            .background(RoundedRectangle(cornerRadius: theme.radiusCard).fill(theme.surface))
            HStack(spacing: 12) {
                Button("Change Warnings") { close { model.page = .resources } }.kcButton(.secondary)
                    .help("Resource Watch: turn these warnings off, or forget what you marked as normal.")
                Spacer()
                Button("Ask Me Tomorrow") { close {} }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                Button { if let first = list.first { look(first) } } label: { Label("Look Into It", systemImage: "magnifyingglass") }
                    .kcButton(.primary).keyboardShortcut(.defaultAction)
            }
        }
        .padding(24)
        .frame(width: 720, height: 560)
        .background(theme.bg)
    }

    private func row(_ trend: ResourceTrends.Trend) -> some View {
        HStack(alignment: .top, spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                HStack(spacing: 8) {
                    Text(trend.name).font(theme.body(14, weight: .semibold)).foregroundStyle(theme.text)
                    if !trend.tags.isEmpty { Chip(text: trend.tags) }
                }
                Text(trend.headline).font(theme.body(12)).foregroundStyle(theme.accentText)
                ForEach(trend.changes, id: \.metric) { change in
                    Text(change.describe() + ".").font(theme.body(12)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
                }
                Text(trend.program).font(theme.body(12)).foregroundStyle(theme.muted).lineLimit(1).truncationMode(.middle).help(trend.program)
            }
            Spacer(minLength: 0)
            Button("That's Normal") { watch.markNormal(trend) }.kcButton(.secondary).accessibilityLabel("\(trend.name): That's Normal")
            Button("Look Into It") { look(trend) }.kcButton(.secondary).accessibilityLabel("\(trend.name): Look Into It")
        }
        .padding(10)
        .contentShape(Rectangle())
        .contextMenu {
            Button("That's Normal") { watch.markNormal(trend) }
            Button("Look Into It in Resource Watch") { look(trend) }
            Button("Show in Task Manager") {
                close {
                    TaskManagerState.shared.search = ((trend.program as NSString).lastPathComponent as NSString).deletingPathExtension
                    model.page = .taskmanager
                }
            }
            Button("Trust This Program") { watch.trust(trend) }
        }
    }

    private func look(_ trend: ResourceTrends.Trend) {
        close {
            ResourceWatchState.shared.highlight = trend.program
            ResourceWatchState.shared.period = "month"
            ResourceWatchState.shared.refresh()
            model.page = .resources
        }
    }

    private func close(_ then: @escaping () -> Void) {
        model.sheet = nil
        then()
    }
}
