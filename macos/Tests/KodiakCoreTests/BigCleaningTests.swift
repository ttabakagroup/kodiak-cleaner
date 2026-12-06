import Foundation
import XCTest
@testable import KodiakCore

final class BigCleaningTests: XCTestCase {
    let mb: Int64 = 1024 * 1024
    var gb: Int64 { mb * 1024 }

    func rec(_ day: Int, _ bytes: Int64) -> BigCleaning.Record { BigCleaning.Record(started: String(format: "2026-12-%02dT10:00:00", day), bytes: bytes) }

    func testUsualNeedsThree() {
        XCTAssertNil(BigCleaning.usual([rec(1, 10), rec(2, 20)]))
        XCTAssertEqual(BigCleaning.usual([rec(1, 10), rec(2, 30), rec(3, 20)]), 20)
        XCTAssertEqual(BigCleaning.usual([rec(1, 10), rec(2, 30), rec(3, 20), rec(4, 40)]), 25)
        XCTAssertEqual(BigCleaning.usual([rec(1, 10), rec(2, 30), rec(3, 20), rec(4, 0)]), 20)
    }

    func testLevelsAndWords() {
        XCTAssertEqual(BigCleaning.level(100 * mb, 10 * mb), .more)
        XCTAssertEqual(BigCleaning.level(2 * gb, 100 * mb), .muchMore)
        XCTAssertEqual(BigCleaning.label(2 * gb, 100 * mb), "20.5x Usual")
        XCTAssertEqual(BigCleaning.label(2 * mb, 1 * mb), "2x Usual")
        XCTAssertEqual(BigCleaning.label(40 * mb, 100 * mb), "Less Than Usual")
        XCTAssertTrue(BigCleaning.sentence(2 * gb, 100 * mb).contains("much more than usual"))
    }

    func testWhyAndSettings() {
        XCTAssertNil(BigCleaning.why(10 * gb, usual: nil, limitGB: 0))
        XCTAssertNil(BigCleaning.why(4 * gb, usual: nil, limitGB: 5))
        XCTAssertTrue(BigCleaning.why(6 * gb, usual: nil, limitGB: 5)!.contains("more than the 5 GB limit"))
        XCTAssertTrue(BigCleaning.why(2 * gb, usual: 100 * mb, limitGB: 5)!.contains("the usual"))
        XCTAssertEqual(BigCleaning.normalizeSize(7), 5)
        XCTAssertEqual(BigCleaning.normalizeAction("delete"), "ask")
        let s = try! JSONDecoder().decode(AppSettings.self, from: Data(#"{"bigCleaningGB": 3, "bigCleaningAction": "nuke"}"#.utf8))
        XCTAssertEqual(s.bigCleaningGB, 5)
        XCTAssertEqual(s.bigCleaningAction, "ask")
    }

    func testRecordsAndPrune() {
        let dir = NSTemporaryDirectory() + "bc-" + UUID().uuidString
        let file = dir + "/records.jsonl"
        for i in 0..<3 { BigCleaning.add([BigCleaning.Item(group: "macOS", name: "Trash", bytes: Int64(100 + i))], when: Date(timeIntervalSince1970: 1_796_083_200 + Double(i) * 86400), path: file) }
        XCTAssertEqual(BigCleaning.load(file).map(\.bytes), [100, 101, 102])
        let zip = dir + "/old.zip"
        FileManager.default.createFile(atPath: zip, contents: Data("x".utf8), attributes: [.modificationDate: Date(timeIntervalSince1970: 0)])
        XCTAssertEqual(BigCleaning.prune(dir), 1)
    }
}

final class WindowFitTests: XCTestCase {
    func testFit() {
        XCTAssertTrue(WindowFit.fit(areaWidth: 1920, areaHeight: 1050) == (1180, 760, false))
        XCTAssertTrue(WindowFit.fit(areaWidth: 1280, areaHeight: 775) == (1180, 760, true))
        XCTAssertTrue(WindowFit.fit(areaWidth: 0, areaHeight: 0) == (1180, 760, false))
    }
}
