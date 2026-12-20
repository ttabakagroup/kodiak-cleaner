import Foundation

/// One address line of the hosts file. `line` is its line number (from 0) in the file.
public struct HostsEntry: Identifiable, Hashable, Sendable {
    public var id: Int { line }
    public let line: Int
    public let address: String
    public let hosts: String
    public let comment: String
    public let isOn: Bool

    public init(line: Int, address: String, hosts: String, comment: String, isOn: Bool) {
        self.line = line
        self.address = address
        self.hosts = hosts
        self.comment = comment
        self.isOn = isOn
    }

    /// 0.0.0.0 or 127.0.0.1 (or ::1, ::): the line blocks the names rather than sending them somewhere else.
    public var blocks: Bool { ["0.0.0.0", "127.0.0.1", "::1", "::"].contains(address) }

    /// macOS's own lines (localhost and broadcasthost). Shown, never changed.
    public var isSystem: Bool {
        hosts.lowercased().split(separator: " ").allSatisfy { HostsFile.systemNames.contains(String($0)) }
    }

    public var what: String { isSystem ? "This Mac" : blocks ? "Blocked" : "Goes to \(address)" }
}

/// Hosts File (the Windows edition's Hosts File Editor, as on Linux, 2026-12-06): reads /etc/hosts and changes it line by
/// line, keeping every other line exactly as it was. Turning an entry off comments it out with "# ". Saving copies the new
/// text over /private/etc/hosts through macOS's own administrator prompt, after a copy of the old file is kept in
/// Backups/Hosts File. No UI here.
public enum HostsFile {
    public static let path = "/private/etc/hosts"
    public static let maxBytes = 16 * 1024 * 1024
    public static let keepBackups = 20
    static let systemNames: Set<String> = ["localhost", "broadcasthost"]
    static let entry = try! NSRegularExpression(pattern: #"^(\s*#\s*)?([0-9A-Fa-f:.%]+)\s+([^#]+?)\s*(#\s*(.*))?$"#)
    static let host = try! NSRegularExpression(pattern: #"^[A-Za-z0-9_]([A-Za-z0-9_-]{0,62})(\.[A-Za-z0-9_]([A-Za-z0-9_-]{0,62}))*\.?$"#)

    public static var backupsFolder: String { Paths.backups + "/Hosts File" }

    public static func isAddress(_ text: String) -> Bool {
        let bare = String(text.split(separator: "%", maxSplits: 1, omittingEmptySubsequences: false).first ?? "")
        var v4 = in_addr()
        var v6 = in6_addr()
        return inet_pton(AF_INET, bare, &v4) == 1 || inet_pton(AF_INET6, bare, &v6) == 1
    }

    public static func isHostName(_ name: String) -> Bool {
        name.count > 0 && name.count <= 253 && host.firstMatch(in: name, range: NSRange(name.startIndex..., in: name)) != nil
    }

    public static func lines(_ text: String) -> [String] {
        text.replacingOccurrences(of: "\r\n", with: "\n").components(separatedBy: "\n")
    }

    public static func names(_ text: String) -> [String] {
        text.components(separatedBy: CharacterSet(charactersIn: " \t,\n")).filter { !$0.isEmpty }
    }

    /// Address lines, on or commented out. A commented line counts only when it starts with an address and names.
    public static func parse(_ text: String) -> [HostsEntry] {
        var found: [HostsEntry] = []
        for (i, line) in lines(text).enumerated() {
            let range = NSRange(line.startIndex..., in: line)
            guard let m = entry.firstMatch(in: line, range: range) else { continue }
            func group(_ n: Int) -> String? { Range(m.range(at: n), in: line).map { String(line[$0]) } }
            guard let address = group(2), isAddress(address), let raw = group(3) else { continue }
            let hosts = names(raw).joined(separator: " ")
            guard !hosts.isEmpty, names(hosts).allSatisfy(isHostName) else { continue }
            found.append(HostsEntry(line: i, address: address, hosts: hosts,
                                    comment: (group(5) ?? "").trimmingCharacters(in: .whitespaces), isOn: group(1) == nil))
        }
        return found
    }

    /// Why a new entry can't be added ("" when it can).
    public static func problem(address: String, hosts: String) -> String {
        if !isAddress(address.trimmingCharacters(in: .whitespaces)) { return "Type an address such as 0.0.0.0 (to block) or 192.168.1.20." }
        let listed = names(hosts)
        if listed.isEmpty { return "Type at least one name, such as ads.example.com." }
        if let bad = listed.first(where: { !isHostName($0) }) { return "\u{201C}\(bad)\u{201D} isn't a name the hosts file can hold." }
        return ""
    }

    public static func add(_ text: String, address: String, hosts: String, comment: String = "") -> String {
        let note = comment.trimmingCharacters(in: .whitespaces)
        let line = "\(address.trimmingCharacters(in: .whitespaces))\t\(names(hosts).joined(separator: " "))" + (note.isEmpty ? "" : "\t# \(note)")
        var all = lines(text)
        if all.last == "" { all.insert(line, at: all.count - 1) } else { all += [line, ""] }
        return all.joined(separator: "\n")
    }

    /// Turns entries on (uncommented) or off ("# " in front); other lines stay as they are. macOS's own lines stay on.
    public static func setOn(_ text: String, _ entries: [HostsEntry], _ on: Bool) -> String {
        var all = lines(text)
        for e in entries where e.line < all.count && !(e.isSystem && !on) {
            let l = all[e.line]
            if on {
                all[e.line] = l.replacingOccurrences(of: #"^\s*#\s*"#, with: "", options: .regularExpression)
            } else if !l.trimmingCharacters(in: .whitespaces).hasPrefix("#") {
                all[e.line] = "# " + l
            }
        }
        return all.joined(separator: "\n")
    }

    /// Takes the entries' lines out (never macOS's own).
    public static func remove(_ text: String, _ entries: [HostsEntry]) -> String {
        var all = lines(text)
        for index in Set(entries.filter { !$0.isSystem }.map(\.line)).sorted(by: >) where index < all.count {
            all.remove(at: index)
        }
        return all.joined(separator: "\n")
    }

    public static func matches(_ e: HostsEntry, query: String) -> Bool {
        let q = query.trimmingCharacters(in: .whitespaces)
        return q.isEmpty || [e.hosts, e.address, e.comment].contains { $0.localizedCaseInsensitiveContains(q) }
    }

    /// Why this text can't become the hosts file ("" when it can): every line that isn't blank or a comment must be an
    /// address followed by names.
    public static func fileProblem(_ text: String) -> String {
        if text.utf8.count > maxBytes { return "The new hosts file is too large." }
        if text.contains("\0") { return "The new hosts file isn't text." }
        for (n, line) in lines(text).enumerated() {
            let bare = (line.split(separator: "#", maxSplits: 1, omittingEmptySubsequences: false).first.map(String.init) ?? "")
                .trimmingCharacters(in: .whitespaces)
            if bare.isEmpty { continue }
            let parts = names(bare)
            if parts.count < 2 || !isAddress(parts[0]) || !parts.dropFirst().allSatisfy(isHostName) {
                return "Line \(n + 1) isn't an address followed by names."
            }
        }
        return ""
    }

    public static func read(_ file: String = path) -> String? { try? String(contentsOfFile: file, encoding: .utf8) }

    /// Keeps a copy of the hosts file as it was (the newest `keepBackups`). Returns the copy's path.
    @discardableResult
    public static func backup(_ text: String, folder: String = backupsFolder, now: Date = Date()) throws -> String {
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd HH-mm-ss"
        let file = folder + "/hosts \(f.string(from: now)).txt"
        try text.write(toFile: file, atomically: true, encoding: .utf8)
        let old = backups(folder: folder)
        for (p, _) in old.dropFirst(keepBackups) { try? FileManager.default.removeItem(atPath: p) }
        return file
    }

    /// Saved copies, newest first.
    public static func backups(folder: String = backupsFolder) -> [(String, Date)] {
        let names = (try? FileManager.default.contentsOfDirectory(atPath: folder)) ?? []
        return names.filter { $0.hasPrefix("hosts ") && $0.hasSuffix(".txt") }
            .map { name -> (String, Date) in
                let p = folder + "/" + name
                let date = (try? FileManager.default.attributesOfItem(atPath: p)[.modificationDate] as? Date) ?? .distantPast
                return (p, date)
            }
            .sorted { $0.1 == $1.1 ? $0.0 > $1.0 : $0.1 > $1.1 }
    }

    /// The commands that put the staged file in place (cp keeps the hosts file's owner and permissions) and make
    /// macOS read it again.
    static func commands(staged: String) -> [String] {
        ["/bin/cp \(Schedules.shellQuote(staged)) \(path)",
         "/usr/bin/dscacheutil -flushcache",
         "/usr/bin/killall -HUP mDNSResponder || true"]
    }

    /// Backs up the old text, then writes the new one through the administrator prompt. Returns (ok, message).
    public static func save(_ newText: String, old: String) -> (Bool, String) {
        let reason = fileProblem(newText)
        if !reason.isEmpty { return (false, reason) }
        if let link = try? FileManager.default.destinationOfSymbolicLink(atPath: path), !link.isEmpty {
            return (false, "\(path) is a link, so another program manages it.")
        }
        do {
            try backup(old)
            let staged = backupsFolder + "/hosts-new.txt"
            try newText.write(toFile: staged, atomically: true, encoding: .utf8)
            defer { try? FileManager.default.removeItem(atPath: staged) }
            let (ok, message) = Triggers.runAsAdmin(commands(staged: staged))
            if ok { GuardState.recordHosts(newText) }   // the copy Hosts File Guard keeps
            return (ok, ok ? "Hosts file saved." : message)
        } catch {
            return (false, error.localizedDescription)
        }
    }
}
