import Foundation
#if canImport(Darwin)
import Darwin
#else
import Glibc
#endif

/// Task Manager (the Windows edition's, within what macOS lets a normal user do; same rules as Linux's core/processes.py):
/// the programs running now, read with `ps`. Ending a program or lowering its priority only works for the person's own.
public struct RunningProcess: Identifiable, Hashable, Sendable {
    public var pid: Int32
    public var ppid: Int32
    public var uid: UInt32
    public var user: String
    public var cpu: Double       // percent of one core, as ps reports it
    public var memory: Int64     // resident bytes
    public var nice: Int32
    /// Processor time used since it started, in seconds (every core added together).
    public var cpuSeconds: Double = 0
    /// Bytes read from and written to the drives since it started (proc_pid_rusage); -1 when macOS doesn't say, as for
    /// another user's process.
    public var diskRead: Int64 = -1
    public var diskWritten: Int64 = -1
    public var path: String      // the program file, or the name when ps doesn't know it
    public var id: Int32 { pid }

    /// The name people know: an app's name for a program inside an .app, else the file name.
    public var name: String {
        if let range = path.range(of: ".app/Contents/MacOS/") {
            let app = String(path[..<range.lowerBound])
            let helper = (path as NSString).lastPathComponent
            let appName = (app as NSString).lastPathComponent
            return helper == appName ? appName : "\(appName) (\(helper))"
        }
        return (path as NSString).lastPathComponent
    }

    /// The .app holding this program, or nil.
    public var appPath: String? {
        guard let range = path.range(of: ".app/") else { return nil }
        return String(path[..<range.lowerBound]) + ".app"
    }
}

public enum Processes {
    /// Priority choices, A to Z by label, with their nice values. Raising a priority above Normal needs an administrator.
    public static let priorities: [(String, Int32)] = [("Below Normal", 10), ("Low", 20), ("Normal", 0)]
    /// macOS's own pieces that keep the Mac running are never ended from here.
    static let protectedNames: Set<String> = ["launchd", "kernel_task", "WindowServer", "loginwindow", "Dock", "Finder",
                                              "SystemUIServer", "ControlCenter", "coreaudiod", "cfprefsd", "distnoted"]
    public static let cores = max(1, ProcessInfo.processInfo.activeProcessorCount)

    /// Parses `ps -axww -o pid=,ppid=,uid=,user=,pcpu=,rss=,nice=,time=,comm=` (rss in KB). The program path is the rest of
    /// the line.
    public static func parse(_ text: String) -> [RunningProcess] {
        text.split(separator: "\n").compactMap { line in
            let parts = line.split(separator: " ", maxSplits: 8, omittingEmptySubsequences: true)
            guard parts.count == 9, let pid = Int32(parts[0]), let ppid = Int32(parts[1]), let uid = UInt32(parts[2]),
                  let cpu = Double(parts[4]), let rss = Int64(parts[5]) else { return nil }
            let nice = Int32(parts[6]) ?? 0
            return RunningProcess(pid: pid, ppid: ppid, uid: uid, user: String(parts[3]), cpu: cpu, memory: rss * 1024, nice: nice,
                                  cpuSeconds: cpuTime(String(parts[7])), path: String(parts[8]).trimmingCharacters(in: .whitespaces))
        }
    }

    /// ps's processor time: "1:23.45" (minutes may pass 59), "2:01:23" or "3-02:01:23", in seconds.
    public static func cpuTime(_ text: String) -> Double {
        var days = 0.0
        var rest = Substring(text)
        if let dash = rest.firstIndex(of: "-") {
            days = Double(rest[..<dash]) ?? 0
            rest = rest[rest.index(after: dash)...]
        }
        let total = rest.split(separator: ":").reduce(0.0) { $0 * 60 + (Double($1) ?? 0) }
        return days * 86400 + total
    }

    static func run(_ tool: String, _ arguments: [String]) -> String {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: tool)
        process.arguments = arguments
        let pipe = Pipe()
        process.standardOutput = pipe
        process.standardError = FileHandle.nullDevice
        do { try process.run() } catch { return "" }
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        return String(decoding: data, as: UTF8.self)
    }

    /// Every process now, with what each read and wrote where macOS says.
    public static func snapshot() -> [RunningProcess] {
        parse(run("/bin/ps", ["-axww", "-o", "pid=,ppid=,uid=,user=,pcpu=,rss=,nice=,time=,comm="])).map { p in
            var p = p
            if let io = diskIO(p.pid) { (p.diskRead, p.diskWritten) = io }
            return p
        }
    }

    /// (read, written) bytes since the process started, or nil.
    public static func diskIO(_ pid: Int32) -> (Int64, Int64)? {
        #if canImport(Darwin)
        var info = rusage_info_v2()
        let result = withUnsafeMutablePointer(to: &info) { pointer in
            pointer.withMemoryRebound(to: rusage_info_t?.self, capacity: 1) { proc_pid_rusage(pid, RUSAGE_INFO_V2, $0) }
        }
        return result == 0 ? (Int64(info.ri_diskio_bytesread), Int64(info.ri_diskio_byteswritten)) : nil
        #else
        return nil
        #endif
    }

    /// Bytes a second each process read and wrote between two snapshots, by process ID (Task Manager's Disk column).
    public static func diskRates(_ before: [RunningProcess], _ now: [RunningProcess], seconds: Double) -> [Int32: Double] {
        guard seconds > 0 else { return [:] }
        var old: [Int32: Int64] = [:]
        for p in before where p.diskRead >= 0 { old[p.pid] = p.diskRead + p.diskWritten }
        var rates: [Int32: Double] = [:]
        for p in now where p.diskRead >= 0 {
            if let was = old[p.pid] { rates[p.pid] = Double(max(0, p.diskRead + p.diskWritten - was)) / seconds }
        }
        return rates
    }

    /// Open network connections per process ID, from `lsof -nP -i -F pn` (only the person's own processes without an
    /// administrator). A connection has a far end ("->"); a program only listening doesn't count.
    public static func parseConnections(_ text: String) -> [Int32: Int] {
        var found: [Int32: Int] = [:]
        var pid: Int32?
        for line in text.split(separator: "\n") {
            if line.hasPrefix("p") { pid = Int32(line.dropFirst()) }
            else if line.hasPrefix("n"), line.contains("->"), let pid { found[pid, default: 0] += 1 }
        }
        return found
    }

    public static func connections() -> [Int32: Int] {
        parseConnections(run("/usr/sbin/lsof", ["-nP", "-i", "-F", "pn"]))
    }

    /// Bytes received and sent by every network interface since the Mac started, from `netstat -ibn` (each interface's
    /// link row only, loopback left out).
    public static func parseNetstat(_ text: String) -> Int64 {
        var lines = text.split(separator: "\n").map { $0.split(separator: " ", omittingEmptySubsequences: true).map(String.init) }
        guard let header = lines.first, let ib = header.firstIndex(of: "Ibytes"), let ob = header.firstIndex(of: "Obytes") else { return 0 }
        lines.removeFirst()
        var seen = Set<String>()
        var total: Int64 = 0
        // Counted from the end: a link row without a hardware address (utun, bridge) has one field fewer.
        let fromEndIn = header.count - ib, fromEndOut = header.count - ob
        for f in lines where f.count >= header.count - 1 && f[2].hasPrefix("<Link#") && !f[0].hasPrefix("lo") && !seen.contains(f[0]) {
            seen.insert(f[0])
            total += (Int64(f[f.count - fromEndIn]) ?? 0) + (Int64(f[f.count - fromEndOut]) ?? 0)
        }
        return total
    }

    public static func networkBytes() -> Int64 { parseNetstat(run("/usr/sbin/netstat", ["-ibn"])) }

    /// Memory in use (active + wired + compressed pages, as Activity Monitor counts it) from `vm_stat`, and the total.
    public static func parseVMStat(_ text: String) -> Int64 {
        var page: Int64 = 4096
        if let range = text.range(of: "page size of "), let size = Int64(text[range.upperBound...].prefix { $0.isNumber }) {
            page = size
        }
        func pages(_ label: String) -> Int64 {
            guard let line = text.split(separator: "\n").first(where: { $0.hasPrefix(label) }) else { return 0 }
            return line.split(separator: ":").last.flatMap { Int64($0.trimmingCharacters(in: CharacterSet(charactersIn: " ."))) } ?? 0
        }
        return (pages("Pages active") + pages("Pages wired down") + pages("Pages occupied by compressor")) * page
    }

    public static func memoryTotals() -> (used: Int64, total: Int64) {
        (parseVMStat(run("/usr/bin/vm_stat", [])), Int64(ProcessInfo.processInfo.physicalMemory))
    }

    /// The whole Mac's processor use, from the processes' own numbers.
    public static func totalCPU(_ list: [RunningProcess]) -> Double {
        min(100, list.reduce(0) { $0 + $1.cpu } / Double(cores))
    }

    public static func sorted(_ list: [RunningProcess], by order: String) -> [RunningProcess] {
        list.sorted { a, b in
            switch order {
            case "cpu": return a.cpu != b.cpu ? a.cpu > b.cpu : a.memory > b.memory
            case "memory": return a.memory != b.memory ? a.memory > b.memory : a.name.lowercased() < b.name.lowercased()
            case "pid": return a.pid < b.pid
            default: return a.name.lowercased() != b.name.lowercased() ? a.name.lowercased() < b.name.lowercased() : a.pid < b.pid
            }
        }
    }

    public static func matches(_ p: RunningProcess, _ query: String) -> Bool {
        let q = query.trimmingCharacters(in: .whitespaces).lowercased()
        return q.isEmpty || "\(p.name) \(p.pid) \(p.user) \(p.path)".lowercased().contains(q)
    }

    /// Why this process can't be ended from here, or nil.
    public static func whyNotEnd(_ p: RunningProcess, myUID: UInt32 = getuid(), myPID: Int32 = getpid()) -> String? {
        if p.pid == myPID { return "That's Kodiak Cleaner itself. Quit it instead." }
        if p.pid <= 1 || protectedNames.contains((p.path as NSString).lastPathComponent) {
            return "\(p.name) keeps your Mac running, so it isn't ended from here."
        }
        if p.uid != myUID { return "\(p.name) belongs to \(p.user). Use Activity Monitor as an administrator to end it." }
        return nil
    }

    /// Asks a process to quit (SIGTERM) or stops it at once (SIGKILL). Returns nil or why it failed.
    public static func end(_ p: RunningProcess, force: Bool) -> String? {
        if let problem = whyNotEnd(p) { return problem }
        if kill(p.pid, force ? SIGKILL : SIGTERM) != 0 {
            return errno == ESRCH ? "It already quit." : "Access was denied."
        }
        return nil
    }

    /// Lowers a program's priority. Raising it back up needs an administrator.
    public static func setPriority(_ p: RunningProcess, _ nice: Int32) -> String? {
        if let problem = whyNotEnd(p) { return problem.replacingOccurrences(of: "ended", with: "changed") }
        #if canImport(Darwin)
        let result = setpriority(PRIO_PROCESS, id_t(p.pid), nice)
        #else
        let result = setpriority(__priority_which_t(PRIO_PROCESS.rawValue), id_t(p.pid), nice)
        #endif
        if result != 0 {
            return errno == EACCES || errno == EPERM
                ? "macOS only lets an administrator raise a priority again. Quit and reopen the program to put it back."
                : "It already quit."
        }
        return nil
    }

    public static func priorityLabel(_ nice: Int32) -> String {
        nice < 0 ? "High" : nice == 0 ? "Normal" : nice >= 20 ? "Low" : "Below Normal"
    }
}
