import Foundation
#if canImport(Darwin)
import Darwin
#endif

/// System Information (Ted, 2026-12-06, as the Windows and Linux editions): a quick, read-only look at this Mac. Nothing leaves
/// the Mac, and no user names or serial numbers are read.
public enum SystemInfo {
    public typealias Section = (title: String, rows: [(String, String)])

    static func sysctlString(_ name: String) -> String {
        #if canImport(Darwin)
        var size = 0
        guard sysctlbyname(name, nil, &size, nil, 0) == 0, size > 0 else { return "" }
        var buffer = [CChar](repeating: 0, count: size)
        guard sysctlbyname(name, &buffer, &size, nil, 0) == 0 else { return "" }
        return String(cString: buffer)
        #else
        return ""
        #endif
    }

    static func sysctlInt(_ name: String) -> Int64 {
        #if canImport(Darwin)
        var value: Int64 = 0
        var size = MemoryLayout<Int64>.size
        guard sysctlbyname(name, &value, &size, nil, 0) == 0 else { return 0 }
        return value
        #else
        return 0
        #endif
    }

    /// "3 days, 4 hours", "2 hours, 5 minutes" or "12 minutes".
    public static func friendlyDuration(_ seconds: TimeInterval) -> String {
        let total = Int(seconds)
        let days = total / 86400, hours = (total % 86400) / 3600, minutes = (total % 3600) / 60
        func plural(_ n: Int, _ word: String) -> String { "\(n) \(word)\(n == 1 ? "" : "s")" }
        if days > 0 { return hours > 0 ? "\(plural(days, "day")), \(plural(hours, "hour"))" : plural(days, "day") }
        if hours > 0 { return minutes > 0 ? "\(plural(hours, "hour")), \(plural(minutes, "minute"))" : plural(hours, "hour") }
        return plural(minutes, "minute")
    }

    /// Mounted volumes people use: (name, path, total, free for the person), the startup volume first.
    public static func volumes() -> [(name: String, path: String, total: Int64, free: Int64)] {
        #if canImport(Darwin)
        let keys: [URLResourceKey] = [.volumeNameKey, .volumeTotalCapacityKey, .volumeAvailableCapacityForImportantUsageKey,
                                      .volumeAvailableCapacityKey, .volumeIsBrowsableKey, .volumeIsRootFileSystemKey]
        #else
        let keys: [URLResourceKey] = [.volumeNameKey, .volumeTotalCapacityKey,
                                      .volumeAvailableCapacityKey, .volumeIsBrowsableKey, .volumeIsRootFileSystemKey]
        #endif
        let urls = FileManager.default.mountedVolumeURLs(includingResourceValuesForKeys: keys, options: [.skipHiddenVolumes]) ?? []
        var result: [(name: String, path: String, total: Int64, free: Int64)] = []
        for url in urls {
            guard let values = try? url.resourceValues(forKeys: Set(keys)), values.volumeIsBrowsable != false,
                  let total = values.volumeTotalCapacity, total > 0 else { continue }
            #if canImport(Darwin)
            let free = values.volumeAvailableCapacityForImportantUsage.map { Int64($0) } ?? Int64(values.volumeAvailableCapacity ?? 0)
            #else
            let free = Int64(values.volumeAvailableCapacity ?? 0)
            #endif
            result.append((values.volumeName ?? url.lastPathComponent, url.path, Int64(total), free))
        }
        return result.sorted { ($0.path == "/" ? 0 : 1, $0.name) < ($1.path == "/" ? 0 : 1, $1.name) }
    }

    /// `system_profiler SPDisplaysDataType` lines "Chipset Model: ..." (one per graphics adapter).
    public static func parseGraphics(_ text: String) -> [String] {
        text.split(separator: "\n").compactMap { line in
            let t = line.trimmingCharacters(in: .whitespaces)
            return t.hasPrefix("Chipset Model:") ? String(t.dropFirst("Chipset Model:".count)).trimmingCharacters(in: .whitespaces) : nil
        }
    }

    public static func sections(extra: [(String, String)] = []) -> [Section] {
        let process = ProcessInfo.processInfo
        var computer: [(String, String)] = [("macOS", AppInfo.osDescription)]
        let model = sysctlString("hw.model")
        if !model.isEmpty { computer.append(("Model", model)) }
        computer.append(("Up Time", friendlyDuration(process.systemUptime)))

        let cpu = sysctlString("machdep.cpu.brand_string")
        let cores = sysctlInt("hw.physicalcpu"), threads = sysctlInt("hw.logicalcpu")
        var hardware: [(String, String)] = [("Processor", cpu.isEmpty ? AppInfo.processorDescription : cpu)]
        if cores > 0 { hardware.append(("Cores", cores == threads || threads == 0 ? "\(cores) cores" : "\(cores) cores, \(threads) threads")) }
        hardware.append(("Memory", Bytes.format(Int64(process.physicalMemory))))
        let graphics = parseGraphics(Run.program("/usr/sbin/system_profiler", ["SPDisplaysDataType"], timeout: 20).output)
        for (index, name) in graphics.enumerated() { hardware.append((graphics.count == 1 ? "Graphics" : "Graphics \(index + 1)", name)) }

        var drives: [(String, String)] = []
        for volume in volumes() {
            drives.append((volume.name, "\(Bytes.format(volume.total)) (\(Bytes.format(volume.total - volume.free)) used, \(Bytes.format(volume.free)) free)"))
        }
        if drives.isEmpty { drives.append(("Drives", "None found")) }

        var sections: [Section] = [("Computer", computer), ("Hardware", hardware), ("Drives", drives)]
        if let battery = Battery.read() { sections.append(("Battery", Battery.rows(battery))) }
        sections.append(("Software", [("Kodiak Cleaner", AppInfo.versionName)] + extra))
        return sections
    }

    public static func asText(_ sections: [Section]) -> String {
        var lines = ["System Information", ""]
        for section in sections {
            lines.append(section.title)
            let width = section.rows.map(\.0.count).max() ?? 0
            for (label, value) in section.rows { lines.append("  \(label.padding(toLength: width, withPad: " ", startingAt: 0))  \(value)") }
            lines.append("")
        }
        return lines.joined(separator: "\n").trimmingCharacters(in: .whitespacesAndNewlines) + "\n"
    }
}
