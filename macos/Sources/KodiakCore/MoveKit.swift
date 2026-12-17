import Foundation

/// Move to a New PC (Ted, 2026-12-15; the Windows edition's Core Tools/MoveKit.cs, Linux core/move_kit.py): one ZIP with your
/// saved Wi-Fi networks and the list of your apps to reinstall. The ZIP is the same as the Windows and Linux editions'
/// (Kit.xml, Wi-Fi/<name>.xml in the WLANProfile form, Programs.csv, Programs.html, Read Me.txt), so kits open on any of them.
/// macOS keeps Wi-Fi passwords in the keychain and asks for your password once per network to share one, so a Mac kit holds
/// the network names only; a kit from Windows or Linux brings its passwords and Open a Kit adds them (one administrator prompt).
public enum MoveKit {
    public static let wifiFolder = "Wi-Fi", programsCsv = "Programs.csv", programsPage = "Programs.html", infoFile = "Kit.xml", readMe = "Read Me.txt"

    public struct Wifi: Equatable, Sendable {
        public var name: String
        public var security: String
        public var password: String
        public init(name: String, security: String, password: String = "") { self.name = name; self.security = security; self.password = password }
        public var passwordText: String { password.isEmpty ? "Not Saved" : "Saved" }
    }

    public struct Program: Equatable, Sendable {
        public var name, publisher, version: String
        public init(name: String, publisher: String, version: String) { self.name = name; self.publisher = publisher; self.version = version }
    }

    public struct Contents: Equatable, Sendable {
        public var computer, made, system, productKey: String
        public var wifi: [Wifi]
        public var programs: [Program]
        /// What the kit carries for Restore Everything (Ted 2026-12-17): this edition's settings file, backups by kind, the record.
        public var hasSettings = false
        public var backups: [Backup] = []
        public var hasRecord = false
        public var backupFiles: Int { backups.reduce(0) { $0 + $1.files } }
        public var canRestore: Bool { !wifi.isEmpty || hasSettings || backupFiles > 0 }
    }

    public struct Backup: Equatable, Sendable {
        public var kind: String
        public var files: Int
        public init(kind: String, files: Int) { self.kind = kind; self.files = files }
    }

    public static func safeName(_ text: String) -> String {
        let clean = String(text.filter { !"\\/:*?\"<>|".contains($0) && !$0.isNewline }).trimmingCharacters(in: .whitespaces)
        return clean.isEmpty ? "Mac" : clean
    }

    public static func defaultFileName(_ computer: String, _ when: Date = Date()) -> String {
        let f = DateFormatter()
        f.dateFormat = "yyyy-MM-dd"
        return "Move to a New PC - \(safeName(computer)) - \(f.string(from: when)).zip"
    }

    static func xmlEscape(_ s: String) -> String {
        s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;")
            .replacingOccurrences(of: "\"", with: "&quot;")
    }

    static func xmlUnescape(_ s: String) -> String {
        s.replacingOccurrences(of: "&lt;", with: "<").replacingOccurrences(of: "&gt;", with: ">").replacingOccurrences(of: "&quot;", with: "\"")
            .replacingOccurrences(of: "&apos;", with: "'").replacingOccurrences(of: "&amp;", with: "&")
    }

    static let auth: [String: (auth: String, cipher: String)] = ["Open": (auth: "open", cipher: "none"), "WPA": (auth: "WPAPSK", cipher: "TKIP"),
                                                             "WPA2": (auth: "WPA2PSK", cipher: "AES"), "WPA3": (auth: "WPA3SAE", cipher: "AES"),
                                                             "Work or School": (auth: "WPA2", cipher: "AES")]
    static let fromAuth = ["OPEN": "Open", "WPA2PSK": "WPA2", "WPA3SAE": "WPA3", "WPAPSK": "WPA", "WPA2": "Work or School", "WPA3ENT": "Work or School", "WPA": "Work or School"]

    /// One network as a WLANProfile (what Windows' netsh reads).
    public static func profileXML(_ n: Wifi) -> String {
        let (a, e) = auth[n.security] ?? (auth: "WPA2PSK", cipher: "AES")
        let name = xmlEscape(n.name)
        var key = ""
        if !n.password.isEmpty && n.security != "Open" && n.security != "Work or School" {
            key = "<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>\(xmlEscape(n.password))</keyMaterial></sharedKey>"
        }
        return "<?xml version=\"1.0\"?>\n<WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>\(name)</name>"
            + "<SSIDConfig><SSID><name>\(name)</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode>"
            + "<MSM><security><authEncryption><authentication>\(a)</authentication><encryption>\(e)</encryption><useOneX>\(n.security == "Work or School")</useOneX></authEncryption>\(key)</security></MSM></WLANProfile>"
    }

    static func first(_ tag: String, in text: String, after: String? = nil) -> String? {
        var scope = Substring(text)
        if let after, let r = text.range(of: "<\(after)>") ?? text.range(of: "<\(after) ") { scope = text[r.lowerBound...] }
        guard let open = scope.range(of: "<\(tag)>"), let close = scope.range(of: "</\(tag)>", range: open.upperBound..<scope.endIndex) else { return nil }
        return xmlUnescape(String(scope[open.upperBound..<close.lowerBound]))
    }

    /// A WLANProfile (from any edition's kit or Windows' netsh export) -> Wifi, or nil.
    public static func readProfile(_ text: String) -> Wifi? {
        guard let name = first("name", in: text, after: "SSID") ?? first("name", in: text), !name.isEmpty else { return nil }
        let plain = first("protected", in: text)?.lowercased() == "false"
        let security = fromAuth[(first("authentication", in: text) ?? "").uppercased()] ?? (first("authentication", in: text) ?? "")
        return Wifi(name: name, security: security, password: plain ? (first("keyMaterial", in: text) ?? "") : "")
    }

    /// `networksetup -listpreferredwirelessnetworks en0` -> the saved network names.
    public static func parsePreferred(_ text: String) -> [String] {
        text.split(separator: "\n").dropFirst().map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
    }

    static func csvCell(_ s: String) -> String {
        var s = s
        if let c = s.first, "=+-@".contains(c) { s = "'" + s }
        return s.contains(",") || s.contains("\"") || s.contains("\n") ? "\"" + s.replacingOccurrences(of: "\"", with: "\"\"") + "\"" : s
    }

    public static func csvSplit(_ line: String) -> [String] {
        var cells: [String] = [], cell = "", quoted = false
        var chars = Array(line)[...]
        while let c = chars.popFirst() {
            if quoted {
                if c == "\"" { if chars.first == "\"" { cell.append("\""); chars = chars.dropFirst() } else { quoted = false } } else { cell.append(c) }
            } else if c == "\"" { quoted = true } else if c == "," { cells.append(cell); cell = "" } else { cell.append(c) }
        }
        cells.append(cell)
        return cells.map { $0.count > 1 && $0.hasPrefix("'") && "=+-@".contains($0[$0.index(after: $0.startIndex)]) ? String($0.dropFirst()) : $0 }
    }

    public static func programsCSV(_ programs: [Program]) -> String {
        "Name,Publisher,Version\r\n" + programs.map { "\(csvCell($0.name)),\(csvCell($0.publisher)),\(csvCell($0.version))\r\n" }.joined()
    }

    public static func programsHTML(_ computer: String, made: String, _ programs: [Program]) -> String {
        let rows = programs.map { "<tr><td>\(xmlEscape($0.name))</td><td>\(xmlEscape($0.publisher))</td><td>\(xmlEscape($0.version))</td></tr>" }.joined()
        return "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Programs on \(xmlEscape(computer))</title>"
            + "<style>body{font-family:sans-serif;margin:2em;max-width:60em}table{border-collapse:collapse;width:100%}td,th{text-align:left;padding:.4em .6em;border-bottom:1px solid}</style></head><body>"
            + "<h1>Programs on \(xmlEscape(computer))</h1><p>Listed by Kodiak Cleaner on \(xmlEscape(String(made.prefix(10)))). Install the ones you still use on your new computer from the App Store or the makers' own websites.</p>"
            + "<table><tr><th>Program</th><th>Maker</th><th>Version</th></tr>\(rows)</table></body></html>"
    }

    public static func infoXML(computer: String, made: String, system: String) -> String {
        "<MoveToNewPc><Computer>\(xmlEscape(computer))</Computer><Made>\(made)</Made><System>\(xmlEscape(system))</System></MoveToNewPc>"
    }

    public static let readMeText = "Move to a New PC (made by Kodiak Cleaner)\n\nOpen this ZIP in Kodiak Cleaner on your new computer (Move to a New PC > Open a Kit) and choose Restore Everything to add the Wi-Fi networks and put Kodiak Cleaner's settings and backups back. Everything on This PC.html lists everything the old computer had: your folders, apps, printers, network drives, extensions, fonts and hardware. On Windows without Kodiak Cleaner: unzip it and open Programs.html.\n\nThis kit lists your Wi-Fi network names; macOS keeps their passwords in your keychain, so type each one once on the new computer.\n"

    /// The files of a kit, by path inside the ZIP.
    public static func files(computer: String, made: String, system: String, wifi: [Wifi], programs: [Program]) -> [String: String] {
        var out = [infoFile: infoXML(computer: computer, made: made, system: system), programsCsv: programsCSV(programs),
                   programsPage: programsHTML(computer, made: made, programs), readMe: readMeText]
        var used = Set<String>()
        for n in wifi {
            var name = safeName(n.name), i = 2
            while used.contains(name.lowercased()) { name = "\(safeName(n.name)) (\(i))"; i += 1 }
            used.insert(name.lowercased())
            out["\(wifiFolder)/\(name).xml"] = profileXML(n)
        }
        return out
    }

    /// Reads a kit from its unzipped folder; nil when it isn't one.
    public static func read(folder: String) -> Contents? {
        guard let info = try? String(contentsOfFile: folder + "/" + infoFile, encoding: .utf8) else { return nil }
        var wifi: [Wifi] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: folder + "/" + wifiFolder)) ?? [] where name.lowercased().hasSuffix(".xml") {
            if let text = try? String(contentsOfFile: folder + "/" + wifiFolder + "/" + name, encoding: .utf8), let n = readProfile(text) { wifi.append(n) }
        }
        var programs: [Program] = []
        if let csv = try? String(contentsOfFile: folder + "/" + programsCsv, encoding: .utf8) {
            for line in csv.replacingOccurrences(of: "\r", with: "").split(separator: "\n").dropFirst() {
                let c = csvSplit(String(line))
                if c.count >= 3 { programs.append(Program(name: c[0], publisher: c[1], version: c[2])) }
            }
        }
        var kit = Contents(computer: first("Computer", in: info) ?? "", made: first("Made", in: info) ?? "",
                           system: first("System", in: info) ?? first("Windows", in: info) ?? "", productKey: first("ProductKey", in: info) ?? "",
                           wifi: wifi.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }, programs: programs)
        let fm = FileManager.default
        kit.hasSettings = fm.fileExists(atPath: folder + "/" + settingsEntry)
        kit.hasRecord = fm.fileExists(atPath: folder + "/" + PcRecord.pageFile)
        kit.backups = carriedBackups.compactMap { kind in
            let n = filesIn(folder + "/" + backupsEntry + kind).count
            return n > 0 ? Backup(kind: kind, files: n) : nil
        }
        return kit
    }

    // MARK: On the Mac

    public static func wifiPort() -> String? {
        let text = Run.program("/usr/sbin/networksetup", ["-listallhardwareports"]).output
        var wifi = false
        for line in text.split(separator: "\n") {
            if line.hasPrefix("Hardware Port:") { wifi = line.contains("Wi-Fi") || line.contains("AirPort") }
            if wifi, line.hasPrefix("Device:") { return line.dropFirst(7).trimmingCharacters(in: .whitespaces) }
        }
        return nil
    }

    public static func savedWifi() -> [Wifi] {
        guard let port = wifiPort() else { return [] }
        return parsePreferred(Run.program("/usr/sbin/networksetup", ["-listpreferredwirelessnetworks", port]).output)
            .map { Wifi(name: $0, security: "WPA2") }
    }

    public static func installedPrograms() -> [Program] {
        Programs.scan().filter { !$0.isApple }.map { Program(name: $0.name, publisher: $0.source, version: $0.version) }
            .sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    public static func systemName() -> String {
        let v = ProcessInfo.processInfo.operatingSystemVersion
        return "macOS \(v.majorVersion).\(v.minorVersion)"
    }

    /// Writes the kit ZIP (a folder zipped with ditto, through a .kodiak-part file). Throws when it can't.
    public static func make(_ path: String, wifi: [Wifi], programs: [Program], computer: String = Host.current().localizedName ?? "Mac", now: Date = Date(),
                            record: (html: String, text: String)? = nil, kodiak: (settings: String, backups: String)? = nil) throws {
        let fm = FileManager.default
        let temp = NSTemporaryDirectory() + "kodiak-kit-" + UUID().uuidString
        defer { try? fm.removeItem(atPath: temp) }
        let made = ISO8601DateFormatter().string(from: now)
        for (name, text) in files(computer: computer, made: made, system: systemName(), wifi: wifi, programs: programs) {
            let file = temp + "/" + name
            try fm.createDirectory(atPath: (file as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
            try text.write(toFile: file, atomically: true, encoding: .utf8)
        }
        if let record {
            try record.html.write(toFile: temp + "/" + PcRecord.pageFile, atomically: true, encoding: .utf8)
            try record.text.write(toFile: temp + "/" + PcRecord.textFile, atomically: true, encoding: .utf8)
        }
        if let kodiak { _ = copyKodiakData(to: temp, settingsFile: kodiak.settings, backups: kodiak.backups) }
        let part = path + ".kodiak-part"
        try? fm.removeItem(atPath: part)
        let r = Run.program("/usr/bin/ditto", ["-c", "-k", "--norsrc", temp, part])
        guard r.code == 0 else { throw NSError(domain: "MoveKit", code: Int(r.code), userInfo: [NSLocalizedDescriptionKey: r.error.isEmpty ? "The ZIP couldn't be made." : r.error]) }
        chmod(part, 0o600)
        try? fm.removeItem(atPath: path)
        try fm.moveItem(atPath: part, toPath: path)
    }

    public static func read(zip: String) -> Contents? {
        let temp = NSTemporaryDirectory() + "kodiak-kit-" + UUID().uuidString
        defer { try? FileManager.default.removeItem(atPath: temp) }
        guard Run.program("/usr/bin/ditto", ["-x", "-k", zip, temp]).code == 0 else { return nil }
        return read(folder: temp)
    }

    static func quote(_ s: String) -> String { "'" + s.replacingOccurrences(of: "'", with: "'\\''") + "'" }

    /// The administrator script that adds the networks (networksetup needs it), every word single-quoted.
    public static func addScript(_ networks: [Wifi], port: String) -> String {
        networks.compactMap { n -> String? in
            let kind = n.security == "Open" ? "OPEN" : n.security == "WPA3" ? "WPA3" : "WPA2"
            if n.security == "Work or School" || (kind != "OPEN" && n.password.isEmpty) { return nil }
            return (["/usr/sbin/networksetup", "-addpreferredwirelessnetworkatindex", port, n.name, "0", kind] + (kind == "OPEN" ? [] : [n.password])).map(quote).joined(separator: " ")
        }.joined(separator: "; ")
    }

    /// What can't be added, with why (no password in the kit, or a work or school network).
    public static func skipReason(_ n: Wifi) -> String? {
        if n.security == "Work or School" { return "Work or school networks need your sign-in; add it from the Wi-Fi menu." }
        if n.security != "Open" && n.password.isEmpty { return "No password in the kit; join it from the Wi-Fi menu and type it once." }
        return nil
    }
}

// MARK: Everything on This PC, Kodiak Cleaner's settings and backups, Save Kits To and the automatic kit (Ted, 2026-12-17)
// "We need a record of everything" and "we should be able to set a direct backup": as the Windows edition's MoveKit.cs and
// MoveKitBuilder.cs and Linux core/move_kit.py. The Mac's settings are Settings.json, so a Windows or Linux kit's settings
// (Settings.ini) aren't restored here and a Mac kit's aren't restored there; Wi-Fi and the record work everywhere.

extension MoveKit {
    public static let kodiakFolder = "Kodiak Cleaner"
    public static let settingsEntry = kodiakFolder + "/Settings.json"
    public static let backupsEntry = kodiakFolder + "/Backups/"
    /// Backups worth taking to a new computer (the same kinds as Linux). Big Cleanings, Mass Rename and Right-Click Menus belong
    /// to this computer's files, so they stay.
    public static let carriedBackups = ["Hosts File", "Network Repair", "Programs History", "Triggers History"]
    public static let defaultKeep = 3
    public static let keepChoices = [1, 2, 3, 5, 10]
    public static let every = [("off", "Off"), ("weekly", "Every Week"), ("biweekly", "Every 2 Weeks"), ("monthly", "Every Month")]
    public static let agentLabel = "app.kodiakcleaner.move-kit"

    /// Regular files under a folder (links skipped), as paths relative to it.
    static func filesIn(_ folder: String) -> [String] {
        let fm = FileManager.default
        guard let walker = fm.enumerator(atPath: folder) else { return [] }
        var out: [String] = []
        while let rel = walker.nextObject() as? String {
            if (walker.fileAttributes?[.type] as? FileAttributeType) == .typeRegular { out.append(rel) }
        }
        return out.sorted()
    }

    /// Copies the settings file and the carried backups into a kit folder. Returns the kinds with files.
    @discardableResult
    public static func copyKodiakData(to kitFolder: String, settingsFile: String, backups: String) -> [Backup] {
        let fm = FileManager.default
        if fm.fileExists(atPath: settingsFile) {
            try? fm.createDirectory(atPath: kitFolder + "/" + kodiakFolder, withIntermediateDirectories: true)
            try? fm.copyItem(atPath: settingsFile, toPath: kitFolder + "/" + settingsEntry)
        }
        return carriedBackups.compactMap { kind in
            var n = 0
            for rel in filesIn(backups + "/" + kind) {
                let target = kitFolder + "/" + backupsEntry + kind + "/" + rel
                try? fm.createDirectory(atPath: (target as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
                if (try? fm.copyItem(atPath: backups + "/" + kind + "/" + rel, toPath: target)) != nil { n += 1 }
            }
            return n > 0 ? Backup(kind: kind, files: n) : nil
        }
    }

    /// (kind, path inside it) for a kit entry under Kodiak Cleaner/Backups/ of a carried kind, else nil (also for ../ tricks).
    public static func backupEntry(_ entry: String) -> (kind: String, inner: String)? {
        let name = entry.replacingOccurrences(of: "\\", with: "/")
        guard name.lowercased().hasPrefix(backupsEntry.lowercased()), !name.hasSuffix("/") else { return nil }
        let rest = name.dropFirst(backupsEntry.count)
        guard let slash = rest.firstIndex(of: "/") else { return nil }
        let kind = String(rest[..<slash]), inner = String(rest[rest.index(after: slash)...])
        guard let match = carriedBackups.first(where: { $0.lowercased() == kind.lowercased() }), !inner.isEmpty,
              !inner.split(separator: "/", omittingEmptySubsequences: false).contains(where: { $0.isEmpty || $0 == "." || $0 == ".." }) else { return nil }
        return (kind: match, inner: inner)
    }

    /// Unzips a kit into a new temporary folder (the caller removes it), or nil.
    public static func unzip(_ zip: String) -> String? {
        let temp = NSTemporaryDirectory() + "kodiak-kit-" + UUID().uuidString
        guard Run.program("/usr/bin/ditto", ["-x", "-k", zip, temp]).code == 0 else { try? FileManager.default.removeItem(atPath: temp); return nil }
        return temp
    }

    /// Puts an unzipped kit's backups into this Mac's Backups folders; a file already there is kept. Returns (copied, kept).
    public static func restoreBackups(fromFolder kit: String, to backups: String) -> (copied: Int, kept: Int) {
        let fm = FileManager.default
        var copied = 0, kept = 0
        for rel in filesIn(kit + "/" + backupsEntry) {
            guard let entry = backupEntry(backupsEntry + rel) else { continue }
            let base = backups + "/" + entry.kind
            let target = base + "/" + entry.inner
            guard Paths.real(target).hasPrefix(Paths.real(base) + "/") else { continue }
            if fm.fileExists(atPath: target) { kept += 1; continue }
            try? fm.createDirectory(atPath: (target as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
            if (try? fm.copyItem(atPath: kit + "/" + backupsEntry + rel, toPath: target)) != nil { copied += 1 }
        }
        return (copied, kept)
    }

    /// Saves an unzipped kit's settings as a settings backup ("Settings <stamp> From the Kit.json") and returns it, or nil when the
    /// kit has none for a Mac or they can't be read.
    public static func extractSettings(fromFolder kit: String, to folder: String = AppSettings.backupsFolder, now: Date = Date()) -> String? {
        guard let data = FileManager.default.contents(atPath: kit + "/" + settingsEntry),
              (try? JSONSerialization.jsonObject(with: data)) is [String: Any] else { return nil }
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HHmmss"
        try? FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let target = folder + "/Settings \(f.string(from: now)) From the Kit.json"
        guard FileManager.default.createFile(atPath: target, contents: data) else { return nil }
        return target
    }

    // MARK: Save Kits To

    public static func filePrefix(_ computer: String) -> String { "Move to a New PC - \(safeName(computer)) - " }

    /// A name in folder that isn't taken: the dated name, else with the time, else numbered (as Windows and Linux).
    public static func freePath(_ folder: String, computer: String, now: Date = Date()) -> String {
        let fm = FileManager.default
        let first = folder + "/" + defaultFileName(computer, now)
        if !fm.fileExists(atPath: first) { return first }
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HHmm"
        let timed = folder + "/" + filePrefix(computer) + f.string(from: now)
        if !fm.fileExists(atPath: timed + ".zip") { return timed + ".zip" }
        var n = 2
        while fm.fileExists(atPath: "\(timed) (\(n)).zip") { n += 1 }
        return "\(timed) (\(n)).zip"
    }

    /// This computer's kits in folder beyond the newest keep, oldest first. Nothing else in the folder is ever chosen.
    public static func oldKits(_ folder: String, computer: String, keep: Int) -> [String] {
        let prefix = filePrefix(computer).lowercased()
        let kits = ((try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? [])
            .filter { $0.lowercased().hasPrefix(prefix) && $0.lowercased().hasSuffix(".zip") }.map { folder + "/" + $0 }
            .sorted { (AppSettings.modified($0) ?? .distantPast) > (AppSettings.modified($1) ?? .distantPast) }
        return Array(kits.dropFirst(max(1, keep)).reversed())
    }

    // MARK: The whole kit, for the page, --movepc and the automatic kit

    public struct Made: Sendable {
        public var path = ""
        public var wifi = 0, programs = 0, backupFiles = 0, recordSections = 0
        public var settings = false
        public var missing: [String] = []
        public var removed: [String] = []

        public var summary: String {
            func plural(_ n: Int, _ w: String) -> String { "\(n) \(w)\(n == 1 ? "" : "s")" }
            return "Saved \((path as NSString).lastPathComponent): the full record of this Mac, \(plural(wifi, "Wi-Fi network name")), \(plural(programs, "app"))"
                + (settings || backupFiles > 0 ? ", Kodiak Cleaner's settings and \(plural(backupFiles, "backup file"))" : "") + "."
        }

        /// The tool report's lines: counts and where it went only, never a password.
        public func reportLines(_ how: String) -> [String] {
            [summary, "Made: \(how)", "Saved to: \(path)", "Wi-Fi networks: \(wifi) (names only)", "Apps: \(programs)",
             "Kodiak Cleaner settings: \(settings ? "included" : "not included")", "Kodiak Cleaner backup files: \(backupFiles)",
             missing.isEmpty ? "Everything could be read." : "Couldn't be read: " + missing.joined(separator: ", ")]
                + removed.map { "Older kit removed: \($0)" }
        }
    }

    /// Reads everything (each part on its own; one that fails is named in the record) and writes the kit.
    public static func build(_ path: String, includeKodiak: Bool, step: (String) -> Void = { _ in }) throws -> Made {
        var missing: [String] = []
        func read<T>(_ what: String, _ empty: T, _ reader: () -> T?) -> T {
            step(what)
            if let value = reader() { return value }
            missing.append(what)
            ActivityLog.log("Move to a New PC", "\(what) couldn't be read")
            return empty
        }
        let computer = Host.current().localizedName ?? "Mac", now = Date()
        var r = PcRecord.Input()
        r.computer = computer; r.made = now; r.system = systemName()
        r.wifi = read("Wi-Fi Networks", []) { wifiPort() == nil ? [] : savedWifi() }
        r.programs = read("Programs", []) { installedPrograms() }
        r.folders = read("Your Files", []) { PcRecord.userFolders() }
        let triggers = read("Startup Programs", [Trigger]()) { Triggers.list(includeSystem: true, includeApple: false) }
        r.startup = triggers.filter { $0.kind == .userAgent || $0.kind == .globalAgent }
            .map { (name: $0.name, command: $0.command, on: $0.enabled ?? true) }
        r.tasks = triggers.filter { $0.kind == .cron }.map { (name: $0.name, when: $0.schedule, runs: $0.command) }
        r.services = triggers.filter { $0.kind == .daemon }.map { (name: $0.name, state: ($0.enabled ?? true) ? "On" : "Off", runs: $0.command) }
        r.printers = read("Printers", []) { PcRecord.printerList() }
        r.networkDrives = read("Network Drives", []) { PcRecord.networkDriveList() }
        r.extensions = read("Browser Extensions", []) { Extensions.scan().map { (browser: $0.browser, name: $0.name, version: $0.version) } }
        r.fonts = read("Fonts", []) { Fonts.scan(includeSystem: false).filter { $0.owner != "macOS" }.map { (name: $0.name, file: ($0.path as NSString).lastPathComponent) } }
        r.hardware = read("Hardware", []) { SystemInfo.sections().flatMap { s in s.rows.map { (part: s.title, label: $0.0, value: $0.1) } } }
        var kodiak: (settings: String, backups: String)?
        if includeKodiak {
            kodiak = (Paths.settingsFile, Paths.backups)
            r.kodiakSettings = FileManager.default.fileExists(atPath: Paths.settingsFile)
            r.kodiakBackups = carriedBackups.compactMap { kind in
                let n = filesIn(Paths.backups + "/" + kind).count
                return n > 0 ? (kind: kind, files: n) : nil
            }
        }
        r.missing = missing
        let facts = PcRecord.facts(r), heading = PcRecord.title(computer)
        step("Saving the Kit")
        try make(path, wifi: r.wifi, programs: r.programs, computer: computer, now: now,
                 record: (PcRecord.toHtml(facts, heading: heading, made: now), PcRecord.toText(facts, heading: heading, made: now)), kodiak: kodiak)
        var made = Made()
        made.path = path; made.wifi = r.wifi.count; made.programs = r.programs.count
        made.settings = r.kodiakSettings; made.backupFiles = r.kodiakBackups.reduce(0) { $0 + $1.files }
        made.recordSections = Set(facts.map(\.group)).count; made.missing = missing
        return made
    }

    /// Save Kits To: the kit goes straight into folder with a dated name; this Mac's older kits beyond keep are deleted.
    public static func buildInFolder(_ folder: String, keep: Int, includeKodiak: Bool, step: (String) -> Void = { _ in }) throws -> Made {
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let computer = Host.current().localizedName ?? "Mac"
        var made = try build(freePath(folder, computer: computer), includeKodiak: includeKodiak, step: step)
        for old in oldKits(folder, computer: computer, keep: keep) where (try? FileManager.default.removeItem(atPath: old)) != nil {
            made.removed.append((old as NSString).lastPathComponent)
        }
        return made
    }

    // MARK: Make a New Kit Automatically (a launch agent, as Windows' scheduled task and Linux's systemd timer)

    /// launchd's StartCalendarInterval for a choice (noon: Sunday, the 1st and 15th, or the 1st), or nil for Off.
    public static func calendar(_ choice: String) -> [[String: Int]]? {
        switch choice {
        case "weekly": return [["Weekday": 0, "Hour": 12, "Minute": 0]]
        case "biweekly": return [["Day": 1, "Hour": 12, "Minute": 0], ["Day": 15, "Hour": 12, "Minute": 0]]
        case "monthly": return [["Day": 1, "Hour": 12, "Minute": 0]]
        default: return nil
        }
    }

    public static let agentArguments = ["--movepc", "make", "--scheduled", "--silent"]

    public static func agent(_ choice: String, executable: String) -> Data? {
        guard let calendar = calendar(choice) else { return nil }
        return Schedules.agentData(label: agentLabel, command: Schedules.command(executable, agentArguments, label: agentLabel), calendar: calendar)
    }

    /// Makes the launch agent match the settings (none without a Save Kits To folder). Returns a problem to show, or nil.
    @discardableResult
    public static func applyAutomatic(_ choice: String, folder: String, executable: String) -> String? {
        guard !folder.isEmpty, !executable.isEmpty, let data = agent(choice, executable: executable) else { Schedules.uninstall(agentLabel); return nil }
        return Schedules.install(agentLabel, data)
    }
}
