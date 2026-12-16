import Foundation

/// Pause and Resume Later, and the question asked when quitting during a task (Ted 2026-12-16, as Windows 0.9.76's Core
/// PausedTasks and ClosePrompt and the Linux edition's core/paused_tasks.py).
///
/// Quitting Kodiak Cleaner while a task runs asks Pause and Resume Later (only when a running task can be paused), Cancel Task
/// and Close, or Keep Running (the default). Only reading tasks are paused (scans, checks, hashing), never a task part way
/// through changing or removing things. Paused tasks are kept in "Paused Tasks.json" in the data folder and offered at the
/// next start: Resume, Not Now or Forget Them. Foundation only; tested.
public struct PausedTask: Codable, Equatable, Sendable {
    public var page: String
    public var title: String
    /// Carries on where it stopped (Hash Checker); otherwise starts again with the same choices.
    public var picksUp: Bool
    public var progress: String
    public var saved: Double
    public var data: [String: String]
    public var items: [String]

    public init(page: String, title: String, picksUp: Bool, progress: String = "", data: [String: String] = [:],
                items: [String] = [], saved: Double = Date().timeIntervalSince1970) {
        self.page = page
        self.title = title
        self.picksUp = picksUp
        self.progress = progress
        self.saved = saved
        self.data = data
        self.items = items
    }

    public var howText: String { picksUp ? "picks up where it left off" : "starts again with the same choices" }
    /// "Working Out Hashes (12 of 40 files done), picks up where it left off".
    public var line: String { title + (progress.isEmpty ? "" : " (\(progress))") + ", " + howText }
    public func get(_ key: String) -> String? { data[key] }
}

public enum PausedTasks {
    public static let fileName = "Paused Tasks.json"
    public static let keepDayChoices = [1, 7, 30, 0]
    public static let defaultKeepDays = 7

    public static func path(in root: String) -> String { (root as NSString).appendingPathComponent(fileName) }

    public static func load(_ root: String) -> [PausedTask] {
        guard let data = FileManager.default.contents(atPath: path(in: root)),
              let tasks = try? JSONDecoder().decode([PausedTask].self, from: data) else { return [] }
        return tasks.filter { !$0.page.isEmpty && !$0.title.isEmpty }
    }

    /// Saves the list; an empty list removes the file. False when it couldn't be written.
    @discardableResult
    public static func save(_ root: String, _ tasks: [PausedTask]) -> Bool {
        let file = path(in: root)
        let fm = FileManager.default
        if tasks.isEmpty {
            if fm.fileExists(atPath: file) { return (try? fm.removeItem(atPath: file)) != nil }
            return true
        }
        do {
            try fm.createDirectory(atPath: root, withIntermediateDirectories: true)
            let encoder = JSONEncoder()
            encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
            try encoder.encode(tasks).write(to: URL(fileURLWithPath: file), options: .atomic)
            return true
        } catch {
            return false
        }
    }

    /// One task per page: a page paused again replaces its older one.
    public static func merge(_ before: [PausedTask], _ added: [PausedTask]) -> [PausedTask] {
        var result = before
        for task in added {
            result.removeAll { $0.page.lowercased() == task.page.lowercased() }
            result.append(task)
        }
        return result
    }

    /// Drops tasks older than keepDays (0 keeps them until resumed or forgotten).
    public static func fresh(_ tasks: [PausedTask], now: Double = Date().timeIntervalSince1970, keepDays: Int) -> [PausedTask] {
        tasks.filter { keepDays <= 0 || now - $0.saved <= Double(keepDays) * 86400 }
    }

    public static func keepLabel(_ days: Int) -> String {
        days <= 0 ? "Until Resumed" : days == 1 ? "1 Day" : "\(days) Days"
    }

    public static func normalizeKeep(_ days: Int) -> Int { keepDayChoices.contains(days) ? days : defaultKeepDays }
}

/// The question asked when quitting during a task (Windows ClosePrompt, Linux paused_tasks.question).
public enum ClosePrompt {
    public static let pause = "Pause and Resume Later"
    public static let cancel = "Cancel Task and Close"
    public static let cancelMany = "Cancel Tasks and Close"
    public static let keep = "Keep Running"
    /// What quitting does while Ask Before Closing During a Task is off.
    public static let choicePause = "pause"
    public static let choiceCancel = "cancel"
    public static let choices = [(choicePause, pause), (choiceCancel, cancel)]

    public struct Question: Equatable, Sendable {
        public var heading: String
        public var message: String
        public var caution: String
        /// Keep Running (or Keep Open) is last and is the default.
        public var buttons: [String]
        public var defaultButton: Int { buttons.count - 1 }
        public var pauseButton: String? { buttons.first { $0 == ClosePrompt.pause } }
        public var stopButton: String? { buttons.count >= 2 ? buttons[buttons.count - 2] : nil }
        public var keepButton: String { buttons[buttons.count - 1] }
    }

    /// running: (title, canPause) per running task; pending: unfinished work that isn't a task.
    public static func question(running: [(String, Bool)], pending: [String] = [], appName: String,
                                action: String = "Close") -> Question {
        var tasks: [(String, Bool)] = []
        for (title, canPause) in running {
            if let i = tasks.firstIndex(where: { $0.0 == title }) {
                tasks[i].1 = tasks[i].1 && canPause
            } else {
                tasks.append((title, canPause))
            }
        }
        let anyPause = tasks.contains { $0.1 }
        let lines = tasks.map { "• " + $0.0 + (anyPause ? ($0.1 ? " (can be paused)" : " (can't be paused, it's changing things)") : "") }
            + pending.map { "• " + $0 }
        let heading = tasks.isEmpty ? "Some Work Isn't Finished" : tasks.count == 1 ? "A Task Is Still Running" : "Tasks Are Still Running"
        let intro = (lines.count == 1 ? "This isn't finished yet:\n" : "These aren't finished yet:\n") + lines.joined(separator: "\n")
        let message = tasks.isEmpty
            ? intro + "\n\n\(action) \(appName) anyway?"
            : intro + "\n\nWhat would you like to do before \(appName) \(action == "Close" ? "closes" : "restarts")?"
        var buttons: [String] = []
        var caution: [String] = []
        let one = tasks.count == 1
        if anyPause {
            buttons.append(pause)
            let pausable = tasks.filter { $0.1 }.count
            caution.append("Pause and Resume Later saves where \(pausable == 1 ? "it is" : "they are") and offers to carry on the next time \(appName) opens.")
        }
        if !tasks.isEmpty {
            let stop = action == "Close" ? (one ? cancel : cancelMany) : "Cancel \(one ? "Task" : "Tasks") and \(action)"
            buttons.append(stop)
            caution.append("\(stop) stops \(one ? "it" : "them") part way" + (pending.isEmpty ? "." : " and loses changes that aren't saved."))
            buttons.append(keep)
            caution.append("Keep Running leaves \(appName) open so \(one ? "it" : "they") can finish.")
        } else {
            buttons.append("\(action) Anyway")
            caution.append("\(action) Anyway loses changes that aren't saved.")
            buttons.append("Keep Open")
            caution.append("Keep Open lets you finish first.")
        }
        return Question(heading: heading, message: message, caution: caution.joined(separator: " "), buttons: buttons)
    }
}
