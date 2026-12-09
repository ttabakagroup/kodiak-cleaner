import XCTest
@testable import KodiakCore

final class OpenToTests: XCTestCase {
    func testNormalize() {
        let pages = ["cleaner", "hash"]
        XCTAssertEqual(OpenTo.normalize("Last", pages: pages), "last")
        XCTAssertEqual(OpenTo.normalize("hash", pages: pages), "hash")
        XCTAssertEqual(OpenTo.normalize("gone", pages: pages), "cleaner")
        XCTAssertEqual(OpenTo.normalize(nil, pages: pages), "cleaner")
    }

    func testDecide() {
        XCTAssertEqual(OpenTo.decide("hash", lastUsed: nil, running: 0, showRunningFirst: true).page, "hash")
        XCTAssertFalse(OpenTo.decide("hash", lastUsed: nil, running: 0, showRunningFirst: true).showRunning)
        XCTAssertTrue(OpenTo.decide("hash", lastUsed: nil, running: 2, showRunningFirst: true).showRunning)
        XCTAssertFalse(OpenTo.decide("hash", lastUsed: nil, running: 2, showRunningFirst: false).showRunning)
        XCTAssertEqual(OpenTo.decide("last", lastUsed: "Wiper", running: 0, showRunningFirst: true).page, "wiper")
        XCTAssertNil(OpenTo.decide("last", lastUsed: "", running: 0, showRunningFirst: true).page)
    }

    func testWordingMatchesWindows() {
        XCTAssertEqual(OpenTo.heading(running: 1), "1 Task Is Running")
        XCTAssertEqual(OpenTo.heading(running: 3), "3 Tasks Are Running")
        XCTAssertEqual(OpenTo.heading(running: 0), "Everything Has Finished")
        XCTAssertEqual(OpenTo.intro(running: 0, openToTitle: "the Cleaner"), "Nothing is running now. Close this to carry on with the Cleaner.")
        XCTAssertEqual(OpenTo.elapsed(65), "1:05 elapsed")
        XCTAssertEqual(OpenTo.elapsed(3725), "1:02:05 elapsed")
    }

    func testSettingsDefaults() {
        let s = AppSettings()
        XCTAssertEqual(s.openTo, "cleaner")
        XCTAssertEqual(s.lastPage, "")
        XCTAssertTrue(s.showRunningTasksFirst)
    }
}
