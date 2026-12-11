import Foundation

/// Snap the Window to Screen Edges (Ted, 2026-12-11; Windows 0.9.69 `WindowSnap`). An edge that comes within a few points of the
/// screen's edge (its visible frame, so the menu bar and Dock stay clear) snaps onto it, and the window is held on its own screen
/// until it was pushed well past the edge. macOS moves windows itself while they are dragged, so the Mac edition settles the window
/// when the drag or resize ends; the numbers and choices are the Windows edition's. Holding Shift lets it go anywhere.
public enum SnapHold: String, Codable, CaseIterable, Identifiable {
    case easy, firm, locked
    public var id: String { rawValue }

    /// The same words as the Windows edition's Moving to Another Screen.
    public var label: String {
        switch self {
        case .easy: return "Push a Little Past the Edge"
        case .firm: return "Push Well Past the Edge"
        case .locked: return "Only While Holding Shift"
        }
    }

    /// How far past the edge (points) the window is still pulled back onto its screen.
    public var points: Double {
        switch self {
        case .easy: return 60
        case .firm: return 160
        case .locked: return .greatestFiniteMagnitude
        }
    }
}

public enum WindowSnap {
    /// A rectangle with y growing downwards or upwards; only the edges are compared, so either works.
    public struct Box: Equatable {
        public var left, bottom, right, top: Double
        public init(left: Double, bottom: Double, right: Double, top: Double) {
            self.left = left; self.bottom = bottom; self.right = right; self.top = top
        }
    }

    public static let defaultDistance = 12
    /// The Windows edition's Snap Distance choices.
    public static let distances: [(points: Int, label: String)] = [
        (6, "Small (6 Pixels)"), (12, "Medium (12 Pixels)"), (24, "Large (24 Pixels)"),
    ]

    public static func normalizeDistance(_ points: Int) -> Int {
        distances.contains { $0.points == points } ? points : defaultDistance
    }

    /// Where the window settles once a drag ends: each edge within `distance` of the screen's edge, or past it by no more than
    /// `hold`, is put on it. An axis pushed further than `hold` is left alone (the window was meant to go to another screen).
    public static func settle(_ w: Box, in area: Box, distance: Double, hold: Double) -> (dx: Double, dy: Double) {
        (axis(w.left, w.right, area.left, area.right, distance, hold),
         axis(w.bottom, w.top, area.bottom, area.top, distance, hold))
    }

    /// Where a resized window settles: only the edges that moved snap, the others stay.
    public static func settleResize(_ w: Box, moved: (left: Bool, bottom: Bool, right: Bool, top: Bool), in area: Box,
                                    distance: Double, hold: Double) -> Box {
        var r = w
        func near(_ inside: Double) -> Bool { inside >= -hold && inside <= distance }
        if moved.left, near(w.left - area.left) { r.left = area.left }
        if moved.right, near(area.right - w.right) { r.right = area.right }
        if moved.bottom, near(w.bottom - area.bottom) { r.bottom = area.bottom }
        if moved.top, near(area.top - w.top) { r.top = area.top }
        return r
    }

    private static func axis(_ low: Double, _ high: Double, _ areaLow: Double, _ areaHigh: Double,
                             _ distance: Double, _ hold: Double) -> Double {
        let inLow = low - areaLow, inHigh = areaHigh - high
        if inLow < -hold || inHigh < -hold { return 0 }
        let snapLow = inLow <= distance, snapHigh = inHigh <= distance
        if snapLow && snapHigh {
            if inLow + inHigh <= 0 { return -inLow }
            return abs(inLow) <= abs(inHigh) ? -inLow : inHigh
        }
        if snapLow { return -inLow }
        if snapHigh { return inHigh }
        return 0
    }
}
