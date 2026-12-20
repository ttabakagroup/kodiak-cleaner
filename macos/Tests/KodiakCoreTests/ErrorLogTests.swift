import Foundation
import XCTest
@testable import KodiakCore

/// Error reports (Ted, 2026-12-20, as Windows ErrorLogTests and Linux test_error_log.py).
final class ErrorLogTests: XCTestCase {
    var dir = ""

    struct Oops: Error, LocalizedError { var errorDescription: String? { "Scan stopped" } }

    override func setUp() {
        dir = NSTemporaryDirectory() + "kc-errors-\(UUID().uuidString)"
        ErrorLog.folderOverride = dir
    }

    override func tearDown() {
        ErrorLog.folderOverride = nil
        try? FileManager.default.removeItem(atPath: dir)
    }

    func testRecordsToolAndSteps() {
        ErrorLog.step("Opened Disk Analyzer")
        XCTAssertNotNil(ErrorLog.record(Oops(), kind: ErrorLog.caught, tool: "Disk Analyzer", doing: "Scanning"))
        let all = ErrorLog.loadAll()
        XCTAssertEqual(all.count, 1)
        XCTAssertEqual(all[0].tool, "Disk Analyzer")
        XCTAssertTrue(all[0].type.hasPrefix("Oops"))
        XCTAssertTrue(all[0].steps.last!.hasSuffix("Opened Disk Analyzer"))
    }

    func testSameMistakeCountedOnce() {
        for _ in 0..<3 { ErrorLog.record(Oops(), tool: "Startup") }
        XCTAssertEqual(ErrorLog.loadAll().count, 1)
        XCTAssertEqual(ErrorLog.loadAll()[0].times, 3)
    }

    func testNothingPersonal() {
        let text = ErrorLog.clean("Couldn't open /Users/alex/Documents/Taxes 2026/return.pdf for alex@example.com from 192.168.1.20 on alexbook",
                                  home: "/Users/alex", user: "alex", computer: "alexbook")
        for secret in ["alex", "Taxes", "return", "192.168", "example.com"] { XCTAssertFalse(text.contains(secret), text) }
        XCTAssertTrue(text.contains("~/<folder>/<file>.pdf"), text)
        XCTAssertEqual(ErrorLog.clean("/usr/lib/libz.dylib", home: "/Users/alex", user: "alex", computer: "b"), "/usr/lib/libz.dylib")
        XCTAssertEqual(ErrorLog.clean("read and/or write", home: "/Users/alex", user: "alex", computer: "b"), "read and/or write")
    }

    func testCrashOfferedOnce() {
        ErrorLog.record(Oops(), kind: ErrorLog.crash)
        ErrorLog.record(Oops(), kind: ErrorLog.caught, tool: "Other")
        let unseen = ErrorLog.unseenClosings()
        XCTAssertEqual(unseen.count, 1)
        ErrorLog.markSeen(unseen)
        XCTAssertTrue(ErrorLog.unseenClosings().isEmpty)
    }

    func testCrashReport() {
        let ips = #"{"app_name":"KodiakCleaner","timestamp":"2026-12-20 07:12:00.00 -0800"}"# + "\n" +
            #"{"exception":{"type":"EXC_BREAKPOINT","signal":"SIGTRAP"},"asi":{"libswiftCore.dylib":["Fatal error: Index out of range"]},"usedImages":[{"name":"KodiakCleaner"},{"name":"libswiftCore.dylib"}],"threads":[{"frames":[]},{"triggered":true,"frames":[{"imageIndex":1,"symbol":"swift_fatal"},{"imageIndex":0,"symbol":"DiskAnalyzerView.body"}]}]}"#
        let crash = ErrorLog.parseCrashReport(ips)
        XCTAssertEqual(crash?.frames, ["KodiakCleaner DiskAnalyzerView.body"])
        XCTAssertTrue(crash!.message.contains("EXC_BREAKPOINT SIGTRAP"))
        XCTAssertTrue(crash!.message.contains("Index out of range"))
    }

    func testReportWords() {
        let text = ErrorLog.build(appName: "Kodiak Cleaner", version: "0.8.45 Dev", system: "macOS 26", admin: false, records: [])
        for heading in ["Error Report", "What You Were Doing (Optional, Add It Here):", "About This Copy", "No errors recorded."] {
            XCTAssertTrue(text.contains(heading))
        }
    }

    func testZip() throws {
        guard FileManager.default.fileExists(atPath: "/usr/bin/zip") else { throw XCTSkip("no zip here") }
        let r = ErrorLog.record(Oops(), kind: ErrorLog.unhandled, tool: "Hash Checker")!
        let path = dir + "/" + ErrorLog.zipName("Kodiak Cleaner")
        try ErrorLog.saveZip(to: path, text: ErrorLog.reportText([r]), records: [r])
        XCTAssertTrue(FileManager.default.fileExists(atPath: path))
    }
}
