import AppKit
import KodiakCore
import SwiftUI

/// Safe Mode for the window start (Ted, 2026-12-20, as Windows 0.9.78's SafeModeRun and Linux 0.8.52's ui/safe_mode.py). Rules in
/// KodiakCore/SafeMode.swift. Here: the start (marker, pause), settling after a minute, the normal quit, the restarts, the bar at the
/// top of the window, the Paused Settings sheet and the pop-up after a start that never got going.
@MainActor
enum SafeModeApp {
    static let run = SafeModeRun()
    /// Arguments for the next start, once Kodiak Cleaner has really quit (a running task can still cancel the quit).
    private static var restartArgs: [String]?
    private static var restartSafe = false

    static var asked: Bool { CommandLine.arguments.contains { SafeMode.args.contains($0) } }

    /// Called from AppModel.init with the settings just read; pauses the risky ones for this start when Safe Mode is on.
    static func begin(_ settings: inout AppSettings) {
        if AppModel.isAutomatedRun {
            // Screenshots and self-tests leave the marker alone; --safe-mode still shows the banner for the screenshots.
            if asked { SafeMode.begin(.asked, SafeMode.pause(&settings, worked: nil)) }
            return
        }
        let why = run.begin(startInSafeMode: settings.startInSafeMode, asked: asked, automaticAfterCrashes: settings.safeModeAfterCrashes)
        if run.lastUnclean {
            ActivityLog.log("Safe Start", run.lastCrashedWhileStarting
                ? "The last start closed unexpectedly while starting (\(run.state.startCrashesInARow) in a row)."
                : "The last start closed unexpectedly.")
        }
        guard why != .none else { return }
        let list = SafeMode.pause(&settings, worked: run.worked())
        SafeMode.begin(why, list)
        ActivityLog.log("Safe Start", "Started with Safe Start (\(why.rawValue)); paused: "
            + (list.isEmpty ? "nothing" : list.map { $0.item.name + ($0.changedRecently ? " (changed just before)" : "") }.joined(separator: ", ")))
    }

    /// A minute in: this start got going, so a later unexpected close doesn't count toward starting in Safe Mode by itself.
    static func settleLater() {
        DispatchQueue.main.asyncAfter(deadline: .now() + SafeMode.settleSeconds) { run.settle() }
    }

    /// The normal quit (applicationWillTerminate): the marker says so, then any restart that was asked for starts.
    static func willTerminate() {
        if restartArgs != nil { run.askNextStart(restartSafe) }
        run.cleanExit()
        if let args = restartArgs { relaunch(args) }
    }

    static func restartInSafeMode() {
        ActivityLog.log("Safe Start", "Restarting with Safe Start.")
        quitAndStart(SafeMode.args[0], safe: true)
    }

    /// Restart Normally: what Keep It Off chose is saved first, and Start in Safe Mode is turned off (the restart would only come
    /// back to Safe Mode otherwise).
    static func restartNormally(_ model: AppModel) {
        let kept = SafeMode.paused.filter { $0.keepOff && !$0.released }.map(\.item.name)
        model.settings.startInSafeMode = false
        SafeMode.saveable(model.settings).save()
        ActivityLog.log("Safe Start", "Restarting normally" + (kept.isEmpty ? "." : "; kept off: " + kept.joined(separator: ", ")))
        quitAndStart(nil, safe: false)
    }

    private static func quitAndStart(_ arg: String?, safe: Bool) {
        restartArgs = arg.map { [$0] } ?? []
        restartSafe = safe
        NSApp.terminate(nil)
        // Still running: a task asked to keep going, so nothing restarts.
        DispatchQueue.main.async { restartArgs = nil }
    }

    /// Waits for this copy to end (only one copy runs at a time), then opens Kodiak Cleaner again.
    private static func relaunch(_ args: [String]) {
        let pid = ProcessInfo.processInfo.processIdentifier
        let bundle = Bundle.main.bundlePath
        let start = bundle.hasSuffix(".app")
            ? "/usr/bin/open -n \"$1\"" + (args.isEmpty ? "" : " --args " + args.joined(separator: " "))
            : "\"$2\" " + args.joined(separator: " ") + " >/dev/null 2>&1 &"
        let script = "while kill -0 \(pid) 2>/dev/null; do sleep 0.2; done; " + start
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", script, "sh", bundle, Bundle.main.executablePath ?? ""]
        try? p.run()
    }

    /// The last start closed while starting and nothing was recorded (macOS may write no crash report): Safe Mode alone is offered.
    static func offerAfterStartingCrash(_ model: AppModel, tries: Int = 0) {
        guard run.lastCrashedWhileStarting, !SafeMode.active else { return }
        if model.sheet != nil || model.dialog != nil {
            if tries < 120 { DispatchQueue.main.asyncAfter(deadline: .now() + 5) { offerAfterStartingCrash(model, tries: tries + 1) } }
            return
        }
        model.ask(DialogRequest(title: "Kodiak Cleaner Closed Unexpectedly",
                                message: "Kodiak Cleaner closed unexpectedly while it was starting last time. Nothing else was changed.\n\n" + offerLine
                                    + " Nothing is lost.",
                                confirm: "Restart with Safe Start", cancel: "Keep Going") { restartInSafeMode() })
    }

    static let offerLine = "Restart with Safe Start pauses the settings that draw effects or run in the background, for one run, so you can see whether one of them is the cause."
}

/// The bar along the top of the window while in Safe Mode: why, how many settings are paused, Paused Settings and Restart Normally.
struct SafeModeBar: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme

    var body: some View {
        let paused = SafeMode.stillPaused
        HStack(spacing: 12) {
            Image(systemName: "shield.lefthalf.filled").foregroundStyle(theme.accentText).accessibilityHidden(true)
            Text(SafeMode.bannerText(SafeMode.reason, paused: paused.count, likely: paused.filter(\.changedRecently).count))
                .font(theme.body(13)).foregroundStyle(theme.text)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 8)
            Button("Paused Settings") { model.sheet = .safeMode }.kcButton(.secondary)
            Button("Restart Normally") { SafeModeApp.restartNormally(model) }.kcButton(.primary)
        }
        .padding(.horizontal, 14).padding(.vertical, 8)
        .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.accentTint))
        .overlay(RoundedRectangle(cornerRadius: theme.radius).strokeBorder(theme.accent, lineWidth: 1))
        .accessibilityElement(children: .contain)
    }
}

/// Paused Settings: each paused setting, whether it changed just before the problem, and Keep It Off; Restart Normally.
struct SafeModeView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.theme) private var theme
    @State private var keep: Set<String> = Set(SafeMode.paused.filter(\.keepOff).map(\.id))

    var body: some View {
        let paused = SafeMode.paused
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 12) {
                Image(systemName: "shield.lefthalf.filled").font(.system(size: 22)).foregroundStyle(theme.accentText)
                    .accessibilityHidden(true)
                Text("Safe Start").font(theme.display(20)).foregroundStyle(theme.text)
            }
            Text(SafeMode.active
                 ? SafeMode.bannerText(SafeMode.reason, paused: SafeMode.stillPaused.count,
                                       likely: SafeMode.stillPaused.filter(\.changedRecently).count)
                    + " Tick Keep It Off for any you want to stay off after Restart Normally."
                 : "Kodiak Cleaner isn't using Safe Start now. Restart with Safe Start (Settings > Advanced) pauses the settings that draw effects or run in the background for one run.")
                .font(theme.body(13)).foregroundStyle(theme.text).fixedSize(horizontal: false, vertical: true)
            ScrollView {
                VStack(alignment: .leading, spacing: 10) {
                    if paused.isEmpty {
                        Text("Nothing Is Paused").font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                        Text("Your effects and background features were already off, so Safe Start had nothing to pause.")
                            .font(theme.body(12)).foregroundStyle(theme.muted)
                    }
                    ForEach(paused) { p in
                        HStack(alignment: .top, spacing: 12) {
                            VStack(alignment: .leading, spacing: 3) {
                                HStack(spacing: 8) {
                                    Text(p.item.name).font(theme.body(13, weight: .semibold)).foregroundStyle(theme.text)
                                    if p.changedRecently { Chip(text: "Changed Just Before") }
                                }
                                Text(p.released ? "\(p.item.place). You changed it in Safe Start, so your choice stays." : SafeMode.detail(p))
                                    .font(theme.body(12)).foregroundStyle(theme.muted).fixedSize(horizontal: false, vertical: true)
                            }
                            Spacer(minLength: 8)
                            if !p.released {
                                Toggle("Keep It Off", isOn: Binding(get: { keep.contains(p.id) }, set: { on in
                                    if on { keep.insert(p.id) } else { keep.remove(p.id) }
                                    p.keepOff = on
                                }))
                                .toggleStyle(KCCheckboxStyle())
                                .accessibilityLabel("Keep \(p.item.name) Off")
                            }
                        }
                        .padding(10)
                        .background(RoundedRectangle(cornerRadius: theme.radius).fill(theme.surface))
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            .frame(minHeight: 120, maxHeight: 360)
            HStack(spacing: 12) {
                Spacer()
                Button("Close") { model.sheet = nil }.kcButton(.secondary).keyboardShortcut(.cancelAction)
                if SafeMode.active {
                    Button("Restart Normally") { model.sheet = nil; SafeModeApp.restartNormally(model) }
                        .kcButton(.primary).keyboardShortcut(.defaultAction)
                }
            }
        }
        .padding(24)
        .frame(width: 640)
        .background(theme.bg)
    }
}
