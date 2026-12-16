import Foundation

/// Tool reports (Ted, 2026-12-15: "saving a report for network repair and any other missing tool"; Windows Core ToolReport,
/// Linux core/tool_report.py): each check, repair or change a tool runs leaves one plain-text report in Reports/<Tool>/, named
/// "YYYY-MM-DD HH-mm-ss <What>.txt". Reports hold what the page showed (names, counts, results), never file contents or
/// passwords. Reports older than keepDays are deleted when the next one is saved.
public enum ToolReport {
    public static let keepDays = 90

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
    public static func prune(_ path: String, now: Date, days: Int = keepDays) -> Int {
        let cutoff = Calendar.current.startOfDay(for: now.addingTimeInterval(-Double(days - 1) * 86400))
        let parse = DateFormatter()
        parse.locale = Locale(identifier: "en_US_POSIX")
        parse.dateFormat = "yyyy-MM-dd"
        var gone = 0
        for name in (try? FileManager.default.contentsOfDirectory(atPath: path)) ?? [] where name.hasSuffix(".txt") && name.count > 11 {
            guard let date = parse.date(from: String(name.prefix(10))), [" ", "_"].contains(name[name.index(name.startIndex, offsetBy: 10)]) else { continue }
            if date < cutoff, (try? FileManager.default.removeItem(atPath: path + "/" + name)) != nil { gone += 1 }
        }
        return gone
    }

    /// Saves the report and prunes old ones. Returns its path, or nil when it can't be written (never stops the tool).
    @discardableResult
    public static func save(_ tool: String, _ what: String, _ lines: [String], when: Date = Date(), base: String? = nil) -> String? {
        let path = folder(tool, base: base)
        do {
            try FileManager.default.createDirectory(atPath: path, withIntermediateDirectories: true)
            let target = path + "/" + fileName(what, when)
            try text(tool, what, when, lines).write(toFile: target, atomically: true, encoding: .utf8)
            prune(path, now: when)
            return target
        } catch {
            ActivityLog.log(tool, "Couldn't save the report: \(error.localizedDescription)")
            return nil
        }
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
