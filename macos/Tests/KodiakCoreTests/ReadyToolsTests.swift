import XCTest
@testable import KodiakCore

/// Ready Tools (Windows 0.9.63): same rules and words as the Windows and Linux editions.
final class ReadyToolsTests: XCTestCase {
    func testPredictOpenToThenUsesThenFavorites() {
        let got = ReadyTools.predict(openTo: "cleaner", lastPage: "", uses: ["startup": 5, "programs": 9, "gone": 50],
                                     favorites: ["hash", "startup"], available: ["cleaner", "startup", "programs", "hash"])
        XCTAssertEqual(got, ["cleaner", "programs", "startup", "hash"])
        XCTAssertEqual(ReadyTools.predict(openTo: "last", lastPage: "Wiper", uses: [:], favorites: [], available: ["wiper"]), ["wiper"])
        let many = Dictionary(uniqueKeysWithValues: "bcdefgh".map { (String($0), 1.0) })
        XCTAssertEqual(ReadyTools.predict(openTo: "a", lastPage: "", uses: many, favorites: [], available: "abcdefgh".map(String.init)).count,
                       ReadyTools.smartCount)
    }

    func testPlan() {
        XCTAssertEqual(ReadyTools.plan(optimized: false, readyAhead: false, likely: ["a"], available: ["a", "b"]), [])
        XCTAssertEqual(ReadyTools.plan(optimized: false, readyAhead: true, likely: ["a"], available: ["a", "b"]), ["a"])
        XCTAssertEqual(ReadyTools.plan(optimized: true, readyAhead: false, likely: ["b"], available: ["a", "b"]), ["b", "a"])
    }

    func testLevels() {
        XCTAssertEqual(ReadyTools.level(of: "taskmanager"), .pageOnly)
        XCTAssertFalse(ReadyTools.readsLists("checkup", optimized: false))
        XCTAssertTrue(ReadyTools.readsLists("checkup", optimized: true))
        XCTAssertTrue(ReadyTools.readsLists("programs", optimized: false))
    }

    func testCountFades() {
        var uses: [String: Double] = ["programs": 3, "old": 0.05]
        ReadyTools.count(&uses, "Programs")
        XCTAssertEqual(uses["programs"]!, 3 * ReadyTools.fade + 1, accuracy: 0.0001)
        XCTAssertNil(uses["old"])
    }

    func testFreeAndRefresh() {
        XCTAssertTrue(ReadyTools.shouldFree(lastUsed: 0, now: 1800, freeAfterMinutes: 30, optimized: false, isLikely: false, isOpen: false, isBusy: false))
        XCTAssertFalse(ReadyTools.shouldFree(lastUsed: 0, now: 1799, freeAfterMinutes: 30, optimized: false, isLikely: false, isOpen: false, isBusy: false))
        XCTAssertFalse(ReadyTools.shouldFree(lastUsed: 0, now: 9999, freeAfterMinutes: 0, optimized: false, isLikely: false, isOpen: false, isBusy: false))
        XCTAssertFalse(ReadyTools.shouldFree(lastUsed: 0, now: 9999, freeAfterMinutes: 30, optimized: true, isLikely: false, isOpen: false, isBusy: false))
        XCTAssertFalse(ReadyTools.shouldFree(lastUsed: 0, now: 9999, freeAfterMinutes: 30, optimized: false, isLikely: true, isOpen: false, isBusy: false))
        XCTAssertFalse(ReadyTools.shouldFree(lastUsed: 0, now: 9999, freeAfterMinutes: 30, optimized: false, isLikely: false, isOpen: false, isBusy: true))
        XCTAssertTrue(ReadyTools.refreshDue(lastRead: 0, now: 900, refreshMinutes: 15, optimized: true, isOpen: false, isBusy: false))
        XCTAssertFalse(ReadyTools.refreshDue(lastRead: 0, now: 900, refreshMinutes: 15, optimized: false, isOpen: false, isBusy: false))
    }

    func testSummaryMatchesWindows() {
        XCTAssertEqual(ReadyTools.summary(["Cleaner", "Programs"], optimized: false, readyAhead: true), "2 tools are ready: Cleaner and Programs.")
        XCTAssertEqual(ReadyTools.summary(["Cleaner"], optimized: false, readyAhead: true), "1 tool is ready: Cleaner.")
        XCTAssertEqual(ReadyTools.summary([], optimized: false, readyAhead: false), "No tools are kept ready. Each tool reads its list when you open it.")
        XCTAssertTrue(ReadyTools.summary("abcdefgh".map(String.init), optimized: true, readyAhead: false).hasSuffix("d, e and 3 more."))
    }

    func testSettingsDefaultsAndBadValues() throws {
        let d = AppSettings()
        XCTAssertFalse(d.optimizedMode)
        XCTAssertTrue(d.readyAhead)
        XCTAssertEqual(d.readyFreeAfterMinutes, 30)
        let json = #"{"readyRefreshMinutes": 7, "readyFreeAfterMinutes": 60, "pageUses": {"programs": 2, "x": -1}}"#
        let s = try JSONDecoder().decode(AppSettings.self, from: Data(json.utf8))
        XCTAssertEqual(s.readyRefreshMinutes, 0)
        XCTAssertEqual(s.readyFreeAfterMinutes, 60)
        XCTAssertEqual(s.pageUses, ["programs": 2])
    }
}
