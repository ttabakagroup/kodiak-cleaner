import Foundation

/// Resource Watch (the Windows edition's, same rules and files as Linux's core/resource_watch.py): while Kodiak Cleaner is
/// open and Watch is on, it notes every 5 seconds how much processor time and memory each program uses, and keeps one row per
/// program per hour, so the page can show which programs were busiest. Off until turned on. Nothing leaves the Mac.
///
/// Files in `~/Library/Application Support/Kodiak Cleaner/Resource Watch`: `hours YYYY-MM-DD.csv`, one row per program per
/// hour (UTC day). The row "*" is the whole Mac: processor time used by everything, and the most memory in use.
public enum ResourceWatch {
    public static let interval: TimeInterval = 5
    /// Longer than this between snapshots means the Mac slept: nothing is counted across it.
    public static let maxGap: TimeInterval = 60
    public static let keepChoices = [7, 14, 30, 90]
    public static let total = "*"
    public static let periods: [(String, String, TimeInterval)] = [
        ("hour", "Last Hour", 3600), ("day", "Last 24 Hours", 86400), ("week", "Last 7 Days", 7 * 86400), ("month", "Last 30 Days", 30 * 86400),
    ]
    static let fields = ["hour", "program", "name", "cpu_seconds", "cpu_peak", "memory_peak", "samples", "writes"]

    public static var folder: String { Paths.appSupport + "/Resource Watch" }

    public struct Row: Equatable, Sendable {
        public var hour: Int
        public var program: String
        public var name: String
        public var cpuSeconds = 0.0
        public var cpuPeak = 0.0
        public var memoryPeak: Int64 = 0
        public var samples = 0
        /// Bytes written to the drives in the hour (Is This Normal?, Windows 0.9.53); 0 in files from before 0.8.24.
        public var writes: Int64 = 0
        public init(hour: Int, program: String, name: String, cpuSeconds: Double = 0, cpuPeak: Double = 0, memoryPeak: Int64 = 0, samples: Int = 0,
                    writes: Int64 = 0) {
            self.hour = hour; self.program = program; self.name = name
            self.cpuSeconds = cpuSeconds; self.cpuPeak = cpuPeak; self.memoryPeak = memoryPeak; self.samples = samples; self.writes = writes
        }
    }

    public struct Summary: Equatable, Sendable {
        public var name: String
        public var cpuSeconds = 0.0
        public var cpuPeak = 0.0
        public var memoryPeak: Int64 = 0
        public var hours = 0
    }

    /// One snapshot's process, as the accumulator needs it.
    public struct Sample: Sendable {
        public var key: String
        public var program: String
        public var name: String
        public var cpuSeconds: Double
        public var memory: Int64
        /// Bytes written to the drives since the process started; -1 when macOS doesn't say (another user's process).
        public var writes: Int64
        public init(key: String, program: String, name: String, cpuSeconds: Double, memory: Int64, writes: Int64 = -1) {
            self.key = key; self.program = program; self.name = name; self.cpuSeconds = cpuSeconds; self.memory = memory; self.writes = writes
        }
    }

    public static func samples(_ list: [RunningProcess]) -> [Sample] {
        list.map { Sample(key: "\($0.pid):\($0.path)", program: $0.appPath ?? $0.path, name: appName($0), cpuSeconds: $0.cpuSeconds, memory: $0.memory,
                                writes: $0.diskWritten) }
    }

    static func appName(_ p: RunningProcess) -> String {
        guard let app = p.appPath else { return p.name }
        return ((app as NSString).lastPathComponent as NSString).deletingPathExtension
    }

    /// Turns snapshots into one row per program per hour. Processes of the same app (every helper) are added together.
    public struct Accumulator: Sendable {
        public var cores: Int
        public var rows: [String: Row] = [:]   // "hour|program"
        var last: [String: Double] = [:]
        var lastWrites: [String: Int64] = [:]
        var lastTime: TimeInterval?

        public init(cores: Int = Processes.cores) { self.cores = max(1, cores) }

        public mutating func add(_ samples: [Sample], now: TimeInterval, usedMemory: Int64 = 0) {
            let hour = Int(now / 3600)
            let elapsed = lastTime.map { now - $0 } ?? 0
            let gap = elapsed > ResourceWatch.maxGap
            var perProgram: [String: (String, Double, Int64, Int64)] = [:]
            var current: [String: Double] = [:]
            var currentWrites: [String: Int64] = [:]
            for s in samples {
                current[s.key] = s.cpuSeconds
                let used = (!gap ? last[s.key].map { max(0, s.cpuSeconds - $0) } : nil) ?? 0
                var written: Int64 = 0
                if s.writes >= 0 {
                    currentWrites[s.key] = s.writes
                    if !gap, let before = lastWrites[s.key] { written = max(0, s.writes - before) }
                }
                let entry = perProgram[s.program] ?? (s.name, 0, 0, 0)
                perProgram[s.program] = (entry.0, entry.1 + used, entry.2 + s.memory, entry.3 + written)
            }
            var totalCPU = 0.0
            var totalWrites: Int64 = 0
            for (program, (name, used, memory, written)) in perProgram {
                update(hour, program, name, used: used, memory: memory, elapsed: elapsed, gap: gap, written: written)
                totalCPU += used
                totalWrites += written
            }
            update(hour, ResourceWatch.total, "All Programs", used: totalCPU,
                   memory: usedMemory > 0 ? usedMemory : samples.reduce(0) { $0 + $1.memory }, elapsed: elapsed, gap: gap, written: totalWrites)
            last = current
            lastWrites = currentWrites
            lastTime = now
        }

        mutating func update(_ hour: Int, _ program: String, _ name: String, used: Double, memory: Int64, elapsed: Double, gap: Bool,
                             written: Int64 = 0) {
            let key = "\(hour)|\(program)"
            var row = rows[key] ?? Row(hour: hour, program: program, name: name)
            row.cpuSeconds += used
            row.writes += written
            row.memoryPeak = max(row.memoryPeak, memory)
            row.samples += 1
            if elapsed > 0, !gap { row.cpuPeak = max(row.cpuPeak, min(100, 100 * used / elapsed / Double(cores))) }
            rows[key] = row
        }

        /// Hidden Activity's "_unseen" row: processor seconds no process accounts for (cpuSeconds) over core-seconds watched
        /// (memoryPeak holds those for this row).
        public mutating func addUnseen(now: TimeInterval, seconds: Double, watched: Double) {
            let hour = Int(now / 3600)
            let key = "\(hour)|\(HiddenActivity.unseen)"
            var row = rows[key] ?? Row(hour: hour, program: HiddenActivity.unseen, name: "Use No Program Accounts For")
            row.cpuSeconds += seconds
            row.memoryPeak += Int64(watched)
            row.samples += 1
            rows[key] = row
        }

        /// Rows of hours that have ended (they won't change again).
        public mutating func takeFinished(now: TimeInterval) -> [Row] {
            let hour = Int(now / 3600)
            let done = rows.values.filter { $0.hour < hour }
            for row in done { rows["\(row.hour)|\(row.program)"] = nil }
            return done
        }

        public var current: [Row] { Array(rows.values) }
    }

    public static func dayFile(_ hour: Int, _ base: String) -> String {
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = TimeZone(identifier: "UTC")
        formatter.dateFormat = "yyyy-MM-dd"
        return base + "/hours \(formatter.string(from: Date(timeIntervalSince1970: TimeInterval(hour) * 3600))).csv"
    }

    static func quote(_ text: String) -> String {
        text.contains(where: { $0 == "," || $0 == "\"" || $0 == "\n" }) ? "\"" + text.replacingOccurrences(of: "\"", with: "\"\"") + "\"" : text
    }

    static func split(_ line: String) -> [String] {
        var fields: [String] = [], field = "", quoted = false
        var chars = line.makeIterator()
        while let c = chars.next() {
            if quoted {
                if c == "\"" {
                    if let next = chars.next() {
                        if next == "\"" { field.append("\"") } else { quoted = false; if next == "," { fields.append(field); field = "" } else { field.append(next) } }
                    } else { quoted = false }
                } else { field.append(c) }
            } else if c == "\"" { quoted = true }
            else if c == "," { fields.append(field); field = "" }
            else { field.append(c) }
        }
        fields.append(field)
        return fields
    }

    public static func readRows(_ path: String) -> [Row] {
        guard let text = try? String(contentsOfFile: path, encoding: .utf8) else { return [] }
        return text.split(separator: "\n").dropFirst().compactMap { line in
            let f = split(String(line))
            // Files from before 0.8.24 have no writes column.
            guard f.count == fields.count || f.count == fields.count - 1, let hour = Int(f[0]), let cpu = Double(f[3]),
                  let peak = Double(f[4]), let memory = Int64(f[5]), let samples = Int(f[6]) else { return nil }
            return Row(hour: hour, program: f[1], name: f[2], cpuSeconds: cpu, cpuPeak: peak, memoryPeak: memory, samples: samples,
                       writes: f.count > 7 ? Int64(f[7]) ?? 0 : 0)
        }
    }

    /// Adds rows to their day files; a row for an hour and program already there replaces it. Returns the bytes written.
    @discardableResult
    public static func writeRows(_ rows: [Row], base: String? = nil) -> Int {
        var written = 0
        let base = base ?? folder
        try? FileManager.default.createDirectory(atPath: base, withIntermediateDirectories: true)
        for (path, new) in Dictionary(grouping: rows, by: { dayFile($0.hour, base) }) {
            var keyed: [String: Row] = [:]
            for row in readRows(path) + new { keyed["\(row.hour)|\(row.program)"] = row }
            let lines = keyed.values.sorted { ($0.hour, $0.program) < ($1.hour, $1.program) }.map { r in
                [String(r.hour), quote(r.program), quote(r.name), String(format: "%.3f", r.cpuSeconds), String(format: "%.3f", r.cpuPeak),
                 String(r.memoryPeak), String(r.samples), String(r.writes)].joined(separator: ",")
            }
            let text = ([fields.joined(separator: ",")] + lines).joined(separator: "\n") + "\n"
            try? text.write(toFile: path, atomically: true, encoding: .utf8)
            written += text.utf8.count
        }
        return written
    }

    /// Deletes day files older than keepDays. Returns how many.
    @discardableResult
    public static func prune(keepDays: Int, now: Date = Date(), base: String? = nil) -> Int {
        let base = base ?? folder
        let cutoff = (dayFile(Int((now.timeIntervalSince1970 - Double(keepDays) * 86400) / 3600), "") as NSString).lastPathComponent
        var removed = 0
        for name in (try? FileManager.default.contentsOfDirectory(atPath: base)) ?? [] where name.hasPrefix("hours ") && name.hasSuffix(".csv") && name < cutoff {
            if (try? FileManager.default.removeItem(atPath: base + "/" + name)) != nil { removed += 1 }
        }
        return removed
    }

    @discardableResult
    public static func clear(base: String? = nil) -> Int {
        let base = base ?? folder
        var removed = 0
        for name in (try? FileManager.default.contentsOfDirectory(atPath: base)) ?? [] where name.hasSuffix(".csv") {
            if (try? FileManager.default.removeItem(atPath: base + "/" + name)) != nil { removed += 1 }
        }
        return removed
    }

    /// Per program over the last `seconds`, plus the whole Mac under "*". `extra`: rows not written yet (the hour so far).
    public static func summarize(_ seconds: TimeInterval, now: Date = Date(), extra: [Row] = [], base: String? = nil) -> [String: Summary] {
        let base = base ?? folder
        let nowHour = Int(now.timeIntervalSince1970 / 3600)
        let firstHour = Int((now.timeIntervalSince1970 - seconds) / 3600)
        var paths = Set(stride(from: firstHour, through: nowHour, by: 24).map { dayFile($0, base) })
        paths.insert(dayFile(nowHour, base))
        var rows: [String: Row] = [:]
        for path in paths { for row in readRows(path) { rows["\(row.hour)|\(row.program)"] = row } }
        for row in extra { rows["\(row.hour)|\(row.program)"] = row }
        var found: [String: Summary] = [:]
        for row in rows.values where row.hour >= firstHour {
            var entry = found[row.program] ?? Summary(name: row.name)
            entry.cpuSeconds += row.cpuSeconds
            entry.cpuPeak = max(entry.cpuPeak, row.cpuPeak)
            entry.memoryPeak = max(entry.memoryPeak, row.memoryPeak)
            entry.hours += 1
            found[row.program] = entry
        }
        return found
    }

    /// The programs (not the total), busiest first: by processor time, or by the most memory held.
    public static func busiest(_ found: [String: Summary], order: String = "cpu") -> [(String, Summary)] {
        found.filter { $0.key != total && !$0.key.hasPrefix("_") }.map { ($0.key, $0.value) }.sorted { a, b in
            if order == "memory" { return a.1.memoryPeak != b.1.memoryPeak ? a.1.memoryPeak > b.1.memoryPeak : a.1.name.lowercased() < b.1.name.lowercased() }
            if a.1.cpuSeconds != b.1.cpuSeconds { return a.1.cpuSeconds > b.1.cpuSeconds }
            return a.1.memoryPeak != b.1.memoryPeak ? a.1.memoryPeak > b.1.memoryPeak : a.1.name.lowercased() < b.1.name.lowercased()
        }
    }

    /// "0 s", "45 s", "12 min", "3 h 5 min".
    public static func durationText(_ seconds: Double) -> String {
        let s = Int(seconds.rounded())
        if s < 60 { return "\(s) s" }
        let m = s / 60
        if m < 60 { return "\(m) min" }
        return m % 60 == 0 ? "\(m / 60) h" : "\(m / 60) h \(m % 60) min"
    }
}
