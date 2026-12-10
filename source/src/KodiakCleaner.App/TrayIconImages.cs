using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KodiakCleaner.App;

/// <summary>
/// Pictures for the icons by the clock (size review, Ted 2026-12-09): Kodiak Cleaner's own icon at the tray's size, and pictures drawn
/// with WPF (the CPU readout, the moving icon's frames) turned into Windows icon handles. Replaces the Windows Forms drawing code.
/// </summary>
public static class TrayIconImages
{
    /// <summary>Kodiak Cleaner's icon at the size the notification area uses on this screen; the caller destroys the handle.</summary>
    public static IntPtr AppIcon(int? size = null)
    {
        int px = size ?? GetSystemMetrics(SM_CXSMICON);
        // The exe's first icon (Assets\app.ico) at exactly this size: Windows picks the closest picture in it and scales it, so it's
        // sharp at any screen scale.
        var icons = new IntPtr[1];
        if (PrivateExtractIcons(Integration.ExePath, 0, px, px, icons, null, 1, 0) == 1 && icons[0] != IntPtr.Zero) return icons[0];
        var large = new IntPtr[1];
        ExtractIconEx(Integration.ExePath, 0, large, null, 1);
        return large[0];
    }

    /// <summary>Kodiak Cleaner's icon as a 32 x 32 picture to draw with.</summary>
    public static BitmapSource AppBitmap()
    {
        var handle = AppIcon(32);
        if (handle == IntPtr.Zero) throw new InvalidOperationException("No app icon.");
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
            source.Freeze();
            return source;
        }
        finally { NativeTrayIcon.DestroyIcon(handle); }
    }

    /// <summary>Draws a <paramref name="size"/> x <paramref name="size"/> picture and returns it as an icon handle (the caller destroys it).</summary>
    public static IntPtr Draw(int size, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) draw(dc);
        var target = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return ToIcon(target);
    }

    /// <summary>
    /// A green circle with a white checkmark (Ted, 2026-12-10), the picture for good-news notifications such as You have the latest
    /// version. Colors come from the scheme's GoodBadge and OnGoodBadge.
    /// </summary>
    public static IntPtr GoodCheck(int size)
    {
        var fill = (Brush)Application.Current.FindResource("GoodBadge");
        var mark = (Brush)Application.Current.FindResource("OnGoodBadge");
        double k = size / 20.0;
        return Draw(size, dc =>
        {
            dc.DrawEllipse(fill, null, new Point(size / 2.0, size / 2.0), size / 2.0, size / 2.0);
            var pen = new Pen(mark, 2.2 * k) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var check = new StreamGeometry();
            using (var g = check.Open())
            {
                g.BeginFigure(new Point(5.6 * k, 10.4 * k), false, false);
                g.LineTo(new Point(8.7 * k, 13.4 * k), true, true);
                g.LineTo(new Point(14.4 * k, 7.2 * k), true, true);
            }
            dc.DrawGeometry(null, pen, check);
        });
    }

    /// <summary>A picture as an icon handle with its see-through edges kept.</summary>
    public static IntPtr ToIcon(BitmapSource picture)
    {
        // Icons take straight (not premultiplied) alpha, rows top to bottom.
        var straight = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int w = straight.PixelWidth, h = straight.PixelHeight, stride = w * 4;
        var pixels = new byte[stride * h];
        straight.CopyPixels(pixels, stride, 0);
        var color = CreateBitmap(w, h, 1, 32, pixels);
        var mask = CreateBitmap(w, h, 1, 1, new byte[((w + 15) / 16) * 2 * h]);
        try
        {
            var info = new ICONINFO { fIcon = true, hbmColor = color, hbmMask = mask };
            return CreateIconIndirect(ref info);
        }
        finally
        {
            DeleteObject(color);
            DeleteObject(mask);
        }
    }

    private const int SM_CXSMICON = 49;

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        [MarshalAs(UnmanagedType.Bool)] public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[]? ids, uint count, uint flags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[]? small, uint count);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, byte[] bits);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr CreateIconIndirect(ref ICONINFO info);
}
