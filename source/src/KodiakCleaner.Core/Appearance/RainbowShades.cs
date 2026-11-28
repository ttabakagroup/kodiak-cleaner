namespace KodiakCleaner.Core.Appearance;

/// <summary>
/// Rainbow Progress (Ted, 2026-11-28): the one place colors outside the theme files are made, for the glowing border and fill on
/// Archives and Discs progress cards. A hue (0 to 1, wrapping) becomes a color tuned for the light or dark scheme: bright on dark,
/// deeper on light so it still stands out on a pale card.
/// </summary>
public static class RainbowShades
{
    /// <summary>The color for a hue (wraps), as red, green and blue bytes.</summary>
    public static (byte R, byte G, byte B) At(double hue, bool dark)
    {
        double h = hue - Math.Floor(hue);
        double s = dark ? 0.72 : 0.85, v = dark ? 1.0 : 0.82;
        double f = h * 6, c = v * s, x = c * (1 - Math.Abs(f % 2 - 1)), m = v - c;
        var (r, g, b) = (int)f switch
        {
            0 => (c, x, 0.0), 1 => (x, c, 0.0), 2 => (0.0, c, x), 3 => (0.0, x, c), 4 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        static byte B(double d) => (byte)Math.Clamp(Math.Round(d * 255), 0, 255);
        return (B(r + m), B(g + m), B(b + m));
    }

    /// <summary>How see-through the fill is (alpha 0 to 255): a tint that keeps text on the card readable.</summary>
    public static byte FillAlpha(bool dark) => (byte)(dark ? 46 : 38);

    /// <summary>
    /// Points around a rounded rectangle, starting at the middle of the top edge and going clockwise, about <paramref name="step"/>
    /// apart; the last point is the first again. The border is drawn along them as far as the progress has got.
    /// </summary>
    public static List<(double X, double Y)> Outline(double width, double height, double radius, double step = 6)
    {
        var pts = new List<(double, double)>();
        radius = Math.Max(0, Math.Min(radius, Math.Min(width, height) / 2));
        double mx = width / 2;
        void Line(double x0, double y0, double x1, double y1)
        {
            int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)) / step));
            for (int i = 0; i < n; i++) pts.Add((x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n));
        }
        void Arc(double cx, double cy, double a0)
        {
            int n = Math.Max(2, (int)Math.Ceiling(Math.PI / 2 * radius / step));
            for (int i = 0; i < n; i++)
            {
                double a = (a0 + 90.0 * i / n) * Math.PI / 180;
                pts.Add((cx + radius * Math.Cos(a), cy + radius * Math.Sin(a)));
            }
        }
        Line(mx, 0, width - radius, 0);
        Arc(width - radius, radius, -90);
        Line(width, radius, width, height - radius);
        Arc(width - radius, height - radius, 0);
        Line(width - radius, height, radius, height);
        Arc(radius, height - radius, 90);
        Line(0, height - radius, 0, radius);
        Arc(radius, radius, 180);
        Line(radius, 0, mx, 0);
        pts.Add((mx, 0));
        return pts;
    }
}
