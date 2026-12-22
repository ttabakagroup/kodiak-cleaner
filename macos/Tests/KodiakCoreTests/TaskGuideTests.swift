import XCTest
@testable import KodiakCore

/// Time Guide (Windows 0.9.57.3, Ted 2026-12-09): every running job explains itself and is timed on this Mac.
final class TaskGuideTests: XCTestCase {
    func testEveryRunningTaskTitleHasARule() {
        // The titles RunningTasks.current() gives (RunningTasksView.swift).
        let titles = ["Analyzing", "Backing Up the Files First", "Cleaning", "Checking Your Mac", "Scanning Folders",
                      "Looking for Duplicates", "Looking for Empty Folders", "Looking for Large Files", "Working Out Hashes",
                      "Checking Drives", "Deep Scan", "Checking Apps", "Checking System Protection", "Checking the Startup Disk",
                      "Checking Drive Error History", "Checking Drive Health", "Working on the Archive", "Wiping",
                      "Checking Hidden Activity", "Writing the USB Drive", "Reading Crash and Wake History", "Making the Move Kit",
                      "Adding Wi-Fi Networks", "Testing the Network", "Repairing the Network", "Shredding Files"]
        for title in titles { XCTAssertNotNil(TaskGuide.rule(for: title), title) }
        XCTAssertEqual(TaskGuide.rule(for: "Checking Drive Health")?.key, "integrity.health")
        XCTAssertEqual(TaskGuide.rule(for: "Checking Drives")?.key, "drivehealth.check")
        XCTAssertNil(TaskGuide.rule(for: "Something New"))
    }

    func testRulesAreComplete() {
        XCTAssertEqual(Set(TaskGuide.declared.map(\.key)).count, TaskGuide.declared.count)
        for rule in TaskGuide.declared {
            XCTAssertTrue(rule.explain.hasSuffix("."), rule.key)
            XCTAssertTrue(rule.estimate.hasPrefix("Usually"), rule.key)
        }
        XCTAssertEqual(TaskGuide.forPage("integrity").count, 5)
    }

    func testRanges() {
        XCTAssertEqual(StepTime.range(2, 10), "Usually a few seconds")
        XCTAssertEqual(StepTime.range(10, 50), "Usually under a minute")
        XCTAssertEqual(StepTime.range(120, 480), "Usually about 2 to 8 min")
        XCTAssertEqual(StepTime.range(10, 120), "Usually about 10 s to 2 min")
        XCTAssertEqual(StepTime.short(3600 + 22 * 60), "1 h 20 min")
        XCTAssertEqual(StepTime.clock(150), "2:30")
    }

    func testStepTimesKeepAveragesAndReadBack() throws {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: dir) }
        let path = dir.appendingPathComponent("Logs/Step Times.csv").path
        let times = StepTimes(path: path)
        times.add("integrity.apps", seconds: 120)
        times.add("integrity.apps", seconds: 180)
        times.add("integrity.apps", seconds: 0.2)       // too short to keep
        times.add("=cmd", scope: "a,b", seconds: 5)     // formula-looking and comma cells stay text
        let again = StepTimes(path: path)
        XCTAssertEqual(again.summary("integrity.apps"), StepTimes.Summary(average: 150, last: 180, runs: 2))
        XCTAssertNil(again.summary("integrity.health"))
        XCTAssertNotNil(again.summary("=cmd", scope: "a,b"))
        let text = try String(contentsOfFile: path, encoding: .utf8)
        XCTAssertTrue(text.hasPrefix(StepTimes.header))
    }

    func testTexts() {
        XCTAssertEqual(StepTimes.text(nil), "")
        XCTAssertEqual(StepTimes.text(.init(average: 150, last: 200, runs: 2)), "On this Mac: 2:30 on average (2 runs), 3:20 last time")
        XCTAssertTrue(StepTimes.compare(42, nil).contains("nothing to compare"))
        XCTAssertEqual(StepTimes.compare(120, .init(average: 150, last: 150, runs: 3)), "Took 2:00, 30 s faster than your average (2:30)")
        XCTAssertEqual(StepTimes.compare(152, .init(average: 150, last: 150, runs: 3)), "Took 2:32, about your usual (2:30)")
        // Under a second says so instead of 0:00 (as Windows, speed and design audit 2026-12-22).
        XCTAssertEqual(StepTimes.compare(0.4, .init(average: 0.3, last: 0.2, runs: 4)), "Took under a second, about your usual (under a second)")
        XCTAssertEqual(StepTimes.text(.init(average: 0.3, last: 0.2, runs: 4)), "On this Mac: under a second on average (4 runs), under a second last time")
    }
}
