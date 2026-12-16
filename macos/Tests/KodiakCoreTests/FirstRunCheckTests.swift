import XCTest
@testable import KodiakCore

final class FirstRunCheckTests: XCTestCase {
    struct Broke: Error {}

    func testSavesOncePerVersion() throws {
        let base = NSTemporaryDirectory() + "frc-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: base) }
        let checks: [FirstRunCheck.Check] = [
            (title: "Works", work: { (ok: true, text: "3 found") }),
            (title: "Breaks", work: { throw Broke() }),
            (title: "Says no", work: { (ok: false, text: "nothing read") }),
        ]
        let lines = FirstRunCheck.run("0.8.43", checks: checks, base: base, asRoot: false)
        XCTAssertEqual(lines[0], "Result: 2 checks failed")
        XCTAssertEqual(lines[1], "Run as a standard user")
        XCTAssertTrue(lines[3].hasPrefix("Passed  Works: 3 found"))
        XCTAssertTrue(lines[4].hasPrefix("FAILED  Breaks: Broke"))
        XCTAssertTrue(FirstRunCheck.alreadyRan("0.8.43", base: base))
        XCTAssertFalse(FirstRunCheck.alreadyRan("0.8.44", base: base))
    }

    func testEveryCheckPassed() {
        let base = NSTemporaryDirectory() + "frc-\(UUID().uuidString)"
        defer { try? FileManager.default.removeItem(atPath: base) }
        let lines = FirstRunCheck.run("1.0", checks: [(title: "A", work: { (ok: true, text: "ok") })], base: base, asRoot: true)
        XCTAssertEqual(Array(lines.prefix(2)), ["Result: every check passed", "Run as root"])
    }

    func testSpeedCheckLeavesNothing() throws {
        let speed = FirstRunCheck.checks.first { $0.title == "Drive Speed Test runs" }!
        let r = try speed.work()
        XCTAssertTrue(r.ok, r.text)
    }
}
