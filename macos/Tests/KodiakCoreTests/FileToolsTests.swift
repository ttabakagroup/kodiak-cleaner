import XCTest
@testable import KodiakCore

final class FileToolsTests: XCTestCase {
    var root = ""
    var savedHome = ""

    override func setUp() {
        savedHome = Paths.home
        root = NSTemporaryDirectory() + "kc-files-\(UUID().uuidString)"
        try? FileManager.default.createDirectory(atPath: root, withIntermediateDirectories: true)
        root = Paths.real(root)   // /var/folders is /private/var/folders on a Mac
        Paths.home = root
    }

    override func tearDown() {
        Paths.home = savedHome
        try? FileManager.default.removeItem(atPath: root)
    }

    func write(_ rel: String, _ bytes: Int, fill: UInt8 = 7, age: Double = 0) {
        let path = root + "/" + rel
        try? FileManager.default.createDirectory(atPath: (path as NSString).deletingLastPathComponent, withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: path, contents: Data(repeating: fill, count: bytes))
        if age > 0 {
            try? FileManager.default.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -age)], ofItemAtPath: path)
        }
    }

    func mkdir(_ rel: String) {
        try? FileManager.default.createDirectory(atPath: root + "/" + rel, withIntermediateDirectories: true)
    }

    func testLargeFilesSkipHiddenAndSortLargestFirst() {
        write("Documents/big.mov", 3000)
        write("Documents/bigger.mov", 5000)
        write("Documents/small.txt", 10)
        write(".hidden/huge.bin", 9000)
        let found = FileTools.findLargeFiles(root, minSize: 1000)
        XCTAssertEqual(found.map(\.name), ["bigger.mov", "big.mov"])
    }

    /// The filling percentage (Ted, 2026-12-24): a share per top folder, rising, never reaching 1 before the end.
    func testLargeFilesReportShareDone() {
        for name in ["A", "B", "C", "D"] { write("\(name)/deep/f.bin", 10) }
        var shares: [Double] = []
        _ = FileTools.findLargeFiles(root, minSize: 1, fraction: { shares.append($0) })
        XCTAssertEqual(shares, [0, 0.25, 0.5, 0.75])
    }

    func testDuplicatesGroupByContentNewestFirst() {
        write("Documents/a.jpg", 2000, fill: 1, age: 500)
        write("Downloads/a copy.jpg", 2000, fill: 1)
        write("Downloads/other.jpg", 2000, fill: 2)
        write("Pictures/three.bin", 100_000, fill: 3, age: 100)
        write("Desktop/three.bin", 100_000, fill: 3)
        let groups = FileTools.findDuplicates(root, minSize: 1)
        XCTAssertEqual(groups.count, 2)
        XCTAssertEqual(groups[0].size, 100_000)   // biggest saving first
        XCTAssertEqual(groups[0].files.first?.path, root + "/Desktop/three.bin")
        XCTAssertEqual(groups[1].files.map(\.name), ["a copy.jpg", "a.jpg"])
        XCTAssertEqual(Set(FileTools.allButOne(groups)), [root + "/Documents/a.jpg", root + "/Pictures/three.bin"])
        // Choosing every copy keeps the newest one back.
        let everything = Set(groups.flatMap { $0.files.map(\.path) })
        let (paths, keptBack) = FileTools.removableDuplicates(groups, chosen: everything)
        XCTAssertEqual(keptBack, 2)
        XCTAssertEqual(Set(paths), [root + "/Documents/a.jpg", root + "/Pictures/three.bin"])
    }

    func testEmptyFoldersTopMostOnlyAndProtected() {
        mkdir("Documents/old/one/two")
        mkdir("Documents/keep")
        write("Documents/keep/file.txt", 1)
        mkdir("Downloads")                 // a user folder, never offered
        mkdir("Library/Caches/empty")      // ~/Library is never searched
        mkdir("Documents/Thing.app/Contents")   // packages are content
        mkdir("Documents/.secret")
        FileManager.default.createFile(atPath: root + "/Documents/finder/.DS_Store", contents: nil)
        mkdir("Documents/finder")
        FileManager.default.createFile(atPath: root + "/Documents/finder/.DS_Store", contents: Data([1]))
        let found = FileTools.findEmptyFolders(root)
        XCTAssertEqual(found.map(\.path), [root + "/Documents/finder", root + "/Documents/old"])
        XCTAssertEqual(found.last?.nested, 2)
        XCTAssertTrue(FileTools.stillEmpty(root + "/Documents/old"))
        XCTAssertFalse(FileTools.stillEmpty(root + "/Documents/keep"))
        XCTAssertTrue(FileTools.canOfferEmpty(root + "/Documents/old"))
        XCTAssertFalse(FileTools.canOfferEmpty(root + "/Downloads"))
        XCTAssertFalse(FileTools.canOfferEmpty(root + "/Library/Caches/empty"))
        XCTAssertFalse(FileTools.canOfferEmpty("/usr/local/empty"))
        XCTAssertNotNil(FileTools.emptySearchProblem(root + "/Library"))
        XCTAssertNotNil(FileTools.emptySearchProblem("/System"))
        XCTAssertNil(FileTools.emptySearchProblem(root + "/Documents"))
    }

    func testDiskAnalyzerTotalsAndLargest() {
        write("Movies/a.mov", 4000)
        write("Movies/b.mov", 1000)
        write("Documents/c.txt", 2000)
        write("loose.bin", 500)
        let report = FileTools.analyzeDisk(root)
        XCTAssertEqual(report.total, 7500)
        XCTAssertEqual(report.files, 4)
        XCTAssertEqual(report.entries.map(\.name), ["Movies", "Documents", "Files in This Folder"])
        XCTAssertEqual(report.largest.first?.name, "a.mov")
        XCTAssertEqual(FileTools.share(1, of: 1000), "<1%")
        XCTAssertEqual(FileTools.share(500, of: 1000), "50%")
    }

    func testStopEndsTheScan() {
        write("Documents/a.bin", 2000)
        let cancel = ScanCancel()
        cancel.set()
        XCTAssertTrue(FileTools.findLargeFiles(root, minSize: 1, cancel: cancel).isEmpty)
    }
}
