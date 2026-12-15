import Foundation

/// Right-Click Menu Cleanup (Ted, 2026-12-06; the Windows edition's Core Tools/RightClickMenu.cs and the Linux edition's
/// right_click.py): what apps and you add to Finder's right-click menu. Finder extensions (Finder Sync, such as cloud-drive
/// badges and menus) are turned off and on with macOS's own `pluginkit -e ignore|use`; your Quick Actions and Services
/// (~/Library/Services) are turned off by moving them into Backups/Right-Click Menus (nothing is deleted) and on by moving
/// them back. Apple's own extensions and Services installed for everyone are only listed.
public enum RightClickMenu {
    public enum Kind: String, Codable, Sendable { case extensionItem = "Finder Extension", service = "Quick Action" }

    public struct Entry: Identifiable, Equatable, Sendable {
        public var id: String
        public var name: String
        public var kind: Kind
        /// The extension's bundle ID, or the workflow's path.
        public var key: String
        public var from: String
        public var on: Bool
        public var canChange: Bool

        public init(id: String, name: String, kind: Kind, key: String, from: String, on: Bool, canChange: Bool) {
            self.id = id; self.name = name; self.kind = kind; self.key = key; self.from = from; self.on = on; self.canChange = canChange
        }

        /// The entry's own name beside the name the menu shows (Ted, 2026-12-15): the extension's bundle ID or the
        /// Quick Action's file name.
        public var entryName: String { kind == .service ? (key as NSString).lastPathComponent : key }
    }

    /// The name a bundle gives itself in its Info.plist: a Quick Action's menu item (NSServices > NSMenuItem > default),
    /// else CFBundleDisplayName, else CFBundleName. Nil when it has none.
    public static func bundleName(_ path: String) -> String? {
        guard let data = FileManager.default.contents(atPath: path + "/Contents/Info.plist"),
              let plist = (try? PropertyListSerialization.propertyList(from: data, format: nil)) as? [String: Any] else { return nil }
        return shownName(plist)
    }

    /// The menu name in an Info.plist dictionary (see bundleName).
    public static func shownName(_ plist: [String: Any]) -> String? {
        if let services = plist["NSServices"] as? [[String: Any]],
           let item = services.first?["NSMenuItem"] as? [String: Any],
           let text = item["default"] as? String, !text.trimmingCharacters(in: .whitespaces).isEmpty {
            return text.trimmingCharacters(in: .whitespaces)
        }
        for key in ["CFBundleDisplayName", "CFBundleName"] {
            if let text = plist[key] as? String, !text.trimmingCharacters(in: .whitespaces).isEmpty {
                return text.trimmingCharacters(in: .whitespaces)
            }
        }
        return nil
    }

    public static var backups: String { Paths.backups + "/Right-Click Menus" }
    public static var userServices: String { Paths.home + "/Library/Services" }

    /// Runs pluginkit (or a stand-in for tests): arguments in, (worked, output) out.
    public typealias Runner = @Sendable ([String]) -> (Bool, String)
    public static let pluginkit: Runner = { args in
        let r = Run.program("/usr/bin/pluginkit", args, timeout: 30)
        return (r.code == 0, r.output)
    }

    static let bundleID = try! NSRegularExpression(pattern: #"^[A-Za-z0-9][A-Za-z0-9.\-]{0,200}$"#)

    static func validID(_ id: String) -> Bool {
        bundleID.firstMatch(in: id, range: NSRange(id.startIndex..., in: id)) != nil
    }

    /// Parses `pluginkit -m -A -v -p com.apple.FinderSync`: lines like "+    com.example.sync(1.2)\tUUID\tdate\t/path/Ext.appex".
    /// "+" or a blank is on (blank: no choice made), "-" is off (ignored), "=" or "!" is a choice pluginkit doesn't let us change.
    public static func parseExtensions(_ text: String, named: (String) -> String? = { _ in nil }) -> [Entry] {
        var found: [Entry] = []
        for raw in text.split(separator: "\n") {
            let line = String(raw)
            guard let first = line.first else { continue }
            let mark: Character = ["+", "-", "=", "!"].contains(first) ? first : " "
            let rest = line.dropFirst(mark == " " ? 0 : 1).trimmingCharacters(in: .whitespaces)
            let fields = rest.split(separator: "\t").map { $0.trimmingCharacters(in: .whitespaces) }
            guard let head = fields.first, !head.isEmpty else { continue }
            let id = head.split(separator: "(").first.map(String.init)?.trimmingCharacters(in: .whitespaces) ?? head
            guard validID(id) else { continue }
            let path = fields.last { $0.hasPrefix("/") } ?? ""
            let app = path.components(separatedBy: "/").first { $0.hasSuffix(".app") }.map { ($0 as NSString).deletingPathExtension } ?? ""
            let appex = ((path as NSString).lastPathComponent as NSString).deletingPathExtension
            let guess = app.isEmpty ? (appex.isEmpty ? id : appex) : (appex.isEmpty || appex == app ? app : "\(app): \(appex)")
            // The extension's own name from its Info.plist, as Finder and System Settings show it.
            let real = path.isEmpty ? nil : named(path)
            let name = real.map { r in app.isEmpty || r == app ? r : "\(app): \(r)" } ?? guess
            let apple = id.hasPrefix("com.apple.")
            found.append(Entry(id: "ext:" + id, name: name, kind: .extensionItem, key: id, from: apple ? "Apple" : (app.isEmpty ? "App" : app),
                               on: mark != "-", canChange: !apple && (mark == "+" || mark == "-" || mark == " ")))
        }
        return found
    }

    public static func extensions(run: Runner = pluginkit) -> [Entry] {
        let (ok, out) = run(["-m", "-A", "-v", "-p", "com.apple.FinderSync"])
        return ok ? parseExtensions(out, named: bundleName) : []
    }

    /// Quick Actions and Services: yours in ~/Library/Services (on), the ones turned off here (off), and everyone's in
    /// /Library/Services (listed only).
    public static func services(home: String = Paths.home, backupsFolder: String = RightClickMenu.backups) -> [Entry] {
        let fm = FileManager.default
        var found: [Entry] = []
        func add(_ folder: String, from: String, on: Bool, canChange: Bool, original: (String) -> String) {
            for name in ((try? fm.contentsOfDirectory(atPath: folder)) ?? []).sorted() where name.hasSuffix(".workflow") || name.hasSuffix(".service") {
                let path = original(name)
                // The name the menu shows is the workflow's NSMenuItem; the file name is the fallback.
                let shown = bundleName(folder + "/" + name) ?? (name as NSString).deletingPathExtension
                found.append(Entry(id: "svc:" + path, name: shown, kind: .service, key: path,
                                   from: from, on: on, canChange: canChange))
            }
        }
        let mine = home + "/Library/Services"
        add(mine, from: "You", on: true, canChange: true) { mine + "/" + $0 }
        add(backupsFolder + "/Services", from: "You", on: false, canChange: true) { mine + "/" + $0 }
        add("/Library/Services", from: "Everyone", on: true, canChange: false) { "/Library/Services/" + $0 }
        return found
    }

    public static func scan(run: Runner = pluginkit) -> [Entry] {
        (extensions(run: run) + services()).sorted {
            $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending
        }
    }

    /// Turns one entry on or off. Returns a problem or "".
    public static func set(_ e: Entry, on: Bool, run: Runner = pluginkit, home: String = Paths.home,
                           backupsFolder: String = RightClickMenu.backups) -> String {
        guard e.canChange else { return "\(e.name): this one isn't changed here" }
        switch e.kind {
        case .extensionItem:
            guard validID(e.key) else { return "\(e.name): its name has characters Kodiak Cleaner won't pass on" }
            let (ok, out) = run(["-e", on ? "use" : "ignore", "-i", e.key])
            return ok ? "" : "\(e.name): \(out.isEmpty ? "pluginkit refused" : out)"
        case .service:
            let mine = home + "/Library/Services"
            let name = (e.key as NSString).lastPathComponent
            guard (e.key as NSString).deletingLastPathComponent == mine, !name.isEmpty, !name.contains("/") else {
                return "\(e.name): only your own Quick Actions are changed"
            }
            let parked = backupsFolder + "/Services/" + name
            let (from, to) = on ? (parked, e.key) : (e.key, parked)
            let fm = FileManager.default
            guard !fm.fileExists(atPath: to) else { return "\(e.name): \(to) is there already" }
            do {
                try fm.createDirectory(atPath: (to as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
                try fm.moveItem(atPath: from, toPath: to)
                return ""
            } catch {
                return "\(e.name): \(error.localizedDescription)"
            }
        }
    }

    /// Turns several on or off. Returns problems.
    public static func set(_ entries: [Entry], on: Bool, run: Runner = pluginkit) -> [String] {
        entries.filter { $0.on != on }.map { set($0, on: on, run: run) }.filter { !$0.isEmpty }
    }
}
