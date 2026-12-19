import Foundation

/// Honey (default), Classic, Glacier and Lagoon color schemes, each light, dusk and dark, one shared Night, plus the accent colors.
///
/// This is the only file that holds colors (tests/check_source.py enforces it). Only colors, fonts and corner radii
/// differ between schemes; the pages use the token names and never a color of their own.
public enum Themes {
    public static let tokens = [
        "bg", "surface", "surface_alt", "row_alt", "row_hover", "row_line", "column_divider", "line",
        "text", "muted", "link", "primary", "on_primary", "accent", "accent_text", "accent_tint",
        "success", "on_success", "toggle_on", "control_border", "focus_ring", "warn_bg", "warn_text", "warn_border",
        "danger", "danger_bg", "danger_fg", "danger_border", "chip_bg", "chip_text", "brand_1", "brand_2",
    ]

    public struct Scheme {
        public var light: [String: String]
        public var dark: [String: String]
        public var radius: Double
        public var radiusCard: Double
        /// "fredoka" in every scheme: one font for all text, so switching never changes sizes (Ted, 0.8.16).
        public var displayFont: String
        public var bodyFont: String
    }

    // The exact colors from Ted's build standard (assets/theme.css), the same tables as the Linux edition.
    public static let schemes: [String: Scheme] = [
        "honey": Scheme(
            light: ["bg": "#F5EFE6", "surface": "#FFFFFF", "surface_alt": "#FBF7F0", "row_alt": "#FBF7F0",
                    "row_hover": "rgba(217,164,65,0.18)", "row_line": "#E8DFD1", "column_divider": "#E8DFD1", "line": "#E8DFD1",
                    "text": "#3D2B1F", "muted": "#6F6152", "link": "#6B4A34", "primary": "#6B4A34", "on_primary": "#FFFFFF",
                    "accent": "#D9A441", "accent_text": "#86611E", "accent_tint": "rgba(217,164,65,0.18)", "success": "#7C9463",
                    "on_success": "#FFFFFF", "toggle_on": "#7C9463", "control_border": "#B27C4B", "focus_ring": "#86611E",
                    "warn_bg": "#F7DDD4", "warn_text": "#A6452F", "warn_border": "#F7DDD4", "danger": "#B4432E",
                    "danger_bg": "#B4432E", "danger_fg": "#FFFFFF", "danger_border": "#B4432E", "chip_bg": "#F6E6C8",
                    "chip_text": "#8A5A16", "brand_1": "#6B4A34", "brand_2": "#86611E"],
            dark: ["bg": "#1E1815", "surface": "#2C2420", "surface_alt": "#241D19", "row_alt": "#241D19",
                   "row_hover": "rgba(224,169,76,0.16)", "row_line": "#3A2F28", "column_divider": "#3A2F28", "line": "#3A2F28",
                   "text": "#EDE6DC", "muted": "#A69A8D", "link": "#E0A94C", "primary": "#EDE6DC", "on_primary": "#1E1815",
                   "accent": "#E0A94C", "accent_text": "#E0A94C", "accent_tint": "rgba(224,169,76,0.16)", "success": "#8FA876",
                   "on_success": "#1E1815", "toggle_on": "#8FA876", "control_border": "#7F6F5F", "focus_ring": "#E0A94C",
                   "warn_bg": "#4A2A22", "warn_text": "#F0A08A", "warn_border": "#4A2A22", "danger": "#F0A08A",
                   "danger_bg": "#B4432E", "danger_fg": "#FFFFFF", "danger_border": "#B4432E", "chip_bg": "#4A3A1D",
                   "chip_text": "#E8C176", "brand_1": "#EDE6DC", "brand_2": "#E0A94C"],
            radius: 10, radiusCard: 16, displayFont: "fredoka", bodyFont: "fredoka"),
        "classic": Scheme(
            light: ["bg": "#F5F6F8", "surface": "#FFFFFF", "surface_alt": "#F2F4F7", "row_alt": "#F1F4F8", "row_hover": "#E6EDF8",
                    "row_line": "#DCE1E7", "column_divider": "#9AA3AE", "line": "#E3E6EA", "text": "#1B1F24", "muted": "#5F6670",
                    "link": "#1D4ED8", "primary": "#2563EB", "on_primary": "#FFFFFF", "accent": "#2563EB", "accent_text": "#1D4ED8",
                    "accent_tint": "rgba(37,99,235,0.18)", "success": "#16A34A", "on_success": "#FFFFFF", "toggle_on": "#2563EB",
                    "control_border": "#828A95", "focus_ring": "#2563EB", "warn_bg": "#FFF4CE", "warn_text": "#5C4400",
                    "warn_border": "#D9B84A", "danger": "#C42B1C", "danger_bg": "#C42B1C", "danger_fg": "#FFFFFF",
                    "danger_border": "#C42B1C", "chip_bg": "#E8EEFD", "chip_text": "#1D4ED8", "brand_1": "#1B1F24",
                    "brand_2": "#2563EB"],
            dark: ["bg": "#1C1D21", "surface": "#25272C", "surface_alt": "#2D2F35", "row_alt": "#2E3036", "row_hover": "#363A42",
                   "row_line": "#3D4047", "column_divider": "#6E7580", "line": "#33363C", "text": "#F1F2F4", "muted": "#A3A9B2",
                   "link": "#7FA6F8", "primary": "#2563EB", "on_primary": "#FFFFFF", "accent": "#60A5FA", "accent_text": "#93BBFB",
                   "accent_tint": "rgba(59,130,246,0.25)", "success": "#22C55E", "on_success": "#0F1A12", "toggle_on": "#3B82F6",
                   "control_border": "#7B828C", "focus_ring": "#60A5FA", "warn_bg": "#3B3116", "warn_text": "#F3D98A",
                   "warn_border": "#8A7330", "danger": "#F87171", "danger_bg": "#DC2626", "danger_fg": "#FFFFFF",
                   "danger_border": "#DC2626", "chip_bg": "#23324D", "chip_text": "#93BBFB", "brand_1": "#F1F2F4",
                   "brand_2": "#60A5FA"],
            radius: 8, radiusCard: 10, displayFont: "fredoka", bodyFont: "fredoka"),
        "glacier": Scheme(
            light: ["bg": "#F1F3F3", "surface": "#F7F8F8", "surface_alt": "#EAEEEF", "row_alt": "#EAEEEF",
                    "row_hover": "rgba(108,147,166,0.16)", "row_line": "#D5DCDF", "column_divider": "#D5DCDF", "line": "#D5DCDF",
                    "text": "#4C5A63", "muted": "#6A6C64", "link": "#4A6F82", "primary": "#6C93A6", "on_primary": "#1E2528",
                    "accent": "#6C93A6", "accent_text": "#3E6072", "accent_tint": "rgba(108,147,166,0.16)", "success": "#6C93A6",
                    "on_success": "#1E2528", "toggle_on": "#4A6F82", "control_border": "#778992", "focus_ring": "#3E6072",
                    "warn_bg": "#F7F8F8", "warn_text": "#735750", "warn_border": "#8E7069", "danger": "#735750",
                    "danger_bg": "#F7F8F8", "danger_fg": "#735750", "danger_border": "#D5DCDF", "chip_bg": "#8FA39B",
                    "chip_text": "#26301F", "brand_1": "#4C5A63", "brand_2": "#4C5A63"],
            dark: ["bg": "#1E2528", "surface": "#252D31", "surface_alt": "#21292C", "row_alt": "#21292C",
                   "row_hover": "rgba(143,182,199,0.14)", "row_line": "#333D42", "column_divider": "#333D42", "line": "#333D42",
                   "text": "#EAEEEE", "muted": "#B7B9AE", "link": "#8FB6C7", "primary": "#8FB6C7", "on_primary": "#1E2528",
                   "accent": "#8FB6C7", "accent_text": "#8FB6C7", "accent_tint": "rgba(143,182,199,0.14)", "success": "#8FB6C7",
                   "on_success": "#1E2528", "toggle_on": "#8FB6C7", "control_border": "#AEB9BE", "focus_ring": "#8FB6C7",
                   "warn_bg": "#252D31", "warn_text": "#B39690", "warn_border": "#B39690", "danger": "#B39690",
                   "danger_bg": "#252D31", "danger_fg": "#B39690", "danger_border": "#333D42", "chip_bg": "#A9BDB4",
                   "chip_text": "#26301F", "brand_1": "#EAEEEE", "brand_2": "#EAEEEE"],
            radius: 6, radiusCard: 6, displayFont: "fredoka", bodyFont: "fredoka"),
        "lagoon": Scheme(
            light: ["bg": "#F2F7FB", "surface": "#FFFFFF", "surface_alt": "#E8F1F8", "row_alt": "#E8F1F8",
                    "row_hover": "rgba(10,132,214,0.16)", "row_line": "#D3E2EE", "column_divider": "#D3E2EE", "line": "#D3E2EE",
                    "text": "#0B1630", "muted": "#4A5B70", "link": "#0053FD", "primary": "#0053FD", "on_primary": "#FFFFFF",
                    "accent": "#0A84D6", "accent_text": "#0053FD", "accent_tint": "rgba(10,132,214,0.16)", "success": "#0B8378",
                    "on_success": "#FFFFFF", "toggle_on": "#0B8378", "control_border": "#6F87A0", "focus_ring": "#0053FD",
                    "warn_bg": "#FFF1E0", "warn_text": "#8A4B08", "warn_border": "#E9B97A", "danger": "#C2362B",
                    "danger_bg": "#C2362B", "danger_fg": "#FFFFFF", "danger_border": "#C2362B", "chip_bg": "#DCEFF8",
                    "chip_text": "#075A7A", "brand_1": "#0B1630", "brand_2": "#0053FD"],
            dark: ["bg": "#0A1424", "surface": "#111E33", "surface_alt": "#0D192C", "row_alt": "#0D192C",
                   "row_hover": "rgba(46,196,232,0.18)", "row_line": "#20324B", "column_divider": "#20324B", "line": "#20324B",
                   "text": "#E8F1F8", "muted": "#9FB3C8", "link": "#5CC6F2", "primary": "#5CC6F2", "on_primary": "#0A1424",
                   "accent": "#2EC4E8", "accent_text": "#5CC6F2", "accent_tint": "rgba(46,196,232,0.18)", "success": "#2DD4BF",
                   "on_success": "#0A1424", "toggle_on": "#2DD4BF", "control_border": "#5F7896", "focus_ring": "#5CC6F2",
                   "warn_bg": "#3A2A14", "warn_text": "#F6C88A", "warn_border": "#8A6A3A", "danger": "#FF8A80",
                   "danger_bg": "#C2362B", "danger_fg": "#FFFFFF", "danger_border": "#C2362B", "chip_bg": "#12324A",
                   "chip_text": "#8EDCF5", "brand_1": "#E8F1F8", "brand_2": "#5CC6F2"],
            radius: 12, radiusCard: 16, displayFont: "fredoka", bodyFont: "fredoka"),
    ]

    /// Color Scheme tiles, always in this order. Honey is free and the default; Classic, Glacier and Lagoon are Supporter themes.
    public static let schemeOrder = ["honey", "classic", "glacier", "lagoon"]
    public static let schemeNames = ["honey": "Honey", "classic": "Classic", "glacier": "Glacier", "lagoon": "Lagoon"]
    public static let schemeBlurbs = ["honey": "Warm cream and gold", "classic": "Crisp white and blue", "glacier": "Calm blue-grey",
                                      "lagoon": "Deep blue and clear water"]
    public static let supporterSchemes: Set<String> = ["classic", "glacier", "lagoon"]
    /// Ted's reasons for each scheme (Settings > Appearance > Why These Colors), word for word as in the Windows edition.
    public static let schemeReasons = [
        "honey": "is inspired by the bear behind Kodiak Cleaner. Its warm golds and creams are part of the Kodiak Cleaner brand.",
        "classic": "is my thank-you to supporters: a timeless, crisp white and blue that show a little class without getting in the way.",
        "glacier": "is another thank-you to supporters, with cool, calm blues inspired by the quiet beauty of glacier ice.",
        "lagoon": "is one more thank-you to supporters: fresh and clear like shallow water, with ocean blues and aqua, and deep water at night in dark mode.",
    ]

    /// Accent colors for everyone, in the standard's fixed order after the scheme's own accent (""). "macOS" follows
    /// the accent color chosen in System Settings, the Mac's equivalent of the standard's Windows swatch.
    public static let systemAccent = "macOS"
    public static let accents: [(String, String)] = [
        ("Blue", "#2563EB"), ("Teal", "#0D9488"), ("Green", "#16A34A"), ("Purple", "#7C3AED"),
        ("Pink", "#DB2777"), ("Orange", "#EA580C"), ("Slate", "#525F73"),
    ]
    /// Used for the macOS swatch when the system accent can't be read (it's Apple's default blue).
    public static let defaultSystemAccent = "#007AFF"
    static let renamedAccents = ["Graphite": "Slate"]
    /// A scheme whose own accent is one of the swatches (Classic is blue) hides that duplicate swatch.
    public static let schemeSwatch = ["classic": "Blue"]

    public static func accentNames(_ scheme: String) -> [String] {
        [""] + [systemAccent] + accents.map(\.0).filter { $0 != schemeSwatch[scheme] }
    }

    public static func effectiveAccent(_ scheme: String, _ accent: String) -> String {
        let accent = renamedAccents[accent] ?? accent
        if accent == systemAccent { return accent }
        if !accents.contains(where: { $0.0 == accent }) || accent == schemeSwatch[scheme] { return "" }
        return accent
    }

    // MARK: Color math (accentTokens() from the standard's accent.js, ported like the Linux edition's themes.py)

    public struct RGB: Equatable {
        public var r, g, b: Double
        public var a: Double = 1
    }

    public static func parse(_ color: String) -> RGB {
        let text = color.trimmingCharacters(in: .whitespaces)
        if text.hasPrefix("rgba(") {
            let parts = text.dropFirst(5).dropLast().split(separator: ",").map {
                Double($0.trimmingCharacters(in: .whitespaces)) ?? 0
            }
            return RGB(r: parts[0], g: parts[1], b: parts[2], a: parts[3])
        }
        let hex = text.hasPrefix("#") ? String(text.dropFirst()) : text
        let value = Int(hex, radix: 16) ?? 0
        return RGB(r: Double((value >> 16) & 0xFF), g: Double((value >> 8) & 0xFF), b: Double(value & 0xFF))
    }

    static func hex(_ r: Double, _ g: Double, _ b: Double) -> String {
        // JavaScript's Math.round rounds halves up.
        func channel(_ c: Double) -> Int { Int(max(0, min(255, c)) + 0.5) }
        return String(format: "#%02X%02X%02X", channel(r), channel(g), channel(b))
    }

    static func linear(_ v: Double) -> Double {
        let v = v / 255
        return v <= 0.03928 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4)
    }

    static func luminance(_ c: RGB) -> Double {
        0.2126 * linear(c.r) + 0.7152 * linear(c.g) + 0.0722 * linear(c.b)
    }

    /// WCAG contrast ratio between two colors.
    public static func contrast(_ a: String, _ b: String) -> Double {
        let x = luminance(parse(a)), y = luminance(parse(b))
        return (max(x, y) + 0.05) / (min(x, y) + 0.05)
    }

    /// A color as it looks drawn on a ground (handles the translucent rgba tokens).
    public static func over(_ color: String, _ ground: String) -> String {
        let fg = parse(color), bg = parse(ground)
        return hex(fg.r * fg.a + bg.r * (1 - fg.a), fg.g * fg.a + bg.g * (1 - fg.a), fg.b * fg.a + bg.b * (1 - fg.a))
    }

    static func toHSL(_ color: String) -> (Double, Double, Double) {
        let c = parse(color)
        let r = c.r / 255, g = c.g / 255, b = c.b / 255
        let high = max(r, g, b), low = min(r, g, b)
        let light = (high + low) / 2
        if high == low { return (0, 0, light) }
        let d = high - low
        let sat = light > 0.5 ? d / (2 - high - low) : d / (high + low)
        var hue: Double
        if high == r {
            hue = (g - b) / d + (g < b ? 6 : 0)
        } else if high == g {
            hue = (b - r) / d + 2
        } else {
            hue = (r - g) / d + 4
        }
        return (hue / 6, sat, light)
    }

    static func fromHSL(_ hue: Double, _ sat: Double, _ light: Double) -> String {
        if sat == 0 { return hex(light * 255, light * 255, light * 255) }
        let q = light < 0.5 ? light * (1 + sat) : light + sat - light * sat
        let p = 2 * light - q
        func channel(_ t: Double) -> Double {
            var t = t.truncatingRemainder(dividingBy: 1)
            t = (t + 1).truncatingRemainder(dividingBy: 1)
            if t < 1.0 / 6 { return p + (q - p) * 6 * t }
            if t < 1.0 / 2 { return q }
            if t < 2.0 / 3 { return p + (q - p) * (2.0 / 3 - t) * 6 }
            return p
        }
        return hex(channel(hue + 1.0 / 3) * 255, channel(hue) * 255, channel(hue - 1.0 / 3) * 255)
    }

    static func fit(_ color: String, against: [String], need: Double, darker: Bool) -> String {
        let color = color.uppercased()
        if against.allSatisfy({ contrast(color, $0) >= need }) { return color }
        var (hue, sat, light) = toHSL(color)
        for _ in 0..<200 {
            let candidate = fromHSL(hue, sat, light)
            if against.allSatisfy({ contrast(candidate, $0) >= need }) { return candidate }
            light = min(1, max(0, light + (darker ? -0.005 : 0.005)))
        }
        return darker ? "#000000" : "#FFFFFF"
    }

    /// Text on an accent fill (the loading screen, Windows 0.9.75): the scheme's own dark or light text-ready color (its page
    /// background and its text), whichever side the accent suits, darkened or lightened only as far as it takes to read 4.5:1.
    public static func textOnAccent(_ accent: String, _ first: String, _ second: String) -> String {
        let firstDarker = contrast(first, "#000000") < contrast(second, "#000000")
        let dark = firstDarker ? first : second, light = firstDarker ? second : first
        let useDark = contrast(accent, "#000000") >= contrast(accent, "#FFFFFF")
        return fit(useDark ? dark : light, against: [accent], need: 4.5, darker: useDark)
    }

    /// The accent's shades for one scheme and mode: keep hue and saturation, move only the lightness until every use
    /// meets WCAG 2.2 AA (fills, switches and the focus ring 3:1; links and accent text 4.5:1, also on the tint; white
    /// button labels 4.5:1 on the primary fill). A color that already passes is kept exactly.
    public static func accentTokens(_ base: String, table: [String: String], dark: Bool) -> [String: String] {
        let grounds = [table["bg"]!, table["surface"]!, table["surface_alt"]!]
        let darker = !dark
        let accent = fit(base, against: grounds, need: 3, darker: darker)
        let alpha = dark ? "0.24" : "0.18"
        let c = parse(accent)
        let tint = "rgba(\(Int(c.r)),\(Int(c.g)),\(Int(c.b)),\(alpha))"
        let accentText = fit(base, against: grounds + [over(tint, table["surface"]!)], need: 4.5, darker: darker)
        let primary = fit(base, against: ["#FFFFFF"], need: 4.5, darker: true)
        return ["accent": accent, "toggle_on": accent, "focus_ring": accent, "accent_text": accentText, "link": accentText,
                "accent_tint": tint, "primary": primary, "on_primary": "#FFFFFF"]
    }

    // Dusk (Ted, 2026-12-19): the in-between mode. Each scheme's dark colors on mid-tone grounds (warm brown in Honey, slate blue
    // in Lagoon), with the text and control colors lightened only as far as they need to stay readable on them (the same colors as
    // the Windows edition's <Scheme>Dusk.xaml and the Linux edition). Dusk has light text, so it counts as dark.
    public static let duskColors: [String: [String: String]] = [
        "honey": ["bg": "#463932", "surface": "#57453D", "surface_alt": "#4E3E35", "row_alt": "#4E3E35",
            "row_line": "#695141", "column_divider": "#695141", "line": "#695141", "warn_bg": "#754E44",
            "warn_border": "#754E44", "chip_bg": "#73603F", "muted": "#C2B6A9", "link": "#FFC96C",
            "accent_text": "#FFC96C", "danger": "#FFC0AA", "warn_text": "#FFC0AA", "chip_text": "#FFDB90",
            "control_border": "#AF8F7B", "brand_2": "#FFC96C", "focus_ring": "#FFC96C", "accent": "#FFC96C"],
        "classic": ["bg": "#3E4045", "surface": "#484B52", "surface_alt": "#51545C", "row_alt": "#52555D",
            "row_line": "#62666F", "column_divider": "#969FAD", "line": "#585C63", "warn_bg": "#625637",
            "warn_border": "#B79D52", "chip_bg": "#455878", "muted": "#C5CBD4", "link": "#A6CEFF",
            "accent_text": "#ABD3FF", "danger": "#FFA19D", "chip_text": "#ABD3FF", "control_border": "#9AA7B8",
            "focus_ring": "#62A7FC", "toggle_on": "#5FA6FF", "brand_2": "#62A7FC", "accent": "#62A7FC"],
        "glacier": ["bg": "#3F494E", "surface": "#475258", "surface_alt": "#424E52", "row_alt": "#424E52",
            "row_line": "#56646B", "column_divider": "#56646B", "line": "#56646B", "warn_bg": "#485257",
            "warn_border": "#C6A59F", "chip_bg": "#9EB4AA", "danger_bg": "#475258", "muted": "#C3C5BA", "link": "#B7DEEF",
            "accent_text": "#B7DEEF", "danger": "#D9BCB6", "danger_fg": "#D9BCB6", "warn_text": "#D9BCB6",
            "text": "#ECF0F0", "success": "#B7DEEF", "toggle_on": "#B7DEEF", "primary": "#B7DEEF", "focus_ring": "#B7DEEF",
            "brand_1": "#ECF0F0", "brand_2": "#ECF0F0", "accent": "#B7DEEF"],
        "lagoon": ["bg": "#28364C", "surface": "#30415E", "surface_alt": "#2B3C55", "row_alt": "#2B3C55",
            "row_line": "#405878", "column_divider": "#405878", "line": "#405878", "warn_bg": "#624E35",
            "warn_border": "#B8935D", "chip_bg": "#345875", "accent_text": "#6CD6FF", "control_border": "#6F8DB6",
            "link": "#6CD6FF", "brand_2": "#6CD6FF", "focus_ring": "#6CD6FF", "primary": "#6CD6FF"],
    ]

    // Night (Ted, 2026-12-19): a night light / blue-light filter look. Warm amber on near-black with almost no blue light, the same
    // colors in every scheme (corners and fonts stay the scheme's own) and no accent color laid over it. The same colors as the
    // Windows edition's <Scheme>Night.xaml and the Linux edition. It counts as dark.
    public static let nightColors: [String: String] = [
        "bg": "#17100A", "surface": "#231911", "surface_alt": "#1D150E", "row_alt": "#1D150E",
        "row_hover": "rgba(232,150,60,0.16)", "row_line": "#36281C", "column_divider": "#36281C", "line": "#36281C",
        "text": "#EFD2A6", "muted": "#C2A27A", "link": "#F2A65A", "primary": "#F2A65A", "on_primary": "#17100A",
        "accent": "#E8963C", "accent_text": "#F2A65A", "accent_tint": "rgba(232,150,60,0.16)", "success": "#B8B04E",
        "on_success": "#17100A", "toggle_on": "#E8963C", "control_border": "#8C6C4A", "focus_ring": "#F2A65A",
        "warn_bg": "#3A1E12", "warn_text": "#F5A27A", "warn_border": "#3A1E12", "danger": "#F5927A",
        "danger_bg": "#B4432E", "danger_fg": "#FFE8C8", "danger_border": "#B4432E", "chip_bg": "#3D2A14",
        "chip_text": "#F2C27A", "brand_1": "#EFD2A6", "brand_2": "#F2A65A",
    ]

    /// A scheme's table for a mode: Dusk is its dark table with the dusk colors laid over it, Night the same with the night colors.
    public static func table(_ scheme: String, dark: Bool, dusk: Bool = false, night: Bool = false) -> [String: String] {
        let info = schemes[scheme] ?? schemes["honey"]!
        if night { return info.dark.merging(nightColors) { _, new in new } }
        if dusk { return info.dark.merging(duskColors[scheme] ?? [:]) { _, new in new } }
        return dark ? info.dark : info.light
    }

    /// The full token table for a scheme and mode (dusk: the in-between mode; night: the warm low blue light mode; both count as
    /// dark), with an accent color laid over it when one is chosen. Night keeps its own colors and takes no accent color.
    public static func tokensFor(_ scheme: String, dark: Bool, accent: String = "",
                                 systemAccentColor: String? = nil, dusk: Bool = false, night: Bool = false) -> [String: String] {
        let scheme = schemes[scheme] == nil ? "honey" : scheme
        var table = table(scheme, dark: dark, dusk: dusk, night: night)
        let dark = dark || dusk || night
        let accent = night ? "" : effectiveAccent(scheme, accent)
        let base: String? = accent.isEmpty ? nil
            : accent == systemAccent ? (systemAccentColor ?? defaultSystemAccent)
            : accents.first(where: { $0.0 == accent })?.1
        if let base {
            table.merge(accentTokens(base, table: table, dark: dark)) { _, new in new }
            if scheme != "classic" { table["row_hover"] = table["accent_tint"] }
        }
        return table
    }

    /// The color a swatch shows: the shade that accent gives in this scheme and mode. Night takes no accent, so its swatches
    /// show the Dark shades.
    public static func swatchColor(_ accent: String, scheme: String, dark: Bool, systemAccentColor: String? = nil,
                                   dusk: Bool = false, night: Bool = false) -> String {
        tokensFor(scheme, dark: dark || night, accent: accent, systemAccentColor: systemAccentColor, dusk: dusk)["accent"]!
    }

    /// The colors on each Color Scheme tile's strip (Ted, 0.8.15): primary, secondary and tertiary, a third each.
    /// The same theme colors as the Windows and Linux editions.
    public static let schemePreviewKeys = ["honey": ["primary", "accent", "bg"], "classic": ["primary", "text", "bg"],
                                           "glacier": ["primary", "chip_bg", "bg"], "lagoon": ["primary", "success", "bg"]]

    /// Three colors a Color Scheme tile shows: its primary, secondary and tertiary (the page background). Night looks the same
    /// in every scheme, so its tiles show the Dark colors instead.
    public static func schemePreview(_ scheme: String, dark: Bool, dusk: Bool = false, night: Bool = false) -> [String] {
        let table = table(scheme, dark: dark || night, dusk: dusk)
        return schemePreviewKeys[scheme]!.map { table[$0]! }
    }
}
