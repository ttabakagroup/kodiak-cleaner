import Foundation

/// Is This Normal? (Ted, 2026-12-07; the Windows edition 0.9.53's ResourceTrends.cs, same rules as Linux's
/// core/resource_trends.py). Resource Watch learns what each program usually uses from its hourly history and lists the
/// programs that changed: the last day against the median of the 14 days before it. A program is listed when one measure is
/// well above its usual level (and above a floor, so tiny numbers never count), when a program new to this Mac is already
/// busy, or when a program is over its limit in almost every hour it runs over several days. That's Normal stores today's
/// level, so it's only listed again when it climbs well past that. Only reads the history Resource Watch keeps; nothing leaves
/// the Mac.
///
/// Measures on the Mac: Processor, Writing to the drives and Memory. Graphics isn't recorded (macOS doesn't say how much of
/// the graphics processor each program uses without an administrator).
public enum ResourceTrends {
    public static let recent: TimeInterval = 86400               // the last day...
    public static let usual: TimeInterval = 14 * 86400           // ...against the 14 days before it
    static let factor = 3.0                                      // this many times the usual level (memory: twice)
    static let memoryFactor = 2.0
    static let usualHours = 6                                    // a usual level needs 6 hours over at least 2 days
    static let usualDays = 2
    static let steadyShare = 0.75                                // over the limit in 75% of hours, over 3+ days
    static let steadyDays = 3
    static let minMinutes = 5.0                                  // a recent hour counts when the program ran 5 minutes in it
    public static let newDays = 7.0
    static let gb = 1_073_741_824.0

    public enum Metric: String, CaseIterable, Sendable {
        case cpu, writes, memory
        /// The Windows edition's names, kept in the Normal setting.
        public var stored: String {
            switch self { case .cpu: return "Cpu"; case .writes: return "DiskWrites"; case .memory: return "Memory" }
        }
        public var title: String {
            switch self { case .cpu: return "Processor"; case .writes: return "Writing to the drives"; case .memory: return "Memory" }
        }
        /// 10% processor, 1 GB written an hour, 1 GB memory.
        var floor: Double { self == .cpu ? 10 : ResourceTrends.gb }
        /// Resource Watch's limits on Windows (no limit settings on the Mac): 50% processor, 10 GB an hour, 4 GB memory.
        var limit: Double {
            switch self { case .cpu: return 50; case .writes: return 10 * ResourceTrends.gb; case .memory: return 4 * ResourceTrends.gb }
        }
    }

    public static func format(_ metric: Metric, _ value: Double) -> String {
        switch metric {
        case .cpu:
            if value >= 10 { return String(format: "%.0f%%", value) }
            var text = String(format: "%.1f", value)
            if text.hasSuffix(".0") { text.removeLast(2) }
            return text + "%"
        case .writes: return ByteCountFormatter.string(fromByteCount: Int64(value), countStyle: .file) + " an hour"
        case .memory: return ByteCountFormatter.string(fromByteCount: Int64(value), countStyle: .file)
        }
    }

    public struct Change: Equatable, Sendable {
        public var metric: Metric
        public var recent: Double
        public var usual: Double        // -1: new to this Mac, nothing to compare with yet
        public var steady = false
        public init(metric: Metric, recent: Double, usual: Double, steady: Bool = false) {
            self.metric = metric; self.recent = recent; self.usual = usual; self.steady = steady
        }

        /// Like "Writing to the drives: 30.0 GB an hour in the last day, usually 200.0 MB an hour".
        public func describe() -> String {
            let what = metric.title, now = ResourceTrends.format(metric, recent)
            if steady { return "\(what): \(now) in the last day, and this high almost every hour it has run" }
            if usual < 0 { return "\(what): \(now) in the last day" }
            if usual <= 0 { return "\(what): \(now) in the last day, usually next to nothing" }
            return "\(what): \(now) in the last day, usually \(ResourceTrends.format(metric, usual))"
        }
    }

    public struct Trend: Identifiable, Equatable, Sendable {
        public var program: String       // the program or app path, Resource Watch's key
        public var name: String
        public var changes: [Change]
        public var isNew = false
        public var id: String { program }
        public init(program: String, name: String, changes: [Change], isNew: Bool = false) {
            self.program = program; self.name = name; self.changes = changes; self.isNew = isNew
        }

        public var headline: String {
            if isNew && changes.allSatisfy({ $0.usual < 0 }) { return "A new program that's already busy" }
            if changes.contains(where: { !$0.steady }) { return "Using more than it usually does" }
            return "Busy most of the time it runs"
        }
        public var tags: String { isNew ? "New" : "" }
    }

    static func minutesRun(_ row: ResourceWatch.Row) -> Double { Double(row.samples) * ResourceWatch.interval / 60 }

    /// One hour row as a measure, scaled to the minutes the program actually ran in that hour.
    public static func value(_ row: ResourceWatch.Row, _ metric: Metric, cores: Int) -> Double {
        if metric == .memory { return Double(row.memoryPeak) }
        let minutes = minutesRun(row)
        guard minutes > 0 else { return 0 }
        let scale = 60 / min(60, minutes)
        if metric == .cpu { return row.cpuSeconds / 3600 / Double(max(1, cores)) * 100 * scale }
        return Double(row.writes) * scale
    }

    public static func median(_ values: [Double]) -> Double {
        let v = values.sorted()
        guard !v.isEmpty else { return 0 }
        let middle = v.count / 2
        return v.count % 2 == 1 ? v[middle] : (v[middle - 1] + v[middle]) / 2
    }

    static func recentLevel(_ rows: [ResourceWatch.Row], _ metric: Metric, cores: Int) -> Double {
        if metric == .memory { return rows.map { Double($0.memoryPeak) }.max() ?? 0 }
        let minutes = rows.reduce(0.0) { $0 + min(60, minutesRun($1)) }
        guard minutes > 0 else { return 0 }
        return rows.reduce(0.0) { $0 + value($1, metric, cores: cores) * min(60, minutesRun($1)) } / minutes
    }

    /// New for a week after the program file appeared and Resource Watch first saw it.
    public static func isNew(_ program: String, firstSeen: TimeInterval, now: TimeInterval) -> Bool {
        guard now - firstSeen <= newDays * 86400,
              let created = (try? FileManager.default.attributesOfItem(atPath: program))?[.creationDate] as? Date else { return false }
        return now - created.timeIntervalSince1970 <= newDays * 86400
    }

    /// The programs to ask about, A to Z. rows: hour rows covering at least the last 15 days.
    public static func find(_ rows: [ResourceWatch.Row], accepted: Accepted, trusted: Set<String>, now: TimeInterval,
                            cores: Int = Processes.cores, firstSeen: [String: TimeInterval] = [:],
                            newCheck: (String, TimeInterval, TimeInterval) -> Bool = ResourceTrends.isNew) -> [Trend] {
        let recentFrom = now - recent, usualFrom = recentFrom - usual
        var groups: [String: [ResourceWatch.Row]] = [:]
        for row in rows where row.program != ResourceWatch.total && !row.program.hasPrefix("_") && row.samples > 0 && Double(row.hour) * 3600 >= usualFrom {
            groups[row.program, default: []].append(row)
        }
        var found: [Trend] = []
        for (program, group) in groups where !trusted.contains(program) {
            let recentRows = group.filter { Double($0.hour) * 3600 >= recentFrom && minutesRun($0) >= minMinutes }
            guard !recentRows.isEmpty else { continue }
            let usualRows = group.filter { Double($0.hour) * 3600 < recentFrom }
            let day = { (r: ResourceWatch.Row) in r.hour / 24 }
            let hasUsual = usualRows.count >= usualHours && Set(usualRows.map(day)).count >= usualDays
            let seen = firstSeen[program] ?? Double(group.map(\.hour).min() ?? 0) * 3600
            let new = newCheck(program, seen, now)
            let every = group.filter { minutesRun($0) >= minMinutes }
            let days = Set(every.map(day)).count
            var changes: [Change] = []
            for metric in Metric.allCases {
                let level = recentLevel(recentRows, metric, cores: cores)
                guard level >= metric.floor else { continue }
                let known = accepted.level(program, metric)
                if hasUsual {
                    let usualLevel = median(usualRows.map { value($0, metric, cores: cores) })
                    let baseline = max(usualLevel, known)
                    let times = metric == .memory ? memoryFactor : factor
                    if level >= baseline * times && level - baseline >= metric.floor / 2 {
                        changes.append(Change(metric: metric, recent: level, usual: usualLevel))
                        continue
                    }
                    // Always heavy: over its limit (half for a new program) in most hours it ran, over several days.
                    let heavy = metric.limit / (new ? 2 : 1)
                    let over = every.filter { value($0, metric, cores: cores) >= heavy }.count
                    if level >= heavy && days >= steadyDays && known < level / 1.5 && Double(over) >= steadyShare * Double(every.count) {
                        changes.append(Change(metric: metric, recent: level, usual: usualLevel, steady: true))
                    }
                } else if new && known < level / 1.5 {
                    changes.append(Change(metric: metric, recent: level, usual: -1))
                }
            }
            if !changes.isEmpty {
                let name = group.max { $0.hour < $1.hour }?.name ?? program
                found.append(Trend(program: program, name: name, changes: changes, isNew: new))
            }
        }
        return found.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    /// The levels marked as normal with That's Normal, kept as "program:Metric=value" (Settings resourceNormal).
    public struct Accepted: Equatable, Sendable {
        var levels: [String: Double] = [:]      // "program\tmetric"
        public init() {}

        public static func parse(_ entries: [String]) -> Accepted {
            var accepted = Accepted()
            for entry in entries {
                guard let eq = entry.lastIndex(of: "="), let colon = entry[..<eq].lastIndex(of: ":"), colon > entry.startIndex,
                      let metric = Metric.allCases.first(where: { $0.stored.lowercased() == entry[entry.index(after: colon)..<eq].lowercased() }),
                      let level = Double(entry[entry.index(after: eq)...]), level >= 0 else { continue }
                accepted.levels["\(entry[..<colon])\t\(metric.rawValue)"] = level
            }
            return accepted
        }

        public func level(_ program: String, _ metric: Metric) -> Double { levels["\(program)\t\(metric.rawValue)"] ?? 0 }

        public mutating func accept(_ trend: Trend) {
            for c in trend.changes {
                let key = "\(trend.program)\t\(c.metric.rawValue)"
                levels[key] = max(levels[key] ?? 0, c.recent)
            }
        }

        public var entries: [String] {
            levels.map { key, level -> (String, String, Double) in
                let parts = key.split(separator: "\t", maxSplits: 1).map(String.init)
                return (parts[0], Metric(rawValue: parts[1])?.stored ?? parts[1], level)
            }
            .sorted { ($0.0, $0.1) < ($1.0, $1.1) }
            .map { program, metric, level in
                var text = String(format: "%.1f", (level * 10).rounded() / 10)
                if text.hasSuffix(".0") { text.removeLast(2) }
                return "\(program):\(metric)=\(text)"
            }
        }
    }

    // MARK: Asked once a day ("program=YYYY-MM-DD", the last week kept)

    public static func day(_ time: TimeInterval) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd"
        return f.string(from: Date(timeIntervalSince1970: time))
    }

    public static func parseAsked(_ entries: [String]) -> [String: String] {
        var asked: [String: String] = [:]
        for entry in entries {
            guard let eq = entry.lastIndex(of: "="), eq > entry.startIndex else { continue }
            let date = String(entry[entry.index(after: eq)...])
            if date.count == 10 { asked[String(entry[..<eq])] = date }
        }
        return asked
    }

    /// The asked list with these programs asked today; dates older than a week dropped.
    public static func markAsked(_ entries: [String], _ trends: [Trend], now: TimeInterval) -> [String] {
        var asked = parseAsked(entries)
        for t in trends { asked[t.program] = day(now) }
        let oldest = day(now - 7 * 86400)
        return asked.filter { $0.value >= oldest }.sorted { $0.key < $1.key }.map { "\($0.key)=\($0.value)" }
    }

    /// Hour rows of the last `days` days, and when each program was first seen in all the history kept.
    public static func history(days: Int = 15, now: TimeInterval, base: String? = nil) -> ([ResourceWatch.Row], [String: TimeInterval]) {
        let folder = base ?? ResourceWatch.folder
        let names = ((try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? [])
            .filter { $0.hasPrefix("hours ") && $0.hasSuffix(".csv") }.sorted()
        let cutoff = String(ResourceWatch.dayFile(Int((now - Double(days) * 86400) / 3600), "").dropFirst(7).prefix(10))
        var rows: [ResourceWatch.Row] = [], first: [String: TimeInterval] = [:]
        for name in names {
            let inRange = String(name.dropFirst(6).prefix(10)) >= cutoff
            for row in ResourceWatch.readRows(folder + "/" + name) {
                if first[row.program] == nil { first[row.program] = Double(row.hour) * 3600 }
                if inRange { rows.append(row) }
            }
        }
        return (rows, first)
    }

    /// The programs to ask about now. showAll (Check Now): also the ones already asked about today.
    public static func check(normal: [String], asked: [String], trusted: [String], showAll: Bool, now: TimeInterval,
                             base: String? = nil) -> [Trend] {
        let (rows, first) = history(now: now, base: base)
        let found = find(rows, accepted: Accepted.parse(normal), trusted: Set(trusted), now: now, firstSeen: first)
        if showAll { return found }
        let askedDays = parseAsked(asked), today = day(now)
        return found.filter { askedDays[$0.program] != today }
    }
}
