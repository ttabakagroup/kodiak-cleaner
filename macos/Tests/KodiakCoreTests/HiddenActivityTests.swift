import XCTest
@testable import KodiakCore

/// Hidden Activity (Windows 0.9.56): the same cases as Linux's tests/test_hidden_activity.py where the Mac works the same.
final class HiddenActivityTests: XCTestCase {
    let hour = 490_000
    var base = ""

    override func setUp() { base = NSTemporaryDirectory() + "kc-ha-\(UUID().uuidString)" }
    override func tearDown() { try? FileManager.default.removeItem(atPath: base) }

    func P(_ pid: Int32, _ ppid: Int32, _ path: String) -> RunningProcess {
        RunningProcess(pid: pid, ppid: ppid, uid: 501, user: "u", cpu: 0, memory: 0, nice: 0, path: path)
    }

    func testShortRunsSkipFirstSnapshotAndOwnChildren() {
        var runs = HiddenActivity.ShortRuns(own: 1)
        let t = Double(hour) * 3600 + 10
        let cron = P(50, 2, "/usr/sbin/cron")
        runs.add([cron, P(40, 50, "/opt/old")], now: t)          // running before watching: skipped
        runs.add([cron, P(60, 50, "/opt/backup")], now: t + 5)
        runs.add([cron], now: t + 10)
        runs.add([cron, P(80, 1, "/opt/child")], now: t + 15)
        runs.add([cron], now: t + 20)
        let rows = runs.takeAll()
        XCTAssertEqual(rows.map { $0.program }, ["/opt/backup"])
        XCTAssertEqual(rows[0].parent, "/usr/sbin/cron")
    }

    func testRunsFilesAndPatterns() {
        var rows: [HiddenActivity.RunRow] = []
        for day in 0..<3 { for h in [1, 9] { rows.append(.init(hour: hour + day * 24 + h, program: "/opt/odd", name: "odd", count: 2, shortest: 1.5, parent: "/bin/zsh")) } }
        rows.append(.init(hour: hour + 1, program: "/usr/libexec/x", name: "x", count: 1, shortest: 3, parent: "/sbin/launchd"))
        XCTAssertGreaterThan(HiddenActivity.appendRuns(rows, base: base), 0)
        HiddenActivity.appendRuns([rows[0]], base: base)
        let read = HiddenActivity.readRuns(fromHour: hour, base: base)
        XCTAssertEqual(read.first { $0.program == "/opt/odd" && $0.hour == hour + 1 }?.count, 4)
        let found = HiddenActivity.onAndOff(read, fromHour: hour)
        XCTAssertEqual(found.map { $0.program }, ["/opt/odd"])
        XCTAssertEqual(found[0].reason, "Started by zsh")
        XCTAssertEqual(HiddenActivity.explain(program: "/Users/a/x", parents: ["/Users/a/y"]), "")
        XCTAssertEqual(HiddenActivity.explain(program: "/usr/libexec/x", parents: []), "Part of macOS")
        XCTAssertEqual(HiddenActivity.explain(program: "/opt/x", parents: ["/sbin/launchd"]), "A launchd job")
        XCTAssertEqual(HiddenActivity.explain(program: "/opt/x", parents: ["/usr/sbin/cron"]), "A cron job")
    }

    func testUnseen() {
        XCTAssertEqual(HiddenActivity.unseenSeconds(busyBefore: nil, busyNow: 1, processesBefore: 0, processesNow: 0), 0)
        XCTAssertEqual(HiddenActivity.unseenSeconds(busyBefore: 10, busyNow: 12, processesBefore: 5, processesNow: 6.5), 0.5, accuracy: 1e-9)
        let now = Double(hour + 400) * 3600
        var rows = (0..<20).map { ResourceWatch.Row(hour: hour + 400 - 24 * 5 + $0, program: HiddenActivity.unseen, name: "", cpuSeconds: 10, memoryPeak: 1000) }
        let quiet = HiddenActivity.summarizeUnseen(rows, now: now)
        XCTAssertFalse(quiet.warn)
        rows += (1...4).map { ResourceWatch.Row(hour: hour + 400 - $0, program: HiddenActivity.unseen, name: "", cpuSeconds: 200, memoryPeak: 1000) }
        let s = HiddenActivity.summarizeUnseen(rows, now: now)
        XCTAssertTrue(s.warn)
        XCTAssertEqual(s.usual, 1, accuracy: 1e-9)
        XCTAssertEqual(s.highHours, 4)
    }

    func testMinersAndAI() {
        let m = HiddenActivity.judgeMiner(name: "xmrig", path: "/tmp/xmrig", pid: 9, command: "xmrig -o stratum+tcp://pool:3333", ports: [3333], cpu: 90, signed: false)
        XCTAssertEqual(m?.certain, true)
        XCTAssertEqual(m?.signs.count, 4)
        XCTAssertNil(HiddenActivity.judgeMiner(name: "miner", path: "/usr/bin/miner", pid: 9, command: "", ports: [], cpu: 0, signed: true))
        XCTAssertEqual(HiddenActivity.judgeMiner(name: "svc", path: "/tmp/svc", pid: 9, command: "", ports: [4444], cpu: 60, signed: false)?.certain, false)
        XCTAssertNil(HiddenActivity.judgeMiner(name: "svc", path: "/tmp/svc", pid: 9, command: "", ports: [4444], cpu: 60, signed: true))
        let ai = HiddenActivity.findAI([("Claude", "/Applications/Claude.app/Contents/MacOS/Claude"), ("ollama", "/usr/local/bin/ollama"), ("zsh", "/bin/zsh")])
        XCTAssertEqual(ai.map { $0.name }, ["Claude", "Ollama"])
        XCTAssertEqual(HiddenActivity.seesText(["a", "b", "c"]), "a, b and c")
    }

    func testHiddenProcesses() {
        var calls = 0
        let found = HiddenActivity.findHidden(listed: { calls += 1; return [1, 5, 6] }, alive: { [1, 5, 6, 12].contains($0) }, limit: 20)
        XCTAssertEqual(found.map { $0.pid }, [12])
        XCTAssertEqual(calls, 2)
        XCTAssertTrue(HiddenActivity.isAlive(getpid()))
    }

    func testNewServicesAndParsers() throws {
        try FileManager.default.createDirectory(atPath: base, withIntermediateDirectories: true)
        let plist: [String: Any] = ["Label": "com.example.updater", "ProgramArguments": ["/Library/Example/updater", "--quiet"]]
        try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0).write(to: URL(fileURLWithPath: base + "/com.example.updater.plist"))
        let found = HiddenActivity.newServices(days: 30, folders: [base])
        XCTAssertEqual(found.map { $0.label }, ["com.example.updater"])
        XCTAssertEqual(found[0].program, "/Library/Example/updater")
        XCTAssertTrue(HiddenActivity.newServices(days: 30, now: Date().addingTimeInterval(40 * 86400), folders: [base]).isEmpty)
        XCTAssertEqual(HiddenActivity.parseLaunchctl("PID\tStatus\tLabel\n312\t0\tcom.example.updater\n-\t0\tcom.other\n"),
                       ["com.example.updater": 312, "com.other": 0])
        XCTAssertEqual(HiddenActivity.parseSigner("Executable=/x\nAuthority=Developer ID Application: Example\nAuthority=Apple Root CA\n"),
                       "Developer ID Application: Example")
    }

    func testGuard() {
        var g = HiddenActivity.OwnUseGuard()
        let t = 1_000_000.0
        for i in 0..<160 { _ = g.add(t + Double(5 * i), cpuPercent: 5, seconds: 5, memory: 100 << 20, threads: 10) }
        XCTAssertEqual(g.mode, .slowed)
        XCTAssertEqual(g.interval, 15)
        for i in 1..<200 { _ = g.add(t + 800 + Double(15 * i), cpuPercent: 0.1, seconds: 15, memory: 100 << 20, threads: 10) }
        XCTAssertEqual(g.mode, .normal)
        var start = HiddenActivity.OwnUseGuard()
        for i in 0..<36 { _ = start.add(t + Double(5 * i), cpuPercent: 40, seconds: 5, memory: 100 << 20, threads: 10) }
        for i in 0..<150 { _ = start.add(t + 180 + Double(5 * i), cpuPercent: 0.5, seconds: 5, memory: 100 << 20, threads: 10) }
        XCTAssertEqual(start.mode, .normal)
        var mem = HiddenActivity.OwnUseGuard()
        XCTAssertTrue(mem.add(t, cpuPercent: 0, seconds: 5, memory: HiddenActivity.OwnUseGuard.memoryCeiling + 1, threads: 1).0)
        _ = mem.add(t + 400, cpuPercent: 0, seconds: 5, memory: HiddenActivity.OwnUseGuard.memoryCeiling + 1, threads: 1)
        XCTAssertEqual(mem.mode, .reduced)
        var w = HiddenActivity.OwnUseGuard()
        XCTAssertNil(w.noteWritten(1000, t))
        XCTAssertNotNil(w.noteWritten(Int(HiddenActivity.OwnUseGuard.dailyWriteBudget), t))
        XCTAssertTrue(w.paused)
        XCTAssertTrue(HiddenActivity.OwnUseGuard.isGrowing((0..<37).map { Int64($0) * (5 << 20) }))
    }

    func testReport() throws {
        var r = HiddenActivity.Result()
        XCTAssertTrue(r.headline.hasPrefix("Nothing hidden found"))
        r.miners = [.init(name: "xmrig", path: "/tmp/<b>xmrig", pid: 3, certain: true, signs: ["Its file name"])]
        XCTAssertTrue(r.headline.hasPrefix("Worth a look: a crypto miner"))
        let path = try HiddenActivity.saveReport(r, folder: base)
        let text = try String(contentsOfFile: path, encoding: .utf8)
        XCTAssertTrue(text.contains("&lt;b&gt;xmrig"))
        XCTAssertFalse(text.contains("<script"))
        XCTAssertTrue(path.hasSuffix(" Hidden Activity.html"))
    }
}
