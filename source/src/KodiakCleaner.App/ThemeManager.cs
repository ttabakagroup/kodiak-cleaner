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
        ScheduleNightLight();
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
                    (Settings.Current.Theme == AppTheme.System || Settings.Current.Accent == "Windows"))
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
