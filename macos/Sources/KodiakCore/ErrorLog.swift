import Foundation

/// Error reports (Ted, 2026-12-20, as Windows 0.9.78's ErrorLog and Linux 0.8.52's core/error_log.py): "if the app or system detects
/// an error caused by Kodiak Cleaner or one of its tools, it should log the error and allow the user to copy it for submission ... only
/// the specific information related to the error ... no data that could compromise the user's privacy ... as a zip file".
/// One JSON record per error in Logs/Errors (always on; the newest 100, for 90 days; the same mistake within a day counted on one
/// record). `clean` removes the home folder, user name, computer name, other paths (folder and file names; the file type stays),
/// email and IP addresses. Nothing is sent: the person copies, saves a ZIP or sends after reading every word.
public enum ErrorLog {
    public static let maxKept = 100
    public static let daysKept = 90
    public static let stepsKept = 12
    public static let framesKept = 12
    public static let caught = "caught", unhandled = "unhandled", crash = "crash", system = "system"
    public static let kindText = [caught: "Error", unhandled: "Unexpected Error", crash: "Closed Unexpectedly", system: "Reported by the System"]

    /// Tests set it; else Logs/Errors beside the activity log.
    nonisolated(unsafe) public static var folderOverride: String?
    public static var folder: String { folderOverride ?? ActivityLog.folder + "/Errors" }
    /// The page on screen ("Disk Analyzer"), set by the app.
    nonisolated(unsafe) public static var currentTool: () -> String = { "" }
    /// Called for each new record (the app may show the error pop-up).
    nonisolated(unsafe) public static var onRecorded: ((Record) -> Void)?

    private static let lock = NSLock()
    nonisolated(unsafe) private static var trail: [String] = []

    public struct Record: Codable, Equatable, Identifiable {
        public var id = ""
        public var whenUtc: Date
        public var lastUtc: Date
        public var times = 1
        public var kind: String
        public var tool = ""
        public var doing = ""
        public var type = ""
        public var message = ""
        public var `where`: [String] = []
        public var causes: [String] = []
        public var steps: [String] = []
        public var version = ""
        public var system = ""
        public var admin = false
        public var seen = false

        public var signature: String { "\(kind)|\(tool)|\(type)|\(self.where.first ?? message)" }
        public var kindName: String { ErrorLog.kindText[kind] ?? kind }
        public var closedTheApp: Bool { kind == ErrorLog.crash || kind == ErrorLog.system }
        public var summary: String {
            let text = (type.isEmpty ? message : "\(type): \(message)").split(whereSeparator: \.isNewline).joined(separator: " ")
            return text.count <= 160 ? text : String(text.prefix(159)) + "…"
        }
    }

    // MARK: privacy

    static let systemRoots = ["/System/", "/usr/", "/Library/", "/Applications/", "/private/var/db/", "/opt/", "/bin/", "/sbin/"]

    public static func clean(_ text: String, home: String = NSHomeDirectory(), user: String = NSUserName(),
                             computer: String = ProcessInfo.processInfo.hostName.components(separatedBy: ".").first ?? "") -> String {
        guard !text.isEmpty else { return "" }
        var out = replace(text, #"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}"#) { _ in "<email>" }
        out = replace(out, #"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b"#) { _ in "<address>" }
        out = replace(out, #"(?<![\w.:/])(?:~|/[\w.\-]+)(?:/[^/"'<>\n]+?(?=/))*(?:/[^/\s"'<>]+)+/?"#) { keepPath($0, home: home) }
        return ProblemReport.scrub(out, home: home, user: user, computer: computer)
    }

    static func keepPath(_ path: String, home: String) -> String {
        let inHome = home.count > 1 && (path.hasPrefix(home + "/") || path.hasPrefix("~/"))
        if !inHome && systemRoots.contains(where: { path.hasPrefix($0) }) { return path }
        let trimmed = String(path.reversed().drop(while: { "/.,);:'\"".contains($0) }).reversed())
        let tail = String(path.dropFirst(trimmed.count))
        let name = trimmed.split(separator: "/").last.map(String.init) ?? ""
        var ext = name.contains(".") ? String(name[name.lastIndex(of: ".")!...]) : ""
        if ext.count > 8 || ext.contains(" ") { ext = "" }
        let start = inHome ? "~" : ""
        return ext.isEmpty ? "\(start)/<folder>\(tail)" : "\(start)/<folder>/<file>\(ext)\(tail)"
    }

    static func replace(_ text: String, _ pattern: String, _ with: (String) -> String) -> String {
        guard let re = try? NSRegularExpression(pattern: pattern) else { return text }
        let ns = text as NSString
        var out = "", last = 0
        for m in re.matches(in: text, range: NSRange(location: 0, length: ns.length)) {
            out += ns.substring(with: NSRange(location: last, length: m.range.location - last))
            out += with(ns.substring(with: m.range))
            last = m.range.location + m.range.length
        }
        return out + ns.substring(from: last)
    }

    // MARK: recording

    /// Remembers a page opened or tool run, the newest `stepsKept`, in memory only.
    public static func step(_ what: String) {
        lock.lock(); defer { lock.unlock() }
        trail.append("\(ActivityLog.stamp("HH:mm:ss", Date()))  \(what)")
        if trail.count > stepsKept { trail.removeFirst(trail.count - stepsKept) }
    }

    public static func steps() -> [String] { lock.lock(); defer { lock.unlock() }; return trail }

    static func context() -> (String, String, Bool) { (AppInfo.versionName, AppInfo.osDescription, getuid() == 0) }

    /// A record for a Swift error, cleaned of anything personal.
    public static func make(_ error: Error, kind: String, tool: String, doing: String = "", now: Date = Date(),
                            where frames: [String] = Thread.callStackSymbols) -> Record {
        let (version, system, admin) = context()
        let ns = error as NSError
        var causes: [String] = []
        if let inner = ns.userInfo[NSUnderlyingErrorKey] as? NSError { causes.append(clean("\(inner.domain) \(inner.code): \(inner.localizedDescription)")) }
        return Record(whenUtc: now, lastUtc: now, kind: kind, tool: tool, doing: clean(doing),
                      type: "\(String(describing: type(of: error))) (\(ns.domain) \(ns.code))", message: clean(error.localizedDescription),
                      where: codeFrames(frames), causes: causes, steps: steps().map { clean($0) },
                      version: version, system: system, admin: admin)
    }

    /// Only frames inside Kodiak Cleaner, as "Module function", never an address or path.
    public static func codeFrames(_ symbols: [String]) -> [String] {
        symbols.compactMap { line -> String? in
            let parts = line.split(separator: " ", omittingEmptySubsequences: true)
            guard parts.count >= 4, parts[1].hasPrefix("Kodiak") else { return nil }
            return parts[1] + " " + parts[3...].joined(separator: " ").components(separatedBy: " + ").first!
        }
        .filter { !$0.contains("ErrorLog.") }
        .prefix(framesKept).map { $0 }
    }

    /// Records an error a tool caught, or one nothing caught. Never throws.
    @discardableResult
    public static func record(_ error: Error, kind: String = caught, tool: String? = nil, doing: String = "") -> Record? {
        save(make(error, kind: kind, tool: tool ?? currentTool(), doing: doing))
    }

    /// Something the system reported about Kodiak Cleaner (a crash report in DiagnosticReports, an Objective-C exception).
    @discardableResult
    public static func recordReported(kind: String = system, what: String, message: String, where frames: [String] = [], when: Date = Date()) -> Record? {
        let (version, system, admin) = context()
        return save(Record(whenUtc: when, lastUtc: when, kind: kind, doing: what, message: clean(message),
                           where: frames.map { clean($0) }.prefix(framesKept).map { $0 }, version: version, system: system, admin: admin))
    }

    static func encoder() -> JSONEncoder { let e = JSONEncoder(); e.outputFormatting = [.prettyPrinted, .sortedKeys]; e.dateEncodingStrategy = .iso8601; return e }
    static func decoder() -> JSONDecoder { let d = JSONDecoder(); d.dateDecodingStrategy = .iso8601; return d }

    @discardableResult
    public static func save(_ new: Record) -> Record? {
        var r = new
        var isNew = true
        lock.lock()
        do {
            try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
            if var same = loadAll().first(where: { $0.signature == r.signature && r.whenUtc.timeIntervalSince($0.lastUtc) < 86400 }) {
                same.times += 1
                same.lastUtc = r.whenUtc
                same.steps = r.steps
                if r.closedTheApp { same.seen = false }
                r = same
                isNew = false
            } else {
                let f = DateFormatter()
                f.locale = Locale(identifier: "en_US_POSIX"); f.timeZone = TimeZone(identifier: "UTC"); f.dateFormat = "yyyyMMdd-HHmmss-SSS"
                let digest = abs(r.signature.unicodeScalars.reduce(5381) { ($0 &* 33) &+ Int($1.value) }) % 100000
                r.id = f.string(from: r.whenUtc) + String(format: "-%05d", digest)
            }
            try encoder().encode(r).write(to: URL(fileURLWithPath: folder + "/\(r.id).json"))
            if isNew { prune(now: r.whenUtc) }
        } catch {
            lock.unlock()
            return nil   // a log that can't be written must never stop the work it describes
        }
        lock.unlock()
        if isNew { onRecorded?(r) }
        return r
    }

    /// Every record, newest first.
    public static func loadAll() -> [Record] {
        let files = (try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []
        return files.filter { $0.hasSuffix(".json") }.compactMap { name in
            (try? Data(contentsOf: URL(fileURLWithPath: folder + "/" + name))).flatMap { try? decoder().decode(Record.self, from: $0) }
        }
        .filter { !$0.id.isEmpty }.sorted { $0.lastUtc > $1.lastUtc }
    }

    static func prune(now: Date) {
        let all = loadAll()
        let old = Array(all.dropFirst(maxKept)) + all.prefix(maxKept).filter { now.timeIntervalSince($0.lastUtc) > Double(daysKept) * 86400 }
        for r in old { try? FileManager.default.removeItem(atPath: folder + "/\(r.id).json") }
    }

    public static func unseenClosings() -> [Record] { loadAll().filter { $0.closedTheApp && !$0.seen } }

    public static func markSeen(_ records: [Record]) {
        for var r in records {
            r.seen = true
            try? encoder().encode(r).write(to: URL(fileURLWithPath: folder + "/\(r.id).json"))
        }
    }

    @discardableResult
    public static func delete(_ records: [Record]) -> Int {
        records.filter { (try? FileManager.default.removeItem(atPath: folder + "/\($0.id).json")) != nil }.count
    }

    // MARK: macOS crash reports

    /// The newest time a crash report was read, so each one is recorded once.
    static var checkedFile: String { folder + "/checked.txt" }

    /// Reads ~/Library/Logs/DiagnosticReports for Kodiak Cleaner crash reports (.ips) since the last look.
    public static func readCrashReports(folder reports: String = NSHomeDirectory() + "/Library/Logs/DiagnosticReports", now: Date = Date()) {
        let since = (try? String(contentsOfFile: checkedFile, encoding: .utf8)).flatMap { Double($0.trimmingCharacters(in: .whitespacesAndNewlines)) }
            .map { Date(timeIntervalSince1970: $0) } ?? now.addingTimeInterval(-7 * 86400)
        let files = ((try? FileManager.default.contentsOfDirectory(atPath: reports)) ?? [])
            .filter { $0.hasPrefix("KodiakCleaner") && $0.hasSuffix(".ips") }.sorted()
        for name in files {
            let path = reports + "/" + name
            guard let date = (try? FileManager.default.attributesOfItem(atPath: path))?[.modificationDate] as? Date, date > since,
                  let text = try? String(contentsOfFile: path, encoding: .utf8), let crash = parseCrashReport(text) else { continue }
            recordReported(what: "macOS: Kodiak Cleaner quit unexpectedly", message: crash.message, where: crash.frames, when: date)
        }
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        try? String(now.timeIntervalSince1970).write(toFile: checkedFile, atomically: true, encoding: .utf8)
    }

    /// An .ips crash report: a one-line JSON header, then the JSON body. Returns the exception and the crashed thread's frames
    /// inside Kodiak Cleaner (symbol names only).
    public static func parseCrashReport(_ text: String) -> (message: String, frames: [String])? {
        guard let newline = text.firstIndex(of: "\n"),
              let body = try? JSONSerialization.jsonObject(with: Data(text[text.index(after: newline)...].utf8)) as? [String: Any]
        else { return nil }
        let exception = body["exception"] as? [String: Any] ?? [:]
        var message = [exception["type"], exception["signal"]].compactMap { $0 as? String }.joined(separator: " ")
        if let asi = body["asi"] as? [String: [String]] { message += " " + asi.values.flatMap { $0 }.joined(separator: " ") }
        if let reason = (body["termination"] as? [String: Any])?["indicator"] as? String { message += " (\(reason))" }
        let images = (body["usedImages"] as? [[String: Any]] ?? []).map { $0["name"] as? String ?? "" }
        let threads = body["threads"] as? [[String: Any]] ?? []
        let crashed = threads.first { $0["triggered"] as? Bool == true } ?? threads.first ?? [:]
        let frames = (crashed["frames"] as? [[String: Any]] ?? []).compactMap { f -> String? in
            guard let i = f["imageIndex"] as? Int, i < images.count, images[i].hasPrefix("Kodiak") else { return nil }
            return "\(images[i]) \(f["symbol"] as? String ?? "+\(f["imageOffset"] ?? 0)")"
        }
        return (message.trimmingCharacters(in: .whitespaces).isEmpty ? "Kodiak Cleaner quit unexpectedly." : message.trimmingCharacters(in: .whitespaces),
                Array(frames.prefix(framesKept)))
    }

    // MARK: the report

    public static func local(_ date: Date) -> String { ActivityLog.stamp("yyyy-MM-dd HH:mm:ss", date) }

    /// The report the person copies, saves or sends (the same words as Windows' ErrorReport.Build).
    public static func build(appName: String, version: String, system: String, admin: Bool, records: [Record], now: Date = Date()) -> String {
        var out = ["\(appName) Error Report",
                   "Made \(ActivityLog.stamp("yyyy-MM-dd HH:mm", now)). It holds only what's needed to fix \(records.count == 1 ? "this error" : "these errors"): no files, folder names, user name, computer name or anything that was found.",
                   "", "What You Were Doing (Optional, Add It Here):", "", "",
                   "About This Copy", "Version: \(version)", "System: \(system)", "Running as Administrator: \(admin ? "Yes" : "No")"]
        for (n, r) in records.enumerated() {
            out += ["", "Error \(n + 1) of \(records.count): \(r.kindName)"]
            out.append("When: \(local(r.whenUtc))" + (r.times > 1 ? " (\(r.times) times, last \(local(r.lastUtc)))" : ""))
            out.append("Tool: \(r.tool.isEmpty ? appName : r.tool)")
            if !r.doing.isEmpty { out.append("Doing: \(r.doing)") }
            if !r.version.isEmpty && r.version != version { out.append("Version Then: \(r.version)") }
            out.append("Error: " + (r.type.isEmpty ? r.message : "\(r.type): \(r.message)"))
            out += r.causes.map { "Caused By: \($0)" }
            if !r.where.isEmpty { out.append("Where in the Code:"); out += r.where.map { "  \($0)" } }
            if !r.steps.isEmpty { out.append("Steps Before It:"); out += r.steps.map { "  \($0)" } }
        }
        if records.isEmpty { out += ["", "No errors recorded."] }
        return clean(out.joined(separator: "\n") + "\n")
    }

    public static func reportText(_ records: [Record]) -> String {
        let (version, system, admin) = context()
        return build(appName: AppInfo.name, version: version, system: system, admin: admin, records: records)
    }

    public static func zipName(_ appName: String, now: Date = Date()) -> String {
        "\(appName) Error Report \(ActivityLog.stamp("yyyy-MM-dd HHmm", now)).zip"
    }

    /// A ZIP with Error Report.txt (the words Copy gives) and errors.json (the same records), ready to attach.
    public static func saveZip(to path: String, text: String, records: [Record]) throws {
        let fm = FileManager.default
        let work = NSTemporaryDirectory() + "kodiak-error-report-\(UUID().uuidString)"
        try fm.createDirectory(atPath: work, withIntermediateDirectories: true)
        defer { try? fm.removeItem(atPath: work) }
        try text.write(toFile: work + "/Error Report.txt", atomically: true, encoding: .utf8)
        var copies = records
        for i in copies.indices { copies[i].id = ""; copies[i].seen = false }
        try encoder().encode(copies).write(to: URL(fileURLWithPath: work + "/errors.json"))
        try? fm.removeItem(atPath: path)
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/zip")   // ships with macOS
        p.currentDirectoryURL = URL(fileURLWithPath: work)
        p.arguments = ["-q", "-X", path, "Error Report.txt", "errors.json"]
        p.standardOutput = FileHandle.nullDevice
        p.standardError = FileHandle.nullDevice
        try p.run()
        p.waitUntilExit()
        if p.terminationStatus != 0 || !fm.fileExists(atPath: path) {
            throw NSError(domain: "KodiakCleaner", code: Int(p.terminationStatus), userInfo: [NSLocalizedDescriptionKey: "The ZIP couldn't be made."])
        }
    }
}
