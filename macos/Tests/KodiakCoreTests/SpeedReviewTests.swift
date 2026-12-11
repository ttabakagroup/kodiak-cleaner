import XCTest
@testable import KodiakCore

/// Speed review (as Windows 0.9.66): Analyze reads plain file items up to four at a time, results in the list's order.
final class SpeedReviewTests: TempHomeTestCase {
    func testFindInOrderMatchesOneAtATimeAndKeepsTheOrder() {
        var targets: [CleanTarget] = []
        for n in 0..<6 {
            for i in 0...n { write("~/Library/Caches/app\(n)/f\(i).tmp", String(repeating: "x", count: 10 * (i + 1))) }
            targets.append(CleanTarget(id: "t\(n)", group: "Test", name: "t\(n)", description: "", patterns: ["~/Library/Caches/app\(n)"]))
        }
        targets.insert(CleanTarget(id: "cmd", group: "Test", name: "cmd", description: "", command: ["true"]), at: 3)
        var seen: [Int] = []
        Cleaner.findInOrder(targets) { index, target, finding in
            seen.append(index)
            XCTAssertEqual(target.id, targets[index].id)
            let alone = Cleaner.find(target)
            XCTAssertEqual(finding.count, alone.count, target.id)
            XCTAssertEqual(finding.size, alone.size, target.id)
        }
        XCTAssertEqual(seen, Array(0..<targets.count))
    }

    func testCanReadAhead() {
        XCTAssertTrue(Cleaner.canReadAhead(CleanTarget(id: "a.cache", group: "", name: "", description: "", patterns: ["~/x"])))
        XCTAssertFalse(Cleaner.canReadAhead(CleanTarget(id: "a.cookies", group: "", name: "", description: "", patterns: ["~/x"])))
        XCTAssertFalse(Cleaner.canReadAhead(CleanTarget(id: "cmd", group: "", name: "", description: "", command: ["true"])))
    }
}
