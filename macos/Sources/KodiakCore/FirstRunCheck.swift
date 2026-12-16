import Foundation

/// First Run Check (Ted, 2026-12-16; the Windows edition's FirstRunCheck.cs): the first time a version starts, the reading parts
/// of the newer tools are tried once in the background and the results are saved in Reports/First Run Check. It changes nothing
/// (one 8 MB Drive Speed Test file in the temporary folder, deleted) and uses no network. The report's name holds the version,
/// so it runs once per version.
public enum FirstRunCheck {
    public static let tool = "First Run Check"
    public static let delaySeconds = 45.0

    public typealias Check = (title: String, work: () throws -> (ok: Bool, text: String))

    public static func what(_ version: String) -> String { "Version \(version)" }

    /// True when this version's report is already in Reports/First Run Check.
    public static func alreadyRan(_ version: String, base: String? = nil) -> Bool {
        let name = String(ToolReport.fileName(what(version), Date(timeIntervalSince1970: 0)).dropFirst(20))
        let files = (try? FileManager.default.contentsOfDirectory(atPath: ToolReport.folder(tool, base: base))) ?? []
        return files.contains { $0.hasSuffix(" " + name) }
    }

    public static let checks: [Check] = [
        (title: "Network Repair reads the adapters", work: {
            let found = NetworkRepair.adapters()
            return (ok: true, text: "\(found.count) found")
        }),
        (title: "Drive Speed Test runs", work: {
            let folder = NSTemporaryDirectory()
            let r = try DriveSpeed.run(folder: folder, size: 8 << 20)
            let left = FileManager.default.fileExists(atPath: (folder as NSString).appendingPathComponent(DriveSpeed.fileName))
            let text = "read \(Int(r.read)) MB/s, write \(Int(r.write)) MB/s" + (left ? ", the test file wasn't deleted" : "")
            return (ok: r.read > 0 && r.write > 0 && !left, text: text)
        }),
        (title: "Crash and Wake History reads the logs", work: {
            let events = CrashHistory.read(days: 7)
            return (ok: true, text: "\(events.count) events in the last 7 days")
        }),
        (title: "Boot Timer reads the last start", work: {
            let (times, started) = BootTimer.read()
            guard times != nil else { return (ok: false, text: "the start time couldn't be read") }
            return (ok: true, text: "\(started.count) programs started with the Mac")
        }),
    ]

    /// Runs every check, saves the report and returns its lines (the first is the result).
    @discardableResult
    public static func run(_ version: String, checks: [Check] = FirstRunCheck.checks, base: String? = nil,
                           asRoot: Bool = getuid() == 0) -> [String] {
        var lines = [asRoot ? "Run as root" : "Run as a standard user", ""]
        var failed = 0
        for check in checks {
            let start = Date()
            var ok = false
            var text = ""
            do {
                let r = try check.work()
                ok = r.ok
                text = r.text
            } catch {
                text = "\(String(describing: type(of: error))): \(error.localizedDescription)"   // what this check is for
            }
            if !ok { failed += 1 }
            let seconds = String(format: "%.1f", Date().timeIntervalSince(start))
            lines.append("\(ok ? "Passed" : "FAILED")  \(check.title): \(text) (\(seconds) s)")
        }
        let result = failed == 0 ? "Result: every check passed" : "Result: \(failed) check\(failed == 1 ? "" : "s") failed"
        lines.insert(result, at: 0)
        ActivityLog.log(tool, result)
        _ = ToolReport.save(tool, what(version), lines, base: base)
        return lines
    }

    /// Starts the check in the background when this version hasn't had one.
    @discardableResult
    public static func runIfNew(_ version: String) -> Bool {
        guard !alreadyRan(version) else { return false }
        DispatchQueue.global(qos: .utility).async { run(version) }
        return true
    }
}
