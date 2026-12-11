import AppKit
import KodiakCore

/// Snap the Window to Screen Edges (Windows 0.9.69, Ted 2026-12-11; rules in KodiakCore `WindowSnap`). macOS moves a window
/// itself while it is dragged and an app can't hold it mid-drag, so the Mac edition settles it the moment the drag or resize
/// ends: edges near the screen's visible frame (clear of the menu bar and Dock) snap onto it, and a window pushed only a little
/// past onto another screen is pulled back onto the screen it started on. Holding Shift when letting go leaves it where it is.
@MainActor
final class WindowSnapper {
    static let shared = WindowSnapper()

    private var home: [ObjectIdentifier: NSRect] = [:]
    private var resizeStart: [ObjectIdentifier: NSRect] = [:]
    private var waiting: Set<ObjectIdentifier> = []
    private var settling = false

    func start() {
        let center = NotificationCenter.default
        center.addObserver(forName: NSWindow.willMoveNotification, object: nil, queue: .main) { note in
            MainActor.assumeIsolated {
                guard let window = Self.snappable(note.object) else { return }
                let id = ObjectIdentifier(window)
                if self.home[id] == nil { self.home[id] = window.screen?.visibleFrame }
            }
        }
        center.addObserver(forName: NSWindow.didMoveNotification, object: nil, queue: .main) { note in
            MainActor.assumeIsolated {
                guard !self.settling, let window = Self.snappable(note.object) else { return }
                self.waitForRelease(window)
            }
        }
        center.addObserver(forName: NSWindow.willStartLiveResizeNotification, object: nil, queue: .main) { note in
            MainActor.assumeIsolated {
                guard let window = Self.snappable(note.object) else { return }
                self.resizeStart[ObjectIdentifier(window)] = window.frame
                self.home[ObjectIdentifier(window)] = window.screen?.visibleFrame
            }
        }
        center.addObserver(forName: NSWindow.didEndLiveResizeNotification, object: nil, queue: .main) { note in
            MainActor.assumeIsolated {
                guard let window = Self.snappable(note.object) else { return }
                self.settleResize(window)
            }
        }
    }

    /// Only Kodiak Cleaner's own main windows: titled, resizable, not panels, sheets or the menu bar's pop-up.
    private static func snappable(_ object: Any?) -> NSWindow? {
        guard let window = object as? NSWindow, !(window is NSPanel), window.sheetParent == nil,
              window.styleMask.contains(.titled), window.styleMask.contains(.resizable), !Motion.still,
              AppModel.shared.settings.snapToEdges else { return nil }
        return window
    }

    private var pixels: (distance: Double, hold: Double) {
        let s = AppModel.shared.settings
        return (Double(WindowSnap.normalizeDistance(s.snapDistance)), s.snapHold.points)
    }

    private static func box(_ r: NSRect) -> WindowSnap.Box {
        WindowSnap.Box(left: r.minX, bottom: r.minY, right: r.maxX, top: r.maxY)
    }

    /// A move notice comes while the mouse is still down: check again shortly until it's let go, then settle once.
    private func waitForRelease(_ window: NSWindow) {
        let id = ObjectIdentifier(window)
        guard !waiting.contains(id) else { return }
        waiting.insert(id)
        func check() {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.06) { [weak window] in
                MainActor.assumeIsolated {
                    guard let window else { self.waiting.remove(id); return }
                    if NSEvent.pressedMouseButtons & 1 != 0 { check(); return }
                    self.waiting.remove(id)
                    self.settleMove(window)
                }
            }
        }
        check()
    }

    private func settleMove(_ window: NSWindow) {
        let id = ObjectIdentifier(window)
        defer { home[id] = nil }
        guard !NSEvent.modifierFlags.contains(.shift), window.styleMask.contains(.fullScreen) == false, !window.isZoomed else { return }
        let area = home[id] ?? window.screen?.visibleFrame
        guard let area else { return }
        let (distance, hold) = pixels
        let frame = window.frame
        var (dx, dy) = WindowSnap.settle(Self.box(frame), in: Self.box(area), distance: distance, hold: hold)
        // Let go onto another screen: line it up with that screen's edges too (no pulling back there).
        if let now = window.screen?.visibleFrame, now != area {
            let (ox, oy) = WindowSnap.settle(Self.box(frame.offsetBy(dx: dx, dy: dy)), in: Self.box(now), distance: distance, hold: 0)
            dx += ox; dy += oy
        }
        guard dx != 0 || dy != 0 else { return }
        settling = true
        window.setFrame(frame.offsetBy(dx: dx, dy: dy), display: true, animate: true)
        settling = false
    }

    private func settleResize(_ window: NSWindow) {
        let id = ObjectIdentifier(window)
        defer { resizeStart[id] = nil; home[id] = nil }
        guard !NSEvent.modifierFlags.contains(.shift), let before = resizeStart[id],
              let area = home[id] ?? window.screen?.visibleFrame else { return }
        let frame = window.frame
        let moved = (left: frame.minX != before.minX, bottom: frame.minY != before.minY,
                     right: frame.maxX != before.maxX, top: frame.maxY != before.maxY)
        let (distance, hold) = pixels
        let to = WindowSnap.settleResize(Self.box(frame), moved: moved, in: Self.box(area), distance: distance, hold: hold)
        let target = NSRect(x: to.left, y: to.bottom, width: to.right - to.left, height: to.top - to.bottom)
        guard target != frame, target.width >= window.minSize.width, target.height >= window.minSize.height else { return }
        settling = true
        window.setFrame(target, display: true, animate: true)
        settling = false
    }
}
