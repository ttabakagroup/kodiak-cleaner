import XCTest
@testable import KodiakCore

/// The same cases as Linux's tests/test_resource_watch.py.
final class ResourceWatchTests: XCTestCase {
    let hour = 490_000 * 3600.0
    var base = ""

    override func setUp() {
        base = NSTemporaryDirectory() + "kc-rw-\(UUID().uuidString)"
    }

    override func tearDown() { try? FileManager.default.removeItem(atPath: base) }

    func S(_ key: String, _ program: String, _ cpu: Double, _ memory: Int64) -> ResourceWatch.Sample {
        .init(key: key, program: program, name: (program as NSString).lastPathComponent, cpuSeconds: cpu, memory: memory)
    }

    func testAddsProgramsTogether() {
        var acc = ResourceWatch.Accumulator(cores: 2)
        acc.add([S("1", "/A/Firefox.app", 0, 100), S("2", "/A/Firefox.app", 0, 50)], now: hour + 10)
        acc.add([S("1", "/A/Firefox.app", 5, 100), S("2", "/A/Firefox.app", 5, 300)], now: hour + 20)
        let row = acc.rows["\(Int(hour / 3600))|/A/Firefox.app"]!
        XCTAssertEqual(row.cpuSeconds, 10)
        XCTAssertEqual(row.memoryPeak, 400)
        XCTAssertEqual(row.cpuPeak, 50)
        XCTAssertEqual(acc.rows["\(Int(hour / 3600))|*"]?.cpuSeconds, 10)
    }

    func testGapCountsNothing() {
        var acc = ResourceWatch.Accumulator(cores: 1)
        acc.add([S("1", "a", 0, 1)], now: hour + 1)
        acc.add([S("1", "a", 100, 1)], now: hour + 500)
        XCTAssertEqual(acc.rows["\(Int(hour / 3600))|a"]?.cpuSeconds, 0)
    }

    func testFinishedHoursAndFiles() {
        var acc = ResourceWatch.Accumulator(cores: 1)
        acc.add([S("1", "a", 0, 10)], now: hour + 3590)
        acc.add([S("1", "a", 3, 20)], now: hour + 3595)
        acc.add([S("1", "a", 4, 5)], now: hour + 3605)
        let finished = acc.takeFinished(now: hour + 3605)
        XCTAssertEqual(Set(finished.map(\.program)), ["a", "*"])
        ResourceWatch.writeRows(finished, base: base)
        ResourceWatch.writeRows(acc.current, base: base)
        let found = ResourceWatch.summarize(7200, now: Date(timeIntervalSince1970: hour + 3606), base: base)
        XCTAssertEqual(found["a"]?.cpuSeconds, 4)
        XCTAssertEqual(found["a"]?.memoryPeak, 20)
        XCTAssertEqual(found["a"]?.hours, 2)
        XCTAssertEqual(ResourceWatch.busiest(found).map(\.0), ["a"])
    }

    func testRewritingAnHourReplacesItAndCommasSurvive() {
        let row = ResourceWatch.Row(hour: Int(hour / 3600), program: "/A/My, \"Odd\" App.app", name: "My, \"Odd\" App", cpuSeconds: 1, cpuPeak: 2, memoryPeak: 3, samples: 1)
        ResourceWatch.writeRows([row], base: base)
        var again = row
        again.cpuSeconds = 9
        ResourceWatch.writeRows([again], base: base)
        let found = ResourceWatch.summarize(3600, now: Date(timeIntervalSince1970: hour + 10), base: base)
        XCTAssertEqual(found[row.program]?.cpuSeconds, 9)
        XCTAssertEqual(found[row.program]?.name, "My, \"Odd\" App")
    }

    func testPruneAndClear() {
        let old = ResourceWatch.Row(hour: Int((hour - 40 * 86400) / 3600), program: "a", name: "A", cpuSeconds: 1, memoryPeak: 1, samples: 1)
        var new = old
        new.hour = Int(hour / 3600)
        ResourceWatch.writeRows([old, new], base: base)
        XCTAssertEqual(ResourceWatch.prune(keepDays: 30, now: Date(timeIntervalSince1970: hour), base: base), 1)
        XCTAssertEqual(ResourceWatch.clear(base: base), 1)
    }

    func testOrderAndText() {
        let found: [String: ResourceWatch.Summary] = ["a": .init(name: "a", cpuSeconds: 5, memoryPeak: 1), "b": .init(name: "b", cpuSeconds: 1, memoryPeak: 9),
                                                      "*": .init(name: "*", cpuSeconds: 6, memoryPeak: 10)]
        XCTAssertEqual(ResourceWatch.busiest(found).map(\.0), ["a", "b"])
        XCTAssertEqual(ResourceWatch.busiest(found, order: "memory").map(\.0), ["b", "a"])
        XCTAssertEqual([0, 45, 720, 3600, 11100].map { ResourceWatch.durationText(Double($0)) }, ["0 s", "45 s", "12 min", "1 h", "3 h 5 min"])
    }
}
