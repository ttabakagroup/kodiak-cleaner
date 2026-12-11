import XCTest
@testable import KodiakCore

/// Snap the Window to Screen Edges (Windows 0.9.69 WindowSnapTests, Ted 2026-12-11).
final class WindowSnapTests: XCTestCase {
    // A 1920x1080 screen with the menu bar (top 30) and Dock (bottom 70) left out, y growing upwards as on the Mac.
    let area = WindowSnap.Box(left: 0, bottom: 70, right: 1920, top: 1050)

    func window(_ left: Double, _ bottom: Double, _ width: Double = 1600, _ height: Double = 900) -> WindowSnap.Box {
        WindowSnap.Box(left: left, bottom: bottom, right: left + width, top: bottom + height)
    }

    func testFarFromTheEdgesNothingMoves() {
        let r = WindowSnap.settle(window(100, 100), in: area, distance: 12, hold: 160)
        XCTAssertEqual(r.dx, 0); XCTAssertEqual(r.dy, 0)
    }

    func testEdgesSnapAndHold() {
        XCTAssertEqual(WindowSnap.settle(window(12, 100), in: area, distance: 12, hold: 160).dx, -12)
        XCTAssertEqual(WindowSnap.settle(window(13, 100), in: area, distance: 12, hold: 160).dx, 0)
        XCTAssertEqual(WindowSnap.settle(window(-160, 100), in: area, distance: 12, hold: 160).dx, 160)
        XCTAssertEqual(WindowSnap.settle(window(-161, 100), in: area, distance: 12, hold: 160).dx, 0)
        // Over the Dock: back above it.
        XCTAssertEqual(WindowSnap.settle(window(100, 60), in: area, distance: 12, hold: 160).dy, 10)
    }

    func testLockedNeverLetsGo() {
        XCTAssertEqual(WindowSnap.settle(window(-1500, 100), in: area, distance: 12, hold: SnapHold.locked.points).dx, 1500)
    }

    func testResizeSnapsOnlyTheMovedEdge() {
        let r = WindowSnap.settleResize(WindowSnap.Box(left: 6, bottom: 100, right: 1912, top: 900),
                                        moved: (left: false, bottom: false, right: true, top: false), in: area, distance: 12, hold: 160)
        XCTAssertEqual(r, WindowSnap.Box(left: 6, bottom: 100, right: 1920, top: 900))
    }

    func testChoicesMatchWindows() {
        XCTAssertEqual(WindowSnap.distances.map(\.points), [6, 12, 24])
        XCTAssertEqual(WindowSnap.normalizeDistance(99), 12)
        XCTAssertEqual(SnapHold.allCases.map(\.label), ["Push a Little Past the Edge", "Push Well Past the Edge", "Only While Holding Shift"])
        XCTAssertEqual(AppSettings().snapHold, .firm)
        XCTAssertTrue(AppSettings().snapToEdges)
    }
}
