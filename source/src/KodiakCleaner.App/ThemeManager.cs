using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace KodiakCleaner.App;

/// <summary>
/// Switches between the Honey (default), Classic, Glacier and Lagoon color schemes, each in light, medium or dark mode.
/// Only colors, fonts and corner radii change; layout stays the same. An optional accent color
/// (<see cref="AccentColors"/>) recolors buttons, links and highlights on top of either scheme.
/// </summary>
public static partial class ThemeManager
{
    public static bool IsDark { get; private set; }

    /// <summary>
    /// Medium (Ted, 2026-12-19): the in-between mode, mid-tone colors with light text. It counts as dark (<see cref="IsDark"/> is
    /// true), so accent shades, the title bar and everything else that asks for dark mode treat it like Dark.
    /// </summary>
    public static bool IsMedium { get; private set; }

    /// <summary>
    /// Night Light (Ted, 2026-12-19): a blue-light filter over Light, Medium or Dark. Every theme color, accent included, is warmed by
    /// Core <see cref="KodiakCleaner.Core.Appearance.NightLight"/>, so the scheme keeps its look with less blue light.
    /// </summary>
    public static bool NightLightOn { get; private set; }

    /// <summary>The theme file's mode part: Light, Medium or Dark.</summary>
    public static string Mode => IsMedium ? "Medium" : IsDark ? "Dark" : "Light";

    /// <summary>Which mode a setting shows: Light, Medium and Dark as chosen; Match Device follows Windows' app mode.</summary>
    public static AppTheme Resolve(AppTheme chosen, bool windowsLight) => chosen switch
    {
        AppTheme.System => windowsLight ? AppTheme.Light : AppTheme.Dark,
        _ => chosen,
    };

    /// <summary>The scheme actually showing: Classic, Glacier and Lagoon are Supporter themes, so they fall back to Honey otherwise.</summary>
    public static Palette ActivePalette => Settings.Current.Palette switch
    {
        Palette.Glacier when Supporter.IsSupporter => Palette.Glacier,
        Palette.Lagoon when Supporter.IsSupporter => Palette.Lagoon,
        Palette.Classic when Supporter.IsSupporter => Palette.Classic,
        _ => Palette.Honey,
    };

    /// <summary>The scheme's own accent before any accent color is applied (for the "Scheme" swatch).</summary>
    public static System.Windows.Media.Brush? SchemeAccent { get; private set; }

    /// <summary>The scheme's colors before any accent color is applied, so accent swatches show the shade each would get.</summary>
    public static ResourceDictionary? SchemeColors { get; private set; }

    /// <summary>Raised after colors change, so swatches can refresh.</summary>
    public static event Action? Applied;

    private static bool _listening;

    public static void Apply()
    {
        var s = Settings.Current;
        var mode = Resolve(s.Theme, s.Theme != AppTheme.System || WindowsUsesLightTheme());
        IsMedium = mode == AppTheme.Medium;
        IsDark = mode == AppTheme.Dark || IsMedium;

        var theme = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{ActivePalette}{Mode}.xaml"),
        };
        SchemeAccent = theme["Accent"] as System.Windows.Media.Brush;
        SchemeColors = new ResourceDictionary { Source = theme.Source };
        if (AccentColors.Effective(s.Accent, ActivePalette) is { Length: > 0 } accent) AccentColors.ApplyTo(theme, accent, IsDark);
        NightLightOn = KodiakCleaner.Core.Appearance.NightLight.IsOn(s.NightLight, s.NightLightOnlyAtNight, s.NightLightFrom, s.NightLightTo, DateTime.Now);
        if (NightLightOn) WarmColors(theme, s.NightLightWarmth);
        KeepTextReadable(theme);
        ScheduleNightLight();
        ApplyWindowLook(theme);
        ApplyLiquidAccent(theme, s.LiquidAccent);
        ApplyScanButton(theme);
        AddConcentricRadii(theme);
        Application.Current.Resources.MergedDictionaries[0] = theme;

        foreach (Window w in Application.Current.Windows) ApplyTitleBar(w);
        Applied?.Invoke();

        if (!_listening)
        {
            _listening = true;
            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color &&
                    (Settings.Current.Theme == AppTheme.System || Settings.Current.Accent == "Windows" ||
                     KodiakCleaner.Core.Appearance.WindowLooks.IsGlass(Settings.Current.WindowLook)))
                    Application.Current.Dispatcher.BeginInvoke(Apply);
            };
        }
    }

    /// <summary>Night Light: every solid color in the theme warmed, with text and edges kept as readable as before.</summary>
    private static void WarmColors(ResourceDictionary theme, int level)
    {
        var colors = new Dictionary<string, string>();
        foreach (var key in theme.Keys.OfType<string>())
            if (theme[key] is System.Windows.Media.SolidColorBrush b) colors[key] = b.Color.ToString(); // #AARRGGBB
        foreach (var (key, hex) in KodiakCleaner.Core.Appearance.NightLight.Apply(colors, level))
        {
            var brush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            theme[key] = brush;
        }
    }

    /// <summary>Text 4.5:1 on every ground it sits on, selected and hovered rows included (Core ReadableColors, WCAG audit
    /// 2026-12-22). Runs after the accent and Night Light, which both move the tint.</summary>
    private static void KeepTextReadable(ResourceDictionary theme)
    {
        var colors = new Dictionary<string, string>();
        foreach (var key in theme.Keys.OfType<string>())
            if (theme[key] is System.Windows.Media.SolidColorBrush b) colors[key] = b.Color.ToString(); // #AARRGGBB
        foreach (var (key, hex) in KodiakCleaner.Core.Appearance.ReadableColors.Fit(colors, IsDark))
        {
            var brush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            theme[key] = brush;
        }
    }

    private static System.Windows.Threading.DispatcherTimer? _nightLightTimer;

    /// <summary>With Only at Night on, re-applies the colors when the schedule turns Night Light on or off.</summary>
    private static void ScheduleNightLight()
    {
        _nightLightTimer?.Stop();
        var s = Settings.Current;
        if (!s.NightLight || !s.NightLightOnlyAtNight || s.NightLightFrom == s.NightLightTo) return;
        var wait = KodiakCleaner.Core.Appearance.NightLight.NextChange(s.NightLightFrom, s.NightLightTo, DateTime.Now) - DateTime.Now;
        _nightLightTimer ??= new System.Windows.Threading.DispatcherTimer();
        _nightLightTimer.Tick -= OnNightLightTick;
        _nightLightTimer.Tick += OnNightLightTick;
        // Checked at least every 10 minutes too, so sleep or a clock change can't leave it a whole night behind.
        _nightLightTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(wait.TotalSeconds + 1, 1, 600));
        _nightLightTimer.Start();
    }

    private static void OnNightLightTick(object? sender, EventArgs e)
    {
        var s = Settings.Current;
        bool on = KodiakCleaner.Core.Appearance.NightLight.IsOn(s.NightLight, s.NightLightOnlyAtNight, s.NightLightFrom, s.NightLightTo, DateTime.Now);
        if (on != NightLightOn) Apply();
        else ScheduleNightLight();
    }

    /// <summary>
    /// Window Style (Ted, 2026-12-19, from Kodiak Snap) actually showing: the glass styles need a Supporter code and Windows 11 that can
    /// draw a backdrop (<see cref="GlassAvailable"/>); otherwise Gradient Glass falls back to Gradient and the rest to Solid.
    /// </summary>
    public static KodiakCleaner.Core.Appearance.WindowLook ActiveLook =>
        KodiakCleaner.Core.Appearance.WindowLooks.Effective(Settings.Current.WindowLook, Supporter.IsSupporter, GlassAvailable);

    public static bool IsGlass => KodiakCleaner.Core.Appearance.WindowLooks.IsGlass(ActiveLook);

    /// <summary>Windows 11 22H2 (build 22621) or later, with Transparency Effects on and High Contrast off: Windows can draw Mica and
    /// Acrylic behind a window (DWMWA_SYSTEMBACKDROP_TYPE).</summary>
    public static bool GlassAvailable =>
        Environment.OSVersion.Version.Build >= 22621 && !SystemParameters.HighContrast && TransparencyEffectsOn();

    /// <summary>Why the glass styles can't be picked right now, or null when they can.</summary>
    public static string? GlassUnavailableReason =>
        !Supporter.IsSupporter ? "The glass styles come with a Supporter code."
        : Environment.OSVersion.Version.Build < 22621 ? "The glass styles need Windows 11 (version 22H2 or later)."
        : SystemParameters.HighContrast ? "The glass styles are off while High Contrast is on."
        : !TransparencyEffectsOn() ? "The glass styles need Transparency Effects, under Windows Settings > Personalization > Colors."
        : null;

    private static bool TransparencyEffectsOn()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("EnableTransparency") is not int v || v != 0;
    }

    /// <summary>
    /// The style's brushes: WindowBg (every window's background), SidebarBg, CardBg and CardBorder, made from the theme's colors
    /// after the accent and Night Light, and for Liquid Glass rounder corners and the light that follows the pointer (CardLight).
    /// </summary>
    private static void ApplyWindowLook(ResourceDictionary theme)
    {
        var colors = new Dictionary<string, string>();
        foreach (var key in theme.Keys.OfType<string>())
            if (theme[key] is System.Windows.Media.SolidColorBrush b) colors[key] = b.Color.ToString();
        var paint = KodiakCleaner.Core.Appearance.WindowLooks.Paint(ActiveLook, colors);
        theme["WindowBg"] = Fill(paint.Window);
        theme["SidebarBg"] = Fill(paint.Sidebar);
        theme["CardBg"] = Fill(paint.Card);
        theme["CardBorder"] = Fill(KodiakCleaner.Core.Appearance.LookFill.Solid(paint.CardBorder));
        theme["CardLight"] = paint.PointerLightHex is { } light ? Fill(KodiakCleaner.Core.Appearance.LookFill.Solid(light)) : theme["CardBg"];
        if (paint.Radius is double r) theme["Radius"] = new CornerRadius(r);
        if (paint.RadiusCard is double rc) theme["RadiusCard"] = new CornerRadius(rc);
        PointerLight = paint.PointerLight;
    }

    /// <summary>
    /// Liquid Glass Accent (Ted, 2026-12-20): with the switch on, PrimaryFill, ButtonFill, ToggleOnFill, KnobOn, ChipFill, SegmentOnFill
    /// and their edges are Core <see cref="KodiakCleaner.Core.Appearance.LiquidAccent"/>'s glass, and the card edge its pearly rim;
    /// with it off (or High Contrast on) each is the solid color it replaces, so Controls.xaml always has them.
    /// </summary>
    /// <summary>The big red scan button's glass face, sheen, gradient outline and halo (Core ScanButtonLook); plain red in High Contrast.</summary>
    private static void ApplyScanButton(ResourceDictionary theme)
    {
        if (SystemParameters.HighContrast || theme["DangerBg"] is not System.Windows.Media.SolidColorBrush bg || theme["DangerFg"] is not System.Windows.Media.SolidColorBrush fg)
        {
            theme["ScanFace"] = theme["DangerBg"]; theme["ScanRing"] = theme["DangerBorder"];
            theme["ScanSheen"] = System.Windows.Media.Brushes.Transparent; theme["ScanHalo"] = System.Windows.Media.Brushes.Transparent;
            return;
        }
        foreach (var (key, fill) in KodiakCleaner.Core.Appearance.ScanButtonLook.Paint(bg.Color.ToString(), fg.Color.ToString())) theme[key] = Fill(fill);
    }

    private static void ApplyLiquidAccent(ResourceDictionary theme, bool on)
    {
        on = on && !SystemParameters.HighContrast;
        if (!on)
        {
            foreach (var (key, off) in KodiakCleaner.Core.Appearance.LiquidAccent.Keys) theme[key] = theme[off];
            return;
        }
        var colors = new Dictionary<string, string>();
        foreach (var key in theme.Keys.OfType<string>())
            if (theme[key] is System.Windows.Media.SolidColorBrush b) colors[key] = b.Color.ToString();
        foreach (var (key, fill) in KodiakCleaner.Core.Appearance.LiquidAccent.Paint(colors, IsDark)) theme[key] = Fill(fill);
        theme["CardBorder"] = Fill(KodiakCleaner.Core.Appearance.LiquidAccent.CardEdge(colors, IsDark));
    }

    /// <summary>Liquid Glass: a soft light on the card under the pointer (Views/CardLight).</summary>
    public static bool PointerLight { get; private set; }

    /// <summary>A Core fill as a frozen WPF brush.</summary>
    public static System.Windows.Media.Brush Fill(KodiakCleaner.Core.Appearance.LookFill fill)
    {
        static System.Windows.Media.Color C(string hex) => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        System.Windows.Media.Brush brush;
        if (fill.IsSolid) brush = new System.Windows.Media.SolidColorBrush(C(fill.Stops[0].Hex));
        else
        {
            var g = new System.Windows.Media.LinearGradientBrush { StartPoint = new Point(fill.From.X, fill.From.Y), EndPoint = new Point(fill.To.X, fill.To.Y) };
            foreach (var (hex, offset) in fill.Stops) g.GradientStops.Add(new System.Windows.Media.GradientStop(C(hex), offset));
            brush = g;
        }
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Adds the radii worked out from the scheme's own Radius (`Concentric`): RadiusInner for a segment's highlight inside its
    /// host, RadiusRing for the keyboard focus ring around a control and RadiusRingNav for the sidebar's ring, so nested and
    /// surrounding corners stay evenly spaced in every scheme.
    /// </summary>
    public static void AddConcentricRadii(ResourceDictionary theme)
    {
        if (theme["Radius"] is not CornerRadius r) return;
        double outer = r.TopLeft;
        theme["RadiusInner"] = new CornerRadius(KodiakCleaner.Core.Appearance.Concentric.Inner(outer, KodiakCleaner.Core.Appearance.Concentric.SegmentInset));
        theme["RadiusRing"] = new CornerRadius(KodiakCleaner.Core.Appearance.Concentric.Outer(outer, KodiakCleaner.Core.Appearance.Concentric.FocusOutset));
        theme["RadiusRingNav"] = new CornerRadius(KodiakCleaner.Core.Appearance.Concentric.Outer(outer, KodiakCleaner.Core.Appearance.Concentric.NavFocusOutset));
    }

    /// <summary>
    /// The three colors a Color Scheme tile shows (Ted, 0.9.5), in the mode now showing: the scheme's primary, then its
    /// second color, then its page background. Read from the scheme's own dictionary, so they always match the theme and
    /// ignore the chosen accent color.
    /// </summary>
    public static System.Windows.Media.Brush[] SchemePreview(Palette palette)
    {
        var key = $"{palette}{Mode}";
        if (!PreviewCache.TryGetValue(key, out var colors))
        {
            var theme = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/{key}.xaml") };
            colors = PreviewKeys(palette).Select(k => (System.Windows.Media.Brush)theme[k]).ToArray();
            PreviewCache[key] = colors;
        }
        return colors;
    }

    /// <summary>Which theme colors make up each scheme's preview: primary, secondary, tertiary.</summary>
    public static string[] PreviewKeys(Palette palette) => palette switch
    {
        Palette.Classic => new[] { "Primary", "Text", "Bg" },
        Palette.Glacier => new[] { "Primary", "ChipBg", "Bg" },
        Palette.Lagoon => new[] { "Primary", "Success", "Bg" },
        _ => new[] { "Primary", "Accent", "Bg" },
    };

    private static readonly Dictionary<string, System.Windows.Media.Brush[]> PreviewCache = new();

    /// <summary>
    /// Gives the window a dark title bar in dark mode (Windows 10 20H1+ / Windows 11). On Windows 11 the title bar takes the page
    /// background a step darker (Core TitleBar.Shade) and the theme's text in every mode, and the window frame the theme's line
    /// color, so the title bar stands apart from the page; a one-pixel line under it does the same on Windows 10 (Ted, 2026-12-19).
    /// </summary>
    public static void ApplyTitleBar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        int dark = IsDark ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int)); // pre-20H1 attribute id
        int caption = DwmDefaultColor, text = DwmDefaultColor, border = DwmDefaultColor;
        var res = Application.Current?.Resources;
        if (res?["Bg"] is System.Windows.Media.SolidColorBrush bg && res["Text"] is System.Windows.Media.SolidColorBrush fg)
        {
            var shade = KodiakCleaner.Core.Appearance.TitleBar.Shade(bg.Color.ToString(), IsDark);
            caption = ColorRef((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(shade));
            text = ColorRef(fg.Color);
        }
        if (res?["Line"] is System.Windows.Media.SolidColorBrush line) border = ColorRef(line.Color);
        // A glass style leaves the title bar to the backdrop, so it's frosted like the rest of the window.
        bool glass = ApplyBackdrop(window, hwnd);
        if (glass) caption = DwmDefaultColor;
        // DWMWA_BORDER_COLOR (34), DWMWA_CAPTION_COLOR (35) and DWMWA_TEXT_COLOR (36) are Windows 11 only; Windows 10 refuses them.
        DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
        DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));
        if (window.WindowStyle != WindowStyle.None)
        {
            window.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "Line");
            window.BorderThickness = new Thickness(0, 1, 0, 0);
        }
    }

    /// <summary>
    /// Glass styles: the window's own background goes see-through (its HwndSource clears to transparent and the frame is extended over
    /// the whole window), and Windows draws Mica or Acrylic behind it (DWMWA_SYSTEMBACKDROP_TYPE 38: 1 none, 2 Mica, 3 Acrylic).
    /// A window that can't (layered windows, or Windows refusing) keeps an opaque background of its own, so it never shows black.
    /// </summary>
    private static bool ApplyBackdrop(Window window, IntPtr hwnd)
    {
        bool want = IsGlass && !window.AllowsTransparency;
        if (HwndSource.FromHwnd(hwnd) is not { CompositionTarget: { } target }) return false;
        int type = !want ? 1 : Settings.Current.GlassBackdrop == KodiakCleaner.Core.Appearance.GlassBackdrop.Acrylic ? 3 : 2;
        bool ok = Environment.OSVersion.Version.Build >= 22621 && DwmSetWindowAttribute(hwnd, 38, ref type, sizeof(int)) == 0;
        var margins = want && ok ? new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 } : default;
        if (Environment.OSVersion.Version.Build >= 22000) DwmExtendFrameIntoClientArea(hwnd, ref margins);
        bool glass = want && ok;
        target.BackgroundColor = glass ? System.Windows.Media.Color.FromArgb(0, 0, 0, 0) : SystemColors.WindowColor;
        if (glass) window.Resources.Remove("WindowBg");
        else if (IsGlass && Application.Current?.Resources["Bg"] is System.Windows.Media.Brush solid) window.Resources["WindowBg"] = solid;
        else window.Resources.Remove("WindowBg");
        return glass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    /// <summary>DWMWA_COLOR_DEFAULT: hands the title bar color back to Windows.</summary>
    private const int DwmDefaultColor = unchecked((int)0xFFFFFFFF);

    private static int ColorRef(System.Windows.Media.Color c) => c.R | (c.G << 8) | (c.B << 16);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static bool WindowsUsesLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is not int v || v != 0;
    }
}
