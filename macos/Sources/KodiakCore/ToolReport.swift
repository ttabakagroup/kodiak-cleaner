import Foundation

/// Tool reports (Ted, 2026-12-15: "saving a report for network repair and any other missing tool"; Windows Core ToolReport,
/// Linux core/tool_report.py): each check, repair or change a tool runs leaves one plain-text report in Reports/<Tool>/, named
/// "YYYY-MM-DD HH-mm-ss <What>.txt". Reports hold what the page showed (names, counts, results), never file contents or
/// passwords. Reports older than Settings > Application > Keep Reports and Logs For (ReportRetention) are deleted when the next
/// one is saved and when Kodiak Cleaner starts.
public enum ToolReport {

    public static func folder(_ tool: String, base: String? = nil) -> String {
        (base ?? Paths.appSupport + "/Reports") + "/" + tool
    }

    static func stamp(_ when: Date, _ format: String) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = format
        return f.string(from: when)
    }

    public static func fileName(_ what: String, _ when: Date) -> String {
        let cleaned = String(what.map { $0.isLetter || $0.isNumber || " -()".contains($0) ? $0 : " " })
        var safe = cleaned.split(separator: " ").joined(separator: " ")
        if safe.count > 60 { safe = String(safe.prefix(60)).trimmingCharacters(in: .whitespaces) }
        return stamp(when, "yyyy-MM-dd HH-mm-ss") + " " + (safe.isEmpty ? "Report" : safe) + ".txt"
    }

    public static func text(_ tool: String, _ what: String, _ when: Date, _ lines: [String]) -> String {
        ([tool + ": " + what, stamp(when, "EEEE, MMMM d, yyyy HH:mm:ss"), ""] + lines).joined(separator: "\n") + "\n"
    }

    /// Deletes this tool's reports dated before the period (files without a date in their name stay). Returns how many.
    @discardableResult
    public static func prune(_ path: String, now: Date, days: Int) -> Int {
        let cutoff = ReportRetention.cutoff(now, days)
        var gone = 0
        for name in (try? FileManager.default.contentsOfDirectory(atPath: path)) ?? [] where name.hasSuffix(".txt") {
            guard let date = ReportRetention.dateInName(name) else { continue }
            if date < cutoff, (try? FileManager.default.removeItem(atPath: path + "/" + name)) != nil { gone += 1 }
        }
        return gone
    }

    /// Every tool's folder in Reports (at start and when the setting changes). Returns how many went.
    @discardableResult
    public static func pruneAll(now: Date = Date(), days: Int, base: String? = nil) -> Int {
        let reports = base ?? Paths.appSupport + "/Reports"
        let folders = ((try? FileManager.default.contentsOfDirectory(atPath: reports)) ?? []).map { reports + "/" + $0 }
        return folders.reduce(0) { $0 + prune($1, now: now, days: days) }
    }

    /// Saves the report and prunes old ones. Returns its path, or nil when it can't be written (never stops the tool).
    @discardableResult
    public static func save(_ tool: String, _ what: String, _ lines: [String], when: Date = Date(), base: String? = nil,
                            keepDays: Int = ReportRetention.days) -> String? {
        let path = folder(tool, base: base)
        do {
            try FileManager.default.createDirectory(atPath: path, withIntermediateDirectories: true)
            let target = path + "/" + fileName(what, when)
            try text(tool, what, when, lines).write(toFile: target, atomically: true, encoding: .utf8)
            prune(path, now: when, days: keepDays)
            return target
        } catch {
            ActivityLog.log(tool, "Couldn't save the report: \(error.localizedDescription)")
            return nil
        }
    }
}

/// Keep Reports and Logs For (Ted 2026-12-16, as Windows ReportRetention and Linux core/report_retention.py): 7, 14, 30, 60
/// or 90 days, 90 by default, for each tool's reports and the Cleaning Reports records. Nothing is kept longer than 90 days.
/// The monthly activity log isn't part of it.
public enum ReportRetention {
    public static let choices = [7, 14, 30, 60, 90]
    public static let defaultDays = 90
    /// The days the running copy keeps (set from the settings at start and when the setting changes).
    nonisolated(unsafe) public static var days = defaultDays

    public static func normalize(_ days: Int) -> Int { choices.contains(days) ? days : defaultDays }
    public static func label(_ days: Int) -> String { "\(days) Days" }

    /// A file dated before this is older than the period (today counts as day one).
    public static func cutoff(_ now: Date, _ days: Int) -> Date {
        Calendar.current.startOfDay(for: now.addingTimeInterval(-Double(normalize(days) - 1) * 86400))
    }

    /// The "yyyy-MM-dd" at the start of a name followed by a space or "_", or nil.
    public static func dateInName(_ name: String) -> Date? {
        guard name.count > 11, [" ", "_"].contains(name[name.index(name.startIndex, offsetBy: 10)]) else { return nil }
        let parse = DateFormatter()
        parse.locale = Locale(identifier: "en_US_POSIX")
        parse.dateFormat = "yyyy-MM-dd"
        return parse.date(from: String(name.prefix(10)))
    }

    /// Tool reports and cleaning records older than the period. Returns how many went.
    @discardableResult
    public static func pruneAll(now: Date = Date(), days: Int = ReportRetention.days, base: String? = nil) -> Int {
        ToolReport.pruneAll(now: now, days: days, base: base.map { $0 + "/Reports" })
            + BigCleaning.pruneRecords(now: now, days: days, path: base.map { $0 + "/Cleaning Records/records.jsonl" })
    }
}

extension NetworkTest {
    /// A test's part of a report: a heading, the verdict, then one line per check.
    public static func reportLines(_ heading: String, _ checks: [Check]) -> [String] {
        [heading, verdict(checks)] + checks.map { "  \($0.title): \($0.stateText). \($0.detail)" } + [""]
    }

    public static func adapterLines(_ adapters: [NetworkRepair.Adapter]) -> [String] {
        var lines = ["Network Adapters"]
        for a in adapters {
            var line = "  \(a.service) (\(a.kind), \(a.status))"
            if !a.addresses.isEmpty { line += ": " + a.addresses.joined(separator: ", ") }
            if !a.router.isEmpty { line += "; router \(a.router)" }
            if !a.dns.isEmpty { line += "; DNS " + a.dns.joined(separator: ", ") }
            lines.append(line)
        }
        lines.append("")
        return lines
    }
}

extension CrashHistory {
    /// A Check What Happened report (as Windows CrashHistory.ReportLines).
    public static func reportLines(_ summaryLine: String, events: [Event], awake: [Assertion], timers: [String]) -> [String] {
        let f = DateFormatter()
        f.dateStyle = .medium
        f.timeStyle = .short
        func line(_ e: Event) -> String {
            var text = "  \(f.string(from: e.when))  \(e.what)"
            if !e.cause.isEmpty { text += ". \(e.cause)" }
            if !e.whatToTry.isEmpty { text += " \(e.whatToTry)" }
            return text
        }
        let crashes: [String] = events.filter { [crash, shutdown, program].contains($0.what) }.map(line)
        let power: [String] = events.filter { [sleep, wake].contains($0.what) }.map(line)
        let keeping: [String] = awake.map { $0.why.isEmpty ? "  \($0.who): \($0.keeps)" : "  \($0.who): \($0.keeps) (\($0.why))" }
        var lines: [String] = [summaryLine, "", "Crashes and Shutdowns"]
        lines += crashes.isEmpty ? ["  None."] : crashes
        lines += ["", "Sleep and Wake"]
        lines += power.isEmpty ? ["  None."] : power
        lines += ["", "Keeping It Awake"]
        lines += keeping.isEmpty ? ["  Nothing listed."] : keeping
        lines += timers.map { "  " + $0 }
        return lines
    }
}

extension FileShredder {
    /// The saved report (Ted 2026-12-16, as Windows FileShredder.ReportLines): counts, passes and the files that couldn't be
    /// shredded. Shredded names are left out: listing them would leave the very trace shredding removes.
    public static func reportLines(level: String, _ results: [Result], stopped: Bool) -> [String] {
        var lines = ["Result: " + (stopped ? "Stopped. " : "") + summary(results),
                     "Passes: " + (levelNames[level] ?? level),
                     "Names of shredded files aren't saved, so this report leaves no trace of them."]
        let failed = results.filter { !$0.done }
        if !failed.isEmpty { lines += ["", "Couldn't Be Shredded (\(failed.count)):"] + failed.map { "  \($0.path): \($0.problem)" } }
        return lines
    }
}

extension MassRename {
    /// The saved report (Ted 2026-12-16, as Windows RenameOutcome.ReportLines): the pattern, each old and new name under its
    /// folder, then any that couldn't be changed.
    public static func reportLines(_ outcome: Outcome, pattern: String?) -> [String] {
        var lines: [String] = []
        if let pattern, !pattern.isEmpty { lines.append("Pattern: " + pattern) }
        lines.append("Changed: \(outcome.done.count)")
        if !outcome.failed.isEmpty { lines.append("Couldn't Be Changed: \(outcome.failed.count)") }
        var order: [String] = []
        var byFolder: [String: [Move]] = [:]
        for m in outcome.done {
            let folder = (m.from as NSString).deletingLastPathComponent
            if byFolder[folder] == nil { order.append(folder) }
            byFolder[folder, default: []].append(m)
        }
        for folder in order {
            lines += ["", folder] + byFolder[folder]!.map { "  \(($0.from as NSString).lastPathComponent)  ->  \(($0.to as NSString).lastPathComponent)" }
        }
        if !outcome.failed.isEmpty { lines += ["", "Couldn't Be Changed:"] + outcome.failed.map { "  \($0.path): \($0.reason)" } }
        return lines
    }
}

extension PrivacySwitches {
    /// The saved report (Ted 2026-12-16, as Windows PrivacySwitches.ReportLines): what changed, what couldn't, then every switch
    /// as it is now, A to Z.
    public static func reportLines(changed: [(title: String, on: Bool)], refused: [String], now: [(title: String, on: Bool)]) -> [String] {
        func state(_ on: Bool) -> String { on ? "On (private)" : "Off (macOS's default)" }
        var lines = ["Changed:"] + changed.map { "  \($0.title): \(state($0.on))" }
        if !refused.isEmpty { lines += ["", "Not Changed:"] + refused.map { "  " + $0 } }
        let every = now.sorted { $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedAscending }
        lines += ["", "Every Switch Now (\(every.filter(\.on).count) of \(every.count) on):"] + every.map { "  \($0.title): \(state($0.on))" }
        return lines
    }
}

extension Checkup {
    /// A Check My Mac report (as Windows PcCheckup.ReportLines): what a fix or tune-up does, the summary, then every check.
    public static func reportLines(_ results: [CheckResult], done: [String] = []) -> [String] {
        let word: (CheckLevel) -> String = { level in
            switch level {
            case .good: return "Good"
            case .notice: return "Worth Knowing"
            case .warning: return "Needs Attention"
            }
        }
        var lines: [String] = done.isEmpty ? [] : ["Done: " + done.joined(separator: "; ") + ".", ""]
        lines += [summary(results), ""]
        lines += results.map { "  \($0.title): \(word($0.level)). \($0.detail)" }
        return lines
    }
}
