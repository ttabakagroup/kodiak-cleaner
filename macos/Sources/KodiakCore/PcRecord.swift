import Foundation

/// Everything on This PC (Ted, 2026-12-17, as the Windows edition's Core Tools/PcRecord.cs and Linux core/pc_record.py): one page in
/// every Move to a New PC kit that lists what the old computer had, so nothing is forgotten on the new one: your folders and how
/// big they are, apps, what starts when you log in, cron jobs, services you added, printers, network drives, Wi-Fi networks,
/// browser extensions, fonts you added, the hardware, and which Kodiak Cleaner backups the kit carries. A self-contained page (no
/// scripts, nothing online) plus the same as plain text. Never holds a password. macOS has no product key and its drivers come
/// with the system, so those Windows sections are left out (as on Linux).
public enum PcRecord {
    public static let pageFile = "Everything on This PC.html", textFile = "Everything on This PC.txt"
    public static let startHere = "Start Here", yourFiles = "Your Files", programs = "Programs", startup = "Startup Programs",
                      tasks = "Scheduled Tasks", services = "Services", printers = "Printers", networkDrives = "Network Drives",
                      wifi = "Wi-Fi Networks", extensions = "Browser Extensions", fonts = "Fonts You Added", hardware = "Hardware",
                      kodiak = "Kodiak Cleaner"
    public static let groups = [startHere, yourFiles, programs, startup, tasks, services, printers, networkDrives, wifi, extensions, fonts, hardware, kodiak]

    public struct Fact: Equatable, Sendable {
        public var group, name, value, item: String
        public init(_ group: String, _ name: String, _ value: String, _ item: String = "") {
            self.group = group; self.name = name; self.value = value; self.item = item
        }
    }

    public struct Folder: Equatable, Sendable {
        public var name, path: String
        public var bytes: Int64
        public var files: Int
        public var cloud: String
        public init(name: String, path: String, bytes: Int64, files: Int, cloud: String = "") {
            self.name = name; self.path = path; self.bytes = bytes; self.files = files; self.cloud = cloud
        }
    }

    /// What the record lists. Pairs and triples are (name, detail[, more]).
    public struct Input: Sendable {
        public var computer = "", system = ""
        public var made = Date()
        public var folders: [Folder] = []
        public var programs: [MoveKit.Program] = []
        public var startup: [(name: String, command: String, on: Bool)] = []
        public var tasks: [(name: String, when: String, runs: String)] = []
        public var services: [(name: String, state: String, runs: String)] = []
        public var printers: [(name: String, port: String, isDefault: Bool)] = []
        public var networkDrives: [(mount: String, source: String)] = []
        public var wifi: [MoveKit.Wifi] = []
        public var extensions: [(browser: String, name: String, version: String)] = []
        public var fonts: [(name: String, file: String)] = []
        public var hardware: [(part: String, label: String, value: String)] = []
        public var kodiakSettings = false
        public var kodiakBackups: [(kind: String, files: Int)] = []
        public var passwordsInKit = false
        public var missing: [String] = []
        public init() {}
    }

    public static func title(_ computer: String) -> String { "Everything on \(computer)" }

    static func plural(_ n: Int, _ word: String) -> String { "\(n) \(word)\(n == 1 ? "" : "s")" }
    static func join(_ parts: String...) -> String { parts.filter { !$0.isEmpty }.joined(separator: " · ") }
    static func lower(_ a: String, _ b: String) -> Bool { a.localizedCaseInsensitiveCompare(b) == .orderedAscending }

    static func long(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "EEEE, dd MMMM yyyy, HH:mm"
        return f.string(from: date)
    }

    /// The record's rows in `groups` order; an empty section says so rather than vanishing.
    public static func facts(_ r: Input) -> [Fact] {
        var out: [Fact] = []
        func add(_ g: String, _ n: String, _ v: String, _ i: String = "") { out.append(Fact(g, n, v, i)) }
        add(startHere, "Computer", r.computer)
        add(startHere, "System", r.system)
        add(startHere, "Made", long(r.made))
        add(startHere, "1. Copy Your Files", r.folders.isEmpty ? "Your folders couldn't be read."
            : "\(Bytes.format(r.folders.reduce(0) { $0 + $1.bytes })) in \(plural(r.folders.count, "folder")) (see Your Files). "
              + "The kit doesn't hold your files: copy them with an external drive or your cloud storage.")
        add(startHere, "2. Reinstall Your Programs", "\(plural(r.programs.count, "program")) (see Programs). Install the ones you still use from "
            + "the App Store or their makers' websites.")
        add(startHere, "3. Wi-Fi", r.wifi.isEmpty ? "No saved Wi-Fi networks." : plural(r.wifi.count, "network")
            + (r.passwordsInKit ? " with their passwords" : " (passwords left out)") + ". Open the kit in Kodiak Cleaner on the new computer to add them.")
        add(startHere, "4. Printers and Network Drives", "\(plural(r.printers.count, "printer")) and \(plural(r.networkDrives.count, "network drive")) to set up again.")
        if r.kodiakSettings || !r.kodiakBackups.isEmpty {
            add(startHere, "5. Kodiak Cleaner", "Your Kodiak Cleaner settings and backups are in the kit. Open the kit on the new computer and choose Restore Everything.")
        }
        if !r.missing.isEmpty {
            add(startHere, "Couldn't Be Read", r.missing.joined(separator: ", ") + ". Those sections are empty for that reason, not because there were none.")
        }

        for f in r.folders {
            add(yourFiles, f.name, "\(Bytes.format(f.bytes)), \(plural(f.files, "file"))" + (f.cloud.isEmpty ? "" : ", synced to \(f.cloud)") + " (\(f.path))")
        }
        if r.folders.isEmpty { add(yourFiles, "None", "Your folders couldn't be read.") }

        func section(_ g: String, _ rows: [(String, String)], _ empty: String) {
            for row in rows.sorted(by: { lower($0.0, $1.0) }) { add(g, row.0, row.1) }
            if rows.isEmpty { add(g, "None", empty) }
        }
        section(programs, r.programs.map { ($0.name, join($0.publisher, $0.version.isEmpty ? "" : "version \($0.version)")) }, "No programs were found.")
        section(startup, r.startup.map { ($0.name, join($0.on ? "On" : "Off", $0.command)) }, "Nothing else starts when you log in.")
        section(tasks, r.tasks.map { ($0.name, join($0.when, $0.runs)) }, "No scheduled jobs you added.")
        section(services, r.services.map { ($0.name, join($0.state, $0.runs)) }, "No services you added.")
        for p in r.printers.sorted(by: { $0.isDefault != $1.isDefault ? $0.isDefault : lower($0.name, $1.name) }) {
            add(printers, p.name, join(p.isDefault ? "Default printer" : "", p.port))
        }
        if r.printers.isEmpty { add(printers, "None", "No printers.") }
        section(networkDrives, r.networkDrives.map { ($0.mount, $0.source) }, "No network drives.")
        // Names and security only: a password never goes on this page, even when the kit carries it.
        section(wifi, r.wifi.map { ($0.name, join($0.security, !$0.password.isEmpty && r.passwordsInKit ? "password in the kit" : "password not in the kit")) },
                "No saved Wi-Fi networks.")
        let exts = r.extensions.sorted { $0.browser.lowercased() != $1.browser.lowercased() ? lower($0.browser, $1.browser) : lower($0.name, $1.name) }
        for e in exts { add(extensions, e.name, e.version.isEmpty ? "" : "version \(e.version)", e.browser) }
        if exts.isEmpty { add(extensions, "None", "No browser extensions found.") }
        section(fonts, r.fonts.map { ($0.name, $0.file) }, "No fonts added.")
        for h in r.hardware { add(hardware, h.label, h.value, h.part) }
        if r.hardware.isEmpty { add(hardware, "None", "The hardware couldn't be read.") }
        add(kodiak, "Settings", r.kodiakSettings ? "In the kit" : "Not in the kit")
        for b in r.kodiakBackups { add(kodiak, b.kind, plural(b.files, "file")) }
        return out
    }

    static func grouped(_ facts: [Fact]) -> [(String, [Fact])] {
        var out: [(String, [Fact])] = []
        for f in facts {
            if out.last?.0 != f.group { out.append((f.group, [])) }
            out[out.count - 1].1.append(f)
        }
        return out
    }

    public static func toText(_ facts: [Fact], heading: String, made: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HH:mm"
        var lines = [heading, "Created \(f.string(from: made))"]
        for (group, items) in grouped(facts) {
            lines += ["", group]
            var last: String?
            for i in items {
                var indent = "  "
                if !i.item.isEmpty {
                    if i.item != last { lines.append("  " + i.item) }
                    indent = "    "; last = i.item
                }
                lines.append("\(indent)\(i.name): \(i.value)")
            }
        }
        return lines.joined(separator: "\n") + "\n"
    }

    static func esc(_ s: String) -> String {
        s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;")
            .replacingOccurrences(of: "\"", with: "&quot;").replacingOccurrences(of: "'", with: "&#x27;")
    }

    /// One self-contained page (no scripts, no remote fonts), the same page as the Windows and Linux editions'.
    public static func toHtml(_ facts: [Fact], heading: String, made: Date) -> String {
        let groups = grouped(facts)
        var p = ""
        p += "<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n"
        p += "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">\n"
        p += "<title>\(esc(heading))</title>\n<style>\n"
        p += "body{margin:0;font:15px/1.5 Fredoka,-apple-system,system-ui,sans-serif}main{max-width:960px;margin:0 auto;padding:32px 20px 48px}"
        p += "header{border-bottom:3px solid AccentColor;padding-bottom:16px;margin-bottom:20px}h1{font-size:28px;margin:0 0 4px}.meta{opacity:.7;margin:0}"
        p += "nav{display:flex;flex-wrap:wrap;gap:8px;margin:0 0 24px}nav a{text-decoration:none;border:1px solid GrayText;border-radius:999px;padding:4px 12px;font-size:13px}"
        p += "section{border:1px solid GrayText;border-radius:10px;padding:18px 20px;margin:0 0 18px;break-inside:avoid}h2{font-size:19px;margin:0 0 10px}"
        p += "h3{font-size:15px;margin:14px 0 4px}table{width:100%;border-collapse:collapse}th,td{text-align:left;vertical-align:top;padding:6px 0;border-top:1px solid GrayText}"
        p += "tr:first-child th,tr:first-child td{border-top:0}th{font-weight:normal;opacity:.75;width:34%;padding-right:16px}td{word-break:break-word}"
        p += "footer{opacity:.7;font-size:13px;margin-top:28px}@media print{nav{display:none}}\n</style>\n</head>\n<body>\n<main>\n"
        p += "<header>\n<h1>\(esc(heading))</h1>\n<p class=\"meta\">Created \(esc(long(made)))</p>\n</header>\n<nav>"
        for (i, g) in groups.enumerated() { p += "<a href=\"#s\(i)\">\(esc(g.0))</a>" }
        p += "</nav>\n"
        for (i, g) in groups.enumerated() {
            p += "<section id=\"s\(i)\">\n<h2>\(esc(g.0))</h2>\n"
            var current: String?
            var open = false
            for f in g.1 {
                if f.item != current || !open {
                    if open { p += "</table>\n" }
                    if !f.item.isEmpty { p += "<h3>\(esc(f.item))</h3>\n" }
                    p += "<table>\n"
                    current = f.item; open = true
                }
                p += "<tr><th scope=\"row\">\(esc(f.name))</th><td>\(esc(f.value))</td></tr>\n"
            }
            if open { p += "</table>\n" }
            p += "</section>\n"
        }
        p += "<footer>Made on this computer by Kodiak Cleaner. It lists your programs, networks and hardware, so share it only with "
        p += "people you trust.</footer>\n</main>\n</body>\n</html>\n"
        return p
    }

    // MARK: What the record lists on a Mac (each read on its own; one that fails leaves its section empty)

    /// Desktop, Documents, Downloads, Movies, Music and Pictures with their size and file count; iCloud Drive's Desktop and
    /// Documents sync is named.
    public static func userFolders(home: String = Paths.home) -> [Folder] {
        let fm = FileManager.default
        let icloud = fm.fileExists(atPath: home + "/Library/Mobile Documents/com~apple~CloudDocs/Desktop")
        return ["Desktop", "Documents", "Downloads", "Movies", "Music", "Pictures"].compactMap { name in
            let path = home + "/" + name
            var isDir: ObjCBool = false
            guard fm.fileExists(atPath: path, isDirectory: &isDir), isDir.boolValue else { return nil }
            var bytes: Int64 = 0, files = 0
            if let walker = fm.enumerator(at: URL(fileURLWithPath: path), includingPropertiesForKeys: [.fileSizeKey, .isRegularFileKey],
                                          options: [], errorHandler: { _, _ in true }) {
                for case let url as URL in walker {
                    guard let v = try? url.resourceValues(forKeys: [.fileSizeKey, .isRegularFileKey]), v.isRegularFile == true else { continue }
                    bytes += Int64(v.fileSize ?? 0); files += 1
                }
            }
            return Folder(name: name, path: path, bytes: bytes, files: files, cloud: icloud && (name == "Desktop" || name == "Documents") ? "iCloud Drive" : "")
        }
    }

    /// `lpstat -p` and `lpstat -d` -> printers, the default one marked.
    public static func parseLpstat(_ printersText: String, _ defaultText: String) -> [(name: String, port: String, isDefault: Bool)] {
        let def = defaultText.components(separatedBy: ":").dropFirst().joined(separator: ":").trimmingCharacters(in: .whitespaces)
        return printersText.split(separator: "\n").compactMap { line in
            let words = line.split(separator: " ")
            guard words.count > 1, words[0] == "printer" else { return nil }
            let name = String(words[1])
            return (name: name, port: line.contains("disabled") ? "Turned off" : "", isDefault: name == def)
        }
    }

    public static func printerList() -> [(name: String, port: String, isDefault: Bool)] {
        parseLpstat(Run.program("/usr/bin/lpstat", ["-p"], timeout: 15).output, Run.program("/usr/bin/lpstat", ["-d"], timeout: 15).output)
    }

    /// `mount` output -> network shares (smbfs, nfs, afpfs, webdav).
    public static func parseMounts(_ text: String) -> [(mount: String, source: String)] {
        text.split(separator: "\n").compactMap { line in
            let s = String(line)
            guard let on = s.range(of: " on "), let open = s.range(of: " (", options: .backwards), open.lowerBound > on.upperBound else { return nil }
            let kind = s[open.upperBound...].split(separator: ",").first.map(String.init) ?? ""
            guard ["smbfs", "nfs", "afpfs", "webdav", "cifs"].contains(kind) else { return nil }
            return (mount: String(s[on.upperBound..<open.lowerBound]), source: String(s[..<on.lowerBound]))
        }
    }

    public static func networkDriveList() -> [(mount: String, source: String)] { parseMounts(Run.program("/sbin/mount", [], timeout: 15).output) }
}
