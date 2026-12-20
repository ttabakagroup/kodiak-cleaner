import Foundation

/// Your own accent colors (Windows 0.9.78 Core CustomAccents, Ted 2026-12-20: "a plus button at the end of the accent color to
/// let users create a swatch of any desired color"). Kept as #RRGGBB in the order added, at most `max` (the oldest goes); a custom
/// accent is saved in `accent` as its #RRGGBB, so swatch names and custom colors never clash. Shades still go through
/// Themes.accentTokens, so any color stays readable in every scheme and mode.
public enum CustomAccents {
    public static let max = 8

    /// "#RRGGBB" in capitals for "#rrggbb", "rrggbb", "#rgb" or "rgb"; nil for anything else.
    public static func normalize(_ text: String?) -> String? {
        var h = (text ?? "").trimmingCharacters(in: .whitespaces)
        if h.hasPrefix("#") { h.removeFirst() }
        if h.count == 3 { h = h.map { "\($0)\($0)" }.joined() }
        guard h.count == 6, h.allSatisfy({ $0.isHexDigit }) else { return nil }
        return "#" + h.uppercased()
    }

    public static func isCustom(_ name: String) -> Bool { name.hasPrefix("#") && normalize(name) != nil }

    /// Bad entries and repeats dropped, at most `max`, newest kept.
    public static func clean(_ colors: [String]) -> [String] {
        var out: [String] = []
        for c in colors { if let n = normalize(c), !out.contains(n) { out.append(n) } }
        return Array(out.suffix(max))
    }

    /// The list with the color added at the end (a color already there stays put), and the color; nil when it isn't one.
    public static func add(_ colors: [String], _ color: String) -> ([String], String?) {
        guard let n = normalize(color) else { return (colors, nil) }
        var out = clean(colors)
        if !out.contains(n) { out.append(n) }
        return (Array(out.suffix(max)), n)
    }

    /// The list without the color, and the accent to use: the scheme's own ("") when the removed color was in use.
    public static func remove(_ colors: [String], _ color: String, current: String) -> ([String], String) {
        let n = normalize(color)
        let out = colors.filter { normalize($0) != n }
        return (out, n != nil && isCustom(current) && normalize(current) == n ? "" : current)
    }

    /// Hue (0-360), strength (saturation) and brightness (lightness), 0-100, for the picker's sliders.
    public static func toHSL(_ color: String) -> (Double, Double, Double) {
        let (h, s, l) = Themes.toHSL(normalize(color) ?? fromHSL(0, 0, 0))
        return ((h * 3600).rounded() / 10, (s * 1000).rounded() / 10, (l * 1000).rounded() / 10)
    }

    public static func fromHSL(_ hue: Double, _ strength: Double, _ brightness: Double) -> String {
        let h = ((hue.truncatingRemainder(dividingBy: 360)) + 360).truncatingRemainder(dividingBy: 360) / 360
        return Themes.fromHSL(h, Swift.min(Swift.max(strength, 0), 100) / 100, Swift.min(Swift.max(brightness, 0), 100) / 100)
    }

    /// The words under the picker's preview.
    public static func adjustNote(_ picked: String, shades: [String: String]) -> String {
        let p = normalize(picked)
        return p == normalize(shades["accent"]) && p == normalize(shades["primary"])
            ? "Used exactly as picked."
            : "Made a little darker or lighter where needed, so text and buttons stay easy to read in this color scheme."
    }
}
