using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace KodiakCleaner.App;

/// <summary>
/// Switches between the Honey (default), Classic, Glacier and Lagoon color schemes, each in light or dark mode.
/// Only colors, fonts and corner radii change; layout stays the same. An optional accent color
/// (<see cref="AccentColors"/>) recolors buttons, links and highlights on top of either scheme.
/// </summary>
public static partial class ThemeManager
{
    public static bool IsDark { get; private set; }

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
        IsDark = s.Theme == AppTheme.Dark || (s.Theme == AppTheme.System && !WindowsUsesLightTheme());

        var theme = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{ActivePalette}{(IsDark ? "Dark" : "Light")}.xaml"),
        };
        SchemeAccent = theme["Accent"] as System.Windows.Media.Brush;
        SchemeColors = new ResourceDictionary { Source = theme.Source };
        if (AccentColors.Effective(s.Accent, ActivePalette) is { Length: > 0 } accent) AccentColors.ApplyTo(theme, accent, IsDark);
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
        var key = $"{palette}{(IsDark ? "Dark" : "Light")}";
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

    /// <summary>Gives the window a dark title bar in dark mode (Windows 10 20H1+ / Windows 11).</summary>
    public static void ApplyTitleBar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        int dark = IsDark ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int)); // pre-20H1 attribute id
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static bool WindowsUsesLightTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is not int v || v != 0;
    }
}
