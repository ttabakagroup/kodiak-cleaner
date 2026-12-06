import Foundation

/// Integrity Check (Ted, 2026-12-06; the Windows edition's Integrity Check and the Linux edition's integrity.py): checks that
/// macOS's own protection is on, that the startup disk is sound (diskutil verifyVolume, read-only) and that each app in
/// Applications still matches its developer's signature. Nothing is changed. macOS's system files sit on a sealed, signed
/// volume, so there is nothing to put back by hand: a broken seal or disk is fixed with First Aid or a reinstall from
/// macOS Recovery, and a damaged app by installing it again.
public enum IntegrityCheck {
    public enum Status: String, Sendable {
        case ok = "OK", problem = "Problem", notSigned = "Not Signed", unknown = "Couldn't Check"
    }

    public struct Finding: Identifiable, Equatable, Sendable {
        public var name: String
        public var kind: String
        public var status: Status
        public var detail: String
        public var path: String
        public var id: String { kind + ":" + (path.isEmpty ? name : path) }
        public init(name: String, kind: String, status: Status, detail: String, path: String = "") {
            self.name = name; self.kind = kind; self.status = status; self.detail = detail; self.path = path
        }
    }

    public typealias Runner = @Sendable (String, [String]) -> (Int32, String)
    public static let system: Runner = { path, args in
        let r = Run.program(path, args, timeout: 60 * 30)
        return (r.code, r.output + (r.error.isEmpty ? "" : "\n" + r.error))
    }

    // MARK: Protection

    /// `csrutil status` / `csrutil authenticated-root status`: "... status: enabled." or "disabled".
    public static func parseEnabled(_ text: String) -> Bool? {
        let lower = text.lowercased()
        if lower.contains("status: enabled") { return true }
        if lower.contains("status: disabled") { return false }
        return nil
    }

    public static func protection(run: Runner = system) -> [Finding] {
        var found: [Finding] = []
        let (_, sip) = run("/usr/bin/csrutil", ["status"])
        switch parseEnabled(sip) {
        case true?: found.append(Finding(name: "System Integrity Protection", kind: "Protection", status: .ok, detail: "On. macOS keeps its own files from being changed."))
        case false?: found.append(Finding(name: "System Integrity Protection", kind: "Protection", status: .problem, detail: "Off. Anything with your password can change macOS's files. Turn it back on from macOS Recovery (csrutil enable)."))
        default: found.append(Finding(name: "System Integrity Protection", kind: "Protection", status: .unknown, detail: "macOS didn't say."))
        }
        let (_, seal) = run("/usr/bin/csrutil", ["authenticated-root", "status"])
        switch parseEnabled(seal) {
        case true?: found.append(Finding(name: "Sealed System Volume", kind: "Protection", status: .ok, detail: "On. macOS checks its system files against Apple's signature every time it starts."))
        case false?: found.append(Finding(name: "Sealed System Volume", kind: "Protection", status: .problem, detail: "Off. macOS no longer checks its system files at start-up. Turn it back on from macOS Recovery (csrutil authenticated-root enable)."))
        default: break  // Older macOS without a sealed volume: nothing to show.
        }
        return found
    }

    // MARK: Startup disk

    /// `diskutil verifyVolume /` ends with "appears to be OK" or names what's wrong.
    public static func parseVerify(code: Int32, text: String) -> (Status, String) {
        let lines = text.split(separator: "\n").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        let lower = text.lowercased()
        if lower.contains("must be run as root") || lower.contains("permission") && code != 0 {
            return (.unknown, "macOS needs the administrator password to check the startup disk.")
        }
        if code == 0 && (lower.contains("appears to be ok") || lower.contains("finished file system verification")) {
            return (.ok, "No problems found.")
        }
        if code == 0 { return (.ok, lines.last ?? "No problems found.") }
        let problem = lines.last { l in
            let x = l.lowercased()
            return x.contains("error") || x.contains("corrupt") || x.contains("invalid") || x.contains("needs to be repaired") || x.contains("couldn't")
        } ?? lines.last ?? "diskutil found a problem."
        return (.problem, problem + " Run First Aid on the startup disk from macOS Recovery (Disk Utility).")
    }

    public static func needsAdmin(_ finding: Finding) -> Bool {
        finding.kind == "Startup Disk" && finding.status == .unknown && finding.detail.contains("administrator")
    }

    public static func startupDisk(asAdministrator: Bool = false, run: Runner = system) -> Finding {
        let (code, text): (Int32, String)
        if asAdministrator {
            let script = "/usr/sbin/diskutil verifyVolume / 2>&1"
            (code, text) = run("/usr/bin/osascript", ["-e", "do shell script \"\(script)\" with administrator privileges"])
            if code != 0 && text.contains("-128") {
                return Finding(name: "Startup Disk", kind: "Startup Disk", status: .unknown, detail: "The administrator password prompt was cancelled, so the disk wasn't checked.", path: "/")
            }
        } else {
            (code, text) = run("/usr/sbin/diskutil", ["verifyVolume", "/"])
        }
        let (status, detail) = parseVerify(code: code, text: text)
        return Finding(name: "Startup Disk", kind: "Startup Disk", status: status, detail: detail, path: "/")
    }

    // MARK: Apps

    /// `codesign --verify --strict APP`: exit 0 = matches its signature.
    public static func parseCodesign(code: Int32, text: String) -> (Status, String) {
        if code == 0 { return (.ok, "Matches its developer's signature.") }
        let lower = text.lowercased()
        if lower.contains("not signed at all") { return (.notSigned, "Not signed, so macOS can't tell if it was changed. Fine if you trust where it came from.") }
        if lower.contains("no such file") { return (.unknown, "It's gone.") }
        let reason = text.split(separator: "\n").map { $0.trimmingCharacters(in: .whitespaces) }.first { !$0.isEmpty } ?? ""
        let short = reason.components(separatedBy: ": ").dropFirst().joined(separator: ": ")
        return (.problem, "Changed or damaged since it was signed\(short.isEmpty ? "" : " (" + short + ")"). Install it again from its developer or the App Store.")
    }

    /// Apps in /Applications, /Applications/Utilities and ~/Applications, A to Z.
    public static func apps(home: String = NSHomeDirectory()) -> [String] {
        var found: [String] = []
        for folder in ["/Applications", "/Applications/Utilities", home + "/Applications"] {
            let names = (try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []
            found += names.filter { $0.hasSuffix(".app") }.map { folder + "/" + $0 }
        }
        return found.sorted { ($0 as NSString).lastPathComponent.localizedCaseInsensitiveCompare(($1 as NSString).lastPathComponent) == .orderedAscending }
    }

    public static func checkApp(_ path: String, run: Runner = system) -> Finding {
        let (code, text) = run("/usr/bin/codesign", ["--verify", "--strict", "--", path])
        let (status, detail) = parseCodesign(code: code, text: text)
        let name = ((path as NSString).lastPathComponent as NSString).deletingPathExtension
        return Finding(name: name, kind: "App", status: status, detail: detail, path: path)
    }

    /// Everything: protection, the startup disk, then every app (progress gets done/total for the apps).
    public static func check(asAdministrator: Bool = false, home: String = NSHomeDirectory(), run: Runner = system,
                             progress: (@Sendable (Int, Int) -> Void)? = nil) -> [Finding] {
        var found = protection(run: run)
        found.append(startupDisk(asAdministrator: asAdministrator, run: run))
        let list = apps(home: home)
        for (i, app) in list.enumerated() {
            found.append(checkApp(app, run: run))
            progress?(i + 1, list.count)
        }
        return found
    }

    public static func summary(_ found: [Finding]) -> String {
        let problems = found.filter { $0.status == .problem }.count
        let apps = found.filter { $0.kind == "App" }.count
        let unsigned = found.filter { $0.status == .notSigned }.count
        var text = problems == 0 ? "Everything checked is sound" : "\(problems) problem\(problems == 1 ? "" : "s") found"
        text += " (\(apps) app\(apps == 1 ? "" : "s") checked"
        if unsigned > 0 { text += ", \(unsigned) not signed" }
        return text + ")."
    }
}

/// The cards of Integrity Check, laid out like the Windows edition's (Drive Error History, Drive File System, Drive Health,
/// System Files) and Check Everything's report.
extension IntegrityCheck {
    public enum Result: String, Sendable {
        case notChecked = "Not Checked", noProblems = "No Problems", problems = "Problems Found", couldnt = "Couldn't Check"
    }

    public struct DiskError: Equatable, Sendable, Identifiable {
        public var device: String
        public var meaning: String
        public var times: Int
        public var lastSeen: String
        public var id: String { device + meaning }
        public init(device: String, meaning: String, times: Int, lastSeen: String) {
            self.device = device; self.meaning = meaning; self.times = times; self.lastSeen = lastSeen
        }
    }

    /// Kernel messages that mean a drive had trouble, and what each means.
    static let diskErrorKinds: [(String, String)] = [
        ("i/o error", "A read or write failed. Once is often a loose cable; again and again means the drive is failing."),
        ("media error", "The drive couldn't read part of itself."),
        ("apfs: ", "APFS found damage. First Aid in Disk Utility repairs it."),
        ("hfs: ", "The Mac OS Extended file system found damage. First Aid in Disk Utility repairs it."),
        ("disk error", "The drive reported an error."),
    ]

    /// The `log show` arguments for the last `days` days of kernel drive errors.
    public static func diskErrorArguments(days: Int = 30) -> [String] {
        ["show", "--last", "\(days)d", "--style", "compact", "--predicate",
         "process == \"kernel\" AND (eventMessage CONTAINS[c] \"I/O error\" OR eventMessage CONTAINS[c] \"media error\" OR eventMessage CONTAINS[c] \"disk error\" OR (eventMessage CONTAINS \"apfs\" AND eventMessage CONTAINS[c] \"corrupt\"))"]
    }

    /// `log show --style compact` lines -> one DiskError per (device, meaning), most recent first.
    public static func parseDiskErrors(_ text: String) -> [DiskError] {
        var found: [String: DiskError] = [:]
        for raw in text.split(separator: "\n") {
            let line = String(raw), lower = line.lowercased()
            guard line.first?.isNumber == true, let kind = diskErrorKinds.first(where: { lower.contains($0.0) }) else { continue }
            let device = line.range(of: #"disk[0-9]+(s[0-9]+)*"#, options: .regularExpression).map { String(line[$0]) } ?? "Unknown"
            let when = String(line.prefix(16))
            let key = device + "|" + kind.1
            var e = found[key] ?? DiskError(device: device, meaning: kind.1, times: 0, lastSeen: when)
            e.times += 1
            if when > e.lastSeen { e.lastSeen = when }
            found[key] = e
        }
        return found.values.sorted { $0.lastSeen > $1.lastSeen }
    }

    public static func diskErrors(days: Int = 30, run: Runner = system) -> ([DiskError], String?) {
        let (code, text) = run("/usr/bin/log", diskErrorArguments(days: days))
        if code != 0 && parseDiskErrors(text).isEmpty { return ([], "The system log couldn't be read.") }
        return (parseDiskErrors(text), nil)
    }

    public static var reportsFolder: String { Paths.appSupport + "/Reports/Integrity Check" }

    /// Check Everything's report: one text file per run. sections = (title, result, lines).
    @discardableResult
    public static func writeReport(_ sections: [(String, Result, [String])], folder: String = reportsFolder, now: Date = Date()) throws -> String {
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd HH-mm-ss"
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let path = folder + "/Integrity Check \(f.string(from: now)).txt"
        f.dateFormat = "yyyy-MM-dd HH:mm"
        var out = ["Integrity Check, \(f.string(from: now))", ""]
        for (title, result, lines) in sections { out += ["\(title): \(result.rawValue)"] + lines.map { "  " + $0 } + [""] }
        try out.joined(separator: "\n").write(toFile: path, atomically: true, encoding: .utf8)
        return path
    }
}
