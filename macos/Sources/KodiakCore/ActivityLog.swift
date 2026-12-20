import Foundation

/// A small activity log (2026-12-10, as the Windows and Linux editions): one plain-text file a month in
/// ~/Library/Application Support/Kodiak Cleaner/Logs, "yyyy-MM-dd HH:mm:ss  Area: message", the newest 12 kept. It notes
/// errors and update checks so Report a Problem has something to go on. Never file contents; it stays on this Mac.
public enum ActivityLog {
    public static let keepMonths = 12
    public static var folder: String { Paths.data + "/Logs" }

    public static func fileName(_ date: Date) -> String { "Kodiak Cleaner \(stamp("yyyy-MM", date)).log" }

    public static func log(_ area: String, _ message: String, at date: Date = Date()) {
        let line = "\(stamp("yyyy-MM-dd HH:mm:ss", date))  \(area): " +
            message.split(whereSeparator: { $0 == "\n" || $0 == "\r" }).joined(separator: " ") + "\n"
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let file = folder + "/" + fileName(date)
        if let handle = FileHandle(forWritingAtPath: file) {
            handle.seekToEndOfFile()
            handle.write(Data(line.utf8))
            try? handle.close()
        } else {
            try? line.write(toFile: file, atomically: true, encoding: .utf8)
            prune()
        }
    }

    /// Logs an error. One that isn't the system refusing (a file in use, no permission, no network) is a mistake inside Kodiak
    /// Cleaner, so it also goes in the error log with a report to send (Ted, 2026-12-20, as Windows' IsUnexpected).
    public static func error(_ area: String, _ error: Error) {
        log("Error", "Error: \(area): \(String(describing: type(of: error))): \(error.localizedDescription)")
        if isUnexpected(error) { ErrorLog.record(error, kind: ErrorLog.caught, tool: area) }
    }

    public static func isUnexpected(_ error: Error) -> Bool {
        let domain = (error as NSError).domain
        return ![NSCocoaErrorDomain, NSPOSIXErrorDomain, NSURLErrorDomain, NSOSStatusErrorDomain].contains(domain)
    }

    static func prune() {
        let files = ((try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? [])
            .filter { $0.hasPrefix("Kodiak Cleaner ") && $0.hasSuffix(".log") }.sorted()
        for old in files.dropLast(keepMonths) { try? FileManager.default.removeItem(atPath: folder + "/" + old) }
    }

    static func stamp(_ format: String, _ date: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = format
        return f.string(from: date)
    }
}

/// Report a Problem (Windows 0.9.60, 2026-12-10): one click copies a short report (the safe details plus the recent error
/// lines of the activity log) and opens the contact form, so the person only pastes and presses Send. Nothing is sent by
/// Kodiak Cleaner itself. The home folder, computer name and user name are replaced first.
public enum ProblemReport {
    public static let maxErrors = 15
    public static let days = 14
    public static let maxLength = 3500

    static func isError(_ line: String) -> Bool {
        let rest = line.dropFirst(19).trimmingCharacters(in: .whitespaces)
        let message = rest.components(separatedBy: ": ").dropFirst().joined(separator: ": ")
        return rest.hasPrefix("Error:") || rest.contains("Error:") || message.hasPrefix("Couldn't")
    }

    public static func errorLines(_ lines: [String], now: Date) -> [String] {
        let since = now.addingTimeInterval(-Double(days) * 86400)
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HH:mm:ss"
        let picked = lines.filter { line in
            guard line.count > 19, let at = f.date(from: String(line.prefix(19))) else { return false }
            return at >= since && isError(line)
        }
        return Array(picked.suffix(maxErrors))
    }

    public static func recentErrors(folder: String = ActivityLog.folder, now: Date = Date()) -> [String] {
        let lastMonth = Calendar(identifier: .gregorian).date(byAdding: .month, value: -1, to: now) ?? now
        var lines: [String] = []
        for month in [lastMonth, now] {
            if let text = try? String(contentsOfFile: folder + "/" + ActivityLog.fileName(month), encoding: .utf8) {
                lines += text.components(separatedBy: "\n")
            }
        }
        return errorLines(lines, now: now)
    }

    public static func scrub(_ text: String, home: String = NSHomeDirectory(), user: String = NSUserName(),
                             computer: String = ProcessInfo.processInfo.hostName.components(separatedBy: ".").first ?? "") -> String {
        var out = text
        if home.count > 3 { out = out.replacingOccurrences(of: home, with: "~") }
        if computer.count > 1 { out = out.replacingOccurrences(of: computer, with: "<computer>", options: .caseInsensitive) }
        if user.count > 1 { out = out.replacingOccurrences(of: user, with: "<user>", options: .caseInsensitive) }
        return out
    }

    public static func build(details: String, errors: [String]) -> String {
        var out = "What happened (and what you were doing):\n\n\n--- Problem report ---\n\(details)\n"
        if errors.isEmpty { return out + "Recent errors: none in the last \(days) days.\n" }
        out += "Recent errors (last \(days) days):\n"
        let room = maxLength - out.count
        var kept = errors
        while kept.count > 1 && kept.reduce(0, { $0 + $1.count + 1 }) > room { kept.removeFirst() }
        for e in kept { out += (e.count <= room ? e : String(e.prefix(max(0, room - 1))) + "…") + "\n" }
        return out
    }

    public static func report() -> String { scrub(build(details: Feedback.details(), errors: recentErrors())) }
}
