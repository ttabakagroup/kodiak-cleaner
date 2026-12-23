import Foundation

/// Liquid Glass Accent (Ted, 2026-12-20: "Liquid Glass should be available in any color, just a toggle to enable it"), as Windows
/// 0.9.78 Core LiquidAccent and Linux themes.liquid_accent, with the same numbers: one switch under Accent Color draws buttons,
/// switches, chips and picked segments as clear, pearly glass tinted with the accent in use, any color, and gives cards a pearly rim.
/// Separate from Window Style. Labels are held at 4.5:1 and a switch's knob at 3:1 over the card and the page.
public enum LiquidAccent {
    public static let pearlPink = "#FFE4F1", pearlLilac = "#ECE4FF", pearlSky = "#E0F0FF", white = "#FFFFFF", knobDark = "#F4F2F8"
    public static let tintTop = 0.86, tintBottom = 0.94, clearTop = 0.62, clearBottom = 0.50, chipAlpha = 0.80

    public struct Glass {
        /// Top to bottom: lighter top, see-through middle, a bottom that catches the light (rgba strings).
        public var primary, toggle, clear, chip, knob: [String]
        /// The rim: lit at the top left, pearl at the bottom right; edge is the line around a plain button and card.
        public var rimHigh, rimLow, edge: String
    }

    static func isLight(_ c: String) -> Bool { Themes.contrast(c, "#000000") > Themes.contrast(c, white) }

    static func toward(_ c: String, _ target: String, _ ok: (String) -> Bool) -> String {
        var keep = 1.0
        while keep > 0.02 {
            let moved = WindowLooks.mix(c, target, keep)
            if ok(moved) { return moved }
            keep -= 0.03
        }
        return target
    }

    public static func tintStops(_ c: String, lightLabel: Bool) -> [String] {
        [WindowLooks.alpha(WindowLooks.mix(c, white, lightLabel ? 0.90 : 0.94), tintTop),
         WindowLooks.alpha(c, tintBottom - 0.04),
         WindowLooks.alpha(WindowLooks.mix(c, white, 0.92), tintBottom)]
    }

    static func clear(_ surface: String, _ alpha: Double, text: String, grounds: [String], dark: Bool) -> String {
        var keep = dark ? 0.90 : 0.55
        while keep <= 1.001 {
            var a = alpha
            while a <= 1.001 {
                let fill = WindowLooks.alpha(WindowLooks.mix(surface, white, min(keep, 1)), min(a, 1))
                if grounds.allSatisfy({ Themes.contrast(text, Themes.over(fill, $0)) >= 4.5 }) { return fill }
                a += 0.04
            }
            keep += 0.03
        }
        return surface
    }

    /// The glass from the theme's tokens (after the accent and Night Light).
    public static func paint(_ t: [String: String], dark: Bool) -> Glass {
        let surface = t["surface"] ?? white, text = t["text"] ?? "#000000", onPrimary = t["on_primary"] ?? white
        let grounds = [surface, t["bg"] ?? surface]
        let lightLabel = isLight(onPrimary)
        let primary = toward(t["primary"] ?? surface, lightLabel ? "#000000" : white) { c in
            grounds.allSatisfy { g in tintStops(c, lightLabel: lightLabel).allSatisfy { Themes.contrast(onPrimary, Themes.over($0, g)) >= 4.5 } }
        }
        let baseToggle = t["toggle_on"] ?? t["accent"] ?? surface
        var knob = dark ? knobDark : white
        if Themes.contrast(knob, baseToggle) < Themes.contrast(surface, baseToggle) { knob = surface }
        let lightKnob = isLight(knob)
        let knobs = lightKnob ? [knob, WindowLooks.mix(knob, pearlPink, 0.55), WindowLooks.mix(knob, pearlSky, 0.55)] : [knob]
        let toggle = toward(baseToggle, lightKnob ? "#000000" : white) { c in
            grounds.allSatisfy { g in tintStops(c, lightLabel: lightKnob).allSatisfy { s in knobs.allSatisfy { Themes.contrast($0, Themes.over(s, g)) >= 3 } } }
        }
        let clearTopFill = clear(surface, clearTop, text: text, grounds: grounds, dark: dark)
        let clearBottomFill = clear(surface, clearBottom, text: text, grounds: grounds, dark: dark)
        let chipText = t["chip_text"] ?? text, chip = t["chip_bg"] ?? surface
        let chipTop = isLight(chipText) ? chip : WindowLooks.mix(chip, white, 0.86)
        var a = chipAlpha
        while a < 1 && !grounds.allSatisfy({ g in [chipTop, chip].allSatisfy { Themes.contrast(chipText, Themes.over(WindowLooks.alpha($0, a), g)) >= 4.5 } }) {
            a += 0.02
        }
        a = min(a, 1)
        let accent = t["accent"] ?? surface, line = t["line"] ?? surface
        let pearl1 = WindowLooks.mix(pearlPink, accent, 0.85), pearl2 = WindowLooks.mix(pearlSky, accent, 0.85)
        return Glass(primary: tintStops(primary, lightLabel: lightLabel), toggle: tintStops(toggle, lightLabel: lightKnob),
                     clear: [clearTopFill, clearBottomFill, clearBottomFill], chip: [WindowLooks.alpha(chipTop, a), WindowLooks.alpha(chip, a)],
                     knob: knobs, rimHigh: WindowLooks.alpha(white, dark ? 0.55 : 0.85), rimLow: WindowLooks.alpha(pearl2, dark ? 0.38 : 0.60),
                     edge: dark ? WindowLooks.alpha(pearl1, 0.22) : WindowLooks.alpha(WindowLooks.mix(pearl1, line, 0.5), 0.80))
    }
}

/// The big red scan button (Troubleshooter's Find the Cause) as glass with a gradient outline (Ted, 2026-12-23 22:43Z: "an outline
/// for the button, maybe a gradient outline ... cleaner, better, and more beautiful, maybe glass-like"). The same numbers as
/// Windows' ScanButtonLook and Linux's themes.scan_button: worked out from danger_bg, the label held at 4.5:1 over every part of
/// the face.
public enum ScanButtonLook {
    public static let faceTop = 0.86, faceBottom = 0.80, ringLight = 0.62, ringDark = 0.60, sheenTop = 0.24, halo = 0.10

    public struct Look: Equatable, Sendable {
        public var face: [String]    // top, middle, bottom
        public var sheen: [String]   // top, clear
        public var ring: [String]    // top left to bottom right
        public var halo: String
    }

    /// The face from top to bottom: lighter, the color itself, a little deeper (only a touch under a dark label).
    public static func face(_ red: String, lightLabel: Bool = true) -> [String] {
        [WindowLooks.mix(red, LiquidAccent.white, faceTop), red, WindowLooks.mix(red, "#000000", lightLabel ? faceBottom : 0.96)]
    }

    public static func paint(dangerBg: String, dangerFg: String) -> Look {
        let light = LiquidAccent.isLight(dangerFg)
        let red = LiquidAccent.toward(dangerBg, light ? "#000000" : LiquidAccent.white) { c in
            face(c, lightLabel: light).allSatisfy { Themes.contrast(dangerFg, $0) >= 4.5 }
        }
        let pearl = WindowLooks.mix(LiquidAccent.pearlPink, red, 0.30)
        return Look(face: face(red, lightLabel: light),
                    sheen: [WindowLooks.alpha(LiquidAccent.white, sheenTop), WindowLooks.alpha(LiquidAccent.white, 0)],
                    ring: [WindowLooks.mix(red, LiquidAccent.white, ringLight), pearl, red, WindowLooks.mix(red, "#000000", ringDark)],
                    halo: WindowLooks.alpha(red, halo))
    }
}
