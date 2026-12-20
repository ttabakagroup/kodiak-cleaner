import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif

/// Send Usage Report and Send Log Report (Ted, 2026-12-11; the Windows edition's UsageCounts, UsageReport, LogReport and
/// ReportSender, Windows 0.9.67, and the Linux edition's usage_report). The counts live in Usage.json beside Settings.json and
/// never leave the Mac on their own: a report is only sent after the person reads every word of it in the report window and
/// presses Send. It goes over HTTPS to www.kodiakcleaner.app/api/report, which emails it to Ted and keeps nothing.
public enum UsageReport {
    public static let endpoint = URL(string: "https://www.kodiakcleaner.app/api/report")!
    public static let maxLog = 190_000
    public static let maxNote = 2000
    public static let usage = "usage", log = "log", error = "error"

    // MARK: Counts

    public struct Counts: Codable, Equatable {
        public var since: Double? = nil
        public var pages: [String: Int] = [:]
        public var tools: [String: Int] = [:]
        public var daysUsed = 0
        public var lastDay = ""
        public init() {}
    }

    public static var countsFile: String { Paths.appSupport + "/Usage.json" }
    private static let queue = DispatchQueue(label: "Kodiak Cleaner usage counts")

    /// Page and tool keys only: letters, digits, "-" and "_", at most 40.
    public static func key(_ text: String) -> String {
        String(text.lowercased().filter { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-" || $0 == "_") }.prefix(40))
    }

    public static func load(_ path: String = countsFile) -> Counts {
        guard let data = FileManager.default.contents(atPath: path), let counts = try? JSONDecoder().decode(Counts.self, from: data) else { return Counts() }
        return counts
    }

    static func save(_ counts: Counts, _ path: String) {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(counts) else { return }
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        try? data.write(to: URL(fileURLWithPath: path), options: .atomic)
    }

    static func change(_ path: String, _ now: Date, wait: Bool, _ edit: @escaping (inout Counts) -> Void) {
        let work = {
            var counts = load(path)
            if counts.since == nil { counts.since = now.timeIntervalSince1970 }
            edit(&counts)
            save(counts, path)
        }
        if wait { queue.sync(execute: work) } else { queue.async(execute: work) }
    }

    /// One more for this page or tool ("pages" or "tools"). Written off the main thread, so a click never waits.
    public static func count(_ kind: String, _ name: String, at now: Date = Date(), path: String = countsFile, wait: Bool = false) {
        let name = key(name)
        guard !name.isEmpty else { return }
        change(path, now, wait: wait) { counts in
            if kind == "tools" { counts.tools[name, default: 0] += 1 } else { counts.pages[name, default: 0] += 1 }
        }
    }

    /// Counts today once.
    public static func countDay(_ today: Date = Date(), path: String = countsFile, wait: Bool = false) {
        let day = ActivityLog.stamp("yyyy-MM-dd", today)
        change(path, today, wait: wait) { counts in
            guard counts.lastDay != day else { return }
            counts.lastDay = day
            counts.daysUsed += 1
        }
    }

    /// Clear Usage Counts: everything back to zero, counting again from now.
    public static func clear(at now: Date = Date(), path: String = countsFile) {
        queue.sync {
            var counts = Counts()
            counts.since = now.timeIntervalSince1970
            save(counts, path)
        }
    }

    // MARK: The reports

    static func plural(_ n: Int, _ word: String) -> String {
        let f = NumberFormatter()
        f.numberStyle = .decimal
        f.locale = Locale(identifier: "en_US")
        return "\(f.string(from: NSNumber(value: n)) ?? String(n)) \(word)\(n == 1 ? "" : "s")"
    }

    static func sorted(_ counts: [String: Int]) -> [(String, Int)] {
        counts.filter { $0.value > 0 }.sorted { $0.value != $1.value ? $0.value > $1.value : $0.key < $1.key }.map { ($0.key, $0.value) }
    }

    static func list(_ title: String, _ counts: [String: Int], _ titleOf: (String) -> String) -> String {
        var out = "\n\(title)\n"
        let items = sorted(counts)
        if items.isEmpty { return out + "None yet\n" }
        for (name, n) in items {
            let shown = titleOf(name)
            out += shown + (shown.lowercased() != name.lowercased() ? " (\(name))" : "") + ": \(n)\n"
        }
        return out
    }

    /// The Usage Report, exactly as shown and sent.
    public static func usageText(details: String, counts: Counts, starts: Int, settings: [(String, String)],
                                 titleOf: (String) -> String, now: Date = Date()) -> String {
        var out = "Kodiak Cleaner Usage Report\nMade " + ActivityLog.stamp("yyyy-MM-dd", now)
        if let since = counts.since {
            let days = max(1, Int((now.timeIntervalSince1970 - since) / 86400) + ((now.timeIntervalSince1970 - since).truncatingRemainder(dividingBy: 86400) > 0 ? 1 : 0))
            out += ", counting since \(ActivityLog.stamp("yyyy-MM-dd", Date(timeIntervalSince1970: since))) (\(plural(days, "day")))"
        }
        out += "\n\nAbout This Copy\n\(details)\n"
        out += "\nUse\nStarted: \(plural(starts, "time"))\nDays used: \(counts.daysUsed)\n"
        out += "Pages opened: \(counts.pages.values.reduce(0, +))\n"
        out += list("Pages Opened (Most First)", counts.pages, titleOf)
        out += list("Tools Run (Most First)", counts.tools, titleOf)
        if !settings.isEmpty { out += "\nSettings\n" + settings.map { "\($0.0): \($0.1)\n" }.joined() }
        return out
    }

    public static func usageSummary(counts: Counts, starts: Int, titleOf: (String) -> String) -> String {
        let top = sorted(counts.pages).prefix(5).map { "\(titleOf($0.0)) \($0.1)" }.joined(separator: ", ")
        return "Started \(plural(starts, "time")), used on \(plural(counts.daysUsed, "day")). Most opened: \(top.isEmpty ? "nothing yet" : top)."
    }

    /// The end of text that fits in room characters, starting on a whole line.
    public static func tail(_ text: String, room: Int) -> String {
        let text = text.replacingOccurrences(of: "\r\n", with: "\n")
        if room <= 0 { return "(left out: too long)\n" }
        if text.count <= room { return text }
        let chars = Array(text)
        let cut = chars.count - room + 40
        var start = cut
        if let nl = chars[min(chars.count - 1, cut)...].firstIndex(of: "\n") { start = nl + 1 }
        return "(older lines left out)\n" + String(chars[min(start, chars.count)...])
    }

    /// The Log Report: details, recent errors and, when ticked, this month's activity log.
    public static func logText(details: String, errors: [String], monthLog: String?, days: Int = ProblemReport.days) -> String {
        var out = "Kodiak Cleaner Log Report\n\nAbout This Copy\n\(details)\n"
        out += "\nRecent Errors (Last \(days) Days)\n" + (errors.isEmpty ? "None\n" : errors.map { $0 + "\n" }.joined())
        if let monthLog {
            let part = tail(monthLog, room: maxLog - out.count - 40)
            out += "\nThis Month's Activity Log\n" + part + (part.hasSuffix("\n") ? "" : "\n")
        }
        return out
    }

    public static func monthLog(folder: String = ActivityLog.folder, now: Date = Date()) -> String {
        (try? String(contentsOfFile: folder + "/" + ActivityLog.fileName(now), encoding: .utf8)) ?? ""
    }

    // MARK: Sending

    public static func emailLooksRight(_ email: String) -> Bool {
        let email = email.trimmingCharacters(in: .whitespacesAndNewlines)
        if email.isEmpty { return true }
        guard email.count <= 254 else { return false }
        return email.range(of: #"^[^\s@<>()",;:]+@[^\s@<>()",;:]+\.[^\s@<>()",;:]{2,}$"#, options: .regularExpression) != nil
    }

    public struct Payload: Codable, Equatable {
        public var kind: String
        public var app = "Kodiak Cleaner"
        public var platform = "Mac"
        public var version: String
        public var os: String
        public var summary: String
        public var note: String
        public var email: String
        public var report: String

        public init(kind: String, version: String, os: String, summary: String, note: String, email: String, report: String) {
            self.kind = kind
            self.version = version
            self.os = os
            self.summary = summary
            self.note = String(note.trimmingCharacters(in: .whitespacesAndNewlines).prefix(UsageReport.maxNote))
            self.email = email.trimmingCharacters(in: .whitespacesAndNewlines)
            self.report = report
        }
    }

    /// (sent, message) from the website's answer.
    public static func readAnswer(ok: Bool, status: Int, body: Data) -> (Bool, String) {
        let json = (try? JSONSerialization.jsonObject(with: body)) as? [String: Any] ?? [:]
        if ok && (json["ok"] as? Bool) == true { return (true, "Sent. Thank you, it really helps.") }
        if let error = json["error"] as? String, !error.isEmpty { return (false, error) }
        return (false, "The website couldn't take the report right now (error \(status)). Please try again later.")
    }

    /// Posts one report the person pressed Send on. Never called on its own.
    public static func send(_ payload: Payload) async -> (Bool, String) {
        guard emailLooksRight(payload.email) else { return (false, "That email address doesn't look right. Fix it or leave it empty.") }
        var request = URLRequest(url: endpoint, timeoutInterval: 30)
        request.httpMethod = "POST"
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.setValue("Kodiak Cleaner for Mac", forHTTPHeaderField: "User-Agent")
        request.httpBody = try? JSONEncoder().encode(payload)
        do {
            let (data, response) = try await URLSession.shared.data(for: request)
            let status = (response as? HTTPURLResponse)?.statusCode ?? 0
            return readAnswer(ok: (200..<300).contains(status), status: status, body: data)
        } catch {
            return (false, "The report couldn't reach www.kodiakcleaner.app (\(error.localizedDescription)). Check your internet connection and try again.")
        }
    }
}
