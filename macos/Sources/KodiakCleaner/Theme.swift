import AppKit
import CoreText
import KodiakCore
import SwiftUI

/// The chosen color scheme and mode as SwiftUI colors and fonts. Every color comes from KodiakCore's Themes tables;
/// pages use these names and never a color of their own.
struct Theme {
    let scheme: String
    let dark: Bool
    /// Medium (Windows 0.9.78): the in-between mode; `dark` is true too, since its text is light.
    let medium: Bool
    let tokens: [String: String]
    let radius: CGFloat
    let radiusCard: CGFloat
    let displayFont: String
    let bodyFont: String
    /// Settings > Appearance > Text Size as a factor (1 = 100%); every font is multiplied by it.
    let scale: CGFloat
    /// Page edge padding: tighter at Settings > Appearance > Size > Compact (Windows 0.9.61).
    let pagePadding: CGFloat
    /// Settings > Appearance > Window Style as drawn (Windows 0.9.78): its fills for the window, sidebar and cards.
    let windowStyle: String
    let look: WindowLooks.Paint
    /// Glass Backdrop: "mica" or "acrylic".
    let glassBackdrop: String
    var isGlass: Bool { WindowLooks.isGlass(windowStyle) }
    /// Liquid Glass Accent (Windows 0.9.78): the glass for buttons, switches, chips and card edges, or nil with the switch off.
    let glass: LiquidAccent.Glass?

    init(scheme: String, dark: Bool, accent: String, systemAccent: String?, scale: CGFloat = 1, pagePadding: CGFloat = 28,
         medium: Bool = false, nightLight: Int = 0, windowStyle: String = "solid", glassBackdrop: String = "mica",
         liquidAccent: Bool = false) {
        self.scheme = scheme
        self.scale = scale
        self.pagePadding = pagePadding
        self.dark = dark || medium
        self.medium = medium
        tokens = Themes.tokensFor(scheme, dark: dark, accent: accent, systemAccentColor: systemAccent, medium: medium,
                                  nightLight: nightLight)
        let info = Themes.schemes[scheme] ?? Themes.schemes["honey"]!
        self.windowStyle = windowStyle
        self.glassBackdrop = glassBackdrop
        look = WindowLooks.paint(windowStyle, tokens)
        glass = liquidAccent ? LiquidAccent.paint(tokens, dark: dark || medium) : nil
        radius = look.radius.map { CGFloat($0) } ?? info.radius
        radiusCard = look.radiusCard.map { CGFloat($0) } ?? info.radiusCard
        displayFont = info.displayFont
        bodyFont = info.bodyFont
    }

    /// A Window Style fill as a SwiftUI style: a color or a linear gradient.
    static func fill(_ f: WindowLooks.Fill) -> AnyShapeStyle {
        if f.isSolid { return AnyShapeStyle(color(f.stops[0].color)) }
        return AnyShapeStyle(LinearGradient(stops: f.stops.map { Gradient.Stop(color: color($0.color), location: CGFloat($0.at)) },
                                            startPoint: UnitPoint(x: CGFloat(f.from.x), y: CGFloat(f.from.y)), endPoint: UnitPoint(x: CGFloat(f.to.x), y: CGFloat(f.to.y))))
    }

    var windowFill: AnyShapeStyle { Theme.fill(look.window) }
    var sidebarFill: AnyShapeStyle { Theme.fill(look.sidebar) }
    var cardFill: AnyShapeStyle { Theme.fill(look.card) }
    var cardBorder: Color { Theme.color(look.cardBorder) }

    /// Liquid Glass Accent fills: top to bottom (tinted or clear glass) and the knob's pearl (top left to bottom right).
    static func glassFill(_ stops: [String], at: [CGFloat] = [0, 0.6, 1]) -> AnyShapeStyle {
        AnyShapeStyle(LinearGradient(stops: zip(stops, at).map { Gradient.Stop(color: color($0), location: $1) }, startPoint: .top, endPoint: .bottom))
    }

    /// The glass rim: lit at the top left, pearl at the bottom right.
    var glassRim: AnyShapeStyle {
        guard let glass else { return AnyShapeStyle(Color.clear) }
        return AnyShapeStyle(LinearGradient(colors: [Theme.color(glass.rimHigh), Theme.color(glass.edge), Theme.color(glass.rimLow)],
                                            startPoint: .topLeading, endPoint: .bottomTrailing))
    }

    static func color(_ token: String) -> Color {
        let c = Themes.parse(token)
        return Color(.sRGB, red: c.r / 255, green: c.g / 255, blue: c.b / 255, opacity: c.a)
    }

    subscript(_ name: String) -> Color { tokens[name].map(Theme.color) ?? .clear }

    var bg: Color { self["bg"] }
    var surface: Color { self["surface"] }
    var surfaceAlt: Color { self["surface_alt"] }
    var rowAlt: Color { self["row_alt"] }
    var rowHover: Color { self["row_hover"] }
    var rowLine: Color { self["row_line"] }
    var line: Color { self["line"] }
    /// The title bar's color: the page a step darker, or lighter on a near-black page (Ted, 2026-12-19).
    var titleBarHex: String { Themes.titleBarShade(tokens["bg"] ?? tokens["surface"] ?? "", dark: dark) }
    var text: Color { self["text"] }
    var muted: Color { self["muted"] }
    var link: Color { self["link"] }
    var primary: Color { self["primary"] }
    var onPrimary: Color { self["on_primary"] }
    var accent: Color { self["accent"] }
    var accentText: Color { self["accent_text"] }
    var accentTint: Color { self["accent_tint"] }
    var success: Color { self["success"] }
    var toggleOn: Color { self["toggle_on"] }
    var controlBorder: Color { self["control_border"] }
    var focusRing: Color { self["focus_ring"] }
    var warnBg: Color { self["warn_bg"] }
    var warnText: Color { self["warn_text"] }
    var warnBorder: Color { self["warn_border"] }
    var danger: Color { self["danger"] }
    var dangerBg: Color { self["danger_bg"] }
    var dangerFg: Color { self["danger_fg"] }
    var dangerBorder: Color { self["danger_border"] }
    /// The big red scan button's glass and gradient outline (Ted, 2026-12-23 22:43Z), from this theme's own red.
    var scanLook: ScanButtonLook.Look { ScanButtonLook.paint(dangerBg: tokens["danger_bg"] ?? "#C2362B", dangerFg: tokens["danger_fg"] ?? "#FFFFFF") }
    var chipBg: Color { self["chip_bg"] }
    var chipText: Color { self["chip_text"] }
    var brand1: Color { self["brand_1"] }
    var brand2: Color { self["brand_2"] }
    /// Hazard stripes are the same black and yellow in every scheme (as the Windows edition's HazardYellow/HazardBlack).
    /// Good news (Windows 0.9.64 GoodBadge): a green circle with a white checkmark, the same greens in every scheme.
    var goodBadge: Color { Theme.color(dark ? "#37A05A" : "#2E7D46") }
    var onGoodBadge: Color { Theme.color("#FFFFFF") }
    var hazardYellow: Color { Theme.color("#F5C400") }
    var hazardBlack: Color { Theme.color("#1A1A1A") }

    /// Headings and text use the bundled Fredoka in every color scheme (Ted, 0.8.16), so switching never changes sizes.
    /// Bold text uses the real SemiBold face rather than a made-up bold.
    func display(_ size: CGFloat) -> Font {
        .custom("Fredoka-SemiBold", size: size * scale)
    }

    func body(_ size: CGFloat = 13, weight: Font.Weight = .regular) -> Font {
        .custom([.semibold, .bold, .heavy, .black].contains(weight) ? "Fredoka-SemiBold" : "Fredoka-Regular", size: size * scale)
    }

    /// Registers the bundled Fredoka faces for this app only (nothing is installed on the Mac).
    static func registerFonts() {
        for name in ["Fredoka-Regular.ttf", "Fredoka-SemiBold.ttf"] {
            guard let path = Resources.path("Fonts/" + name) else { continue }
            CTFontManagerRegisterFontsForURL(URL(fileURLWithPath: path) as CFURL, .process, nil)
        }
    }

    /// The accent color chosen in System Settings, as #RRGGBB, for the macOS swatch.
    static func systemAccentHex() -> String? {
        guard let color = NSColor.controlAccentColor.usingColorSpace(.sRGB) else { return nil }
        return String(format: "#%02X%02X%02X", Int(color.redComponent * 255 + 0.5), Int(color.greenComponent * 255 + 0.5),
                      Int(color.blueComponent * 255 + 0.5))
    }
}

private struct ThemeKey: EnvironmentKey {
    static let defaultValue = Theme(scheme: "honey", dark: false, accent: "", systemAccent: nil)
}

extension EnvironmentValues {
    var theme: Theme {
        get { self[ThemeKey.self] }
        set { self[ThemeKey.self] = newValue }
    }
}
