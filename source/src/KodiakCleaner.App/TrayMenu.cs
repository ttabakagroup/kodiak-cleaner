using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using WinForms = System.Windows.Forms;

namespace KodiakCleaner.App;

/// <summary>
/// The right-click menus of the icons by the clock (Ted, 2026-12-06: "apply the same theme to the menu in the tray icon"). Windows
/// draws a tray menu in its own plain gray style, so these are drawn like the app's own right-click menus instead: the scheme's
/// Surface, Text and Line colors, the RowHover highlight with the scheme's corner radius, Fredoka at 14 with the Text Size setting,
/// a Segoe Fluent icon at the left of each item and rounded corners on Windows 11. Used by the Minimize/Close to System Tray icon,
/// the CPU and Memory readout and the moving icon. The colors are read again each time a menu opens, so a scheme or accent change
/// shows straight away.
/// </summary>
public static class TrayMenu
{
    /// <summary>
    /// A themed menu. <paramref name="theme"/> is asked for the colors each time the menu opens, on the thread the menu lives on;
    /// the icons on the window's thread pass <see cref="TrayMenuTheme.Current"/>, the moving icon (its own thread) a snapshot.
    /// </summary>
    public static WinForms.ContextMenuStrip Create(Func<TrayMenuTheme> theme)
    {
        var menu = new WinForms.ContextMenuStrip
        {
            ShowImageMargin = true,
            ShowCheckMargin = false,
            Padding = new WinForms.Padding(4),
            DropShadowEnabled = true,
        };
        var renderer = new TrayMenuRenderer(theme());
        menu.Renderer = renderer;
        menu.Opening += (_, _) =>
        {
            var t = theme();
            renderer.Theme = t;
            menu.Font = t.Font;
            menu.BackColor = t.Surface;
            menu.ForeColor = t.Text;
            menu.MinimumSize = new Size(Px(menu, 190 * t.Scale), 0);
            foreach (WinForms.ToolStripItem item in menu.Items)
            {
                if (item is WinForms.ToolStripMenuItem m) Size(menu, m, t);
                // The app's separators: a 1 px line with 4 above and below.
                else if (item is WinForms.ToolStripSeparator line) { line.AutoSize = false; line.Height = Px(menu, 9 * t.Scale); }
            }
            if (menu.IsHandleCreated) Rounded(menu, t);
        };
        menu.HandleCreated += (_, _) => Rounded(menu, renderer.Theme);
        return menu;
    }

    /// <summary>An item with a Segoe Fluent icon (the same glyph codes as the app's own menus and buttons).</summary>
    public static WinForms.ToolStripMenuItem Add(WinForms.ContextMenuStrip menu, string text, string glyph, Action? click)
    {
        var item = new WinForms.ToolStripMenuItem(text) { Tag = glyph, Image = Blank, ImageScaling = WinForms.ToolStripItemImageScaling.None };
        if (click is not null) item.Click += (_, _) => click();
        menu.Items.Add(item);
        return item;
    }

    public static void Line(WinForms.ContextMenuStrip menu) => menu.Items.Add(new WinForms.ToolStripSeparator());

    // The image only makes Windows keep the icon's space; the icon itself is drawn from the font (TrayMenuRenderer).
    private static readonly Bitmap Blank = new(18, 18);

    private static void Size(WinForms.ContextMenuStrip menu, WinForms.ToolStripMenuItem item, TrayMenuTheme t)
    {
        // The app's menu items: 7 above and below, 16 at the right, an 18-wide icon with 10 after it.
        item.Padding = new WinForms.Padding(Px(menu, 2 * t.Scale), Px(menu, 7 * t.Scale), Px(menu, 16 * t.Scale), Px(menu, 7 * t.Scale));
        var icon = Px(menu, 18 * t.Scale);
        if (item.Image is null || item.Image.Width != icon)
        {
            if (!ReferenceEquals(item.Image, Blank)) item.Image?.Dispose();
            item.Image = icon == Blank.Width ? Blank : new Bitmap(icon, icon);
        }
    }

    private static int Px(WinForms.Control c, double logical) => (int)Math.Round(logical * c.DeviceDpi / 96.0);

    /// <summary>Windows 11 rounds the menu's corners and draws its edge in the scheme's Line color; Windows 10 keeps square corners
    /// and the renderer draws the edge.</summary>
    private static void Rounded(WinForms.ContextMenuStrip menu, TrayMenuTheme t)
    {
        try
        {
            int round = 2; // DWMWCP_ROUND
            // Windows 11 (build 22000) is the first with rounded menus; earlier ones (and Wine) may still answer "done".
            var rounded = Environment.OSVersion.Version.Build >= 22000 && DwmSetWindowAttribute(menu.Handle, 33, ref round, sizeof(int)) == 0;
            if (rounded)
            {
                int edge = ColorTranslator.ToWin32(t.Line);
                DwmSetWindowAttribute(menu.Handle, 34, ref edge, sizeof(int)); // DWMWA_BORDER_COLOR
            }
            if (menu.Renderer is TrayMenuRenderer r) r.WindowsDrawsEdge = rounded;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}

/// <summary>The colors, font and corner radius a tray menu is drawn with: the current scheme's, read on the window's thread.</summary>
public sealed record TrayMenuTheme(Color Surface, Color Text, Color Muted, Color Line, Color Hover, Color Accent, int Radius, double Scale, Font Font, Font IconFont)
{
    /// <summary>The current scheme (call on the window's thread). Before a scheme is loaded, or without one, Windows' own colors.</summary>
    public static TrayMenuTheme Current()
    {
        var app = System.Windows.Application.Current;
        Color Brush(string key, Color fallback) => app?.TryFindResource(key) is System.Windows.Media.SolidColorBrush b
            ? Color.FromArgb(b.Color.A, b.Color.R, b.Color.G, b.Color.B) : fallback;
        var radius = app?.TryFindResource("Radius") is System.Windows.CornerRadius r ? (int)Math.Round(r.TopLeft) : 6;
        double scale;
        try { scale = TextScale.Factor; } catch (InvalidOperationException) { scale = 1; }
        var size = (float)(10.5 * scale); // the app's menus are 14 px, which is 10.5 pt
        if (_font is null || Math.Abs(_font.Size - size) > 0.01f)
        {
            _font = Fonts.Body(size);
            _iconFont = new Font(Fonts.IconFamily, (float)(10.5 * scale), GraphicsUnit.Point);
        }
        return new TrayMenuTheme(
            Brush("Surface", SystemColors.Menu),
            Brush("Text", SystemColors.MenuText),
            Brush("Muted", SystemColors.GrayText),
            Brush("Line", SystemColors.ControlDark),
            Brush("RowHover", SystemColors.MenuHighlight),
            Brush("AccentText", SystemColors.Highlight),
            radius, scale, _font, _iconFont!);
    }

    private static Font? _font;
    private static Font? _iconFont;

    /// <summary>Fredoka (bundled with the app, not installed in Windows) made known to the menus: GDI+ gets it from a private
    /// collection and GDI's text drawing from the process's own font table.</summary>
    private static class Fonts
    {
        private static readonly PrivateFontCollection Collection = new();
        private static readonly FontFamily? Fredoka = Load();
        public static readonly string IconFamily = Installed("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

        public static Font Body(float points) => Fredoka is null
            ? new Font("Segoe UI", points, GraphicsUnit.Point)
            : new Font(Fredoka, points, GraphicsUnit.Point);

        private static FontFamily? Load()
        {
            try
            {
                var info = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Fonts/Fredoka-Regular.ttf"));
                if (info is null) return null;
                using var stream = info.Stream;
                var bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
                var memory = Marshal.AllocCoTaskMem(bytes.Length); // kept for the life of the process, as both font tables need it
                Marshal.Copy(bytes, 0, memory, bytes.Length);
                uint count = 0;
                AddFontMemResourceEx(memory, (uint)bytes.Length, IntPtr.Zero, ref count);
                Collection.AddMemoryFont(memory, bytes.Length);
                return Collection.Families.FirstOrDefault();
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or ExternalException or UriFormatException or NotSupportedException)
            {
                return null; // Segoe UI then
            }
        }

        private static bool Installed(string family)
        {
            using var installed = new InstalledFontCollection();
            return installed.Families.Any(f => f.Name.Equals(family, StringComparison.OrdinalIgnoreCase));
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr AddFontMemResourceEx(IntPtr font, uint length, IntPtr reserved, ref uint fonts);
    }
}

/// <summary>Draws a tray menu like <c>Themes/Controls.xaml</c>'s ContextMenu and MenuItem styles.</summary>
internal sealed class TrayMenuRenderer : WinForms.ToolStripRenderer
{
    public TrayMenuRenderer(TrayMenuTheme theme) => Theme = theme;

    public TrayMenuTheme Theme { get; set; }

    /// <summary>Windows 11 rounds the corners and draws the edge itself.</summary>
    public bool WindowsDrawsEdge { get; set; }

    protected override void OnRenderToolStripBackground(WinForms.ToolStripRenderEventArgs e)
    {
        using var back = new SolidBrush(Theme.Surface);
        e.Graphics.FillRectangle(back, e.AffectedBounds);
    }

    protected override void OnRenderImageMargin(WinForms.ToolStripRenderEventArgs e) { } // no gray strip behind the icons

    protected override void OnRenderToolStripBorder(WinForms.ToolStripRenderEventArgs e)
    {
        if (WindowsDrawsEdge) return;
        using var pen = new Pen(Theme.Line);
        var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        e.Graphics.DrawRectangle(pen, r);
    }

    protected override void OnRenderMenuItemBackground(WinForms.ToolStripItemRenderEventArgs e)
    {
        var g = e.Graphics;
        var bounds = new Rectangle(Point.Empty, e.Item.Size);
        using (var back = new SolidBrush(Theme.Surface)) g.FillRectangle(back, bounds);
        if (!e.Item.Selected || !e.Item.Enabled) return;
        var scale = e.ToolStrip?.DeviceDpi / 96.0 ?? 1;
        // The same 4 px gap to the menu's edge on both sides, as in the app (Windows makes the item run under the right edge).
        var inset = (int)Math.Round(4 * scale);
        var left = e.Item.Bounds.X;
        var width = e.ToolStrip is { } strip ? strip.Width - 2 * (left + inset) : bounds.Width - 2 * inset;
        var r = new Rectangle(inset, 0, Math.Max(1, width), bounds.Height);
        using var path = Round(r, (float)(Theme.Radius * scale));
        using var hover = new SolidBrush(Theme.Hover);
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPath(hover, path);
        g.SmoothingMode = mode;
    }

    protected override void OnRenderItemText(WinForms.ToolStripItemTextRenderEventArgs e)
    {
        var color = e.Item.Enabled ? Theme.Text : Theme.Muted;
        // Centered on the whole row, not on Windows' text box inside it (which sat Fredoka a few pixels high, Ted 2026-12-06).
        var row = new Rectangle(e.TextRectangle.X, 0, Math.Max(1, e.Item.Width - e.TextRectangle.X), e.Item.Height);
        WinForms.TextRenderer.DrawText(e.Graphics, e.Text, Theme.Font, row, color,
            WinForms.TextFormatFlags.Left | WinForms.TextFormatFlags.VerticalCenter | WinForms.TextFormatFlags.SingleLine
            | WinForms.TextFormatFlags.NoPrefix | WinForms.TextFormatFlags.EndEllipsis);
    }

    protected override void OnRenderItemImage(WinForms.ToolStripItemImageRenderEventArgs e)
    {
        if (e.Item.Tag is not string glyph || glyph.Length == 0) return;
        var color = e.Item.Enabled ? Theme.Accent : Theme.Muted;
        using var brush = new SolidBrush(color);
        using var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var hint = e.Graphics.TextRenderingHint;
        e.Graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var box = new RectangleF(e.ImageRectangle.X, 0, e.ImageRectangle.Width, e.Item.Height);
        e.Graphics.DrawString(glyph, Theme.IconFont, brush, box, format);
        e.Graphics.TextRenderingHint = hint;
    }

    protected override void OnRenderSeparator(WinForms.ToolStripSeparatorRenderEventArgs e)
    {
        var scale = e.ToolStrip?.DeviceDpi / 96.0 ?? 1;
        var inset = (int)Math.Round(8 * scale);
        var y = e.Item.Height / 2;
        using (var back = new SolidBrush(Theme.Surface)) e.Graphics.FillRectangle(back, new Rectangle(Point.Empty, e.Item.Size));
        using var pen = new Pen(Theme.Line);
        e.Graphics.DrawLine(pen, inset, y, e.Item.Width - inset, y);
    }

    private static GraphicsPath Round(Rectangle r, float radius)
    {
        var p = new GraphicsPath();
        var d = Math.Max(1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
