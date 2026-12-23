import Foundation

/// Time Guide (Windows 0.9.57.3 TaskGuide and StepTimes, Ted 2026-12-09: "a more detailed explanation on what each process is
/// doing, for every tool", estimates "before you run the tool, during, and compare after unless it is a first run", and "the
/// average on how long it takes ... measure against this over time").
public enum StepTime {
    /// "40 s", "3 min", "1 h 20 min", "5 h".
    public static func short(_ seconds: Double) -> String {
        let t = max(0, seconds)
        if t < 60 { return "\(max(1, Int(t.rounded()))) s" }
        let minutes = Int((t / 60).rounded())
        if minutes < 60 { return "\(minutes) min" }
        let h = minutes / 60
        var m = minutes % 60
        m = h >= 5 ? 0 : Int((Double(m) / 5).rounded()) * 5 % 60
        return m == 0 ? "\(h) h" : "\(h) h \(m) min"
    }

    /// "Usually a few seconds", "Usually under a minute", "Usually about 2 to 8 min" (seconds in).
    public static func range(_ low: Double, _ high: Double) -> String {
        let lo0 = min(low, high), hi0 = max(low, high)
        if hi0 <= 15 { return "Usually a few seconds" }
        if hi0 <= 60 { return "Usually under a minute" }
        var lo = short(lo0)
        let hi = short(hi0)
        if lo.hasSuffix(" min") && !lo.contains(" h") && hi.hasSuffix(" min") && !hi.contains(" h") { lo = String(lo.dropLast(4)) }
        else if lo.hasSuffix(" s") && hi.hasSuffix(" s") { lo = String(lo.dropLast(2)) }
        return lo == hi ? "Usually about \(hi)" : "Usually about \(lo) to \(hi)"
    }

    /// A time said in a sentence: "under a second" below one (as Windows' StepTimes.Said, speed and design audit 2026-12-22).
    public static func said(_ seconds: Double) -> String { seconds < 1 ? "under a second" : clock(seconds) }

    /// "0:42", "12:05", "1:02:03".
    public static func clock(_ seconds: Double) -> String {
        let s = max(0, Int(seconds.rounded()))
        return s >= 3600 ? String(format: "%d:%02d:%02d", s / 3600, s / 60 % 60, s % 60) : String(format: "%d:%02d", s / 60, s % 60)
    }
}

/// How long each job took on this Mac: one line per finished job in Logs/Step Times.csv (when in UTC, key, scope, seconds),
/// the newest 5000 kept. Averages use the newest 20 runs, so they follow the Mac as it changes. Kept on this Mac only.
public final class StepTimes: @unchecked Sendable {
    public static let keep = 5000
    public static let averageOf = 20
    public static let header = "When (UTC),Step,Scope,Seconds"

    public struct Entry: Equatable { public let when: String; public let key: String; public let scope: String; public let seconds: Double }
    public struct Summary: Equatable {
        public let average: Double, last: Double, runs: Int
        public init(average: Double, last: Double, runs: Int) { self.average = average; self.last = last; self.runs = runs }
    }

    public static var defaultPath: String { Paths.data + "/Logs/Step Times.csv" }
    public static let shared = StepTimes(path: defaultPath)

    public let path: String?
    private var entries: [Entry] = []
    private let lock = NSLock()

    public init(path: String?) {
        self.path = path
        guard let path, let text = try? String(contentsOfFile: path, encoding: .utf8) else { return }
        for line in text.split(whereSeparator: \.isNewline).dropFirst() {
            if let e = StepTimes.parse(String(line)) { entries.append(e) }
        }
    }

    /// Keeps one finished job. Under half a second or over two days isn't kept (nothing to compare / clock jumps).
    public func add(_ key: String, scope: String = "", seconds: Double, when: Date = Date()) {
        guard !key.isEmpty, seconds >= 0.5, seconds <= 2 * 86400 else { return }
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime]
        let e = Entry(when: f.string(from: when), key: key, scope: scope, seconds: (seconds * 10).rounded() / 10)
        lock.lock(); defer { lock.unlock() }
        entries.append(e)
        guard let path else { return }
        let fm = FileManager.default
        try? fm.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        if entries.count > StepTimes.keep + 500 || !fm.fileExists(atPath: path) {
            if entries.count > StepTimes.keep { entries.removeFirst(entries.count - StepTimes.keep) }
            let text = ([StepTimes.header] + entries.map(StepTimes.line)).joined(separator: "\n") + "\n"
            try? text.write(toFile: path, atomically: true, encoding: .utf8)
        } else if let handle = FileHandle(forWritingAtPath: path) {
            handle.seekToEndOfFile()
            handle.write(Data((StepTimes.line(e) + "\n").utf8))
            try? handle.close()
        }
    }

    /// This Mac's times for a job (same scope only, when one is given), or nil before its first run.
    public func summary(_ key: String, scope: String = "") -> Summary? {
        lock.lock(); let runs = entries.filter { $0.key == key && (scope.isEmpty || $0.scope == scope) }; lock.unlock()
        guard let last = runs.last else { return nil }
        let recent = runs.suffix(StepTimes.averageOf)
        return Summary(average: recent.reduce(0) { $0 + $1.seconds } / Double(recent.count), last: last.seconds, runs: runs.count)
    }

    /// "On this Mac: 2:30 on average (2 runs), 3:20 last time"; "" before the first run.
    public static func text(_ s: Summary?) -> String {
        guard let s else { return "" }
        return s.runs == 1 ? "On this Mac it took \(StepTime.said(s.last)) last time"
                           : "On this Mac: \(StepTime.said(s.average)) on average (\(s.runs) runs), \(StepTime.said(s.last)) last time"
    }

    /// After a run: "Took 2:50, 22 s faster than your average (3:12)". The first run only says how long it took (Ted).
    public static func compare(_ took: Double, _ before: Summary?) -> String {
        let out = "Took \(StepTime.said(took))"
        guard let before else { return out + " (the first time on this Mac, so there's nothing to compare with yet)" }
        let diff = took - before.average
        if abs(diff) <= 3 || abs(diff) <= before.average * 0.05 { return out + ", about your usual (\(StepTime.said(before.average)))" }
        return out + ", \(StepTime.short(abs(diff))) \(diff < 0 ? "faster" : "slower") than your average (\(StepTime.said(before.average)))"
    }

    /// A spreadsheet runs cells that start with = + - @ as formulas; a leading ' keeps them text (as Windows' CsvCell).
    static func cell(_ value: String) -> String {
        var v = value
        if let first = v.first, "=+-@".contains(first) { v = "'" + v }
        return v.contains(",") || v.contains("\"") ? "\"" + v.replacingOccurrences(of: "\"", with: "\"\"") + "\"" : v
    }

    static func line(_ e: Entry) -> String {
        [e.when, cell(e.key), cell(e.scope), String(format: "%.1f", e.seconds)].joined(separator: ",")
    }

    public static func parse(_ line: String) -> Entry? {
        var parts: [String] = [], current = "", quoted = false
        var chars = Array(line)[...]
        while let c = chars.popFirst() {
            if quoted {
                if c == "\"" && chars.first == "\"" { current.append("\""); chars = chars.dropFirst() }
                else if c == "\"" { quoted = false } else { current.append(c) }
            } else if c == "\"" { quoted = true }
            else if c == "," { parts.append(current); current = "" }
            else { current.append(c) }
        }
        parts.append(current)
        guard parts.count == 4, let seconds = Double(parts[3]), ISO8601DateFormatter().date(from: parts[0]) != nil else { return nil }
        func plain(_ s: String) -> String { s.hasPrefix("'") ? String(s.dropFirst()) : s }
        return Entry(when: parts[0], key: plain(parts[1]), scope: plain(parts[2]), seconds: seconds)
    }
}

/// What a running job is doing, in plain words, and how long it usually takes, found from the title the Running Tasks list
/// gives it. The Time Guide line at the bottom of a page lists that page's rules with this Mac's average.
public enum TaskGuide {
    public struct Rule: Equatable {
        public let prefix: String, key: String, page: String, name: String, explain: String, estimate: String
    }

    private static let s = 1.0, m = 60.0, h = 3600.0
    private static func r(_ lo: Double, _ hi: Double) -> String { StepTime.range(lo, hi) }

    public static let declared: [Rule] = [
        Rule(prefix: "Checking Your Mac", key: "checkup.check", page: "checkup", name: "Check My Mac",
             explain: "Looks at free space, junk files, login items, updates and drive health to find what needs attention. Nothing is changed.", estimate: r(10 * s, 1 * m)),
        Rule(prefix: "Analyzing", key: "cleaner.analyze", page: "cleaner", name: "Analyze",
             explain: "Looks in each ticked place (browsers, caches, logs, temporary files) for files that are safe to remove and adds up their sizes. Nothing is deleted yet.", estimate: r(10 * s, 2 * m)),
        Rule(prefix: "Backing Up the Files First", key: "cleaner.backup", page: "cleaner", name: "Back Up First",
             explain: "Copies the files that will be cleaned into Backups first, so they can be put back.", estimate: r(5 * s, 2 * m)),
        Rule(prefix: "Cleaning", key: "cleaner.clean", page: "cleaner", name: "Clean",
             explain: "Deletes the files Analyze found, place by place. Files an open app is using are skipped and listed afterwards. Big browser caches take the longest.", estimate: r(10 * s, 3 * m)),
        Rule(prefix: "Scanning Folders", key: "disk.scan", page: "disk", name: "Scan",
             explain: "Walks every folder below the one you chose and adds up the size of each. Folders full of small files take longest.", estimate: r(10 * s, 5 * m)),
        Rule(prefix: "Looking for Duplicates", key: "duplicates.scan", page: "duplicates", name: "Find Duplicates",
             explain: "Groups files by size first, then reads only the files that share a size to compare their contents. Many large files of the same size take the longest.", estimate: r(30 * s, 15 * m)),
        Rule(prefix: "Looking for Empty Folders", key: "empty.scan", page: "empty", name: "Find Empty Folders",
             explain: "Walks every folder below the one you chose and lists the ones with nothing inside.", estimate: r(5 * s, 2 * m)),
        Rule(prefix: "Looking for Large Files", key: "large.scan", page: "large", name: "Find Large Files",
             explain: "Walks every folder below the one you chose and keeps the biggest files.", estimate: r(10 * s, 3 * m)),
        Rule(prefix: "Reading Crash and Wake History", key: "crashwake.read", page: "crashwake", name: "Check What Happened",
             explain: "Reads macOS's crash reports, its log of why the Mac last shut down and the power log of sleeps and wakes. Nothing is changed.", estimate: r(2 * s, 30 * s)),
        Rule(prefix: "Reading macOS's Logs", key: "troubleshoot.read", page: "troubleshoot", name: "Find the Cause",
             explain: "Reads the power log (each sleep with why, each wake), crash reports, graphics restarts, the log of why the Mac last shut down and its network link lines, then works out the likely cause. Nothing is changed.", estimate: r(2 * s, 30 * s)),
        Rule(prefix: "Making the Move Kit", key: "movepc.make", page: "movepc", name: "Make a Move Kit",
             explain: "Reads everything on this Mac for the full record (your folders' sizes, apps, startup items, printers, extensions, fonts and hardware), then puts it in one ZIP with your Wi-Fi network names and Kodiak Cleaner's settings and backups. Big Documents or Pictures folders take longest. Nothing is uploaded.", estimate: r(1 * m, 3 * m)),
        Rule(prefix: "Restoring from the Kit", key: "movepc.restore", page: "movepc", name: "Restore Everything",
             explain: "Adds the kit's Wi-Fi networks, puts its backups in Kodiak Cleaner's Backups folder (any already there are kept) and restores its settings after backing up yours.", estimate: r(2 * s, 30 * s)),
        Rule(prefix: "Adding Wi-Fi Networks", key: "movepc.wifi", page: "movepc", name: "Add the Wi-Fi Networks",
             explain: "Adds each network from the kit to this Mac's Wi-Fi list, after macOS asks for your password once.", estimate: r(1 * s, 20 * s)),
        Rule(prefix: "Testing the Network", key: "network.test", page: "network", name: "Test the Network",
             explain: "Checks the adapter, address, router, DNS server, website names and the internet, pinging each for up to 2 seconds.", estimate: r(2 * s, 15 * s)),
        Rule(prefix: "Repairing the Network", key: "network.repair", page: "network", name: "Repair the Network",
             explain: "Clears the DNS cache, asks the router for a new address and turns Wi-Fi off and on. The connection drops for a few seconds.", estimate: r(10 * s, 1 * m)),
        Rule(prefix: "Shredding Files", key: "shredder.shred", page: "shredder", name: "Shred Files",
             explain: "Writes over every byte of each file with each pass, renames it and deletes it. The time depends on the size and the passes: about 1 GB a second for each pass on a Mac's own SSD.", estimate: r(1 * s, 5 * m)),
        Rule(prefix: "Working Out Hashes", key: "hash.compute", page: "hash", name: "Work Out Hashes",
             explain: "Reads each file from start to end and works out its checksum. The time depends on the file size and the drive: about 1 to 3 GB a second on a Mac's own SSD.", estimate: r(2 * s, 2 * m)),
        Rule(prefix: "Checking Drives", key: "drivehealth.check", page: "drivehealth", name: "Check Drives",
             explain: "Asks each drive for its own self-monitoring report and compares it with the drive's history.", estimate: r(2 * s, 30 * s)),
        Rule(prefix: "Deep Scan", key: "drivehealth.scan", page: "drivehealth", name: "Deep Scan",
             explain: "Reads every part of the drive, start to end, to find areas that are slow or can't be read. Nothing is written. The time depends on the drive's size and speed: about 1 to 3 hours per terabyte on a hard drive, much less on an SSD.", estimate: r(10 * m, 4 * h)),
        Rule(prefix: "Testing Drive Speed", key: "drivehealth.speed", page: "drivehealth", name: "Run Speed Test",
             explain: "Writes a test file of up to 1 GB into the drive's free space, reads it back, times small random reads for 3 seconds, then deletes it.", estimate: r(10 * s, 2 * m)),
        Rule(prefix: "Checking Apps", key: "integrity.apps", page: "integrity", name: "Apps",
             explain: "Checks each app's code signature against what its developer signed, file by file. Big apps take the longest.", estimate: r(30 * s, 10 * m)),
        Rule(prefix: "Checking System Protection", key: "integrity.protection", page: "integrity", name: "System Protection",
             explain: "Asks macOS whether System Integrity Protection and the Sealed System Volume are on.", estimate: r(1 * s, 5 * s)),
        Rule(prefix: "Checking the Startup Disk", key: "integrity.filesystem", page: "integrity", name: "Startup Disk",
             explain: "Asks macOS to verify the startup disk's file system (diskutil verifyVolume). It reads the disk's records while the Mac keeps running, so it can pause near the end while it checks the last records.", estimate: r(30 * s, 10 * m)),
        Rule(prefix: "Checking Drive Error History", key: "integrity.history", page: "integrity", name: "Drive Error History",
             explain: "Reads the system log for read and write errors macOS logged for your drives in the last 30 days.", estimate: r(1 * s, 15 * s)),
        Rule(prefix: "Checking Drive Health", key: "integrity.health", page: "integrity", name: "Drive Health",
             explain: "Asks each drive for its own self-monitoring report.", estimate: r(1 * s, 15 * s)),
        Rule(prefix: "Working on the Archive", key: "archives.work", page: "archives", name: "Archive",
             explain: "Packs or unpacks the files one by one. The time depends on how much there is and how well it compresses.", estimate: r(5 * s, 10 * m)),
        Rule(prefix: "Wiping", key: "wiper.wipe", page: "wiper", name: "Wipe",
             explain: "Writes over the free space (or the whole drive) so deleted files can't be recovered. Each pass takes about as long as copying that much data to the drive.", estimate: r(5 * m, 6 * h)),
        Rule(prefix: "Checking Hidden Activity", key: "resources.hidden", page: "resources", name: "Check Hidden Activity",
             explain: "Compares the processes running now with what Resource Watch recorded, and looks for new services and apps that use the Mac while nobody watches.", estimate: r(2 * s, 20 * s)),
        Rule(prefix: "Writing the USB Drive", key: "usbwriter.write", page: "usbwriter", name: "Write",
             explain: "Copies the image to the drive block by block, then reads it back to check it. Most USB drives write at 10 to 100 MB/s, so a 5 GB image takes about 1 to 8 minutes.", estimate: r(1 * m, 20 * m)),
    ]

    public static let rules = declared.sorted { $0.prefix.count > $1.prefix.count }

    public static func rule(for title: String) -> Rule? {
        let t = title.trimmingCharacters(in: .whitespaces).replacingOccurrences(of: "…", with: "").lowercased()
        return rules.first { t.hasPrefix($0.prefix.lowercased()) }
    }

    public static func forPage(_ page: String) -> [Rule] { declared.filter { $0.page == page } }

    /// "Usually about 1 to 10 min · On this Mac: 3:10 on average (4 runs), 2:55 last time".
    public static func timesText(_ rule: Rule, times: StepTimes = .shared) -> String {
        [rule.estimate, StepTimes.text(times.summary(rule.key))].filter { !$0.isEmpty }.joined(separator: " · ")
    }
}
