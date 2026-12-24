import XCTest
@testable import KodiakCore

final class YourResultsTests: XCTestCase {
    func testNothingToCompareShowsNothing() {
        XCTAssertTrue(YourResults.lines(records: [], baseline: .init(), startupOn: nil, boots: []).isEmpty)
        let b = YourResults.Baseline(since: "2026-12-01", startupOn: 9, firstStart: 40)
        let lines = YourResults.lines(records: [.init(started: "2026-12-01T10:00:00", bytes: 0)], baseline: b, startupOn: 9, boots: [40])
        XCTAssertEqual(lines.map { $0.0 }, ["Startup"])
    }

    func testLinesSayWhatChanged() {
        var b = YourResults.Baseline()
        XCTAssertTrue(YourResults.remember(&b, today: "2026-11-03", startupOn: 12, boots: [48]))
        XCTAssertFalse(YourResults.remember(&b, today: "2026-12-24", startupOn: 8, boots: [48, 39]))
        let lines = YourResults.lines(records: [.init(started: "2026-11-03T09:00:00", bytes: 1 << 30), .init(started: "2026-12-01T09:00:00", bytes: 1 << 30)],
                                      baseline: b, startupOn: 8, boots: [48, 39])
        XCTAssertEqual(lines.map { $0.0 }, ["Space Freed", "Startup", "Start Time"])
        XCTAssertTrue(lines[0].1.contains("in 2 cleanings since November 3, 2026"))
        XCTAssertTrue(lines[1].1.contains("8 programs start at login, 4 fewer than on November 3, 2026 (12)"))
        XCTAssertTrue(lines[2].1.contains("9.0 s faster than the first one"))
    }
}
