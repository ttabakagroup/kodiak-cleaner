import Foundation
import XCTest
@testable import KodiakCore

/// Send Usage Report / Send Log Report (2026-12-11, as Windows' UsageReportTests and Linux's test_usage_report).
final class UsageReportTests: XCTestCase {
    func tempFile() -> String { NSTemporaryDirectory() + "usage-\(UUID().uuidString).json" }

    func testCountsPagesToolsAndDaysOnce() {
        let path = tempFile()
        defer { try? FileManager.default.removeItem(atPath: path) }
        let day = Date(timeIntervalSince1970: 1_765_000_000)
        UsageReport.count("pages", "Cleaner", at: day, path: path, wait: true)
        UsageReport.count("pages", "cleaner", at: day, path: path, wait: true)
        UsageReport.count("tools", "check up!", at: day, path: path, wait: true)
        UsageReport.count("pages", "/../", at: day, path: path, wait: true)
        UsageReport.countDay(day, path: path, wait: true)
        UsageReport.countDay(day, path: path, wait: true)
        let counts = UsageReport.load(path)
        XCTAssertTrue(counts.pages == ["cleaner": 2])
        XCTAssertTrue(counts.tools == ["checkup": 1])
        XCTAssertTrue(counts.daysUsed == 1)
        XCTAssertTrue(counts.since == day.timeIntervalSince1970)
        UsageReport.clear(at: day, path: path)
        XCTAssertTrue(UsageReport.load(path).pages.isEmpty)
    }

    func testUsageTextListsMostFirst() {
        var counts = UsageReport.Counts()
        counts.pages = ["cleaner": 5, "disk": 9]
        counts.tools = ["checkup": 2]
        counts.daysUsed = 3
        let text = UsageReport.usageText(details: "Kodiak Cleaner 0.8.38 Dev", counts: counts, starts: 12,
                                         settings: [("Animations", "On")], titleOf: { $0 == "disk" ? "Disk Analyzer" : $0.capitalized })
        XCTAssertTrue(text.contains("Started: 12 times\nDays used: 3\nPages opened: 14"))
        XCTAssertTrue(text.range(of: "Disk Analyzer (disk): 9")!.lowerBound < text.range(of: "Cleaner: 5")!.lowerBound)
        XCTAssertTrue(text.contains("Animations: On"))
        XCTAssertTrue(UsageReport.usageSummary(counts: counts, starts: 1, titleOf: { $0 }).hasPrefix("Started 1 time, used on 3 days."))
    }

    func testLogTextKeepsTheEndOfALongLog() {
        let long = (1...20000).map { "2026-12-11 10:00:00  Line \($0)" }.joined(separator: "\n")
        let text = UsageReport.logText(details: "d", errors: [], monthLog: long)
        XCTAssertTrue(text.count <= UsageReport.maxLog)
        XCTAssertTrue(text.contains("(older lines left out)"))
        XCTAssertTrue(text.hasSuffix("Line 20000\n"))
        XCTAssertTrue(UsageReport.logText(details: "d", errors: [], monthLog: nil).contains("None\n"))
    }

    func testPayloadAndAnswers() throws {
        let p = UsageReport.Payload(kind: "usage", version: "0.8.38 Dev", os: "macOS 27", summary: "s", note: "  hi  ", email: " a@b.co ", report: "r")
        let json = try JSONSerialization.jsonObject(with: JSONEncoder().encode(p)) as! [String: Any]
        XCTAssertTrue(json["platform"] as? String == "Mac")
        XCTAssertTrue(json["note"] as? String == "hi")
        XCTAssertTrue(json["email"] as? String == "a@b.co")
        XCTAssertTrue(UsageReport.emailLooksRight(""))
        XCTAssertTrue(!UsageReport.emailLooksRight("not an email"))
        XCTAssertTrue(UsageReport.readAnswer(ok: true, status: 200, body: Data(#"{"ok":true}"#.utf8)).0)
        XCTAssertTrue(UsageReport.readAnswer(ok: false, status: 429, body: Data(#"{"ok":false,"error":"Too many"}"#.utf8)) == (false, "Too many"))
    }
}
