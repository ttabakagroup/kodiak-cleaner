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

    // Scans (as Windows 0.9.66): Empty Folders and Duplicate Finder read several folders or files at once and find the same.

    func testInParallelKeepsTheOrderAndRunsEveryIndexOnce() {
        let results = FileTools.inParallel(100, width: 4) { $0 * 2 }
        XCTAssertEqual(results.compactMap { $0 }, (0..<100).map { $0 * 2 })
        XCTAssertEqual(FileTools.inParallel(3, width: 1) { $0 }.compactMap { $0 }, [0, 1, 2])
    }

    func testEmptyFoldersFoundLevelByLevelAreTheOutermostOnes() {
        var expected: [String] = []
        for a in 0..<4 {
            for b in 0..<3 {
                if (a + b) % 2 == 1 {
                    write("~/p\(a)/q\(b)/x/y/.DS_Store", "")
                    expected.append(FileTools.home + "/p\(a)/q\(b)")
                } else {
                    write("~/p\(a)/q\(b)/file.txt", "1")
                    write("~/p\(a)/q\(b)/empty/inner/.DS_Store", "")
                    expected.append(FileTools.home + "/p\(a)/q\(b)/empty")
                }
            }
        }
        try? FileManager.default.createSymbolicLink(atPath: FileTools.home + "/p0/link", withDestinationPath: FileTools.home + "/p1")
        let found = FileTools.findEmptyFolders(FileTools.home).map(\.path)
        XCTAssertEqual(found, expected.sorted { $0.lowercased() < $1.lowercased() })
    }

    func testDuplicatesReadSeveralAtOnceMatchOneAtATime() {
        for i in 0..<30 {
            let body = String(repeating: "abcdefgh\(i % 6)", count: i % 2 == 0 ? 20 : 20_000)
            write("~/d\(i % 7)/sub\(i % 3)/f\(i).bin", body)
        }
        write("~/odd/tail.bin", String(repeating: "abcdefgh1", count: 19_999) + "abcdefghX")
        let groups = FileTools.findDuplicates(FileTools.home, minSize: 1)
        XCTAssertEqual(groups.count, 6)
        XCTAssertFalse(groups.flatMap(\.files).contains { $0.path.hasSuffix("tail.bin") })
        let paths = groups.flatMap(\.files).map(\.path)
        XCTAssertEqual(FileTools.hashAll(paths, limit: nil, ticker: FileTools.Ticker(nil, nil), width: 4),
                       FileTools.hashAll(paths, limit: nil, ticker: FileTools.Ticker(nil, nil), width: 1))
    }

    func testOtherDrivesAreReadOneFileAtATime() {
        XCTAssertEqual(FileTools.readWidth(for: [FileTools.home]), FileTools.readAtOnce)
        XCTAssertEqual(FileTools.readWidth(for: ["/dev"]), 1)   // devfs is its own device
    }
}
