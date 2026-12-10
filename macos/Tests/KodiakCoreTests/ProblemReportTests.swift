import Foundation
import XCTest
@testable import KodiakCore

final class ProblemReportTests: XCTestCase {
    let now = ISO8601DateFormatter().date(from: "2026-12-10T12:00:00Z")!

    func testPicksRecentErrors() {
        let lines = [
            "Kodiak Cleaner activity log",
            "2026-11-01 10:00:00  Error: Error: Old: gone",
            "2026-12-09 10:00:00  Cleaner: Cleaned 3 items",
            "2026-12-09 11:00:00  Error: Error: Cleaner: CocoaError: denied",
            "2026-12-09 12:00:00  Updates: Couldn't check for updates: offline",
        ]
        let errors = ProblemReport.errorLines(lines, now: now)
        XCTAssertEqual(errors.count, 2)
        XCTAssertTrue(errors[0].contains("CocoaError"))
    }

    func testKeepsNewest() {
        let lines = (0..<40).map { String(format: "2026-12-09 10:%02d:00  Error: Error: x: n%d", $0, $0) }
        let errors = ProblemReport.errorLines(lines, now: now)
        XCTAssertEqual(errors.count, ProblemReport.maxErrors)
        XCTAssertTrue(errors.last!.hasSuffix("n39"))
    }

    func testScrub() {
        let clean = ProblemReport.scrub("/Users/alex/Documents/x on Alex-MacBook by alex", home: "/Users/alex", user: "alex", computer: "alex-macbook")
        XCTAssertFalse(clean.lowercased().contains("alex"))
        XCTAssertTrue(clean.contains("~/Documents"))
    }

    func testBuildStaysShort() {
        XCTAssertTrue(ProblemReport.build(details: "v", errors: []).contains("none in the last"))
        let many = (0..<15).map { "2026-12-09 10:00:00  Error: Error: " + String(repeating: "x", count: 600) + "\($0)" }
        let big = ProblemReport.build(details: "v", errors: many)
        XCTAssertLessThanOrEqual(big.count, ProblemReport.maxLength + 2)
        XCTAssertTrue(big.contains("x14"))
    }

    func testUpdateFile() {
        let sha = String(repeating: "a", count: 64)
        let json = """
        {"channel":"mac","version":"9.9.9","dmg":{"url":"https://www.kodiakcleaner.app/download/KodiakCleanerMac.dmg","sha256":"\(sha)"},
         "zip":{"url":"https://www.kodiakcleaner.app/download/KodiakCleanerMac.zip","sha256":"\(sha.uppercased())"}}
        """
        let info = UpdateCheck.parse(Data(json.utf8), keyPEM: "")
        XCTAssertNotNil(info)
        XCTAssertNil(UpdateCheck.parse(Data(json.replacingOccurrences(of: "\"mac\"", with: "\"beta\"").utf8), keyPEM: ""))
        XCTAssertNil(UpdateCheck.parse(Data(json.replacingOccurrences(of: "https://www.kodiakcleaner.app/download/KodiakCleanerMac.zip", with: "https://example.com/x.zip").utf8), keyPEM: ""))
        let lines = String(decoding: UpdateCheck.payload(info!), as: UTF8.self).split(separator: "\n").map(String.init)
        XCTAssertEqual(Array(lines.prefix(3)), ["kodiak-cleaner-update-1", "mac", "9.9.9"])
        XCTAssertEqual(lines[6], sha)
        XCTAssertTrue(UpdateCheck.isNewer(info!, than: "0.8.31"))
        XCTAssertTrue(UpdateCheck.isDue(enabled: true, lastCheck: 0))
        XCTAssertFalse(UpdateCheck.isDue(enabled: false, lastCheck: 0))
    }
}
