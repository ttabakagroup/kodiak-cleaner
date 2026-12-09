import XCTest
@testable import KodiakCore

/// Is This Normal? (Ted, 2026-12-07): the same cases as the Windows edition's ResourceTrendsTests and Linux's
/// tests/test_resource_trends.py.
final class ResourceTrendsTests: XCTestCase {
    typealias T = ResourceTrends
    let now: TimeInterval = 1_796_644_800      // 2026-12-07 12:00 UTC
    let day: TimeInterval = 86400
    let gb: Int64 = 1 << 30
    let mb: Int64 = 1 << 20

    /// One hour row per hour, `count` back from `end` (cpu: % of the whole processor on 1 core).
    func hours(_ program: String, _ end: TimeInterval, _ count: Int, cpu: Double = 1, writes: Int64 = 0, memory: Int64 = 100 << 20,
               minutes: Double = 60) -> [ResourceWatch.Row] {
        (1...count).map { h in
            ResourceWatch.Row(hour: Int((end - Double(h) * 3600) / 3600), program: program, name: "Driver Helper",
                              cpuSeconds: cpu * 36 * minutes / 60, cpuPeak: cpu, memoryPeak: memory,
                              samples: Int(minutes * 60 / ResourceWatch.interval), writes: Int64(Double(writes) * minutes / 60))
        }
    }

    func find(_ rows: [ResourceWatch.Row], new: Bool = false, accepted: T.Accepted = .init(), trusted: Set<String> = []) -> [T.Trend] {
        T.find(rows, accepted: accepted, trusted: trusted, now: now, cores: 1, newCheck: { _, _, _ in new })
    }

    func testWritesJumpingToThirtyGigabytesAreListed() {
        let found = find(hours("a", now - day, 240, writes: 200 * mb) + hours("a", now, 20, writes: 30 * gb))
        XCTAssertEqual(found.count, 1)
        XCTAssertEqual(found[0].changes.map(\.metric), [.writes])
        XCTAssertFalse(found[0].changes[0].steady)
        XCTAssertEqual(found[0].headline, "Using more than it usually does")
        XCTAssertTrue(found[0].changes[0].describe().contains("usually"))
    }

    func testAboutTheSameIsNotListed() {
        XCTAssertTrue(find(hours("a", now - day, 240, cpu: 4) + hours("a", now, 20, cpu: 5)).isEmpty)
    }

    func testBigJumpUnderTheFloorIsNotListed() {
        XCTAssertTrue(find(hours("a", now - day, 240, cpu: 0.5) + hours("a", now, 20, cpu: 6)).isEmpty)
    }

    func testHoursAreScaledToMinutesRun() {
        let row = hours("a", now, 1, cpu: 50, writes: gb, minutes: 6)[0]
        XCTAssertEqual(T.value(row, .cpu, cores: 1), 50, accuracy: 0.01)
        XCTAssertEqual(T.value(row, .writes, cores: 1), Double(gb), accuracy: Double(gb) / 1000)
    }

    func testNewBusyProgramIsListed() {
        let found = find(hours("n", now, 10, cpu: 40), new: true)
        XCTAssertEqual(found.count, 1)
        XCTAssertTrue(found[0].isNew)
        XCTAssertEqual(found[0].tags, "New")
        XCTAssertEqual(found[0].headline, "A new program that's already busy")
    }

    func testOlderProgramWithLittleHistoryIsNotJudged() {
        XCTAssertTrue(find(hours("a", now, 10, cpu: 40)).isEmpty)
    }

    func testBusyAlmostEveryHourIsSteady() {
        let found = find(hours("s", now - day, 120, cpu: 55) + hours("s", now, 20, cpu: 56))
        XCTAssertEqual(found.count, 1)
        XCTAssertTrue(found[0].changes[0].steady)
        XCTAssertEqual(found[0].headline, "Busy most of the time it runs")
    }

    func testSteadilyUnderTheLimitIsNotListed() {
        let rows = hours("p", now - day, 240, cpu: 13, memory: 2700 * mb) + hours("p", now, 20, cpu: 14, memory: 2800 * mb)
        XCTAssertTrue(find(rows).isEmpty)
    }

    func testThatsNormalStopsListingUntilWellPastIt() {
        let rows = hours("s", now - day, 120, cpu: 55) + hours("s", now, 20, cpu: 56)
        var accepted = T.Accepted()
        accepted.accept(find(rows)[0])
        let again = T.Accepted.parse(accepted.entries)
        XCTAssertTrue(find(rows, accepted: again).isEmpty)
        XCTAssertEqual(find(hours("s", now - day, 120, cpu: 55) + hours("s", now, 20, cpu: 190), accepted: again).count, 1)
    }

    func testTrustedAndTotalRowNeverListed() {
        let rows = hours("a", now - day, 240, writes: mb) + hours("a", now, 20, writes: 30 * gb) + hours(ResourceWatch.total, now, 20, cpu: 90)
        XCTAssertTrue(find(rows, trusted: ["a"]).isEmpty)
    }

    func testMemoryNeedsTwiceItsUsualLevel() {
        let found = find(hours("m", now - day, 240, memory: 2 * gb) + hours("m", now, 10, memory: 5 * gb))
        XCTAssertEqual(found.first?.changes.map(\.metric), [.memory])
    }

    func testAcceptedEntriesSkipBadText() {
        let a = T.Accepted.parse(["a1:Cpu=12.5", "junk", "b2:Nope=3", "c3:Memory=-1", "d4:DiskWrites=1073741824"])
        XCTAssertEqual(a.level("a1", .cpu), 12.5)
        XCTAssertEqual(a.level("c3", .memory), 0)
        XCTAssertEqual(a.entries, ["a1:Cpu=12.5", "d4:DiskWrites=1073741824"])
    }

    func testMedian() {
        XCTAssertEqual(T.median([4, 1, 3, 2]), 2.5)
        XCTAssertEqual(T.median([]), 0)
    }

    func testCheckReadsHistoryAndAsksOnceADay() {
        let base = NSTemporaryDirectory() + "kc-trends-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: base) }
        ResourceWatch.writeRows(hours("/usr/bin/a1", now - day, 240, writes: 200 * mb) + hours("/usr/bin/a1", now, 20, writes: 30 * gb), base: base)
        let found = T.check(normal: [], asked: [], trusted: [], showAll: false, now: now, base: base)
        XCTAssertEqual(found.count, 1)
        let asked = T.markAsked(["/old=2026-11-01"], found, now: now)
        XCTAssertEqual(asked, ["/usr/bin/a1=\(T.day(now))"])
        XCTAssertTrue(T.check(normal: [], asked: asked, trusted: [], showAll: false, now: now, base: base).isEmpty)
        XCTAssertEqual(T.check(normal: [], asked: asked, trusted: [], showAll: true, now: now, base: base).count, 1)
        var accepted = T.Accepted()
        accepted.accept(found[0])
        XCTAssertTrue(T.check(normal: accepted.entries, asked: [], trusted: [], showAll: true, now: now, base: base).isEmpty)
        XCTAssertTrue(T.check(normal: [], asked: [], trusted: ["/usr/bin/a1"], showAll: true, now: now, base: base).isEmpty)
    }

    func testWritesSurviveTheFileAndOldFilesStillRead() {
        let base = NSTemporaryDirectory() + "kc-trends-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: base) }
        try? FileManager.default.createDirectory(atPath: base, withIntermediateDirectories: true)
        let path = base + "/hours 2026-12-07.csv"
        try? "hour,program,name,cpu_seconds,cpu_peak,memory_peak,samples\n499068,a,A,1.000,2.000,3,4\n".write(toFile: path, atomically: true, encoding: .utf8)
        XCTAssertEqual(ResourceWatch.readRows(path).first?.writes, 0)
        ResourceWatch.writeRows([ResourceWatch.Row(hour: 499068, program: "b", name: "B", samples: 1, writes: 42)], base: base)
        XCTAssertEqual(ResourceWatch.readRows(path).first { $0.program == "b" }?.writes, 42)
        XCTAssertEqual(ResourceWatch.readRows(path).count, 2)
    }

    func testAccumulatorAddsWrites() {
        var acc = ResourceWatch.Accumulator(cores: 1)
        let h = 490_000 * 3600.0
        acc.add([.init(key: "1", program: "a", name: "a", cpuSeconds: 0, memory: 1, writes: 100)], now: h + 1)
        acc.add([.init(key: "1", program: "a", name: "a", cpuSeconds: 0, memory: 1, writes: 600)], now: h + 6)
        acc.add([.init(key: "2", program: "a", name: "a", cpuSeconds: 0, memory: 1, writes: -1)], now: h + 11)
        XCTAssertEqual(acc.rows["490000|a"]?.writes, 500)
        XCTAssertEqual(acc.rows["490000|*"]?.writes, 500)
    }

    func testConnectionsAndNetstat() {
        let lsof = "p42\nf3\nn127.0.0.1:5000->10.0.0.1:443\nf4\nn*:22\np43\nf5\nn*:80\n"
        XCTAssertEqual(Processes.parseConnections(lsof), [42: 1])
        let netstat = """
        Name       Mtu   Network       Address            Ipkts Ierrs     Ibytes    Opkts Oerrs     Obytes  Coll
        lo0        16384 <Link#1>                        100     0      5000      100     0      5000     0
        en0        1500  <Link#6>    aa:bb:cc:dd:ee:ff   10     0      1000       20     0      2000     0
        en0        1500  192.168.1     192.168.1.5        10     -      1000       20     -      2000     -
        utun0      1380  <Link#9>                          5     0       300        5     0       400     0
        """
        XCTAssertEqual(Processes.parseNetstat(netstat), 3700)
    }

    func testDiskRates() {
        var a = RunningProcess(pid: 1, ppid: 0, uid: 0, user: "u", cpu: 0, memory: 0, nice: 0, path: "/x")
        a.diskRead = 100; a.diskWritten = 100
        var b = a
        b.diskWritten = 2100
        XCTAssertEqual(Processes.diskRates([a], [b], seconds: 2), [1: 1000])
    }
}
