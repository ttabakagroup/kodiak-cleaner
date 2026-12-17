import Foundation
import XCTest
@testable import KodiakCore

/// File Shredder, Network Repair, Crash and Wake History, Move to a New PC, Cleaning Reports and Boot Timer (as Windows 0.9.76).
final class DecemberToolsTests: XCTestCase {
    func temp() -> String {
        let dir = NSTemporaryDirectory() + "kodiak-dec-" + UUID().uuidString
        try? FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
        addTeardownBlock { try? FileManager.default.removeItem(atPath: dir) }
        return dir
    }

    // MARK: File Shredder

    func testShredderLevels() {
        XCTAssertEqual(FileShredder.passes("1").count, 1)
        XCTAssertEqual(FileShredder.passes("3").count, 3)
        XCTAssertEqual(FileShredder.passes("7").count, 7)
        XCTAssertEqual(FileShredder.normalizeLevel("9"), "1")
    }

    func testShredderRefusals() {
        let keep = FileShredder.keepFolders(home: "/Users/ted")
        let own = ["/Applications/Kodiak Cleaner.app", "/Users/ted/Library/Application Support/Kodiak Cleaner"]
        XCTAssertTrue(FileShredder.refusal("relative.txt", keep: keep, own: own).contains("full path"))
        XCTAssertTrue(FileShredder.refusal("/", keep: keep, own: own).contains("Drive Wiper"))
        XCTAssertTrue(FileShredder.refusal("/Users/ted", keep: keep, own: own).contains("only the files inside"))
        XCTAssertTrue(FileShredder.refusal("/Users/ted/Documents", keep: keep, own: own).contains("only the files inside"))
        XCTAssertTrue(FileShredder.refusal("/System/Library/x", keep: keep, own: own).contains("macOS"))
        XCTAssertTrue(FileShredder.refusal("/Users/ted/Library/Application Support/Kodiak Cleaner/a.ini", keep: keep, own: own).contains("own files"))
        XCTAssertTrue(FileShredder.refusal("/Volumes/USB", keep: keep, own: own).contains("Drive Wiper"))
        XCTAssertEqual(FileShredder.refusal("/Users/ted/Documents/taxes.pdf", keep: keep, own: own), "")
        XCTAssertEqual(FileShredder.refusal("/Volumes/USB/old.doc", keep: keep, own: own), "")
    }

    func testShredFileOverwritesAndRemoves() throws {
        let dir = temp()
        let file = dir + "/secret.txt"
        FileManager.default.createFile(atPath: file, contents: Data(repeating: 65, count: 300_000))
        try FileManager.default.createDirectory(atPath: dir + "/inner", withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: dir + "/inner/b.txt", contents: Data("b".utf8))
        XCTAssertEqual(FileShredder.filesIn(dir).count, 2)
        XCTAssertEqual(FileShredder.sizeOf(FileShredder.filesIn(dir)), 300_001)
        let r = FileShredder.shredFile(file, level: "3")
        XCTAssertTrue(r.done, r.problem)
        XCTAssertEqual(r.size, 300_000)
        XCTAssertFalse(FileManager.default.fileExists(atPath: file))
        XCTAssertEqual((try FileManager.default.contentsOfDirectory(atPath: dir)).filter { !$0.hasPrefix("inner") && $0 != "inner" }.count, 0)
        _ = FileShredder.shredFile(dir + "/inner/b.txt")
        XCTAssertEqual(FileShredder.removeFolders(dir + "/inner"), 1)
        XCTAssertFalse(FileManager.default.fileExists(atPath: dir + "/inner"))
    }

    func testShredderSummaryAndArgs() {
        XCTAssertEqual(FileShredder.summary([]), "Nothing was shredded.")
        let s = FileShredder.summary([.init(path: "/a", done: true, problem: "", size: 10), .init(path: "/b", done: false, problem: "Locked", size: 5)])
        XCTAssertTrue(s.hasPrefix("Shredded 1 file "))
        XCTAssertTrue(s.contains("1 couldn't be shredded"))
        XCTAssertEqual(FileShredder.parseArgs(["--shred", "a.txt", "/x/b.txt", "--shred=/y/c"], cwd: "/home"), ["/home/a.txt", "/x/b.txt", "/y/c"])
    }

    func testQuickActionRunsTheApp() {
        let files = FileShredder.quickActionFiles(app: "/Applications/Kodiak Cleaner.app")
        XCTAssertTrue(files.keys.contains { $0.hasSuffix("document.wflow") })
        XCTAssertTrue(files.values.joined().contains("--shred"))
    }

    // MARK: Network Repair

    func testNetworkParsers() {
        let order = """
        An asterisk (*) denotes that a network service is disabled.
        (1) Wi-Fi
        (Hardware Port: Wi-Fi, Device: en0)

        (2) Thunderbolt Bridge
        (Hardware Port: Thunderbolt Bridge, Device: bridge0)

        (3) *Old VPN
        (Hardware Port: VPN, Device: utun3)
        """
        let services = NetworkRepair.parseServiceOrder(order)
        XCTAssertEqual(services.map(\.0), ["Wi-Fi", "Thunderbolt Bridge"])
        XCTAssertEqual(services.first?.1, "en0")
        let (addresses, router) = NetworkRepair.parseInfo("DHCP Configuration\nIP address: 192.168.1.20\nSubnet mask: 255.255.255.0\nRouter: 192.168.1.1\nIPv6 IP address: none\n")
        XCTAssertEqual(addresses, ["192.168.1.20"])
        XCTAssertEqual(router, "192.168.1.1")
        XCTAssertEqual(NetworkRepair.parseDNS("resolver #1\n  nameserver[0] : 1.1.1.1\n  nameserver[1] : 8.8.8.8\nresolver #2\n  nameserver[0] : 1.1.1.1\n"), ["1.1.1.1", "8.8.8.8"])
    }

    func testNetworkPlanAndScript() {
        XCTAssertEqual(NetworkRepair.recommended, ["dns", "renew", "restart"])
        XCTAssertEqual(NetworkRepair.plan(["proxy", "dns"]), ["dns", "proxy"])
        let script = NetworkRepair.adminScript(["dns", "renew"], ports: ["en0", "en1; rm -rf /"])
        XCTAssertTrue(script.contains("killall -HUP mDNSResponder"))
        XCTAssertTrue(script.contains("ipconfig set 'en0' DHCP"))
        XCTAssertFalse(script.contains("rm -rf"))
        XCTAssertEqual(NetworkRepair.adminScript(["proxy"], ports: ["en0"]), "")
    }

    // MARK: Crash and Wake History

    func testCrashReports() {
        let now = Date()
        let panic = CrashHistory.report(name: "Kernel-2026-12-14-101010.panic", modified: now)
        XCTAssertEqual(panic?.what, CrashHistory.crash)
        let app = CrashHistory.report(name: "Safari-2026-12-14-101010.ips", modified: now)
        XCTAssertEqual(app?.what, CrashHistory.program)
        XCTAssertTrue(app?.cause.contains("Safari") ?? false)
        XCTAssertNil(CrashHistory.report(name: "JetsamEvent-2026-12-14-101010.ips", modified: now))
        XCTAssertNil(CrashHistory.report(name: "notes.txt", modified: now))
    }

    func testShutdownAndPmset() {
        let log = "2026-12-14 08:00:00.123456-0800 0x1 Default 0x0 0 0 kernel: Previous shutdown cause: -128\n2026-12-13 08:00:00.123456-0800 0x1 Default 0x0 0 0 kernel: Previous shutdown cause: 5\n"
        let events = CrashHistory.parseShutdownCauses(log)
        XCTAssertEqual(events.count, 1)
        XCTAssertEqual(events.first?.what, CrashHistory.shutdown)
        let pm = """
        2026-12-14 23:10:01 -0800 Sleep               	Entering Sleep state due to 'Idle Sleep':TCPKeepAlive=active Using AC (Charge:100%) 2 secs
        2026-12-15 07:01:02 -0800 Wake                	DarkWake to FullWake from Deep Idle [CDNVA] : due to EC.LidOpen/Lid Open Using BATT
        2026-12-15 07:01:03 -0800 Wake Requests       	[*process=mDNSResponder request=Maintenance]
        """
        let p = CrashHistory.parsePmset(pm)
        XCTAssertEqual(p.map(\.what), [CrashHistory.sleep, CrashHistory.wake])
        XCTAssertTrue(p[0].cause.contains("Idle Sleep"))
        XCTAssertTrue(p[1].cause.contains("opening the lid"))
    }

    func testAssertionsAndSchedule() {
        let text = """
        Listed by owning process:
           pid 312(caffeinate): [0x0001] 00:10:00 PreventUserIdleSystemSleep named: "caffeinate command-line tool"
           pid 99(Music): [0x0002] 00:01:00 PreventUserIdleDisplaySleep named: "Playing video"
        """
        let a = CrashHistory.parseAssertions(text)
        XCTAssertEqual(a.map(\.who), ["caffeinate", "Music"])
        XCTAssertEqual(a.map(\.keeps), ["Awake", "Screen On"])
        XCTAssertEqual(a.first?.why, "caffeinate command-line tool")
        XCTAssertEqual(CrashHistory.parseSchedule("Scheduled power events:\n [0]  wake at 12/16/2026 06:00:00 by 'com.apple.alarm'\n"), ["wake at 12/16/2026 06:00:00 by 'com.apple.alarm'"])
    }

    // MARK: Move to a New PC

    func testWifiProfileRoundTrip() {
        let n = MoveKit.Wifi(name: "Home & <Garage>", security: "WPA2", password: "p@ss")
        let back = MoveKit.readProfile(MoveKit.profileXML(n))
        XCTAssertEqual(back, n)
        let noPass = MoveKit.readProfile(MoveKit.profileXML(.init(name: "Cafe", security: "Open")))
        XCTAssertEqual(noPass?.security, "Open")
        XCTAssertEqual(noPass?.passwordText, "Not Saved")
    }

    func testKitFilesReadBack() throws {
        let dir = temp()
        let programs = [MoveKit.Program(name: "=Evil, \"Quoted\"", publisher: "Maker", version: "1.0")]
        let wifi = [MoveKit.Wifi(name: "Home", security: "WPA2"), MoveKit.Wifi(name: "home", security: "Open")]
        for (path, text) in MoveKit.files(computer: "Ted's Mac", made: "2026-12-15T10:00:00", system: "macOS 26", wifi: wifi, programs: programs) {
            let full = dir + "/" + path
            try FileManager.default.createDirectory(atPath: (full as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
            try text.write(toFile: full, atomically: true, encoding: .utf8)
        }
        let kit = try XCTUnwrap(MoveKit.read(folder: dir))
        XCTAssertEqual(kit.computer, "Ted's Mac")
        XCTAssertEqual(kit.system, "macOS 26")
        XCTAssertEqual(kit.wifi.count, 2)
        XCTAssertEqual(kit.programs, programs)
        XCTAssertNil(MoveKit.read(folder: dir + "/nothing"))
        XCTAssertTrue(MoveKit.defaultFileName("Ted/Mac").hasPrefix("Move to a New PC - TedMac - "))
    }

    func testAddScriptSkipsWhatItCant() {
        let nets = [MoveKit.Wifi(name: "Home's", security: "WPA2", password: "pw"), MoveKit.Wifi(name: "Cafe", security: "Open"),
                    MoveKit.Wifi(name: "Office", security: "Work or School"), MoveKit.Wifi(name: "Neighbour", security: "WPA2")]
        let script = MoveKit.addScript(nets, port: "en0")
        XCTAssertTrue(script.contains("'Home'\\''s'"))
        XCTAssertTrue(script.contains("'Cafe' '0' 'OPEN'"))
        XCTAssertFalse(script.contains("Office"))
        XCTAssertFalse(script.contains("Neighbour"))
        XCTAssertNotNil(MoveKit.skipReason(nets[2]))
        XCTAssertNotNil(MoveKit.skipReason(nets[3]))
        XCTAssertNil(MoveKit.skipReason(nets[0]))
        XCTAssertEqual(MoveKit.parsePreferred("Preferred networks on en0:\n\tHome\n\tCafe\n"), ["Home", "Cafe"])
    }

    // MARK: Move to a New PC: record, Kodiak Cleaner data, Save Kits To (Ted 2026-12-17)

    func testRecordStartsWithChecklistAndHidesPasswords() {
        var r = PcRecord.Input()
        r.computer = "Ted's Mac"; r.system = "macOS 26"
        r.folders = [PcRecord.Folder(name: "Documents", path: "/Users/ted/Documents", bytes: 6_000_000_000, files: 12)]
        r.programs = [MoveKit.Program(name: "Zed", publisher: "Zed", version: "1"), MoveKit.Program(name: "Arc", publisher: "", version: "")]
        r.wifi = [MoveKit.Wifi(name: "Home", security: "WPA2", password: "secret-pw")]
        r.kodiakSettings = true
        r.kodiakBackups = [(kind: "Hosts File", files: 2)]
        r.missing = ["Printers"]
        let facts = PcRecord.facts(r)
        XCTAssertEqual(facts.first?.group, PcRecord.startHere)
        XCTAssertEqual(facts.map(\.group).reduce(into: [String]()) { if $0.last != $1 { $0.append($1) } }, PcRecord.groups)
        XCTAssertTrue(facts.contains { $0.name == "5. Kodiak Cleaner" })
        XCTAssertTrue(facts.contains { $0.name == "Couldn't Be Read" && $0.value.hasPrefix("Printers") })
        XCTAssertEqual(facts.filter { $0.group == PcRecord.programs }.map(\.name), ["Arc", "Zed"])
        XCTAssertEqual(facts.first { $0.group == PcRecord.printers }?.name, "None")
        let html = PcRecord.toHtml(facts, heading: PcRecord.title(r.computer), made: r.made)
        let text = PcRecord.toText(facts, heading: PcRecord.title(r.computer), made: r.made)
        XCTAssertFalse(html.contains("secret-pw"))
        XCTAssertFalse(text.contains("secret-pw"))
        XCTAssertTrue(html.contains("Everything on Ted&#x27;s Mac"))
        XCTAssertFalse(html.contains("<script"))
    }

    func testKodiakDataRoundTrip() throws {
        let old = temp(), kit = temp(), new = temp()
        try FileManager.default.createDirectory(atPath: old + "/Backups/Hosts File", withIntermediateDirectories: true)
        try FileManager.default.createDirectory(atPath: old + "/Backups/Big Cleanings", withIntermediateDirectories: true)
        try "hosts".write(toFile: old + "/Backups/Hosts File/hosts-1.txt", atomically: true, encoding: .utf8)
        try "big".write(toFile: old + "/Backups/Big Cleanings/a.zip", atomically: true, encoding: .utf8)
        try "{\"scheme\": \"honey\"}".write(toFile: old + "/Settings.json", atomically: true, encoding: .utf8)
        try "<MoveToNewPc><Computer>Old</Computer></MoveToNewPc>".write(toFile: kit + "/" + MoveKit.infoFile, atomically: true, encoding: .utf8)
        let carried = MoveKit.copyKodiakData(to: kit, settingsFile: old + "/Settings.json", backups: old + "/Backups")
        XCTAssertEqual(carried, [MoveKit.Backup(kind: "Hosts File", files: 1)])
        let read = try XCTUnwrap(MoveKit.read(folder: kit))
        XCTAssertTrue(read.hasSettings)
        XCTAssertEqual(read.backupFiles, 1)
        XCTAssertTrue(read.canRestore)
        try FileManager.default.createDirectory(atPath: new + "/Backups/Hosts File", withIntermediateDirectories: true)
        var result = MoveKit.restoreBackups(fromFolder: kit, to: new + "/Backups")
        XCTAssertEqual(result.copied, 1)
        result = MoveKit.restoreBackups(fromFolder: kit, to: new + "/Backups")
        XCTAssertEqual(result.kept, 1)
        let settings = try XCTUnwrap(MoveKit.extractSettings(fromFolder: kit, to: new + "/Settings"))
        XCTAssertTrue(settings.hasSuffix("From the Kit.json"))
        XCTAssertNil(MoveKit.backupEntry("Kodiak Cleaner/Backups/Hosts File/../../x"))
        XCTAssertNil(MoveKit.backupEntry("Kodiak Cleaner/Backups/Big Cleanings/a.zip"))
        XCTAssertEqual(MoveKit.backupEntry("Kodiak Cleaner/Backups/hosts file/a.txt")?.kind, "Hosts File")
    }

    func testSaveKitsToKeepsNewestOfThisMacOnly() throws {
        let dir = temp()
        let first = MoveKit.freePath(dir, computer: "Mac")
        XCTAssertTrue(FileManager.default.createFile(atPath: first, contents: Data()))
        let second = MoveKit.freePath(dir, computer: "Mac")
        XCTAssertNotEqual(first, second)
        XCTAssertTrue(FileManager.default.createFile(atPath: second, contents: Data()))
        XCTAssertTrue(FileManager.default.createFile(atPath: dir + "/Move to a New PC - Other - 2026-01-01.zip", contents: Data()))
        try FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -3600)], ofItemAtPath: first)
        XCTAssertEqual(MoveKit.oldKits(dir, computer: "Mac", keep: 1), [first])
        XCTAssertEqual(MoveKit.oldKits(dir, computer: "Mac", keep: 3), [])
        XCTAssertNil(MoveKit.calendar("off"))
        XCTAssertEqual(MoveKit.calendar("biweekly")?.count, 2)
        XCTAssertEqual(MoveKit.every.map(\.1), ["Off", "Every Week", "Every 2 Weeks", "Every Month"])
    }

    // MARK: Cleaning Reports

    func testCleaningReportRows() {
        let mb: Int64 = 1024 * 1024
        let recs = (1...4).map { BigCleaning.Record(started: String(format: "2026-12-%02dT10:00:00", $0), bytes: 10 * mb,
                                                     items: [BigCleaning.Item(group: "Safari", name: "Cache", bytes: 10 * mb)]) }
            + [BigCleaning.Record(started: "2026-12-05T10:00:00", bytes: 2048 * mb, items: [BigCleaning.Item(group: "Safari", name: "Cache", bytes: 2000 * mb),
                                                                                           BigCleaning.Item(group: "System", name: "Logs", bytes: 48 * mb, result: "In Use")], source: "Scheduled Cleaning")]
        let rows = CleaningReports.rows(recs)
        XCTAssertEqual(rows.first?.record.started, "2026-12-05T10:00:00")
        XCTAssertTrue(rows.first?.muchMore ?? false)
        XCTAssertEqual(CleaningReports.resultText(rows[0].record), "Finished With Problems")
        XCTAssertEqual(CleaningReports.sourceText(rows[0].record), "Scheduled Cleaning")
        XCTAssertEqual(CleaningReports.sourceText(recs[0]), "Cleaner Page")
        let (earlier, changes) = CleaningReports.compare(recs, recs[4])
        XCTAssertEqual(earlier?.started, "2026-12-04T10:00:00")
        XCTAssertEqual(changes.map(\.name), ["Cache", "Logs"])
        XCTAssertTrue(CleaningReports.changeText(10, 20).hasPrefix("+"))
        XCTAssertTrue(CleaningReports.summary(recs).hasPrefix("5 cleanings"))
    }

    // MARK: Boot Timer

    func testBootTimer() throws {
        let boot = Date(timeIntervalSince1970: 1_800_000_000)
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "EEE MMM d HH:mm:ss yyyy"
        func line(_ uid: Int, _ after: Double, _ path: String) -> String { "\(uid) \(f.string(from: boot.addingTimeInterval(after))) \(path)" }
        let ps = [line(0, 12, "/System/Library/CoreServices/loginwindow.app/Contents/MacOS/loginwindow"), line(501, 30, "/System/Library/CoreServices/Dock.app/Contents/MacOS/Dock"),
                  line(501, 35, "/Applications/Some App.app/Contents/MacOS/Some App"), line(501, 900, "/usr/bin/late")].joined(separator: "\n")
        let processes = BootTimer.parsePs(ps)
        XCTAssertEqual(processes.count, 4)
        XCTAssertEqual(processes[2].2, "Some App")
        let t = BootTimer.times(boot: boot, processes: processes)
        XCTAssertEqual(t.loginWindow ?? 0, 12, accuracy: 1)
        XCTAssertEqual(t.desktop ?? 0, 30, accuracy: 1)
        let started = BootTimer.startedWith(boot: boot, processes: processes, myUID: 501)
        XCTAssertEqual(started.map(\.name), ["loginwindow", "Dock", "Some App"])
        XCTAssertEqual(started.map(\.yours), [false, true, true])
        XCTAssertEqual(BootTimer.secondsText(12.34), "12.3 s")
        XCTAssertEqual(BootTimer.secondsText(75), "1 min 15 s")

        let file = temp() + "/Boot Timer.json"
        for i in 0..<3 { BootTimer.remember(.init(boot: boot.addingTimeInterval(Double(i) * 86400), loginWindow: 12, desktop: 30), path: file) }
        BootTimer.remember(.init(boot: boot.addingTimeInterval(2 * 86400), loginWindow: 12, desktop: 30), path: file)   // same start again
        XCTAssertEqual(BootTimer.loadHistory(file).count, 3)
        let slow = BootTimer.remember(.init(boot: boot.addingTimeInterval(3 * 86400), loginWindow: 40, desktop: 60), path: file)
        XCTAssertTrue(BootTimer.trend(slow).contains("slower"))
        XCTAssertEqual(BootTimer.trend(Array(slow.dropFirst())), "The last start took about as long as usual.")
    }
}

/// Network Test (Ted, 2026-12-15, as Windows NetworkTestTests and Linux test_network_test): fake probes, no network.
final class NetworkTestTests: XCTestCase {
    let wifi = NetworkRepair.Adapter(service: "Wi-Fi", port: "en0", kind: "Wi-Fi", status: "Connected", addresses: ["192.168.1.20"], router: "192.168.1.1", dns: ["192.168.1.1"])
    let off = NetworkRepair.Adapter(service: "Ethernet", port: "en1", kind: "Ethernet", status: "Not Connected", addresses: [], router: "", dns: [])

    func state(_ list: [NetworkTest.Check], _ key: String) -> NetworkTest.State? { list.first { $0.key == key }?.state }

    func testWorkingNetworkPassesEveryCheckInOrder() {
        let list = NetworkTest.run([wifi, off], ping: { _ in 5 }, lookup: { _ in ["17.253.1.1"] }, proxy: "")
        XCTAssertEqual(list.map(\.key), NetworkTest.checks.map(\.key))
        XCTAssertTrue(list.allSatisfy { $0.state == .passed })
        XCTAssertEqual(NetworkTest.verdict(list), "The network works: every check passed.")
    }

    func testNoAdapterFailsFirstAndSkipsTheRest() {
        let list = NetworkTest.run([off], ping: { _ in 5 }, lookup: { _ in ["1.2.3.4"] }, proxy: "")
        XCTAssertEqual(list[0].state, .failed)
        XCTAssertTrue(list.dropFirst().allSatisfy { $0.state == .skipped })
    }

    func testSelfAssignedAddressFails() {
        var bad = wifi; bad.addresses = ["169.254.3.4"]; bad.router = ""
        let list = NetworkTest.run([bad], ping: { _ in 5 }, lookup: { _ in ["1.2.3.4"] }, proxy: "")
        XCTAssertEqual(state(list, "address"), .failed)
        XCTAssertEqual(state(list, "router"), .failed)
    }

    func testBlockedPingsWithNamesWorkingIsWorthALook() {
        let list = NetworkTest.run([wifi], ping: { $0 == "192.168.1.1" ? 3 : nil }, lookup: { _ in ["1.2.3.4"] }, proxy: "")
        XCTAssertEqual(state(list, "internet"), .warning)
        XCTAssertTrue(NetworkTest.allPassed(list))
        XCTAssertEqual(list.first { $0.key == "internet" }?.stateText, "Worth a Look")
    }

    func testCompareAndAfterRepair() {
        let before = NetworkTest.run([wifi], ping: { _ in nil }, lookup: { _ in [] }, proxy: "")
        let after = NetworkTest.run([wifi], ping: { _ in 5 }, lookup: { _ in ["1.2.3.4"] }, proxy: "")
        XCTAssertEqual(NetworkTest.compare(before, after), "Fixed: Router Answers, Website Names Work, Internet Reachable.")
        XCTAssertTrue(NetworkTest.afterRepair(before, after).hasSuffix("The test passes now."))
        XCTAssertTrue(NetworkTest.verdict(before).hasPrefix("The router isn't giving"))
    }

    func testParsers() {
        XCTAssertEqual(NetworkTest.parsePingTime("64 bytes from 1.1.1.1: icmp_seq=0 ttl=57 time=12.4 ms"), 12)
        XCTAssertEqual(NetworkTest.parseProxy("<dictionary> {\n  HTTPEnable : 1\n  HTTPPort : 8080\n  HTTPProxy : proxy.example\n}"), "proxy.example:8080")
        XCTAssertEqual(NetworkTest.parseProxy("<dictionary> {\n  HTTPEnable : 0\n}"), "")
        XCTAssertEqual(NetworkTest.checks.map(\.title), ["Connected to a Network", "Address from the Router", "Router Answers", "DNS Server Answers", "Website Names Work", "Internet Reachable", "No Proxy in the Way"])
    }
}

/// Tool reports (Ted, 2026-12-15, as Windows ToolReportTests and Linux test_tool_report).
final class ToolReportTests: XCTestCase {
    func testSavesDatedReportAndPrunesOldOnes() throws {
        let base = NSTemporaryDirectory() + "kc-reports-" + UUID().uuidString
        defer { try? FileManager.default.removeItem(atPath: base) }
        let folder = ToolReport.folder("Network Repair", base: base)
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: folder + "/2026-01-01 10-00-00 Network Test.txt", contents: Data())
        FileManager.default.createFile(atPath: folder + "/notes.txt", contents: Data())
        var parts = DateComponents(); parts.year = 2026; parts.month = 12; parts.day = 15; parts.hour = 21; parts.minute = 5; parts.second = 9
        let when = Calendar.current.date(from: parts)!
        let path = try XCTUnwrap(ToolReport.save("Network Repair", "Repair the Network", ["Result: fixed"], when: when, base: base))
        XCTAssertEqual((path as NSString).lastPathComponent, "2026-12-15 21-05-09 Repair the Network.txt")
        let text = try String(contentsOfFile: path, encoding: .utf8)
        XCTAssertTrue(text.hasPrefix("Network Repair: Repair the Network\n"))
        XCTAssertFalse(FileManager.default.fileExists(atPath: folder + "/2026-01-01 10-00-00 Network Test.txt"))
        XCTAssertTrue(FileManager.default.fileExists(atPath: folder + "/notes.txt"))
    }

    func testFileNamesAreSafeAndLinesRead() {
        var parts = DateComponents(); parts.year = 2026; parts.month = 12; parts.day = 15; parts.hour = 9
        let when = Calendar.current.date(from: parts)!
        XCTAssertEqual(ToolReport.fileName("Clean AMD/NVIDIA: Drivers?", when), "2026-12-15 09-00-00 Clean AMD NVIDIA Drivers.txt")
        XCTAssertEqual(ToolReport.fileName("::", when), "2026-12-15 09-00-00 Report.txt")
        let wifi = NetworkRepair.Adapter(service: "Wi-Fi", port: "en0", kind: "Wi-Fi", status: "Connected", addresses: ["192.168.1.20"], router: "192.168.1.1", dns: ["192.168.1.1"])
        let checks = NetworkTest.run([wifi], ping: { _ in 4 }, lookup: { _ in ["1.2.3.4"] }, proxy: "")
        XCTAssertEqual(NetworkTest.reportLines("Network Test", checks)[1], "The network works: every check passed.")
        XCTAssertTrue(NetworkTest.adapterLines([wifi]).contains { $0.contains("router 192.168.1.1") })
        XCTAssertEqual(CrashHistory.reportLines("Nothing.", events: [], awake: [], timers: [])[2], "Crashes and Shutdowns")
    }

    /// Ted 2026-12-16: File Shredder, Privacy Switches and Mass Rename save reports too. The shredder never names what it shredded.
    func testShredderPrivacyAndRenameReports() {
        let results = [FileShredder.Result(path: "/Users/a/secret.txt", done: true, problem: "", size: 10),
                       FileShredder.Result(path: "/Users/a/locked.txt", done: false, problem: "In use", size: 5)]
        let shred = FileShredder.reportLines(level: "1", results, stopped: true)
        XCTAssertTrue(shred[0].hasPrefix("Result: Stopped. Shredded 1 file"))
        XCTAssertEqual(shred[1], "Passes: 1 Pass of Random Data (Recommended)")
        XCTAssertFalse(shred.joined(separator: "\n").contains("secret"))
        XCTAssertTrue(shred.contains("  /Users/a/locked.txt: In use"))

        var outcome = MassRename.Outcome()
        outcome.done = [MassRename.Move(from: "/p/a.jpg", to: "/p/Trip 001.jpg")]
        outcome.failed = [(path: "/p/b.jpg", reason: "Name taken")]
        let rename = MassRename.reportLines(outcome, pattern: "Trip {num:3}")
        XCTAssertEqual(Array(rename.prefix(3)), ["Pattern: Trip {num:3}", "Changed: 1", "Couldn't Be Changed: 1"])
        XCTAssertTrue(rename.contains("  a.jpg  ->  Trip 001.jpg"))
        XCTAssertTrue(rename.contains("  /p/b.jpg: Name taken"))
        XCTAssertFalse(MassRename.reportLines(outcome, pattern: nil).contains { $0.hasPrefix("Pattern") })

        let privacy = PrivacySwitches.reportLines(changed: [(title: "Usage", on: true)], refused: [],
                                                   now: [(title: "Usage", on: true), (title: "Ads", on: false)])
        XCTAssertEqual(Array(privacy.prefix(2)), ["Changed:", "  Usage: On (private)"])
        let every = Array(privacy.drop { !$0.hasPrefix("Every Switch Now") })
        XCTAssertEqual(every, ["Every Switch Now (1 of 2 on):", "  Ads: Off (macOS's default)", "  Usage: On (private)"])
    }

    /// Keep Reports and Logs For (Ted 2026-12-16, as Windows ReportRetention and Linux core/report_retention.py).
    func testReportRetention() throws {
        XCTAssertEqual(ReportRetention.choices, [7, 14, 30, 60, 90])
        XCTAssertEqual(ReportRetention.normalize(45), 90)
        XCTAssertEqual(ReportRetention.label(14), "14 Days")
        XCTAssertEqual(AppSettings().keepReportsDays, 90)
        let base = NSTemporaryDirectory() + "kc-retention-" + UUID().uuidString
        defer { try? FileManager.default.removeItem(atPath: base) }
        let folder = base + "/Reports/Mass Rename"
        try FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
        for name in ["2026-12-01 09-00-00 Rename Files.txt", "2026-12-10 09-00-00 Rename Files.txt", "notes.txt"] {
            FileManager.default.createFile(atPath: folder + "/" + name, contents: Data())
        }
        var parts = DateComponents(); parts.year = 2026; parts.month = 12; parts.day = 16; parts.hour = 12
        let now = Calendar.current.date(from: parts)!
        let records = base + "/Cleaning Records/records.jsonl"
        BigCleaning.add([], when: now.addingTimeInterval(-15 * 86400), path: records)
        BigCleaning.add([], when: now.addingTimeInterval(-2 * 86400), path: records)
        XCTAssertEqual(ReportRetention.pruneAll(now: now, days: 14, base: base), 2)
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: folder).sorted(), ["2026-12-10 09-00-00 Rename Files.txt", "notes.txt"])
        XCTAssertEqual(BigCleaning.load(records).count, 1)
    }
}
