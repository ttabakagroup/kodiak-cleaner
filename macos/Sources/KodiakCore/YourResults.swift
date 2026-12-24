import Foundation

/// Your Results So Far (audit 2026-12-24, as Windows Core/Tools/YourResults.cs and Linux core/your_results.py): Check My Mac
/// shows what really changed on this Mac, measured: the space every cleaning freed, how many programs start at login now
/// against the first check, and the latest start against the first one Boot Timer saw. A line with nothing to compare yet is
/// left out.
public enum YourResults {
    public struct Line: Identifiable, Equatable, Sendable {
        public var title: String
        public var detail: String
        public var id: String { title }
    }

    /// Reads the cleaning records, Boot Timer's starts and the baseline, and saves the baseline the first time.
    public static func collect(startupOn: Int?, now: Date = Date()) -> [Line] {
        let boots = BootTimer.loadHistory().reversed().compactMap { $0.desktop ?? $0.loginWindow }   // the history is newest first
        var b = load()
        let today = String(DriveHealth.stamp(now).prefix(10))
        if remember(&b, today: today, startupOn: startupOn, boots: boots) { save(b) }
        return lines(records: BigCleaning.load(), baseline: b, startupOn: startupOn, boots: boots).map { Line(title: $0.0, detail: $0.1) }
    }

    public struct Baseline: Codable, Equatable, Sendable {
        public var since: String?        // yyyy-MM-dd of the first check
        public var startupOn: Int?
        public var firstStart: Double?   // seconds
        public init(since: String? = nil, startupOn: Int? = nil, firstStart: Double? = nil) {
            self.since = since; self.startupOn = startupOn; self.firstStart = firstStart
        }
    }

    public static var baselineFile: String { Paths.appSupport + "/Check My Mac/results-baseline.json" }

    public static func load(_ path: String? = nil) -> Baseline {
        guard let data = FileManager.default.contents(atPath: path ?? baselineFile),
              let b = try? JSONDecoder().decode(Baseline.self, from: data) else { return Baseline() }
        return b
    }

    public static func save(_ b: Baseline, _ path: String? = nil) {
        let file = path ?? baselineFile
        try? FileManager.default.createDirectory(atPath: (file as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        if let data = try? JSONEncoder().encode(b) { try? data.write(to: URL(fileURLWithPath: file), options: .atomic) }
    }

    /// Fills in what the baseline doesn't hold yet. True when it changed. boots: start times in seconds, oldest first.
    public static func remember(_ b: inout Baseline, today: String, startupOn: Int?, boots: [Double]) -> Bool {
        var changed = false
        if b.startupOn == nil, let on = startupOn { b.startupOn = on; b.since = today; changed = true }
        if b.firstStart == nil, let first = boots.first { b.firstStart = first; changed = true }
        return changed
    }

    /// (title, detail) lines in a fixed order: space, startup, start time.
    public static func lines(records: [BigCleaning.Record], baseline b: Baseline, startupOn: Int?, boots: [Double]) -> [(String, String)] {
        var out: [(String, String)] = []
        let cleanings = records.filter { $0.bytes > 0 }
        if let first = cleanings.map(\.started).min() {
            out.append(("Space Freed", "\(Bytes.format(cleanings.reduce(0) { $0 + $1.bytes })) in \(count(cleanings.count, "cleaning")) since \(day(first))."))
        }
        if let now = startupOn, let then = b.startupOn, let since = b.since {
            let programs = count(now, "program"), verb = now == 1 ? "starts" : "start"
            if now == then {
                out.append(("Startup", "\(programs) \(verb) at login, the same as on \(day(since))."))
            } else if now < then {
                out.append(("Startup", "\(programs) \(verb) at login, \(then - now) fewer than on \(day(since)) (\(then))."))
            } else {
                out.append(("Startup", "\(programs) \(verb) at login, \(now - then) more than on \(day(since)) (\(then))."))
            }
        }
        if let first = b.firstStart, boots.count > 1, let last = boots.last {
            let gap = ((first - last) * 10).rounded() / 10
            let text = abs(gap) < 1
                ? "The last start took \(seconds(last)), about the same as the first one (\(seconds(first)))."
                : "The last start took \(seconds(last)), \(seconds(abs(gap))) \(gap > 0 ? "faster" : "slower") than the first one (\(seconds(first)))."
            out.append(("Start Time", text))
        }
        return out
    }

    static func count(_ n: Int, _ word: String) -> String { n == 1 ? "1 \(word)" : "\(n) \(word)s" }

    static func seconds(_ s: Double) -> String {
        s < 60 ? String(format: "%.1f s", s) : "\(Int(s) / 60) min \(Int(s) % 60) s"
    }

    static func day(_ stamp: String) -> String {
        let read = DateFormatter()
        read.locale = Locale(identifier: "en_US_POSIX")
        read.dateFormat = "yyyy-MM-dd"
        guard let date = read.date(from: String(stamp.prefix(10))) else { return stamp }
        let show = DateFormatter()
        show.locale = Locale(identifier: "en_US_POSIX")
        show.dateFormat = "MMMM d, yyyy"
        return show.string(from: date)
    }
}
