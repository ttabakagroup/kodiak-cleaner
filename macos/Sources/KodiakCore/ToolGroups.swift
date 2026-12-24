import Foundation

/// The sidebar's tool headings and the words Find a Tool matches (Ted, 2026-12-06; the same headings and everyday words as the
/// Windows edition's ToolGroups). With Group the Tools on (the default), the Tools list shows the headings A to Z, each tool under
/// its own; inside a heading the tools keep the Tools order.
public enum ToolGroups {
    public static let backup = "Backup and Moving"
    public static let cleaning = "Cleaning"
    public static let discs = "Discs and Images"
    public static let drives = "Drives"
    public static let files = "Files and Space"
    public static let privacy = "Privacy and Security"
    public static let programs = "Programs and Apps"
    public static let repair = "Repair and History"
    public static let speed = "Speed and Startup"

    /// Headings A to Z, as the sidebar shows them.
    public static let order = [backup, cleaning, discs, drives, files, privacy, programs, repair, speed]

    /// Page key to heading (the same headings as Windows since the 2026-12-15 audit).
    public static let byKey: [String: String] = [
        "movepc": backup,
        "checkup": cleaning, "cleaner": cleaning, "schedule": cleaning,
        "archives": discs, "burner": discs, "usbwriter": discs, "virtualdrives": discs,
        "drivehealth": drives, "wiper": drives, "integrity": drives, "sectors": drives,
        "disk": files, "duplicates": files, "empty": files, "hash": files, "large": files, "rename": files,
        "hosts": privacy, "privacyswitches": privacy, "shredder": privacy,
        "extensions": programs, "fonts": programs, "programs": programs, "programupdates": programs, "rightclick": programs,
        "crashwake": repair, "network": repair, "troubleshoot": repair, "updatehistory": repair,
        "boottimer": speed, "startup": speed, "triggers": speed, "resources": speed, "taskmanager": speed,
    ]

    /// Extra words Find a Tool matches besides the page's own name (what people call the job).
    public static let keywords: [String: String] = [
        "checkup": "check health slow problems status overview scan computer mac pc",
        "cleaner": "junk temp temporary cache browser cookies history space clean",
        "schedule": "schedule timer automatic every day week clean later",
        "triggers": "startup start boot slow login sign-in launch agents daemons login items cron",
        "startup": "startup start login log in launch agents login items programs slow turn off",
        "programs": "programs apps uninstall remove software installed applications",
        "archives": "zip 7z rar tar iso dmg extract compress archive unzip open image",
        "boottimer": "boot slow start startup time how long",
        "extensions": "browser extensions add-ons addons plugins chrome edge firefox brave safari",
        "burner": "burn cd dvd blu-ray disc audio",
        "troubleshoot": "troubleshoot troubleshooter diagnose diagnostics why problem cause sleep wont sleep awake power network drops disconnects wi-fi wifi driver graphics crash restart freeze logs",
        "crashwake": "crash crashed froze freeze kernel panic shutdown restarted sleep wake woke awake insomnia logs why",
        "disk": "space full drive usage what takes treemap size",
        "drivehealth": "drive health smart failing dying replace ssd hard disk nvme wear life self-test bad blocks sectors forecast",
        "wiper": "wipe erase shred secure delete sell give away free space",
        "duplicates": "duplicate copies same identical similar photos pictures",
        "empty": "empty folders",
        "fonts": "fonts typefaces installed remove preview text letters font book",
        "hosts": "hosts file block sites ads redirect domain etc hosts 0.0.0.0",
        "rightclick": "right-click context menu finder extensions quick actions services cluttered",
        "privacyswitches": "privacy private ads siri recent documents dock icloud look up tracking personalized",
        "hash": "hash checksum sha md5 verify download",
        "integrity": "smart repair check health errors first aid verify",
        "large": "large big biggest files space",
        "movepc": "move new computer pc mac migrate transfer wi-fi wifi programs apps list kit",
        "network": "internet network wi-fi wifi dns no connection not working fix repair reset proxy ip address",
        "shredder": "shred shredder secure delete permanently erase file wipe gone forever unrecoverable",
        "rename": "rename bulk batch files names",
        "resources": "cpu processor memory ram disk usage history watch",
        "sectors": "sector hex raw disk bytes",
        "taskmanager": "task manager activity processes end quit force running",
        "programupdates": "update updates upgrade new version outdated homebrew brew app store mas software update programs",
        "updatehistory": "updates software update installed history versions",
        "usbwriter": "usb bootable flash stick iso linux windows install",
        "virtualdrives": "mount iso dmg img virtual drive disk image",
    ]

    /// Shorter sidebar (audit 2026-12-24, as Windows ToolGroups.MoreTools and Linux MORE_TOOLS): the tools most people use now and
    /// then sit under More Tools, folded at first (settings shortSidebar, moreToolsOpen). Find a Tool still searches every tool.
    public static let moreTools: Set<String> = [
        "archives", "boottimer", "burner", "crashwake", "empty", "extensions", "fonts", "hash", "hosts", "integrity", "large",
        "movepc", "network", "rename", "resources", "rightclick", "sectors", "updatehistory", "usbwriter", "virtualdrives",
    ]

    public static func inMore(_ key: String) -> Bool { moreTools.contains(key) }

    /// The heading for a page key ("" when it has none).
    public static func group(for key: String) -> String { byKey[key] ?? "" }

    /// The heading's place in `order` (unknown headings last).
    public static func rank(_ group: String) -> Int { order.firstIndex(of: group) ?? order.count }

    private static func split(_ text: String) -> [String] {
        text.split(whereSeparator: { " -,./".contains($0) }).map { String($0).lowercased() }
    }

    /// True when every word typed starts a word of the page's name, its heading or its keywords (case ignored), so "dup"
    /// finds Duplicate Finder and "slow start" finds Triggers. An empty query matches everything.
    public static func matches(key: String, title: String, query: String) -> Bool {
        let typed = split(query)
        if typed.isEmpty { return true }
        let words = split("\(title) \(keywords[key] ?? "") \(group(for: key))")
        return typed.allSatisfy { q in words.contains { $0.hasPrefix(q) } }
    }

    /// The keys in heading order, keeping the given order inside each heading (Group the Tools on).
    public static func grouped(_ keys: [String]) -> [(group: String, keys: [String])] {
        var result: [(group: String, keys: [String])] = []
        let sorted = keys.enumerated().sorted { a, b in
            let ra = rank(group(for: a.element)), rb = rank(group(for: b.element))
            return ra != rb ? ra < rb : a.offset < b.offset
        }.map(\.element)
        for key in sorted {
            let g = group(for: key)
            if result.last?.group == g { result[result.count - 1].keys.append(key) } else { result.append((g, [key])) }
        }
        return result
    }
}

/// Favorites and the Tools order (the same rules as the Windows edition's SidebarFavorites and the Linux edition's sidebar.py):
/// Favorites are page keys in the order they show; pinned pages leave the Tools list; Tools follow the order set by moving
/// them, or A to Z when none was set.
public enum SidebarOrder {
    public static let defaultFavorites = ["cleaner", "triggers", "programs", "schedule"]

    /// Saved keys made safe: only pages that exist, each once, in the saved order. nil (never saved) gives the default.
    public static func normalize(_ saved: [String]?, known: Set<String>) -> [String] {
        guard let saved else { return defaultFavorites.filter { known.contains($0) } }
        var result: [String] = []
        for key in saved where known.contains(key) && !result.contains(key) { result.append(key) }
        return result
    }

    /// What Favorites shows: the saved order, or A to Z by name.
    public static func arrange(_ favorites: [String], titles: [String: String], aToZ: Bool) -> [String] {
        let shown = favorites.filter { titles[$0] != nil }
        return aToZ ? shown.sorted { titles[$0]!.localizedCaseInsensitiveCompare(titles[$1]!) == .orderedAscending } : shown
    }

    /// Every page not in Favorites, in the order set by moving, or A to Z (pages missing from a saved order go at the end).
    public static func arrangeTools(_ all: [String], favorites: [String], order: [String]?, titles: [String: String]) -> [String] {
        let tools = all.filter { !favorites.contains($0) }
            .sorted { (titles[$0] ?? $0).localizedCaseInsensitiveCompare(titles[$1] ?? $1) == .orderedAscending }
        guard let order else { return tools }
        var listed: [String] = []
        for key in order where tools.contains(key) && !listed.contains(key) { listed.append(key) }
        return listed + tools.filter { !listed.contains($0) }
    }

    /// Moves key to index in list (clamped); false when nothing changed.
    @discardableResult
    public static func move(_ list: inout [String], _ key: String, to index: Int) -> Bool {
        guard let old = list.firstIndex(of: key) else { return false }
        let target = max(0, min(index, list.count - 1))
        if target == old { return false }
        list.remove(at: old)
        list.insert(key, at: target)
        return true
    }
}
