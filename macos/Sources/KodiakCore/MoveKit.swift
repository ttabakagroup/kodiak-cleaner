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

    public static let readMeText = "Move to a New PC (made by Kodiak Cleaner)\n\nOpen this ZIP in Kodiak Cleaner on your new computer (Move to a New PC > Open a Kit) to see your apps and add the Wi-Fi networks. On Windows without Kodiak Cleaner: unzip it and open Programs.html.\n\nThis kit lists your Wi-Fi network names; macOS keeps their passwords in your keychain, so type each one once on the new computer.\n"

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
        return Contents(computer: first("Computer", in: info) ?? "", made: first("Made", in: info) ?? "",
                        system: first("System", in: info) ?? first("Windows", in: info) ?? "", productKey: first("ProductKey", in: info) ?? "",
                        wifi: wifi.sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }, programs: programs)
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
    public static func make(_ path: String, wifi: [Wifi], programs: [Program], computer: String = Host.current().localizedName ?? "Mac", now: Date = Date()) throws {
        let fm = FileManager.default
        let temp = NSTemporaryDirectory() + "kodiak-kit-" + UUID().uuidString
        defer { try? fm.removeItem(atPath: temp) }
        let made = ISO8601DateFormatter().string(from: now)
        for (name, text) in files(computer: computer, made: made, system: systemName(), wifi: wifi, programs: programs) {
            let file = temp + "/" + name
            try fm.createDirectory(atPath: (file as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
            try text.write(toFile: file, atomically: true, encoding: .utf8)
        }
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
