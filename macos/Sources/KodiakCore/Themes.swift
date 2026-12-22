import Foundation

/// Honey (default), Classic, Glacier and Lagoon color schemes, each light, medium and dark, plus the optional accent colors.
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
            radius: 10, radiusCard: 16, displayFont: "fredoka", bodyFont: "fredoka"),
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
            radius: 10, radiusCard: 16, displayFont: "fredoka", bodyFont: "fredoka"),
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
            radius: 10, radiusCard: 16, displayFont: "fredoka", bodyFont: "fredoka"),
    ]

    /// Color Scheme tiles, always in this order. Honey is free and the default; Classic, Glacier and Lagoon are Supporter themes.
    public static let schemeOrder = ["honey", "classic", "glacier", "lagoon"]
    public static let schemeNames = ["honey": "Honey", "classic": "Classic", "glacier": "Glacier", "lagoon": "Lagoon"]
    public static let schemeBlurbs = ["honey": "Warm cream and gold", "classic": "Crisp white and blue", "glacier": "Calm blue-gray",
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

    public static func accentNames(_ scheme: String, custom: [String] = []) -> [String] {
        [""] + [systemAccent] + accents.map(\.0).filter { $0 != schemeSwatch[scheme] } + custom
    }

    public static func effectiveAccent(_ scheme: String, _ accent: String) -> String {
        if CustomAccents.isCustom(accent) { return CustomAccents.normalize(accent)! }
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

    // Medium (Ted, 2026-12-19): the in-between mode. Each scheme's dark colors on mid-tone grounds (warm brown in Honey, slate blue
    // in Lagoon), with the text and control colors lightened only as far as they need to stay readable on them (the same colors as
    // the Windows edition's <Scheme>Medium.xaml and the Linux edition). Medium has light text, so it counts as dark.
    public static let mediumColors: [String: [String: String]] = [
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

    /// A scheme's table for a mode: Medium is its dark table with the medium colors laid over it.
    public static func table(_ scheme: String, dark: Bool, medium: Bool = false) -> [String: String] {
        let info = schemes[scheme] ?? schemes["honey"]!
        if medium { return info.dark.merging(mediumColors[scheme] ?? [:]) { _, new in new } }
        return dark ? info.dark : info.light
    }

    /// The full token table for a scheme and mode (medium: the in-between mode, which counts as dark), with an accent color laid
    /// over it when one is chosen.
    public static func tokensFor(_ scheme: String, dark: Bool, accent: String = "",
                                 systemAccentColor: String? = nil, medium: Bool = false, nightLight: Int = 0) -> [String: String] {
        let scheme = schemes[scheme] == nil ? "honey" : scheme
        var table = table(scheme, dark: dark, medium: medium)
        let dark = dark || medium
        let accent = effectiveAccent(scheme, accent)
        let base: String? = accent.isEmpty ? nil
            : accent == systemAccent ? (systemAccentColor ?? defaultSystemAccent)
            : CustomAccents.isCustom(accent) ? accent
            : accents.first(where: { $0.0 == accent })?.1
        if let base {
            table.merge(accentTokens(base, table: table, dark: dark)) { _, new in new }
            if scheme != "classic" { table["row_hover"] = table["accent_tint"] }
        }
        let lit = nightLight > 0 ? Themes.nightLight(table, level: nightLight) : table
        return readableTokens(lit, dark: dark)
    }

    public static let readableText = ["text", "muted", "link", "accent_text", "warn_text", "danger"]
    public static let readableGrounds = ["bg", "surface", "surface_alt", "row_alt", "row_hover", "accent_tint"]

    /// Text 4.5:1 on every ground it sits on, selected and hovered rows included (WCAG 2.1 audit, Ted 2026-12-22; the same rule as
    /// Windows' Core ReadableColors and the Linux edition's themes.readable_tokens). A text color under 4.5:1 is darkened (light)
    /// or lightened (dark and medium) only as far as it takes; one that passes is kept exactly. A very bright picked color can make
    /// a tint no text reads on, so the tint gets fainter until one does. Labels on button and success fills get 4.5:1, and
    /// ticked boxes keep 3:1 on a card.
    /// The color within 16 steps per channel of a #RRGGBB color that meets ok, closest first (Windows' ReadableColors.Nearest).
    static func nearest(_ color: String, _ ok: (String) -> Bool) -> String? {
        let c = parse(color)
        let r0 = Int(c.r), g0 = Int(c.g), b0 = Int(c.b)
        var best: String?
        var bestDistance = Int.max
        for dr in -16...16 {
            for dg in -16...16 {
                for db in -16...16 {
                    let distance = abs(dr) + abs(dg) + abs(db)
                    if distance >= bestDistance { continue }
                    let r = r0 + dr, g = g0 + dg, b = b0 + db
                    if r < 0 || r > 255 || g < 0 || g > 255 || b < 0 || b > 255 { continue }
                    let candidate = String(format: "#%02X%02X%02X", r, g, b)
                    if ok(candidate) {
                        best = candidate
                        bestDistance = distance
                    }
                }
            }
        }
        return best
    }

    public static func readableTokens(_ input: [String: String], dark: Bool) -> [String: String] {
        var table = input
        guard let surface = table["surface"], parse(surface).a >= 1 else { return table }
        for _ in 0..<12 {
            let grounds = readableGrounds.compactMap { table[$0] }.map { over($0, surface) }
            var missed = false
            for key in readableText {
                guard let value = table[key], parse(value).a >= 1 else { continue }
                var against = grounds
                if key == "warn_text", let warnBg = table["warn_bg"] { against.append(over(warnBg, surface)) }
                let old = over(value, surface)
                let shade = fit(old, against: against, need: 4.5, darker: !dark)
                if against.allSatisfy({ contrast(shade, $0) >= 4.5 }) {
                    if shade != old.uppercased() { table[key] = shade }
                } else {
                    missed = true
                }
            }
            if !missed { break }
            for key in ["accent_tint", "row_hover"] {
                guard let value = table[key] else { continue }
                let c = parse(value)
                if c.a < 1 {
                    table[key] = String(format: "rgba(%d,%d,%d,%.2f)", Int(c.r), Int(c.g), Int(c.b), max(0.04, c.a - 0.03))
                }
            }
        }
        for (labelKey, fillKey) in [("on_primary", "primary"), ("danger_fg", "danger_bg")] {
            guard let label = table[labelKey], let fill = table[fillKey], parse(fill).a >= 1, contrast(label, fill) < 4.5 else { continue }
            let lightLabel = contrast(label, "#000000") > contrast(label, "#FFFFFF")
            let moved = fit(fill, against: [label], need: 4.5, darker: lightLabel)
            if contrast(label, moved) >= 4.5 { table[fillKey] = moved }
        }
        if let success = table["success"], let onSuccess = table["on_success"], parse(success).a >= 1, parse(onSuccess).a >= 1 {
            let fill0 = success.uppercased(), label0 = onSuccess.uppercased()
            let lightLabel = contrast(label0, "#000000") > contrast(label0, "#FFFFFF")
            var fill = fit(fill0, against: [surface], need: 3, darker: !dark)
            let label = fit(label0, against: [fill], need: 4.5, darker: !lightLabel)
            if contrast(label, fill) < 4.5 {
                let moved = fit(fill, against: [label], need: 4.5, darker: lightLabel)
                if contrast(moved, surface) >= 3 {
                    fill = moved
                } else if let near = nearest(fill, { contrast($0, label) >= 4.5 && contrast($0, surface) >= 3 }) {
                    // The room between both needs can be narrower than one lightness step (Glacier light, Warmest Night Light).
                    fill = near
                }
            }
            if contrast(label, fill) >= 4.5 || contrast(label, fill) > contrast(label0, fill0) {
                table["success"] = fill
                table["on_success"] = label
            }
        }
        return table
    }

    /// The color a swatch shows: the shade that accent gives in this scheme and mode.
    public static func swatchColor(_ accent: String, scheme: String, dark: Bool, systemAccentColor: String? = nil,
                                   medium: Bool = false) -> String {
        tokensFor(scheme, dark: dark, accent: accent, systemAccentColor: systemAccentColor, medium: medium)["accent"]!
    }

    /// The colors on each Color Scheme tile's strip (Ted, 0.8.15): primary, secondary and tertiary, a third each.
    /// The same theme colors as the Windows and Linux editions.
    public static let schemePreviewKeys = ["honey": ["primary", "accent", "bg"], "classic": ["primary", "text", "bg"],
                                           "glacier": ["primary", "chip_bg", "bg"], "lagoon": ["primary", "success", "bg"]]

    /// Three colors a Color Scheme tile shows: its primary, secondary and tertiary (the page background).
    public static func schemePreview(_ scheme: String, dark: Bool, medium: Bool = false) -> [String] {
        let table = table(scheme, dark: dark, medium: medium)
        return schemePreviewKeys[scheme]!.map { table[$0]! }
    }

    // MARK: Night Light (Windows 0.9.78, Ted 2026-12-19): a blue-light filter over light, medium or dark that keeps the scheme.
    // The same math as the Windows edition's Core NightLight and the Linux edition's themes.night_light.

    public static let nightLightLevels: [(Int, String)] = [(1, "Gentle"), (2, "Warm"), (3, "Warmest")]
    /// Green and blue gains: warm light at about 5000 K, 4300 K and 3400 K.
    public static let nightLightGains: [Int: (Double, Double)] = [1: (0.93, 0.83), 2: (0.86, 0.70), 3: (0.77, 0.53)]
    public static let nightLightPairs: [(String, String, Double)] = [
        ("text", "bg", 4.5), ("text", "surface", 4.5), ("text", "surface_alt", 4.5), ("text", "row_alt", 4.5),
        ("muted", "bg", 4.5), ("muted", "surface", 4.5), ("muted", "surface_alt", 4.5), ("muted", "row_alt", 4.5),
        ("link", "bg", 4.5), ("link", "surface", 4.5), ("link", "surface_alt", 4.5),
        ("accent_text", "bg", 4.5), ("accent_text", "surface", 4.5), ("on_primary", "primary", 4.5),
        ("danger", "bg", 4.5), ("danger", "surface", 4.5), ("danger_fg", "danger_bg", 4.5), ("warn_text", "warn_bg", 4.5),
        ("chip_text", "chip_bg", 4.5),
        ("control_border", "surface", 3), ("control_border", "surface_alt", 3), ("control_border", "bg", 3),
        ("focus_ring", "bg", 3), ("focus_ring", "surface", 3), ("focus_ring", "surface_alt", 3),
        ("toggle_on", "surface", 3), ("toggle_on", "surface_alt", 3), ("success", "surface", 3), ("on_success", "success", 3),
    ]

    private static func nlLin(_ v: Double) -> Double { let x = v / 255; return x <= 0.03928 ? x / 12.92 : pow((x + 0.055) / 1.055, 2.4) }
    private static func nlUnlin(_ v: Double) -> Double { 255 * (v <= 0.0031308 ? v * 12.92 : 1.055 * pow(v, 1 / 2.4) - 0.055) }
    private static func nlLum(_ c: [Double]) -> Double { 0.2126 * nlLin(c[0]) + 0.7152 * nlLin(c[1]) + 0.0722 * nlLin(c[2]) }

    /// Channels of #RRGGBB or rgba(r,g,b,a), and a function that writes new channels back in the same format (alpha kept).
    private static func nlParse(_ color: String) -> ([Double], ([Double]) -> String) {
        let t = color.trimmingCharacters(in: .whitespaces)
        func clamp(_ v: Double) -> Int { Int(max(0, min(255, v)) + 0.5) }
        if t.hasPrefix("rgba(") {
            let parts = t.dropFirst(5).dropLast().split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }
            let rgb = parts.prefix(3).map { Double($0) ?? 0 }
            let alpha = parts.count > 3 ? parts[3] : "1"
            return (rgb, { c in "rgba(\(clamp(c[0])),\(clamp(c[1])),\(clamp(c[2])),\(alpha))" })
        }
        let h = Array(t.hasPrefix("#") ? String(t.dropFirst()) : t)
        let rgb = stride(from: 0, to: 6, by: 2).map { Double(Int(String(h[$0..<$0 + 2]), radix: 16) ?? 0) }
        return (rgb, { c in "#" + c.map { String(format: "%02X", clamp($0)) }.joined() })
    }

    /// One color warmed: green and blue turned down, then brightened back toward its old brightness without changing hue.
    public static func nightLightColor(_ color: String, level: Int) -> String {
        let (c, write) = nlParse(color)
        let (gg, gb) = nightLightGains[level] ?? nightLightGains[2]!
        let before = nlLum(c)
        let lin = [nlLin(c[0]), nlLin(c[1] * gg), nlLin(c[2] * gb)]
        let after = 0.2126 * lin[0] + 0.7152 * lin[1] + 0.0722 * lin[2]
        var k = after > 0 ? before / after : 1
        let high = lin.max()!
        if high > 0 && high * k > 1 { k = 1 / high }
        return write(lin.map { nlUnlin($0 * k) })
    }

    private static func nlContrast(_ a: String, _ b: String) -> Double {
        let x = nlLum(nlParse(a).0), y = nlLum(nlParse(b).0)
        return (max(x, y) + 0.05) / (min(x, y) + 0.05)
    }

    private static func nlFit(_ fg: String, _ bg: String, _ target: Double) -> String {
        if nlContrast(fg, bg) >= target - 0.005 { return fg }
        let (c, write) = nlParse(fg)
        let darker = nlLum(nlParse(bg).0) > nlLum(c)
        let lin = c.map { nlLin($0) }
        var result = fg
        for i in 1...100 {
            let k = darker ? 1 - Double(i) * 0.01 : 1 + Double(i) * 0.03
            result = write(lin.map { nlUnlin(min(1, (darker ? $0 : max($0, 0.0005)) * k)) })
            if nlContrast(result, bg) >= target - 0.005 { return result }
        }
        return result
    }

    /// Every color of a token table warmed, with the pairs kept at least as readable as before (or as AA asks).
    public static func nightLight(_ colors: [String: String], level: Int) -> [String: String] {
        var warm = colors.mapValues { nightLightColor($0, level: level) }
        for _ in 0..<2 {
            for (fg, bg, need) in nightLightPairs {
                guard let f = warm[fg], let b = warm[bg], let f0 = colors[fg], let b0 = colors[bg] else { continue }
                warm[fg] = nlFit(f, b, min(need, nlContrast(f0, b0)))
            }
        }
        return warm
    }

    /// Whether Night Light shows now: always when on, or only between the two hours with Only at Night.
    public static func nightLightOn(enabled: Bool, onlyAtNight: Bool, from: Int, to: Int, hour: Int) -> Bool {
        if !enabled { return false }
        if !onlyAtNight || from == to { return true }
        return from < to ? (hour >= from && hour < to) : (hour >= from || hour < to)
    }

    /// The window's title bar color (Ted, 2026-12-19, all modes): the page a step darker (7% in light, 35% in medium), or on a
    /// near-black dark page a step lighter (8% toward white). The same as Windows' Core TitleBar.Shade.
    public static func titleBarShade(_ bg: String, dark: Bool) -> String {
        let (c, write) = nlParse(bg)
        let nearBlack = nlContrast(write(c), "#000000") < 1.5
        return write(c.map { !dark ? $0 * 0.93 : nearBlack ? $0 + (255 - $0) * 0.08 : $0 * 0.65 })
    }
}
