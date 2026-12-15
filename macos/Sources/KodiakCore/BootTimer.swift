import Foundation
#if canImport(Darwin)
import Darwin
#endif

/// Boot Timer for Mac (Ted, 2026-12-15, as the Windows and Linux editions' Boot Timer): how long the last start took, from
/// macOS's own clock (kern.boottime) to the login window and to the desktop (the Dock starting; this part includes typing
/// your password), which programs started with the Mac, and Recent Starts kept in Boot Timer.json. Read-only: macOS times
/// every start by itself, so there's nothing to turn on.
public enum BootTimer {
    public struct Started: Equatable, Sendable {
        public var name: String
        public var seconds: Double     // after the Mac started
        public var yours: Bool
    }

    public struct Times: Equatable, Sendable {
        public var boot: Date
        public var loginWindow: Double?
        public var desktop: Double?
    }

    public struct Entry: Codable, Equatable, Sendable {
        public var boot: Double
        public var loginWindow: Double?
        public var desktop: Double?
    }

    static let lstart: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "EEE MMM d HH:mm:ss yyyy"
        return f
    }()

    /// `ps -axo uid=,lstart=,comm=` -> (uid, start, program name).
    public static func parsePs(_ text: String) -> [(Int, Date, String)] {
        text.split(separator: "\n").compactMap { line in
            let parts = line.split(separator: " ", omittingEmptySubsequences: true)
            guard parts.count >= 7, let uid = Int(parts[0]),
                  let when = lstart.date(from: parts[1...5].joined(separator: " ")) else { return nil }
            let path = parts[6...].joined(separator: " ")
            return (uid, when, (path as NSString).lastPathComponent)
        }
    }

    /// The last start's times from the boot time and the running processes.
    public static func times(boot: Date, processes: [(Int, Date, String)]) -> Times {
        func first(_ name: String) -> Double? {
            processes.filter { $0.2 == name }.map { $0.1.timeIntervalSince(boot) }.filter { $0 >= 0 }.min()
        }
        return Times(boot: boot, loginWindow: first("loginwindow"), desktop: first("Dock"))
    }

    /// Programs that started in the first 3 minutes, latest first is how long the start ran on; sorted by when they started.
    public static func startedWith(boot: Date, processes: [(Int, Date, String)], myUID: Int, within: Double = 180) -> [Started] {
        var seen = Set<String>()
        return processes.compactMap { uid, when, name -> Started? in
            let s = when.timeIntervalSince(boot)
            guard s >= 0, s <= within, !seen.contains(name) else { return nil }
            seen.insert(name)
            return Started(name: name, seconds: s, yours: uid == myUID)
        }.sorted { $0.seconds < $1.seconds }
    }

    public static func secondsText(_ s: Double?) -> String {
        guard let s else { return "" }
        return s < 60 ? String(format: "%.1f s", s) : "\(Int(s) / 60) min \(Int(s) % 60) s"
    }

    public static func bootTime() -> Date? {
        #if canImport(Darwin)
        var tv = timeval()
        var size = MemoryLayout<timeval>.size
        guard sysctlbyname("kern.boottime", &tv, &size, nil, 0) == 0 else { return nil }
        return Date(timeIntervalSince1970: Double(tv.tv_sec) + Double(tv.tv_usec) / 1_000_000)
        #else
        return nil
        #endif
    }

    public static func read() -> (Times?, [Started]) {
        guard let boot = bootTime() else { return (nil, []) }
        let processes = parsePs(Run.program("/bin/ps", ["-axo", "uid=,lstart=,comm="]).output)
        return (times(boot: boot, processes: processes), startedWith(boot: boot, processes: processes, myUID: Int(getuid())))
    }

    public static var historyFile: String { Paths.appSupport + "/Boot Timer.json" }

    public static func loadHistory(_ path: String? = nil) -> [Entry] {
        guard let data = FileManager.default.contents(atPath: path ?? historyFile),
              let list = try? JSONDecoder().decode([Entry].self, from: data) else { return [] }
        return list.sorted { $0.boot > $1.boot }
    }

    /// Keeps this start (once, by its boot time) with the newest 30. Returns the history newest first.
    @discardableResult
    public static func remember(_ t: Times, path: String? = nil) -> [Entry] {
        var list = loadHistory(path).filter { abs($0.boot - t.boot.timeIntervalSince1970) > 1 }
        list.insert(Entry(boot: t.boot.timeIntervalSince1970, loginWindow: t.loginWindow, desktop: t.desktop), at: 0)
        list = Array(list.prefix(30))
        let file = path ?? historyFile
        try? FileManager.default.createDirectory(atPath: (file as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        if let data = try? JSONEncoder().encode(list) { FileManager.default.createFile(atPath: file, contents: data) }
        return list
    }

    /// "This start took about as long as usual." from the login-window times (the part without your password).
    public static func trend(_ history: [Entry]) -> String {
        let times = history.compactMap(\.loginWindow)
        guard times.count >= 3, let last = times.first else { return "" }
        let rest = times.dropFirst().sorted()
        let usual = rest[rest.count / 2]
        if last > usual * 1.5 && last - usual > 5 { return "The last start was slower than usual (\(secondsText(usual)) to the login window)." }
        if last < usual * 0.67 { return "The last start was faster than usual." }
        return "The last start took about as long as usual."
    }
}
