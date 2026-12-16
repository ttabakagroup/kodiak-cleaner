import Foundation

/// Cleaning records, Compared With Usual and Big Cleaning Safeguard (the Windows edition's CleaningCompare and BigCleaning,
/// as on Linux, Ted 2026-12-06). Every real cleaning adds a line to Cleaning Records/records.jsonl; the usual amount is the
/// median of the last 10 that removed something. A cleaning is big when it would remove more than the size set in
/// Settings > Cleaning, or much more than usual. Ask Me First asks; Back Up the Files First saves every file in one ZIP in
/// Backups/Big Cleanings (kept 7 days); Don't Clean, Just Tell Me stops. Cleanings without a window can't ask, so Ask stops
/// them there. No UI here.
public enum BigCleaning {
    public struct Item: Codable, Equatable, Sendable {
        public var group: String
        public var name: String
        public var bytes: Int64
        /// What happened to it ("" or nil = cleaned), for Cleaning Reports.
        public var result: String?
        public init(group: String, name: String, bytes: Int64, result: String? = nil) {
            self.group = group; self.name = name; self.bytes = bytes; self.result = (result ?? "").isEmpty ? nil : result
        }
    }

    public struct Record: Codable, Equatable, Sendable {
        public var started: String
        public var bytes: Int64
        public var items: [Item]
        /// Where it was started (Cleaner Page, Scheduled Cleaning, Command Line...), for Cleaning Reports (Ted, 2026-12-15).
        public var source: String?
        public init(started: String, bytes: Int64, items: [Item] = [], source: String? = nil) {
            self.started = started; self.bytes = bytes; self.items = items; self.source = source
        }
    }

    public enum Level { case noHistory, less, usual, more, muchMore }

    public static let window = 10
    public static let minHistory = 3
    public static let muchMoreTimes = 3.0
    public static let muchMoreAtLeast: Int64 = 500 * 1024 * 1024
    public static let keepRecords = 200
    public static let sizeChoices = [1, 2, 5, 10, 20, 50]
    public static let defaultSizeGB = 5
    public static let backupDays = 7.0
    public static let actions = [("ask", "Ask Me First"), ("backup", "Back Up the Files First"), ("stop", "Don't Clean, Just Tell Me")]

    public static func normalizeSize(_ gb: Int) -> Int { gb == 0 || sizeChoices.contains(gb) ? gb : defaultSizeGB }
    public static func normalizeAction(_ action: String) -> String { actions.contains { $0.0 == action } ? action : "ask" }

    // MARK: Records

    public static var recordsFile: String { Paths.appSupport + "/Cleaning Records/records.jsonl" }
    public static var backupsFolder: String { Paths.backups + "/Big Cleanings" }

    public static func load(_ path: String? = nil) -> [Record] {
        guard let text = try? String(contentsOfFile: path ?? recordsFile, encoding: .utf8) else { return [] }
        let decoder = JSONDecoder()
        return text.split(separator: "\n").compactMap { try? decoder.decode(Record.self, from: Data($0.utf8)) }.sorted { $0.started < $1.started }
    }

    @discardableResult
    public static func add(_ items: [Item], when: Date = Date(), path: String? = nil, source: String? = nil) -> Record {
        let file = path ?? recordsFile
        let record = Record(started: DriveHealth.stamp(when), bytes: items.reduce(0) { $0 + $1.bytes }, items: items, source: source)
        let limit = DriveHealth.stamp(ReportRetention.cutoff(when, ReportRetention.days))
        let kept = Array(load(file).filter { $0.started >= limit }.suffix(keepRecords - 1)) + [record]
        write(kept, to: file)
        return record
    }

    static func write(_ records: [Record], to file: String) {
        try? FileManager.default.createDirectory(atPath: (file as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .withoutEscapingSlashes]
        let text = records.compactMap { try? encoder.encode($0) }.map { String(decoding: $0, as: UTF8.self) + "\n" }.joined()
        try? text.write(toFile: file, atomically: true, encoding: .utf8)
    }

    /// Drops records older than Keep Reports and Logs For (ReportRetention). Returns how many went.
    @discardableResult
    public static func pruneRecords(now: Date = Date(), days: Int, path: String? = nil) -> Int {
        let file = path ?? recordsFile
        let records = load(file)
        let limit = DriveHealth.stamp(ReportRetention.cutoff(now, days))
        let kept = records.filter { $0.started >= limit }
        guard kept.count < records.count else { return 0 }
        write(kept, to: file)
        return records.count - kept.count
    }

    public static func usual(_ records: [Record], before: String? = nil) -> Int64? {
        let last = records.filter { $0.bytes > 0 && (before == nil || $0.started < before!) }.sorted { $0.started < $1.started }
            .suffix(window).map(\.bytes).sorted()
        guard last.count >= minHistory else { return nil }
        let mid = last.count / 2
        return last.count % 2 == 1 ? last[mid] : (last[mid - 1] + last[mid]) / 2
    }

    public static func level(_ bytes: Int64, _ usual: Int64?) -> Level {
        guard let usual, usual > 0 else { return .noHistory }
        let times = Double(bytes) / Double(usual)
        if times >= muchMoreTimes && bytes - usual >= muchMoreAtLeast { return .muchMore }
        if times >= 1.5 { return .more }
        if times <= 0.5 { return .less }
        return .usual
    }

    public static func times(_ bytes: Int64, _ usual: Int64) -> String {
        guard usual > 0 else { return "" }
        let value = (Double(bytes) / Double(usual) * 10).rounded() / 10
        return (value == value.rounded() ? String(Int(value)) : String(format: "%.1f", value)) + "x"
    }

    public static func label(_ bytes: Int64, _ usual: Int64?) -> String {
        switch level(bytes, usual) {
        case .noHistory: return ""
        case .more, .muchMore: return "\(times(bytes, usual!)) Usual"
        case .less: return "Less Than Usual"
        case .usual: return "About Usual"
        }
    }

    public static func sentence(_ bytes: Int64, _ usual: Int64?) -> String {
        guard let usual else { return "It freed \(Bytes.format(bytes)). After \(minHistory) cleanings, each one is compared with the usual amount." }
        switch level(bytes, usual) {
        case .muchMore: return "It freed \(Bytes.format(bytes)), \(times(bytes, usual)) the usual \(Bytes.format(usual)): much more than usual. Check what it removed."
        case .more: return "It freed \(Bytes.format(bytes)), \(times(bytes, usual)) the usual \(Bytes.format(usual))."
        case .less: return "It freed \(Bytes.format(bytes)), less than the usual \(Bytes.format(usual))."
        default: return "It freed \(Bytes.format(bytes)), about the usual \(Bytes.format(usual))."
        }
    }

    // MARK: Big Cleaning Safeguard

    /// Why this cleaning counts as big, or nil (also nil while the safeguard is Off).
    public static func why(_ planned: Int64, usual: Int64?, limitGB: Int) -> String? {
        let limit = normalizeSize(limitGB)
        guard limit > 0 else { return nil }
        var reasons: [String] = []
        if planned > Int64(limit) * 1024 * 1024 * 1024 { reasons.append("more than the \(limit) GB limit") }
        if level(planned, usual) == .muchMore { reasons.append("\(times(planned, usual!)) the usual \(Bytes.format(usual!))") }
        return reasons.isEmpty ? nil : "\(Bytes.format(planned)), " + reasons.joined(separator: " and ")
    }

    public static func why(_ planned: Int64, settings: AppSettings) -> String? {
        why(planned, usual: usual(load()), limitGB: settings.bigCleaningGB)
    }

    /// The five biggest items, one "•  Group: Name, 1.2 GB" line each.
    public static func biggest(_ findings: [Finding]) -> String {
        findings.filter { $0.size > 0 }.sorted { $0.size > $1.size }.prefix(5)
            .map { "•  \($0.target.group): \($0.target.name), \(Bytes.format($0.size))" }.joined(separator: "\n")
    }

    /// Deletes backups older than 7 days. Returns how many.
    @discardableResult
    public static func prune(_ folder: String, now: Date = Date()) -> Int {
        var gone = 0
        for name in (try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? [] where name.hasSuffix(".zip") {
            let path = folder + "/" + name
            if let info = FS.info(path), now.timeIntervalSince1970 - info.modified > backupDays * 86400,
               (try? FileManager.default.removeItem(atPath: path)) != nil { gone += 1 }
        }
        return gone
    }

    public enum BackupError: Error, CustomStringConvertible {
        case noRoom(String), failed(String)
        public var description: String { switch self { case .noRoom(let t), .failed(let t): return t } }
    }

    /// Copies the files into one ZIP in `folder` ("2026-12-06 071500 Cleaning.zip") with macOS's own zip, each under its
    /// full path. Files that are gone or aren't plain files are counted, not fatal. (zip, saved, missed)
    public static func backUp(_ paths: [String], folder: String, now: Date = Date(), zip: String = "/usr/bin/zip") throws -> (String, Int, Int) {
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let present = paths.filter { FS.info($0)?.kind == .file }
        let need = present.reduce(Int64(0)) { $0 + (FS.info($1)?.size ?? 0) }
        let free = ((try? FileManager.default.attributesOfFileSystem(forPath: folder))?[.systemFreeSize] as? NSNumber)?.int64Value ?? Int64.max
        if free < need + 256 * 1024 * 1024 {
            throw BackupError.noRoom("The drive has \(Bytes.format(free)) free, not enough for a \(Bytes.format(need)) backup.")
        }
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HHmmss"
        var path = folder + "/\(f.string(from: now)) Cleaning.zip"
        var n = 2
        while FileManager.default.fileExists(atPath: path) { path = folder + "/\(f.string(from: now)) Cleaning (\(n)).zip"; n += 1 }
        if !present.isEmpty {
            let r = Run.program(zip, ["-q", "-1", "-y", path, "-@"], input: present.joined(separator: "\n") + "\n", timeout: 6 * 3600)
            if r.code != 0 && r.code != 18 { throw BackupError.failed("zip couldn't make the backup (code \(r.code)).") }
            chmod(path, 0o600)
        }
        return (path, present.count, paths.count - present.count)
    }

    /// Backs up every file the findings would remove and returns the line saying so.
    public static func backUp(_ findings: [Finding]) throws -> String {
        prune(backupsFolder)
        let (zip, saved, missed) = try backUp(findings.flatMap(\.files), folder: backupsFolder)
        return "Backed up \(saved) file\(saved == 1 ? "" : "s") to \((zip as NSString).lastPathComponent) in Backups/Big Cleanings before cleaning"
            + (missed > 0 ? " (\(missed) gone or not plain files weren't copied)." : ".")
    }

    /// For a cleaning with no window, once every item is found: true to go on.
    public static func allowUnattended(_ findings: [Finding], settings: AppSettings, say: (String) -> Void,
                                       notify: (String) -> Void) -> Bool {
        guard let reason = why(findings.reduce(0) { $0 + $1.size }, settings: settings) else { return true }
        let message: String
        if normalizeAction(settings.bigCleaningAction) == "backup" {
            do {
                say("This is a big cleaning (\(reason)), so its files are backed up first.")
                say(try backUp(findings))
                return true
            } catch {
                message = "Nothing was cleaned: this cleaning is big (\(reason)) and the backup couldn't be made. \(error)"
            }
        } else {
            message = "Nothing was cleaned: this cleaning is big (\(reason)). Open the Cleaner to check it, or change Settings > Cleaning > Big Cleaning Safeguard."
        }
        say(message)
        notify(message)
        return false
    }
}

/// Fit to Screen (the Windows edition's MainWindowSize.FitToScreen, Ted 2026-12-06): the size every page was laid out for,
/// centered on the screen, or the whole screen when it's too small for it.
public enum WindowFit {
    public static let comfortable = (width: 1180.0, height: 760.0)
    public static let margin = 24.0

    /// (width, height, fill the screen) for a screen with this much room, at this Text Size scale.
    public static func fit(areaWidth: Double, areaHeight: Double, scale: Double = 1) -> (Double, Double, Bool) {
        let s = scale > 0 ? scale : 1
        let w = (comfortable.width * s).rounded(), h = (comfortable.height * s).rounded()
        guard areaWidth > 0, areaHeight > 0 else { return (comfortable.width, comfortable.height, false) }
        if w <= areaWidth - 2 * margin && h <= areaHeight - 2 * margin { return (w, h, false) }
        return (min(w, areaWidth), min(h, areaHeight), true)
    }
}
