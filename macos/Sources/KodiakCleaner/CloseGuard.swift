import AppKit
import KodiakCore
import SwiftUI

/// Quitting during a task (Ted 2026-12-16, as Windows 0.9.76's BackgroundTasks.ConfirmStop and PausedTaskService, and the
/// Linux edition's ui/close_guard.py).
///
/// Quitting (or closing the last window) while a task runs asks Pause and Resume Later (only when a running task can be
/// paused), Cancel Task and Close, or Keep Running (Esc). Cancel asks each task to stop and waits up to 10 seconds so it can
/// tidy up. Paused tasks are saved by KodiakCore/PausedTasks.swift and offered at the next start: Resume, Not Now, Forget Them.
/// Only reading tasks can be paused; never add a task that changes or removes things to `pausable`.
@MainActor
enum CloseGuard {
    /// The running task titles (RunningTasks.current) that can be saved for later. Reading only.
    static let pausable = ["Analyzing", "Scanning Folders", "Looking for Duplicates", "Looking for Empty Folders",
                           "Looking for Large Files", "Working Out Hashes", "Deep Scan"]
    static let stopWait: TimeInterval = 10

    /// Set once the person agreed (or the setting answered); the next applicationShouldTerminate goes ahead.
    private static var agreed = false
    private static var asking = false

    /// True when quitting may go ahead now. Otherwise the question is up (or tasks are stopping) and quitting happens later.
    static func mayQuit() -> Bool {
        if agreed || Motion.still || AppModel.isAutomatedRun { return true }
        // Drive Wiper's whole-drive wipe keeps its own question (WiperModel.shouldQuit), which runs after this one.
        let tasks = RunningTasks.current().filter { $0.page != .wiper }
        guard !tasks.isEmpty else { return true }
        guard !asking else { return false }
        let saved = tasks.map { ($0, saveForLater($0)) }
        let settings = AppModel.shared.settings
        if !settings.askBeforeClosingTask {
            finish(saved, pause: settings.closeTaskChoice != ClosePrompt.choiceCancel)
            return false
        }
        let q = ClosePrompt.question(running: saved.map { ($0.0.title, $0.1 != nil) }, appName: AppInfo.name)
        // The window may be closed (or hidden in the menu bar): bring it back so the question has somewhere to show.
        if !NSApp.windows.contains(where: { $0.canBecomeMain && $0.isVisible }) { MenuBarIcon.shared.open() }
        asking = true
        let stopText = q.stopButton ?? ClosePrompt.cancel
        var request = DialogRequest(title: q.heading, message: q.message + "\n\n" + q.caution,
                                    confirm: q.pauseButton ?? stopText, cancel: q.keepButton,
                                    danger: q.pauseButton == nil, delete: false)
        request.action = { asking = false; finish(saved, pause: q.pauseButton != nil) }
        if q.pauseButton != nil {
            request.other = stopText
            request.otherAction = { asking = false; finish(saved, pause: false) }
        }
        AppModel.shared.ask(request)
        // Keep Running (Esc) only closes the question.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { watchAnswer(request.id) }
        return false
    }

    /// Notices when the question went away with Keep Running, so a later quit asks again.
    private static func watchAnswer(_ id: UUID) {
        guard asking else { return }
        if AppModel.shared.dialog?.id == id {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { watchAnswer(id) }
        } else {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { asking = false }
        }
    }

    private static func finish(_ saved: [(RunningTask, PausedTask?)], pause: Bool) {
        if pause {
            let paused = saved.compactMap(\.1)
            if !paused.isEmpty {
                let root = Paths.appSupport
                if PausedTasks.save(root, PausedTasks.merge(PausedTasks.load(root), paused)) {
                    ActivityLog.log("Running Tasks", "Paused to resume later: " + paused.map { $0.title + ($0.progress.isEmpty ? "" : " (\($0.progress))") }.joined(separator: "; "))
                } else {
                    ActivityLog.log("Running Tasks", "Couldn't save the paused tasks.")
                }
            }
        }
        var asked = false
        for (task, _) in saved { asked = stop(task) || asked }
        var titles: [String] = []
        for (task, _) in saved where !titles.contains(task.title) { titles.append(task.title) }
        ActivityLog.log("Running Tasks", "Close: stopped " + titles.joined(separator: "; "))
        let until = Date().addingTimeInterval(asked ? stopWait : 0)
        func wait() {
            let left = RunningTasks.current().filter { t in saved.contains { $0.0.id == t.id } && canStop(t) }
            if !left.isEmpty && Date() < until {
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) { wait() }
                return
            }
            agreed = true
            NSApp.terminate(nil)
        }
        wait()
    }

    // MARK: Each page's part

    private static func canStop(_ task: RunningTask) -> Bool {
        switch task.page {
        case .disk, .duplicates, .empty, .large, .hash, .shredder, .usbwriter: return true
        case .drivehealth: return DriveHealthState.shared.deepFolder != nil
        default: return false
        }
    }

    /// Asks the task to stop; false when it has no Stop (it ends with Kodiak Cleaner).
    private static func stop(_ task: RunningTask) -> Bool {
        switch task.page {
        case .disk: DiskState.shared.stop()
        case .duplicates: DuplicatesState.shared.stop()
        case .empty: EmptyFoldersState.shared.stop()
        case .large: LargeFilesState.shared.stop()
        case .hash: HashState.shared.stop()
        case .shredder: ShredderState.shared.cancel()
        case .usbwriter: UsbWriterState.shared.stopWriting()
        case .drivehealth: DriveHealthState.shared.stopDeep()
        default: return false
        }
        return canStop(task)
    }

    /// What the task needs to carry on later, or nil when it can't be paused.
    static func saveForLater(_ task: RunningTask) -> PausedTask? {
        guard pausable.contains(task.title) else { return nil }
        switch task.page {
        case .cleaner:
            guard task.title == "Analyzing" else { return nil }
            return PausedTask(page: "cleaner", title: "Analyzing", picksUp: false)
        case .disk:
            return PausedTask(page: "disk", title: task.title, picksUp: false, progress: DiskState.shared.status, data: ["folder": DiskState.shared.folder])
        case .empty:
            return PausedTask(page: "empty", title: task.title, picksUp: false, data: ["folder": EmptyFoldersState.shared.folder])
        case .large:
            let s = LargeFilesState.shared
            return PausedTask(page: "large", title: task.title, picksUp: false, data: ["folder": s.folder, "minimum": "\(s.minimum)"])
        case .duplicates:
            let s = DuplicatesState.shared
            return PausedTask(page: "duplicates", title: task.title, picksUp: false,
                              data: ["folder": s.folder, "minimum": "\(s.minimum)", "skipHidden": s.skipHidden ? "1" : "0",
                                     "simple": s.simple ? "1" : "0", "place": s.place, "simpleFolder": s.simpleFolder])
        case .hash:
            return HashState.shared.saveForLater()
        case .drivehealth:
            // Deep Scan (audit gaps, Ted 2026-12-16, as Linux): starts again on the same drive, after the password.
            return DriveHealthState.shared.saveForLater()
        default:
            return nil
        }
    }

    // MARK: At start

    /// At start, once nothing else is showing: the tasks paused at the last quit (Resume, Not Now, Forget Them), or straight
    /// away with Resume Paused Tasks Right Away.
    static func hasPaused() -> Bool { !freshTasks().isEmpty }

    private static func freshTasks() -> [PausedTask] {
        let pages = Set(["cleaner", "disk", "duplicates", "empty", "large", "hash", "drivehealth"])
        let root = Paths.appSupport
        let all = PausedTasks.load(root)
        let fresh = PausedTasks.fresh(all, keepDays: AppModel.shared.settings.pausedKeepDays).filter { pages.contains($0.page) }
        if fresh.count != all.count { PausedTasks.save(root, fresh) }
        return fresh
    }

    static func offer(then done: (() -> Void)? = nil, tries: Int = 0) {
        let model = AppModel.shared
        let tasks = freshTasks()
        guard !tasks.isEmpty, !AppModel.isAutomatedRun else { done?(); return }
        if model.sheet != nil || model.dialog != nil {
            // After the Beta Software notice or What's New closes (up to 10 minutes).
            if tries < 600 { DispatchQueue.main.asyncAfter(deadline: .now() + 1) { offer(then: done, tries: tries + 1) } }
            return
        }
        if model.settings.resumePausedRightAway {
            resume(tasks)
            done?()
            return
        }
        let one = tasks.count == 1
        var request = DialogRequest(
            title: one ? "Resume the Paused Task?" : "Resume the Paused Tasks?",
            message: (one ? "This was paused when \(AppInfo.name) last closed:\n" : "These were paused when \(AppInfo.name) last closed:\n")
                + tasks.map { "• " + $0.line }.joined(separator: "\n"),
            confirm: "Resume", cancel: "Not Now")
        request.action = { resume(tasks); done?() }
        request.other = "Forget Them"
        request.otherPlain = true
        request.otherAction = {
            PausedTasks.save(Paths.appSupport, [])
            ActivityLog.log("Running Tasks", "Forgot the paused tasks.")
            done?()
        }
        model.ask(request)
    }

    /// Clears the file first, then starts each one; pages are shown in turn so each one's scan starts where its folder is.
    static func resume(_ tasks: [PausedTask]) {
        PausedTasks.save(Paths.appSupport, [])
        var delay = 0.0
        for task in tasks.reversed() {
            DispatchQueue.main.asyncAfter(deadline: .now() + delay) { resumeOne(task) }
            delay += 0.4
        }
    }

    private static func resumeOne(_ task: PausedTask) {
        let model = AppModel.shared
        ActivityLog.log("Running Tasks", "Resumed " + task.title)
        func number(_ key: String) -> Int64? { task.get(key).flatMap { Int64($0) } }
        func folder(_ key: String = "folder") -> String? {
            task.get(key).flatMap { FS.info($0)?.kind == .directory ? $0 : nil }
        }
        switch task.page {
        case "cleaner":
            model.page = .cleaner
            if model.working == nil { model.analyze() }
        case "disk":
            DiskState.shared.folder = folder() ?? DiskState.shared.folder
            DiskState.shared.resumePending = true
            model.page = .disk
        case "empty":
            EmptyFoldersState.shared.folder = folder() ?? EmptyFoldersState.shared.folder
            EmptyFoldersState.shared.resumePending = true
            model.page = .empty
        case "large":
            let s = LargeFilesState.shared
            s.folder = folder() ?? s.folder
            s.minimum = number("minimum") ?? s.minimum
            s.resumePending = true
            model.page = .large
        case "duplicates":
            let s = DuplicatesState.shared
            s.simple = task.get("simple") != "0"
            s.folder = folder() ?? s.folder
            s.simpleFolder = folder("simpleFolder") ?? s.simpleFolder
            s.place = task.get("place") ?? s.place
            if !s.simple {
                s.minimum = number("minimum") ?? s.minimum
                s.skipHidden = task.get("skipHidden") != "0"
            }
            s.resumePending = true
            model.page = .duplicates
        case "hash":
            model.page = .hash
            HashState.shared.resume(task)
        case "drivehealth":
            model.page = .drivehealth
            DriveHealthState.shared.resume(task)
        default:
            break
        }
    }
}

extension View {
    /// Starts the page's scan again when a paused one is resumed (CloseGuard.resume sets resumePending and opens the page).
    func resumesScan(_ state: ToolScan, _ scan: @escaping () -> Void) -> some View {
        self
            .onAppear { if state.resumePending && !state.working { state.resumePending = false; scan() } }
            .onChange(of: state.resumePending) { _, pending in
                if pending && !state.working { state.resumePending = false; scan() }
            }
    }
}
