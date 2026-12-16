import XCTest
@testable import KodiakCore

/// Pause and Resume Later and the quit question (Ted 2026-12-16): the same cases as Windows PausedTasksTests and the Linux
/// edition's tests/test_paused_tasks.py.
final class PausedTasksTests: XCTestCase {
    func folder() -> String { NSTemporaryDirectory() + "kc-paused-\(UUID().uuidString)" }

    func testSaveLoadAndEmptyRemovesTheFile() {
        let root = folder()
        defer { try? FileManager.default.removeItem(atPath: root) }
        XCTAssertTrue(PausedTasks.save(root, [PausedTask(page: "hash", title: "Working Out Hashes", picksUp: true,
                                                         progress: "1 of 2 files done", data: ["list": "abc"],
                                                         items: ["/a.iso"], saved: 100)]))
        let back = PausedTasks.load(root)
        XCTAssertEqual(back.count, 1)
        XCTAssertEqual(back[0].get("list"), "abc")
        XCTAssertEqual(back[0].items, ["/a.iso"])
        XCTAssertTrue(PausedTasks.save(root, []))
        XCTAssertFalse(FileManager.default.fileExists(atPath: PausedTasks.path(in: root)))
        XCTAssertEqual(PausedTasks.load(root), [])
    }

    func testDamagedFileLoadsAsNothing() throws {
        let root = folder()
        defer { try? FileManager.default.removeItem(atPath: root) }
        try FileManager.default.createDirectory(atPath: root, withIntermediateDirectories: true)
        try "{ not json".write(toFile: PausedTasks.path(in: root), atomically: true, encoding: .utf8)
        XCTAssertEqual(PausedTasks.load(root), [])
    }

    func testMergeKeepsOnePerPage() {
        let old = [PausedTask(page: "hash", title: "A", picksUp: true, saved: 1), PausedTask(page: "disk", title: "B", picksUp: false, saved: 1)]
        let merged = PausedTasks.merge(old, [PausedTask(page: "HASH", title: "A", picksUp: true, saved: 2)])
        XCTAssertEqual(merged.count, 2)
        XCTAssertEqual(merged.first { $0.page.lowercased() == "hash" }?.saved, 2)
    }

    func testFreshAndKeepLabels() {
        let now = 100.0 * 86400
        let tasks = [PausedTask(page: "hash", title: "A", picksUp: true, saved: now - 2 * 86400),
                     PausedTask(page: "disk", title: "B", picksUp: false, saved: now - 10 * 86400)]
        XCTAssertEqual(PausedTasks.fresh(tasks, now: now, keepDays: 7).count, 1)
        XCTAssertEqual(PausedTasks.fresh(tasks, now: now, keepDays: 1).count, 0)
        XCTAssertEqual(PausedTasks.fresh(tasks, now: now, keepDays: 0).count, 2)
        XCTAssertEqual(PausedTasks.keepDayChoices.map(PausedTasks.keepLabel), ["1 Day", "7 Days", "30 Days", "Until Resumed"])
        XCTAssertEqual(PausedTasks.normalizeKeep(5), 7)
    }

    func testLine() {
        XCTAssertEqual(PausedTask(page: "hash", title: "Working Out Hashes", picksUp: true, progress: "1 of 2 files done").line,
                       "Working Out Hashes (1 of 2 files done), picks up where it left off")
        XCTAssertEqual(PausedTask(page: "cleaner", title: "Analyzing", picksUp: false).line,
                       "Analyzing, starts again with the same choices")
    }

    func testQuestionMatchesWindows() {
        let q = ClosePrompt.question(running: [("Working Out Hashes", true)], appName: "Kodiak Cleaner")
        XCTAssertEqual(q.buttons, [ClosePrompt.pause, ClosePrompt.cancel, ClosePrompt.keep])
        XCTAssertEqual(q.defaultButton, 2)
        XCTAssertEqual(q.heading, "A Task Is Still Running")
        let cleaning = ClosePrompt.question(running: [("Cleaning", false)], appName: "Kodiak Cleaner")
        XCTAssertEqual(cleaning.buttons, [ClosePrompt.cancel, ClosePrompt.keep])
        XCTAssertNil(cleaning.pauseButton)
        let mixed = ClosePrompt.question(running: [("Working Out Hashes", true), ("Cleaning", false)], appName: "Kodiak Cleaner")
        XCTAssertEqual(mixed.buttons, [ClosePrompt.pause, ClosePrompt.cancelMany, ClosePrompt.keep])
        XCTAssertTrue(mixed.message.contains("Cleaning (can't be paused, it's changing things)"))
        XCTAssertEqual(mixed.heading, "Tasks Are Still Running")
        let restart = ClosePrompt.question(running: [("Analyzing", true)], appName: "Kodiak Cleaner", action: "Restart")
        XCTAssertEqual(restart.buttons, [ClosePrompt.pause, "Cancel Task and Restart", ClosePrompt.keep])
    }

    /// Only reading tasks can be paused: the app's pausable list names reading titles only.
    func testOnlyReadingTasksArePausable() throws {
        let source = URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().appendingPathComponent("Sources/KodiakCleaner/CloseGuard.swift")
        let text = try String(contentsOf: source, encoding: .utf8)
        let start = try XCTUnwrap(text.range(of: "static let pausable"))
        let end = try XCTUnwrap(text.range(of: "]", range: start.upperBound..<text.endIndex))
        let list = String(text[start.upperBound..<end.lowerBound])
        for title in ["Analyzing", "Scanning Folders", "Looking for Duplicates", "Looking for Empty Folders", "Looking for Large Files", "Working Out Hashes"] {
            XCTAssertTrue(list.contains("\"\(title)\""), title)
        }
        for changing in ["Cleaning", "Wiping", "Shredding", "Writing", "Repairing", "Making", "Adding", "Backing"] {
            XCTAssertFalse(list.contains(changing), changing)
        }
    }
}
