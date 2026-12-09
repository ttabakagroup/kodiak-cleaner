import Foundation
#if canImport(Darwin)
import Darwin
#elseif canImport(Glibc)
import Glibc
#endif

/// Hidden Activity (Ted, 2026-12-09; the Windows edition 0.9.56's Resource Watch > Hidden Activity, same rules as Linux's
/// core/hidden_activity.py). Looks for what's easy to miss: launchd jobs (the Mac's services) added in the last 30, 60 or 90
/// days with their process now, programs that run on and off, processes hiding from the process list, processor time no
/// process accounts for, crypto miners and AI tools. Each check is saved as a report. Read-only: nothing here changes the Mac,
/// and nothing leaves it.
///
/// Mac differences (named in the review): a "service" is a launchd daemon or agent plist (added = the file's creation date);
/// "signature" is the code signature's first authority; programs shorter than one snapshot aren't caught; camera, microphone
/// and screen capture use can't be read without Full Disk Access, so only running AI tools are listed.
public enum HiddenActivity {
    public static let dayChoices = [30, 60, 90]
    /// Resource Watch's hour row for processor time no process accounts for (cpuSeconds = unexplained seconds,
    /// memoryPeak = core-seconds watched).
    public static let unseen = "_unseen"
    public static let shortRun: TimeInterval = 600
    public static let maxProgramsPerHour = 500
    public static let minHours = 3, minDays = 2
    public static let keepReports = 30
    public static var reportsFolder: String { Paths.appSupport + "/Reports/Resource Watch" }

    // MARK: Crypto miners (Windows' MinerCheck lists)

    public static let minerNames: Set<String> = [
        "bfgminer", "bminer", "ccminer", "cgminer", "claymore", "cpuminer", "cpuminer-opt", "cudominer", "ethdcrminer64", "ethminer",
        "excavator", "gminer", "lolminer", "miner", "minerd", "minergate", "minergate-cli", "nanominer", "nbminer", "nheqminer",
        "nicehashminer", "nicehashquickminer", "phoenixminer", "rigel", "srbminer", "srbminer-multi", "t-rex", "teamredminer",
        "wildrig", "xmr-stak", "xmr-stak-cpu", "xmrig", "xmrig-cuda", "xmrig-nvidia", "xmrig-amd", "z-enemy", "zm",
    ]
    public static let minerSigns = [
        "stratum+tcp://", "stratum+ssl://", "stratum2+tcp://", "stratum1+tcp://", "--donate-level", "--randomx", "--coin=", "--coin ",
        "-a randomx", "--algo=randomx", "--algo randomx", "cryptonight", "kawpow", "ethash", "etchash", "autolykos", "--cuda-devices",
        "--nicehash", "moneroocean", "supportxmr", "nanopool.org", "2miners.com", "f2pool.com", "minexmr", "hashvault.pro",
        "unmineable.com", "herominers.com", "c3pool.com", "xmrpool", "nicehash.com", "ethermine.org", "flexpool.io",
    ]
    public static let poolPorts: Set<Int> = [3333, 3334, 3357, 4444, 5555, 7777, 8008, 9000, 9999, 10128, 14433, 14444, 20535, 45560, 45700]
    public static let busyPercent = 25.0
    public static let minerWarning = "Crypto miners use the processor or graphics card heavily, which raises power use, heat and wear, and some also collect information about the Mac. If you didn't install it on purpose, remove it and check the Mac with a malware scanner you trust."

    public struct Miner: Equatable, Sendable {
        public var name: String, path: String, pid: Int32, certain: Bool, signs: [String]
    }

    /// A Miner when the program is a known miner, its command line has mining settings, or it's busy, not signed and talking
    /// to a port mining pools use.
    public static func judgeMiner(name: String, path: String, pid: Int32, command: String, ports: Set<Int>, cpu: Double, signed: Bool) -> Miner? {
        var signs: [String] = []
        let file = ((path.isEmpty ? name : path) as NSString).lastPathComponent.lowercased()
        let named = minerNames.contains(file) && !(file == "miner" && signed)
        if named { signs.append("Its file name, \(file), is a well-known mining program") }
        let cmd = command.lowercased()
        var found: [String] = []
        for s in minerSigns where cmd.contains(s) {
            let t = s.trimmingCharacters(in: .whitespaces)
            if !found.contains(t) { found.append(t) }
        }
        found = Array(found.prefix(3))
        if !found.isEmpty { signs.append("Its settings mention mining (" + found.joined(separator: ", ") + ")") }
        let certain = (named && (!found.isEmpty || file != "miner")) || !found.isEmpty
        let pool = ports.filter { poolPorts.contains($0) }.sorted()
        let busy = cpu >= busyPercent
        if !pool.isEmpty, certain || (busy && !signed) {
            signs.append("It's connected to port \(pool.map(String.init).joined(separator: ", ")), which mining pools use")
        }
        if busy, certain || !pool.isEmpty { signs.append(String(format: "It keeps the processor busy (%.0f%%)", cpu)) }
        if certain { return Miner(name: file.isEmpty ? name : file, path: path, pid: pid, certain: true, signs: signs) }
        if !pool.isEmpty, busy, !signed { return Miner(name: file.isEmpty ? name : file, path: path, pid: pid, certain: false, signs: signs) }
        return nil
    }

    // MARK: AI tools (Windows' AiWatchers.Known, with Mac app names)

    public static let screen = "your screen", audio = "what the microphone hears", typing = "what you type", files = "files you give it"
    public static let aiKnown: [String: (String, [String])] = [
        "chatgpt": ("ChatGPT", [screen, audio, files]), "claude": ("Claude", [screen, files]), "cluely": ("Cluely", [screen, audio]),
        "copilot": ("Microsoft Copilot", [screen, audio, files]), "cursor": ("Cursor", [files]), "fireflies": ("Fireflies", [audio]),
        "gemini": ("Gemini", [screen, audio, files]), "granola": ("Granola", [audio]), "grammarly": ("Grammarly", [typing]),
        "grammarly desktop": ("Grammarly", [typing]), "highlight": ("Highlight AI", [screen, audio]), "limitless": ("Limitless", [screen, audio]),
        "lm studio": ("LM Studio", [files]), "ollama": ("Ollama", [files]), "otter": ("Otter", [audio]),
        "perplexity": ("Perplexity", [screen, files]), "read ai": ("Read AI", [audio, screen]), "rewind": ("Rewind", [screen, audio]),
        "screenpipe": ("Screenpipe", [screen, audio]), "windsurf": ("Windsurf", [files]),
    ]
    public static let aiWarning = "It looks like these AI tools might be collecting system data or watching what happens on this Mac. Many are tools people use on purpose; please be aware of what each one can see, and remove any you don't recognise."

    public struct AiTool: Equatable, Sendable {
        public var name: String, path: String, sees: [String], signs: [String]
    }

    /// The tool for a running program: its app's name (Claude.app) or its file name (ollama).
    public static func aiMatch(name: String, path: String) -> (String, [String])? {
        var keys = [(path as NSString).lastPathComponent.lowercased(), name.lowercased()]
        if let range = path.range(of: ".app/") {
            keys.insert(((String(path[..<range.lowerBound]) as NSString).lastPathComponent).lowercased(), at: 0)
        }
        for key in keys { if let k = aiKnown[key] { return k } }
        return nil
    }

    public static func findAI(_ running: [(name: String, path: String)]) -> [AiTool] {
        var found: [String: AiTool] = [:]
        for p in running {
            guard let match = aiMatch(name: p.name, path: p.path), found[match.0] == nil else { continue }
            found[match.0] = AiTool(name: match.0, path: p.path, sees: match.1, signs: ["Running now"])
        }
        return found.values.sorted { $0.name.lowercased() < $1.name.lowercased() }
    }

    public static func seesText(_ sees: [String]) -> String {
        sees.count <= 1 ? (sees.first ?? "") : sees.dropLast().joined(separator: ", ") + " and " + sees.last!
    }

    // MARK: Processor time no process accounts for (Windows' UnseenUse)

    public static let highPercent = 8.0
    public static let warnHours = 3
    public static let unseenWarning = "This Mac is using processor time that no program in the list accounts for. Programs that start and stop within seconds, busy drivers or something hiding from the process list can cause this, and hidden malware is one possibility. Check the Mac with a malware scanner you trust to be sure."
    public static let hiddenWarning = "A process is hiding from the process list. Programs rarely do this and malware often does. Check the Mac with a malware scanner you trust."

    /// Processor seconds (all cores) the Mac counted as busy in the interval that no listed process was charged with.
    public static func unseenSeconds(busyBefore: Double?, busyNow: Double, processesBefore: Double?, processesNow: Double) -> Double {
        guard let busyBefore, let processesBefore else { return 0 }
        return max(0, (busyNow - busyBefore) - (processesNow - processesBefore))
    }

    public struct UnseenSummary: Equatable, Sendable {
        public var lastDay = 0.0, usual = -1.0, peak = 0.0
        public var hours = 0, highHours = 0
        public var warn = false
        public init() {}
    }

    /// The last day of UNSEEN hour rows against the median of the 14 days before.
    public static func summarizeUnseen(_ rows: [ResourceWatch.Row], now: TimeInterval) -> UnseenSummary {
        func pct(_ r: ResourceWatch.Row) -> Double { r.memoryPeak > 0 ? 100 * r.cpuSeconds / Double(r.memoryPeak) : 0 }
        let mine = rows.filter { $0.program == unseen && $0.memoryPeak > 0 }
        let dayFrom = Int((now - 86400) / 3600)
        let last = mine.filter { $0.hour >= dayFrom }
        let before = mine.filter { $0.hour < dayFrom && $0.hour >= dayFrom - 14 * 24 }.map(pct).sorted()
        var s = UnseenSummary()
        s.usual = before.count >= 6 ? before[before.count / 2] : -1
        guard !last.isEmpty else { return s }
        s.lastDay = 100 * last.reduce(0) { $0 + $1.cpuSeconds } / Double(max(1, last.reduce(Int64(0)) { $0 + $1.memoryPeak }))
        s.highHours = last.filter { pct($0) >= highPercent }.count
        s.hours = last.count
        s.peak = last.map(pct).max() ?? 0
        s.warn = s.highHours >= warnHours && (s.usual < 0 || s.lastDay >= s.usual * 2)
        return s
    }

    /// (busy, total) processor ticks of the whole Mac (host_statistics); nil where it can't be read.
    public static func machineTicks() -> (busy: Double, total: Double)? {
        #if canImport(Darwin)
        var info = host_cpu_load_info()
        var count = mach_msg_type_number_t(MemoryLayout<host_cpu_load_info>.size / MemoryLayout<integer_t>.size)
        let result = withUnsafeMutablePointer(to: &info) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) { host_statistics(mach_host_self(), HOST_CPU_LOAD_INFO, $0, &count) }
        }
        guard result == KERN_SUCCESS else { return nil }
        let user = Double(info.cpu_ticks.0), system = Double(info.cpu_ticks.1), idle = Double(info.cpu_ticks.2), nice = Double(info.cpu_ticks.3)
        return (user + system + nice, user + system + idle + nice)
        #else
        return nil
        #endif
    }

    // MARK: Short runs and programs that run on and off

    public struct RunRow: Equatable, Sendable {
        public var hour: Int, program: String, name: String, count: Int, shortest: Double, parent: String
        public init(hour: Int, program: String, name: String, count: Int, shortest: Double, parent: String) {
            self.hour = hour; self.program = program; self.name = name; self.count = count; self.shortest = shortest; self.parent = parent
        }
    }

    /// Notes every process that starts and ends again within 10 minutes (one row per program per hour). Processes already
    /// running at the first snapshot, and Kodiak Cleaner's own children, are skipped.
    public struct ShortRuns: Sendable {
        struct Alive: Sendable { var program: String, name: String, first: Double, last: Double, parent: String }
        var alive: [String: Alive] = [:]
        var known: Set<String> = []
        var started = false
        public var rows: [String: RunRow] = [:]
        let own: Int32

        public init(own: Int32 = getpid()) { self.own = own }

        public mutating func add(_ processes: [RunningProcess], now: Double) {
            let byPID = Dictionary(processes.map { ($0.pid, $0) }, uniquingKeysWith: { a, _ in a })
            var current: Set<String> = []
            for p in processes {
                let key = "\(p.pid):\(p.path)"
                current.insert(key)
                if alive[key] != nil { alive[key]!.last = now; continue }
                if !started { known.insert(key); continue }
                if known.contains(key) || p.pid == own || p.ppid == own { continue }
                alive[key] = Alive(program: p.appPath ?? p.path, name: p.name, first: now, last: now, parent: byPID[p.ppid].map { $0.appPath ?? $0.path } ?? "")
            }
            started = true
            known = known.intersection(current)
            for key in alive.keys where !current.contains(key) {
                let a = alive.removeValue(forKey: key)!
                let lived = a.last - a.first
                guard lived < HiddenActivity.shortRun else { continue }
                let hour = Int(a.last / 3600)
                let id = "\(hour)|\(a.program)"
                if rows[id] == nil {
                    guard rows.values.filter({ $0.hour == hour }).count < HiddenActivity.maxProgramsPerHour else { continue }
                    rows[id] = RunRow(hour: hour, program: a.program, name: a.name, count: 0, shortest: lived, parent: a.parent)
                }
                rows[id]!.count += 1
                rows[id]!.shortest = min(rows[id]!.shortest, lived)
                if rows[id]!.parent.isEmpty { rows[id]!.parent = a.parent }
            }
        }

        public mutating func takeFinished(now: Double) -> [RunRow] {
            let hour = Int(now / 3600)
            let done = rows.values.filter { $0.hour < hour }
            for r in done { rows["\(r.hour)|\(r.program)"] = nil }
            return done
        }

        public mutating func takeAll() -> [RunRow] {
            defer { rows.removeAll() }
            return Array(rows.values)
        }
    }

    static func runsFile(_ hour: Int, _ base: String) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX"); f.timeZone = TimeZone(identifier: "UTC"); f.dateFormat = "yyyy-MM"
        return base + "/runs \(f.string(from: Date(timeIntervalSince1970: Double(hour) * 3600))).csv"
    }

    /// Adds rows to their month files. Returns the bytes written.
    @discardableResult
    public static func appendRuns(_ rows: [RunRow], base: String? = nil) -> Int {
        let base = base ?? ResourceWatch.folder
        try? FileManager.default.createDirectory(atPath: base, withIntermediateDirectories: true)
        var written = 0
        for (path, new) in Dictionary(grouping: rows, by: { runsFile($0.hour, base) }) {
            var text = FileManager.default.fileExists(atPath: path) ? "" : "hour,program,name,count,shortest,parent\n"
            for r in new {
                text += [String(r.hour), ResourceWatch.quote(r.program), ResourceWatch.quote(r.name), String(r.count),
                         String(format: "%.1f", r.shortest), ResourceWatch.quote(r.parent)].joined(separator: ",") + "\n"
            }
            let data = Data(text.utf8)
            if let handle = FileHandle(forWritingAtPath: path) {
                handle.seekToEndOfFile(); handle.write(data); handle.closeFile()
            } else {
                try? data.write(to: URL(fileURLWithPath: path))
            }
            written += data.count
        }
        return written
    }

    /// Rows from fromHour on; the same hour and program added together.
    public static func readRuns(fromHour: Int, base: String? = nil) -> [RunRow] {
        let base = base ?? ResourceWatch.folder
        let first = runsFile(fromHour, base)
        var found: [String: RunRow] = [:]
        for name in ((try? FileManager.default.contentsOfDirectory(atPath: base)) ?? []).sorted()
        where name.hasPrefix("runs ") && name.hasSuffix(".csv") && base + "/" + name >= first {
            guard let text = try? String(contentsOfFile: base + "/" + name, encoding: .utf8) else { continue }
            for line in text.split(separator: "\n").dropFirst() {
                let f = ResourceWatch.split(String(line))
                guard f.count >= 6, let hour = Int(f[0]), let count = Int(f[3]), let shortest = Double(f[4]), hour >= fromHour else { continue }
                let id = "\(hour)|\(f[1])"
                if var had = found[id] {
                    had.count += count; had.shortest = min(had.shortest, shortest); found[id] = had
                } else {
                    found[id] = RunRow(hour: hour, program: f[1], name: f[2], count: count, shortest: shortest, parent: f[5])
                }
            }
        }
        return Array(found.values)
    }

    /// Run files are kept at least 90 days.
    public static func pruneRuns(keepDays: Int, now: Date = Date(), base: String? = nil) {
        let base = base ?? ResourceWatch.folder
        let cutoff = (runsFile(Int((now.timeIntervalSince1970 - Double(max(keepDays, 90) + 31) * 86400) / 3600), "") as NSString).lastPathComponent
        for name in (try? FileManager.default.contentsOfDirectory(atPath: base)) ?? [] where name.hasPrefix("runs ") && name < cutoff {
            try? FileManager.default.removeItem(atPath: base + "/" + name)
        }
    }

    public struct OnAndOff: Equatable, Sendable {
        public var program: String, name: String, runs: Int, days: Int, hours: Int, shortest: Double, parents: [String], reason: String
        public var unexplained: Bool { reason.isEmpty }
    }

    public static func partOfMacOS(_ path: String) -> Bool {
        ["/System/", "/usr/bin/", "/usr/sbin/", "/usr/libexec/", "/usr/lib/", "/bin/", "/sbin/", "/Library/Apple/"].contains { path.hasPrefix($0) }
    }

    /// Why a program runs, or "" when nothing on this Mac explains it.
    public static func explain(program: String, parents: [String]) -> String {
        if parents.contains(where: { ["cron", "atrun"].contains(($0 as NSString).lastPathComponent) }) { return "A cron job" }
        if partOfMacOS(program) { return "Part of macOS" }
        if parents.contains(where: { $0 == "/sbin/launchd" || ($0 as NSString).lastPathComponent == "launchd" }) { return "A launchd job" }
        if let p = parents.first(where: { partOfMacOS($0) || $0.hasPrefix("/Applications/") }) {
            return "Started by " + ((p as NSString).lastPathComponent as NSString).deletingPathExtension
        }
        return ""
    }

    public static func onAndOff(_ rows: [RunRow], fromHour: Int) -> [OnAndOff] {
        var found: [OnAndOff] = []
        for (program, group) in Dictionary(grouping: rows.filter { $0.hour >= fromHour && !$0.program.hasPrefix("_") }, by: { $0.program }) {
            let hours = Set(group.map { $0.hour })
            let days = Set(hours.map { $0 / 24 })
            guard hours.count >= minHours, days.count >= minDays else { continue }
            let parents = Array(Set(group.map { $0.parent }.filter { !$0.isEmpty })).sorted()
            found.append(OnAndOff(program: program, name: group[0].name, runs: group.reduce(0) { $0 + $1.count }, days: days.count, hours: hours.count,
                                  shortest: group.map { $0.shortest }.min() ?? 0,
                                  parents: parents.prefix(4).map { ($0 as NSString).lastPathComponent }, reason: explain(program: program, parents: parents)))
        }
        return found.sorted { a, b in
            if a.unexplained != b.unexplained { return a.unexplained }
            let am = partOfMacOS(a.program), bm = partOfMacOS(b.program)
            if am != bm { return !am }
            return a.runs > b.runs
        }
    }

    // MARK: Hidden processes

    public struct HiddenProcess: Equatable, Sendable { public var pid: Int32, path: String }

    /// Process numbers that exist (kill with signal 0 answers) but aren't in the process list, checked twice.
    public static func findHidden(listed: () -> Set<Int32>, alive: (Int32) -> Bool, limit: Int32 = 99_999,
                                  path: (Int32) -> String = { _ in "" }) -> [HiddenProcess] {
        let first = listed()
        guard !first.isEmpty else { return [] }
        let top = min(limit, (first.max() ?? 0) + 8192)
        let candidates = (1...max(1, top)).filter { !first.contains($0) && alive($0) }
        guard !candidates.isEmpty else { return [] }
        usleep(200_000)
        let again = listed()
        return candidates.filter { !again.contains($0) && alive($0) }.map { HiddenProcess(pid: $0, path: path($0)) }
    }

    public static func isAlive(_ pid: Int32) -> Bool {
        if kill(pid, 0) == 0 { return true }
        return errno == EPERM
    }

    // MARK: New launchd jobs

    public struct NewService: Equatable, Sendable {
        public var label: String, added: Date, path: String, program: String, kind: String
        public var pid: Int32 = 0
        public var loaded = false
        public var signer = ""
    }

    public static let serviceFolders = ["/Library/LaunchDaemons", "/Library/LaunchAgents"]

    /// Daemon and agent plists created in the last `days` days (system folders, then the person's own LaunchAgents).
    public static func newServices(days: Int, now: Date = Date(), folders: [String]? = nil) -> [NewService] {
        let folders = folders ?? (serviceFolders + [Paths.home + "/Library/LaunchAgents"])
        let cutoff = now.addingTimeInterval(-Double(days) * 86400)
        var found: [NewService] = []
        for folder in folders {
            for name in (try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? [] where name.hasSuffix(".plist") {
                let path = folder + "/" + name
                guard let attributes = try? FileManager.default.attributesOfItem(atPath: path),
                      attributes[.type] as? FileAttributeType == .typeRegular else { continue }
                let added = (attributes[.creationDate] as? Date) ?? (attributes[.modificationDate] as? Date) ?? .distantPast
                guard added >= cutoff else { continue }
                let plist = (FileManager.default.contents(atPath: path)).flatMap {
                    try? PropertyListSerialization.propertyList(from: $0, format: nil) as? [String: Any]
                } ?? [:]
                let program = (plist["Program"] as? String) ?? ((plist["ProgramArguments"] as? [String])?.first ?? "")
                let kind = folder.hasSuffix("LaunchDaemons") ? "Daemon" : folder.hasPrefix(Paths.home) ? "Agent (yours)" : "Agent"
                found.append(NewService(label: (plist["Label"] as? String) ?? (name as NSString).deletingPathExtension, added: added, path: path,
                                        program: program, kind: kind))
            }
        }
        return found.sorted { $0.added > $1.added }
    }

    /// {label: pid (0 when loaded but not running)} from `launchctl list` (PID, Status, Label).
    public static func parseLaunchctl(_ text: String) -> [String: Int32] {
        var found: [String: Int32] = [:]
        for line in text.split(separator: "\n").dropFirst() {
            let parts = line.split(separator: "\t")
            guard parts.count >= 3 else { continue }
            found[String(parts[2])] = Int32(parts[0]) ?? 0
        }
        return found
    }

    /// The first "Authority=" line of `codesign -dv --verbose=2` ("Apple Software", "Developer ID Application: ..."), or "".
    public static func parseSigner(_ text: String) -> String {
        for line in text.split(separator: "\n") where line.hasPrefix("Authority=") { return String(line.dropFirst(10)) }
        return ""
    }

    // MARK: Kodiak Cleaner's own use (Windows' OwnUseGuard)

    public struct OwnUseGuard: Sendable {
        public static let cpuBudget = 2.0
        public static let memoryBudget: Int64 = 500 << 20
        public static let memoryCeiling: Int64 = 900 << 20
        public static let dailyWriteBudget: Int64 = 64 << 20
        public static let startGrace: Double = 180
        public enum Mode: String, Sendable { case normal, slowed, reduced }
        public var mode = Mode.normal
        public var paused = false
        public var growing = false
        public var events: [String] = []
        public var memory: Int64 = 0, peak: Int64 = 0, threads = 0, written: Int64 = 0
        var cpu: [(Double, Double, Double)] = []
        var first: Double?
        var memorySamples: [Int64] = []
        var lastMemorySample = 0.0, lastTrim = -1e12, underSince = 0.0, lastLeakNote = -1e12
        var trimmedForCeiling = false
        var writeDay = -1

        public init() {}

        public var interval: Double { mode == .slowed ? 15 : mode == .reduced ? 30 : 5 }
        public var cpuPercent: Double {
            let seconds = cpu.reduce(0) { $0 + $1.2 }
            return seconds > 0 ? cpu.reduce(0) { $0 + $1.1 * $1.2 } / seconds : 0
        }
        public var modeText: String {
            switch mode {
            case .slowed: return "Slowed down: a snapshot every 15 seconds while Kodiak Cleaner itself is busy"
            case .reduced: return "Reduced: a snapshot every 30 seconds, because its memory stayed high"
            case .normal: return "Normal: a snapshot every 5 seconds"
            }
        }

        static func mb(_ n: Int64) -> String { String(format: "%.0f MB", Double(n) / 1_048_576) }

        mutating func note(_ t: Double, _ text: String) -> String {
            let f = DateFormatter(); f.dateFormat = "MMM d, h:mm a"
            events = Array((events + ["\(f.string(from: Date(timeIntervalSince1970: t))): \(text)"]).suffix(20))
            return text
        }

        public static func isGrowing(_ s: [Int64]) -> Bool {
            guard s.count >= 37 else { return false }
            let ups = zip(s, s.dropFirst()).filter { $1 > $0 }.count
            return ups >= (s.count - 1) * 9 / 10 && s.last! - s.first! >= 100 << 20
        }

        /// Returns (trim, log line).
        public mutating func add(_ t: Double, cpuPercent c: Double, seconds: Double, memory m: Int64, threads th: Int) -> (Bool, String?) {
            var log: String?
            var trim = false
            memory = m; peak = max(peak, m); threads = th
            if first == nil { first = t }
            if seconds > 0, t - first! >= Self.startGrace { cpu.append((t, c, seconds)) }
            cpu.removeAll { t - $0.0 > 600 }
            let avg = cpuPercent
            let full = !cpu.isEmpty && t - cpu[0].0 >= 540
            if mode == .normal, full, avg > Self.cpuBudget {
                mode = .slowed; underSince = 0
                log = note(t, String(format: "Kodiak Cleaner used %.1f%% of the processor for 10 minutes (budget 2%%): snapshots every 15 seconds", avg))
            } else if mode == .slowed {
                if avg <= Self.cpuBudget / 2 { if underSince == 0 { underSince = t } } else { underSince = 0 }
                if underSince > 0, t - underSince >= 1800 { mode = .normal; log = note(t, "Kodiak Cleaner's own processor use settled: snapshots every 5 seconds again") }
            }
            if m > Self.memoryBudget, t - lastTrim >= 3600 {
                trim = true; lastTrim = t; trimmedForCeiling = m > Self.memoryCeiling
                log = log ?? note(t, "Kodiak Cleaner held \(Self.mb(m)) of memory (budget \(Self.mb(Self.memoryBudget))): handing unused memory back")
            } else if m > Self.memoryCeiling, trimmedForCeiling, mode != .reduced, t - lastTrim >= 300 {
                mode = .reduced
                log = log ?? note(t, "Kodiak Cleaner still held \(Self.mb(m)) after handing memory back: Resource Watch reduced until Kodiak Cleaner restarts")
            }
            if t - lastMemorySample >= 600 {
                lastMemorySample = t
                memorySamples = Array((memorySamples + [m]).suffix(37))
                growing = Self.isGrowing(memorySamples)
                if growing, t - lastLeakNote >= 6 * 3600 {
                    lastLeakNote = t; lastTrim = t; trim = true
                    log = log ?? note(t, "Kodiak Cleaner's memory kept growing for 6 hours (now \(Self.mb(m))): noted in the report")
                }
            }
            return (trim, log)
        }

        /// Counts bytes written to the history; a log line when the day's budget is first passed.
        public mutating func noteWritten(_ n: Int, _ t: Double) -> String? {
            let day = Int(t / 86400)
            if day != writeDay { writeDay = day; written = 0; paused = false }
            written += Int64(n)
            if !paused, written > Self.dailyWriteBudget {
                paused = true
                return note(t, "Resource Watch wrote \(Self.mb(written)) today (budget 64 MB): saves of the hour so far paused until tomorrow")
            }
            return nil
        }
    }

    // MARK: The check and its report

    public struct Result: Sendable {
        public var checked = Date()
        public var days = 30
        public var newServices: [NewService] = []
        public var onAndOff: [OnAndOff] = []
        public var hidden: [HiddenProcess] = []
        public var unseen = UnseenSummary()
        public var miners: [Miner] = []
        public var ai: [AiTool] = []
        public var own = OwnUseGuard()
        public var problems: [String] = []
        public init() {}

        public var hasWarnings: Bool { !miners.isEmpty || !hidden.isEmpty || unseen.warn || onAndOff.contains { $0.unexplained } }

        public var headline: String {
            let tail = "\(newServices.count) new \(newServices.count == 1 ? "service" : "services") in \(days) days, \(ai.count) AI \(ai.count == 1 ? "tool" : "tools")."
            var worth: [String] = []
            if !miners.isEmpty { worth.append(miners.count == 1 ? "a crypto miner" : "\(miners.count) crypto miners") }
            if !hidden.isEmpty { worth.append(hidden.count == 1 ? "a hidden process" : "\(hidden.count) hidden processes") }
            if unseen.warn { worth.append("processor use no program accounts for") }
            let odd = onAndOff.filter { $0.unexplained }.count
            if odd > 0 { worth.append("\(odd) unexplained on-and-off \(odd == 1 ? "program" : "programs")") }
            let cap = tail.prefix(1).uppercased() + tail.dropFirst()
            return worth.isEmpty ? "Nothing hidden found. " + cap : "Worth a look: " + worth.joined(separator: ", ") + ". " + cap
        }
    }

    static func when(_ d: Date) -> String {
        let f = DateFormatter(); f.dateFormat = "MMM d, yyyy h:mm a"
        return f.string(from: d)
    }

    /// (title, intro, warning, header, rows) in page order.
    public static func sections(_ r: Result) -> [(String, String, String, [String], [[String]])] {
        let u = r.unseen, o = r.own
        var list: [(String, String, String, [String], [[String]])] = [
            ("Crypto Miners", r.miners.isEmpty ? "No known miner and no program with mining settings was running." : "", r.miners.isEmpty ? "" : minerWarning,
             ["Program", "Certain", "Signs", "File"], r.miners.map { [$0.name, $0.certain ? "Yes" : "Likely", $0.signs.joined(separator: "; "), $0.path] }),
            ("Hidden Processes", r.hidden.isEmpty ? "Every process number was checked against the process list; nothing was missing." : "",
             r.hidden.isEmpty ? "" : hiddenWarning, ["Process", "File"], r.hidden.map { [String($0.pid), $0.path.isEmpty ? "Couldn't be read" : $0.path] }),
            ("Use No Program Accounts For", u.warn ? "" : "Within the usual range: a little is normal (programs that start and end between two snapshots).",
             u.warn ? unseenWarning : "", ["Measure", "Value"],
             [["Last day, average share of the processor", String(format: "%.1f%%", u.lastDay)],
              ["Usual (two weeks before)", u.usual >= 0 ? String(format: "%.1f%%", u.usual) : "Not enough history yet"],
              ["Highest hour", String(format: "%.1f%%", u.peak)], ["Hours over 8%", "\(u.highHours) of \(u.hours)"]]),
            ("Programs That Run On and Off", r.onAndOff.isEmpty ? "No program started and stopped again in a pattern over several days. Programs that run for less than one snapshot (5 seconds) can't be caught on the Mac." : "",
             "", ["Program", "Why It Runs", "Runs", "Started By"],
             r.onAndOff.map { [$0.name, $0.reason.isEmpty ? "Nothing on this Mac explains it" : $0.reason, "\($0.runs) runs in \($0.hours) hours on \($0.days) days",
                               $0.parents.joined(separator: ", ")] }),
            ("Services Added in the Last \(r.days) Days", r.newServices.isEmpty ? "No launchd daemon or agent was added in this period." : "", "",
             ["Service", "Added", "Kind", "State", "Signed By", "Program"],
             r.newServices.map { [$0.label, when($0.added), $0.kind, $0.pid > 0 ? "Running, process \($0.pid)" : $0.loaded ? "Loaded" : "Not loaded",
                                  $0.signer.isEmpty ? "Not signed" : $0.signer, $0.program] }),
            ("AI Tools and Programs That Watch", r.ai.isEmpty ? "No AI tool was running." : "", r.ai.isEmpty ? "" : aiWarning,
             ["Program", "What It Did", "What It Can See"], r.ai.map { [$0.name, $0.signs.joined(separator: "; "), seesText($0.sees)] }),
            ("Kodiak Cleaner's Own Use", o.modeText, "", ["Measure", "Value"],
             [["Processor, last 10 minutes", String(format: "%.2f%% (budget 2%%)", o.cpuPercent)],
              ["Memory", String(format: "%.1f MB now, %.1f MB at most (budget 500 MB)", Double(o.memory) / 1_048_576, Double(o.peak) / 1_048_576)],
              ["Memory Climbing Steadily", o.growing ? "Yes" : "No"], ["Threads", String(o.threads)],
              ["History Written Today", String(format: "%.1f KB (budget 64 MB)", Double(o.written) / 1024)]] + o.events.map { ["Note", $0] }),
        ]
        if !r.problems.isEmpty { list.append(("Couldn't Read", "These parts couldn't be checked this time.", "", ["Part"], r.problems.map { [$0] })) }
        return list
    }

    static func escape(_ s: String) -> String {
        s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;")
            .replacingOccurrences(of: "\"", with: "&quot;").replacingOccurrences(of: "'", with: "&#39;")
    }

    public static func html(_ r: Result) -> String {
        let t = Themes.schemes["honey"]?.light ?? [:]
        func c(_ k: String) -> String { t[k] ?? "" }
        var out = ["<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Hidden Activity Report</title><style>",
                   "body{font-family:-apple-system,sans-serif;background:\(c("bg"));color:\(c("text"));max-width:1000px;margin:24px auto;padding:0 16px}",
                   "section{background:\(c("surface"));border:1px solid \(c("line"));border-radius:10px;padding:4px 20px 12px;margin:14px 0}",
                   "section.warn{border-left:4px solid \(c("accent"))}table{border-collapse:collapse;width:100%;font-size:13px}",
                   "th,td{text-align:left;padding:6px 8px;border-bottom:1px solid \(c("line"))}.muted{color:\(c("muted"))}</style></head><body>",
                   "<h1>Hidden Activity Report</h1>",
                   "<p class=\"muted\">Kodiak Cleaner for Mac · checked \(escape(when(r.checked)))</p>",
                   "<p><b>\(escape(r.headline))</b></p>"]
        for (title, intro, warning, header, rows) in sections(r) {
            out.append("<section\(warning.isEmpty ? "" : " class=\"warn\"")><h2>\(escape(title))</h2>")
            for text in [warning, intro] where !text.isEmpty { out.append("<p>\(escape(text))</p>") }
            if !rows.isEmpty {
                out.append("<table><tr>" + header.map { "<th>\(escape($0))</th>" }.joined() + "</tr>")
                out += rows.map { "<tr>" + $0.map { "<td>\(escape($0))</td>" }.joined() + "</tr>" }
                out.append("</table>")
            }
            out.append("</section>")
        }
        out.append("</body></html>")
        return out.joined(separator: "\n")
    }

    /// "yyyy-MM-dd Hidden Activity.html", one a day (a later check replaces it); the newest keepReports are kept.
    @discardableResult
    public static func saveReport(_ r: Result, folder: String? = nil) throws -> String {
        let folder = folder ?? reportsFolder
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX"); f.dateFormat = "yyyy-MM-dd"
        let path = folder + "/\(f.string(from: r.checked)) Hidden Activity.html"
        try html(r).write(toFile: path, atomically: true, encoding: .utf8)
        let reports = ((try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []).filter { $0.hasSuffix(" Hidden Activity.html") }.sorted()
        for name in reports.dropLast(keepReports) { try? FileManager.default.removeItem(atPath: folder + "/" + name) }
        return path
    }
}
