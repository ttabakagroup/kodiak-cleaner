import Foundation

/// Window Style (Windows 0.9.78, Ted 2026-12-19, from Kodiak Snap): how the window's background, sidebar and cards are drawn. The same
/// five styles, names and numbers as the Windows edition's Core WindowLooks. Solid is the default; Gradient adds soft accent tints; the
/// glass styles (Supporter) let the desktop show through macOS's own frosted material: Glass, Gradient Glass and Liquid Glass (rounder
/// corners, bright edges and a soft light that follows the pointer).
public enum WindowLooks {
    public static let styles: [(key: String, name: String, about: String)] = [
        ("solid", "Solid", "Clean and opaque"),
        ("gradient", "Gradient", "Soft accent tints"),
        ("glass", "Glass", "Frosted, see-through"),
        ("gradient-glass", "Gradient Glass", "Frosted with tints"),
        ("liquid-glass", "Liquid Glass", "Rounded, bright edges"),
    ]
    public static let glassStyles: Set<String> = ["glass", "gradient-glass", "liquid-glass"]
    /// Glass Backdrop (sub-setting): Mica (soft, the usual choice) or Acrylic (more see-through). On the Mac these pick between the
    /// window-background and HUD materials.
    public static let backdrops: [(key: String, name: String)] = [("mica", "Mica (Soft)"), ("acrylic", "Acrylic (See-Through)")]

    public static func isGlass(_ style: String) -> Bool { glassStyles.contains(style) }

    /// The style actually drawn: the glass styles need a Supporter code (and Reduce Transparency off); otherwise Gradient Glass falls
    /// back to Gradient and the others to Solid, as on Windows.
    public static func effective(_ style: String, supporter: Bool, glassAvailable: Bool = true) -> String {
        guard styles.contains(where: { $0.key == style }) else { return "solid" }
        if !isGlass(style) || (supporter && glassAvailable) { return style }
        return style == "gradient-glass" ? "gradient" : "solid"
    }

    /// The system backdrop behind a glass window follows the light or dark mode; these are a little past its extremes.
    public static let lightBackdrops = ["#FFFFFF", "#D4D4D4"]
    public static let darkBackdrops = ["#000000", "#3A3A3A"]
    public static let glassWindow = 0.78, glassSidebar = 0.72, glassCard = 0.86, liquidCardTop = 0.90, liquidCardBottom = 0.84

    /// A fill: one color or a gradient (colors as #RRGGBB or rgba(...)), from and to as unit points.
    public struct Fill: Equatable {
        public var stops: [(color: String, at: Double)]
        public var from: (x: Double, y: Double)
        public var to: (x: Double, y: Double)
        public var isSolid: Bool { stops.count == 1 }
        static func solid(_ c: String) -> Fill { Fill(stops: [(c, 0)], from: (0, 0), to: (1, 1)) }
        public static func == (a: Fill, b: Fill) -> Bool {
            a.stops.map(\.color) == b.stops.map(\.color) && a.stops.map(\.at) == b.stops.map(\.at)
        }
    }

    public struct Paint {
        public var window, sidebar, card: Fill
        public var cardBorder: String
        public var radius: Double?, radiusCard: Double?
        public var pointerLight: String?
    }

    /// The fills for a style from the theme's tokens (bg, surface, accent, primary, line, text, muted): the same stops as Windows, each
    /// tint or see-through fill held back until text and muted text read at 4.5:1 on it (over the system backdrop).
    public static func paint(_ style: String, _ t: [String: String]) -> Paint {
        let bg = t["bg"] ?? "#FFFFFF", surface = t["surface"] ?? bg, accent = t["accent"] ?? bg, primary = t["primary"] ?? accent
        let line = t["line"] ?? surface
        let texts = [t["text"] ?? "#000000", t["muted"] ?? t["text"] ?? "#000000"]
        let backdrops = Themes.contrast(bg, "#000000") > Themes.contrast(bg, "#FFFFFF") ? lightBackdrops : darkBackdrops
        func mix(_ a: String, _ b: String, _ start: Double) -> String {
            var share = start
            while share < 1 {
                let m = WindowLooks.mix(a, b, share)
                if texts.allSatisfy({ Themes.contrast($0, m) >= 4.5 }) { return m }
                share += 0.02
            }
            return a
        }
        func see(_ color: String, _ start: Double) -> String {
            var opacity = start
            while opacity < 1 {
                let c = alpha(color, opacity)
                if backdrops.allSatisfy({ b in texts.allSatisfy { Themes.contrast($0, Themes.over(c, b)) >= 4.5 } }) { return c }
                opacity += 0.02
            }
            return color
        }
        let tr = (x: 1.0, y: 0.0), bl = (x: 0.0, y: 1.0), tl = (x: 0.0, y: 0.0), br = (x: 1.0, y: 1.0)
        let top = (x: 0.5, y: 0.0), bottom = (x: 0.5, y: 1.0)
        let edge = alpha(line, 0.80)
        switch style {
        case "gradient":
            return Paint(window: Fill(stops: [(mix(bg, accent, 0.80), 0), (bg, 0.55), (mix(bg, primary, 0.88), 1)], from: tr, to: bl),
                         sidebar: Fill(stops: [(mix(surface, accent, 0.84), 0), (surface, 0.70)], from: top, to: bottom),
                         card: Fill(stops: [(mix(surface, accent, 0.86), 0), (surface, 0.60)], from: tl, to: br),
                         cardBorder: line, radius: nil, radiusCard: nil, pointerLight: nil)
        case "glass":
            return Paint(window: .solid(see(bg, glassWindow)), sidebar: .solid(see(surface, glassSidebar)), card: .solid(see(surface, glassCard)),
                         cardBorder: edge, radius: nil, radiusCard: nil, pointerLight: nil)
        case "gradient-glass":
            return Paint(window: Fill(stops: [(see(mix(bg, accent, 0.84), glassWindow), 0), (see(bg, glassWindow), 0.45),
                                              (see(mix(bg, accent, 0.80), glassWindow), 1)], from: tl, to: br),
                         sidebar: Fill(stops: [(see(mix(surface, accent, 0.86), glassSidebar), 0), (see(surface, glassSidebar), 0.70)], from: top, to: bottom),
                         card: Fill(stops: [(see(mix(surface, accent, 0.90), glassCard), 0), (see(surface, glassCard), 0.55)], from: tl, to: br),
                         cardBorder: edge, radius: nil, radiusCard: nil, pointerLight: nil)
        case "liquid-glass":
            return Paint(window: .solid(see(bg, glassWindow)), sidebar: .solid(see(surface, glassSidebar)),
                         card: Fill(stops: [(see(surface, liquidCardTop), 0), (see(surface, liquidCardBottom), 1)], from: tl, to: br),
                         cardBorder: alpha(WindowLooks.mix("#FFFFFF", accent, 0.82), 0.60), radius: 18, radiusCard: 30,
                         pointerLight: see(mix(surface, "#FFFFFF", 0.80), liquidCardTop))
        default:
            return Paint(window: .solid(bg), sidebar: .solid(surface), card: .solid(surface), cardBorder: line, radius: nil, radiusCard: nil,
                         pointerLight: nil)
        }
    }

    /// a mixed with b, keeping share of a (CSS color-mix).
    public static func mix(_ a: String, _ b: String, _ share: Double) -> String {
        let x = Themes.parse(a), y = Themes.parse(b)
        return Themes.hex(x.r * share + y.r * (1 - share), x.g * share + y.g * (1 - share), x.b * share + y.b * (1 - share))
    }

    /// A color with the given opacity, as rgba(r, g, b, a) (the form Themes.parse reads).
    public static func alpha(_ color: String, _ opacity: Double) -> String {
        let c = Themes.parse(color)
        let a = (min(1, max(0, opacity * c.a)) * 100).rounded() / 100
        return "rgba(\(Int(c.r.rounded())), \(Int(c.g.rounded())), \(Int(c.b.rounded())), \(a))"
    }
}
