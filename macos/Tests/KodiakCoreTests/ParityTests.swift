import XCTest
#if canImport(SQLite3)
import SQLite3
#endif
@testable import KodiakCore

/// Tool headings and Find a Tool, Favorites, Low Space Alert, Battery Health, Check My PC, Undo Center and Clean Everything
/// (Ted, 2026-12-06: the same rules as the Windows edition's 0.9.42 and 0.9.43).
final class ParityTests: XCTestCase {
    func testHeadingsAToZAndFind() {
        XCTAssertEqual(ToolGroups.order, ToolGroups.order.sorted())
        XCTAssertTrue(ToolGroups.matches(key: "duplicates", title: "Duplicate Finder", query: "dup"))
        XCTAssertTrue(ToolGroups.matches(key: "triggers", title: "Triggers", query: "slow start"))
        XCTAssertTrue(ToolGroups.matches(key: "wiper", title: "Drive Wiper", query: "SELL"))
        XCTAssertTrue(ToolGroups.matches(key: "wiper", title: "Drive Wiper", query: "  "))
        XCTAssertFalse(ToolGroups.matches(key: "hash", title: "Hash Checker", query: "wipe"))
        let grouped = ToolGroups.grouped(["wiper", "large", "extensions", "disk"])
        XCTAssertEqual(grouped.map(\.group), ["Drives", "Files and Space", "Speed and Startup"])
        XCTAssertEqual(grouped[1].keys, ["large", "disk"])
    }

    func testFavorites() {
        let known: Set<String> = ["cleaner", "triggers", "wiper", "checkup"]
        XCTAssertEqual(SidebarOrder.normalize(nil, known: known), ["cleaner", "triggers"])
        XCTAssertEqual(SidebarOrder.normalize(["wiper", "gone", "wiper"], known: known), ["wiper"])
        let titles = ["cleaner": "Cleaner", "triggers": "Triggers", "wiper": "Drive Wiper", "checkup": "Check My PC"]
        XCTAssertEqual(SidebarOrder.arrangeTools(Array(titles.keys), favorites: ["cleaner"], order: nil, titles: titles),
                       ["checkup", "wiper", "triggers"])
        XCTAssertEqual(SidebarOrder.arrangeTools(Array(titles.keys), favorites: ["cleaner"], order: ["triggers"], titles: titles),
                       ["triggers", "checkup", "wiper"])
        var list = ["a", "b", "c"]
        XCTAssertTrue(SidebarOrder.move(&list, "c", to: 0))
        XCTAssertEqual(list, ["c", "a", "b"])
    }

    func testLowSpace() {
        let gb: Int64 = 1 << 30
        XCTAssertTrue(LowSpace.isLow(total: 500 * gb, free: 5 * gb, limitGB: 10))
        XCTAssertFalse(LowSpace.isLow(total: 500 * gb, free: 15 * gb, limitGB: 10))
        XCTAssertTrue(LowSpace.isLow(total: 30 * gb, free: 5 * gb, limitGB: 10))
        XCTAssertFalse(LowSpace.isLow(total: gb / 2, free: 0, limitGB: 10))
        XCTAssertEqual(LowSpace.normalize(7), 10)
        let drives = [(name: "Macintosh HD", total: 500 * gb, free: 5 * gb)]
        let first = LowSpace.check(drives, warned: [], limitGB: 10)
        XCTAssertEqual(first.warn.count, 1)
        XCTAssertEqual(LowSpace.check(drives, warned: first.warned, limitGB: 10).warn.count, 0)
        XCTAssertEqual(LowSpace.check([(name: "Macintosh HD", total: 500 * gb, free: 50 * gb)], warned: first.warned, limitGB: 10).warned, [])
    }

    func testBatteryParse() {
        let sample = """
        +-o AppleSmartBattery  <class AppleSmartBattery>
            {
              "CurrentCapacity" = 88
              "MaxCapacity" = 100
              "AppleRawMaxCapacity" = 3900
              "DesignCapacity" = 5100
              "CycleCount" = 412
              "IsCharging" = Yes
            }
        """
        let info = Battery.parse(sample)
        XCTAssertEqual(info?.health, 76)
        XCTAssertEqual(info?.cycles, 412)
        XCTAssertEqual(info?.charge, 88)
        XCTAssertEqual(Battery.grade(76), "Worn")
        XCTAssertEqual(Battery.grade(80), "Good")
        XCTAssertEqual(Battery.grade(59), "Replace Soon")
        XCTAssertNil(Battery.parse(""))
        let rows = Dictionary(uniqueKeysWithValues: Battery.rows(info!))
        XCTAssertEqual(rows["Health"], "Worn: holds 76% of its original charge")
        XCTAssertEqual(rows["Charge"], "88% (Charging)")
    }

    func testCheckup() {
        let gb: Int64 = 1 << 30
        XCTAssertEqual(Checkup.freeSpace(name: "Macintosh HD", free: 5 * gb, total: 500 * gb).level, .warning)
        XCTAssertEqual(Checkup.freeSpace(name: "Macintosh HD", free: 20 * gb, total: 500 * gb).level, .notice)
        XCTAssertEqual(Checkup.freeSpace(name: "Macintosh HD", free: 200 * gb, total: 500 * gb).level, .good)
        XCTAssertEqual(Checkup.startup(16).level, .warning)
        XCTAssertEqual(Checkup.startup(1).detail, "1 program starts when you log in.")
        let now = Date()
        XCTAssertEqual(Checkup.lastCleaning(now, now: now).detail, "Last cleaned today.")
        XCTAssertEqual(Checkup.lastCleaning(nil, now: now).level, .notice)
        XCTAssertEqual(Checkup.uptime(100, updatesWaiting: true).level, .warning)
        XCTAssertEqual(Checkup.battery(55).actionPage, "sysinfo")
        let results = [Checkup.trash(bytes: 0, items: 0), Checkup.startup(20), Checkup.uptime(8 * 86400, updatesWaiting: false)]
        XCTAssertEqual(Checkup.order(results).map(\.title), ["Startup Programs", "Restart", "Trash"])
        XCTAssertEqual(Checkup.summary(results), "1 thing needs attention and 1 suggestion.")
        XCTAssertTrue(Checkup.updatesNeedRestart("* Label: macOS 26.2\n\tTitle: macOS, Action: restart"))
    }

    func testUndoWords() {
        let now = Date()
        XCTAssertEqual(UndoPlaces.describe(count: 0, newest: nil), "Nothing saved yet.")
        XCTAssertEqual(UndoPlaces.describe(count: 1, newest: now, now: now), "1 backup, newest today.")
        XCTAssertEqual(UndoPlaces.describe(count: 3, newest: now.addingTimeInterval(-2 * 86400), now: now, noun: "file"),
                       "3 files, newest 2 days ago.")
    }

    func testCleanEverything() {
        let targets = Cleaner.catalog()
        let recommended = Set(Cleaner.everythingRecommended(targets))
        let left = Cleaner.everythingLeftOut(targets)
        XCTAssertTrue(targets.filter { !$0.warning.isEmpty }.allSatisfy { !recommended.contains($0.id) && left[$0.id] != nil })
        XCTAssertEqual(Cleaner.everythingChosen(targets, saved: ["gone", targets[0].id]), [targets[0].id])
        XCTAssertEqual(Cleaner.everythingChosen(targets, saved: nil), Cleaner.everythingRecommended(targets))
    }

    func testSettingsDefaultsAndLimits() throws {
        let fresh = try JSONDecoder().decode(AppSettings.self, from: Data("{\"textSize\": 500, \"lowSpaceGB\": 7}".utf8))
        XCTAssertEqual(fresh.textSize, 200)
        XCTAssertEqual(fresh.lowSpaceGB, 10)
        XCTAssertTrue(fresh.groupTools)
        XCTAssertNil(fresh.favorites)
    }

    func testDurations() {
        XCTAssertEqual(SystemInfo.friendlyDuration(3 * 86400 + 4 * 3600), "3 days, 4 hours")
        XCTAssertEqual(SystemInfo.friendlyDuration(60), "1 minute")
        XCTAssertEqual(SystemInfo.parseGraphics("Graphics/Displays:\n\n    Apple M2:\n\n      Chipset Model: Apple M2\n"), ["Apple M2"])
    }

    func testCookiesToKeepNames() {
        XCTAssertEqual(CookieKeep.normalize("https://www.Google.com/mail?x=1"), "google.com")
        XCTAssertEqual(CookieKeep.normalize("github.com:443"), "github.com")
        XCTAssertNil(CookieKeep.normalize("localhost"))
        XCTAssertNil(CookieKeep.normalize("bad site.com"))
        XCTAssertEqual(CookieKeep.clean(["b.com", "A.com", "junk", "b.com"]), ["a.com", "b.com"])
        XCTAssertTrue(CookieKeep.keeps(".mail.google.com", ["google.com"]))
        XCTAssertFalse(CookieKeep.keeps("notgoogle.com", ["google.com"]))
        XCTAssertTrue(CookieKeep.isCookieFile("/x/Default/Network/Cookies"))
        XCTAssertFalse(CookieKeep.isCookieFile("/x/Default/Cookies-journal"))
    }

    #if canImport(SQLite3)
    func testCookiesToKeepRemovesOnlyOtherSites() throws {
        let folder = NSTemporaryDirectory() + "kc-cookies-\(UUID().uuidString)"
        try FileManager.default.createDirectory(atPath: folder + "/Network", withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(atPath: folder) }
        let chrome = folder + "/Network/Cookies", fox = folder + "/cookies.sqlite"
        for (path, table, column) in [(chrome, "cookies", "host_key"), (fox, "moz_cookies", "host")] {
            var db: OpaquePointer?
            XCTAssertEqual(sqlite3_open(path, &db), SQLITE_OK)
            sqlite3_exec(db, "CREATE TABLE \(table) (\(column) TEXT, name TEXT); INSERT INTO \(table) VALUES ('.google.com','a'),('mail.google.com','b'),('.ads.net','c');", nil, nil, nil)
            sqlite3_close(db)
        }
        XCTAssertEqual(CookieKeep.counts([chrome, fox], keep: ["google.com"])?.gone, 2)
        XCTAssertEqual(CookieKeep.counts([chrome, fox], keep: ["google.com"], remove: true)?.kept, 4)
        XCTAssertEqual(CookieKeep.counts([chrome, fox], keep: ["google.com"])?.gone, 0)
    }
    #endif
}

/// Service Options (Windows 0.9.54): launchctl state and the fixed Start/Stop/Restart forms.
final class ServiceOptionsTests: XCTestCase {
    func item(_ kind: Trigger.Kind = .userAgent, label: String = "com.example.backup", path: String = "/Users/me/Library/LaunchAgents/com.example.backup.plist") -> Trigger {
        Trigger(id: path, kind: kind, label: label, name: label, path: path, enabled: true)
    }

    func testState() {
        XCTAssertEqual(Triggers.parseServiceState("com.example = {\n\tstate = running\n\tpid = 412\n}", code: 0), .running(pid: 412))
        XCTAssertEqual(Triggers.parseServiceState("com.example = {\n\tstate = not running\n}", code: 0), .loaded)
        XCTAssertEqual(Triggers.parseServiceState("", code: 113), .notLoaded)
    }

    func testArguments() {
        let agent = item()
        let uid = FS.userID
        XCTAssertEqual(Triggers.serviceArguments(agent, verb: "restart"), [["kickstart", "-k", "gui/\(uid)/com.example.backup"]])
        XCTAssertEqual(Triggers.serviceArguments(agent, verb: "stop"), [["bootout", "gui/\(uid)/com.example.backup"]])
        let daemon = item(.daemon, path: "/Library/LaunchDaemons/com.example.backup.plist")
        XCTAssertEqual(Triggers.serviceArguments(daemon, verb: "start"),
                       [["bootstrap", "system", "/Library/LaunchDaemons/com.example.backup.plist"], ["kickstart", "system/com.example.backup"]])
        XCTAssertEqual(Triggers.serviceArguments(agent, verb: "kill"), [])
    }

    func testDaemonsShareOnePromptAndBadOnesRefused() {
        let saved = Triggers.runAsAdmin
        defer { Triggers.runAsAdmin = saved }
        var batches: [[String]] = []
        Triggers.runAsAdmin = { batches.append($0); return (true, "") }
        let errors = Triggers.serviceAction([item(.daemon, label: "a.one", path: "/Library/LaunchDaemons/a.one.plist"),
                                             item(.daemon, label: "b.two", path: "/Library/LaunchDaemons/b.two.plist"),
                                             item(.daemon, label: "c;rm", path: "/Library/LaunchDaemons/c.plist"),
                                             item(.appleDaemon, label: "com.apple.x", path: "/System/x.plist")], verb: "restart")
        XCTAssertEqual(batches, [["/bin/launchctl kickstart -k system/a.one", "/bin/launchctl kickstart -k system/b.two"]])
        XCTAssertEqual(errors.count, 2)
    }
}
