using System.Runtime.InteropServices;
using System.Windows;
using KodiakCleaner.Core.Appearance;

namespace KodiakCleaner.App;

/// <summary>
/// The loading screen (Ted, 2026-12-14: "It seems to flash white when it loads. Is it possible to have it immediately say loading
/// with the accent color instead of white?"). A plain Windows window, drawn with GDI on a thread of its own, so it shows in a few
/// milliseconds and keeps drawing (and its dots keep moving) while the main window is still being built on the window's thread. It
/// covers exactly where the window is about to open, in the scheme's accent color, with the icon, "Kodiak Cleaner" and "Loading".
/// The main window is kept cloaked (drawn but not shown, <see cref="Cloak"/>) until its first frame is ready, so Windows never shows
/// its empty white inside; then the window appears and the loading screen goes in the same moment (<see cref="Done"/>).
/// </summary>
internal static partial class LoadingSplash
{
    private static readonly object Gate = new();
    private static IntPtr _hwnd;
    private static bool _closed = true;
    private static Look? _look;
    private static int _tick;
    private static WndProc? _proc; // kept alive while the window lives
    private static IntPtr _font, _bigFont, _icon;
    private static readonly List<IntPtr> FontHandles = new();

    /// <summary>The colors, fonts and words the loading screen draws with, read on the window's thread before it starts.</summary>
    private sealed record Look(uint Back, uint Fore, double Scale, bool Motion, byte[][] Fonts);

    /// <summary>Whether the loading screen is showing (or about to).</summary>
    public static bool IsUp { get { lock (Gate) return !_closed; } }

    /// <summary>
    /// Shows the loading screen over <paramref name="place"/> (screen pixels, as the window will be seen), after
    /// <paramref name="delayMs"/> unless <see cref="Done"/> comes first. Call after <see cref="ThemeManager.Apply"/>: it takes the
    /// scheme's Accent, and its Bg or Text, whichever reads better on it.
    /// </summary>
    public static void Show((int Left, int Top, int Width, int Height) place, int delayMs = 0)
    {
        if (place.Width < 50 || place.Height < 50) return;
        Look look;
        try { look = ReadLook(); }
        catch (Exception e) when (e is InvalidOperationException or IOException or NotSupportedException or FormatException or ResourceReferenceKeyNotFoundException)
        {
            return; // no theme yet: the window cloaking alone still keeps the white away
        }
        lock (Gate)
        {
            if (!_closed) return;
            _closed = false;
            _look = look;
        }
        var thread = new Thread(() => Run(place, delayMs)) { IsBackground = true, Name = "Loading screen" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Moves the loading screen onto the window's real place once that is known (the first guess can be a few pixels off),
    /// and above the window, which Windows just brought to the front, so the window can't show through before its first frame.</summary>
    public static void MoveTo((int Left, int Top, int Width, int Height) place)
    {
        IntPtr hwnd;
        lock (Gate) hwnd = _closed ? IntPtr.Zero : _hwnd;
        if (hwnd == IntPtr.Zero || place.Width < 50 || place.Height < 50) return;
        SetWindowPos(hwnd, IntPtr.Zero /* HWND_TOP */, place.Left, place.Top, place.Width, place.Height, SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
    }

    /// <summary>The window has drawn itself: the loading screen goes.</summary>
    public static void Done()
    {
        IntPtr hwnd;
        lock (Gate)
        {
            if (_closed) return;
            _closed = true;
            hwnd = _hwnd;
        }
        if (hwnd != IntPtr.Zero) PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// Hides a window from the screen while it still draws (DWM cloaking), so its first, empty white frame is never seen. Windows 8
    /// and later; anywhere else nothing happens and the window shows as before.
    /// </summary>
    public static void Cloak(IntPtr hwnd, bool on)
    {
        if (hwnd == IntPtr.Zero) return;
        int value = on ? 1 : 0;
        try { DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref value, sizeof(int)); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    private static Look ReadLook()
    {
        var res = Application.Current.Resources;
        if (res["Accent"] is not System.Windows.Media.SolidColorBrush { Color: var accent } ||
            res["Bg"] is not System.Windows.Media.SolidColorBrush { Color: var bg } ||
            res["Text"] is not System.Windows.Media.SolidColorBrush { Color: var text })
            throw new InvalidOperationException("The scheme's colors aren't loaded yet.");
        var fore = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(LoadingScreen.TextOn(Hex(accent), Hex(bg), Hex(text)));
        var fonts = new List<byte[]>();
        foreach (var name in new[] { "Fredoka-Regular.ttf", "Fredoka-SemiBold.ttf" })
        {
            var info = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/Fonts/{name}"));
            if (info is null) continue;
            using var s = info.Stream;
            using var copy = new MemoryStream();
            s.CopyTo(copy);
            fonts.Add(copy.ToArray());
        }
        return new Look(ColorRef(accent), ColorRef(fore), TextScale.Factor, Motion.Instance.Enabled, fonts.ToArray());
    }

    private static string Hex(System.Windows.Media.Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    private static uint ColorRef(System.Windows.Media.Color c) => (uint)(c.R | (c.G << 8) | (c.B << 16));

    private static void Run((int Left, int Top, int Width, int Height) place, int delayMs)
    {
        try
        {
            if (delayMs > 0)
            {
                Thread.Sleep(delayMs);
                lock (Gate) if (_closed) return;
            }
            var look = _look!;
            foreach (var data in look.Fonts)
            {
                var handle = AddFontMemResourceEx(data, (uint)data.Length, IntPtr.Zero, out _);
                if (handle != IntPtr.Zero) FontHandles.Add(handle);
            }
            var instance = GetModuleHandle(null);
            _proc = Proc;
            var cls = new WNDCLASSEX
            {
                cbSize = Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
                hInstance = instance,
                hCursor = LoadCursor(IntPtr.Zero, IDC_APPSTARTING),
                hbrBackground = CreateSolidBrush(look.Back),
                lpszClassName = ClassName,
            };
            RegisterClassEx(ref cls);
            var hwnd = CreateWindowEx(WS_EX_TOOLWINDOW, ClassName, AppInfo.Name + " " + LoadingScreen.Text, WS_POPUP,
                place.Left, place.Top, place.Width, place.Height, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            if (hwnd == IntPtr.Zero) return;
            int round = DWMWCP_ROUND; // Windows 11's rounded corners, like the window it stands in for
            try { DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
            MakeFonts(hwnd, look);
            lock (Gate)
            {
                if (_closed) { DestroyWindow(hwnd); return; }
                _hwnd = hwnd;
            }
            ShowWindow(hwnd, SW_SHOWNOACTIVATE);
            UpdateWindow(hwnd);
            if (look.Motion) SetTimer(hwnd, DotsTimer, LoadingScreen.DotEveryMs, IntPtr.Zero);
            SetTimer(hwnd, LongestTimer, LoadingScreen.LongestMs, IntPtr.Zero);
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            KodiakCleaner.Core.Util.ActivityLog.Write("Speed", "Couldn't show the loading screen: " + e.Message);
        }
        finally
        {
            lock (Gate) { _closed = true; _hwnd = IntPtr.Zero; }
            if (_font != IntPtr.Zero) DeleteObject(_font);
            if (_bigFont != IntPtr.Zero) DeleteObject(_bigFont);
            if (_icon != IntPtr.Zero) DestroyIcon(_icon);
            _font = _bigFont = _icon = IntPtr.Zero;
            foreach (var h in FontHandles) RemoveFontMemResourceEx(h);
            FontHandles.Clear();
        }
    }

    private static void MakeFonts(IntPtr hwnd, Look look)
    {
        double dpi = 96;
        try { var d = GetDpiForWindow(hwnd); if (d > 0) dpi = d; }
        catch (EntryPointNotFoundException) { }
        double px = dpi / 96.0 * look.Scale;
        _bigFont = CreateFont(-(int)Math.Round(30 * px), 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, ANTIALIASED_QUALITY, 0, "Fredoka");
        _font = CreateFont(-(int)Math.Round(19 * px), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, ANTIALIASED_QUALITY, 0, "Fredoka");
        int iconSize = (int)Math.Round(96 * px);
        var icons = new IntPtr[1];
        if (Environment.ProcessPath is { } exe && PrivateExtractIcons(exe, 0, iconSize, iconSize, icons, null, 1, 0) > 0) _icon = icons[0];
    }

    private static IntPtr Proc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_PAINT:
                Paint(hwnd);
                return IntPtr.Zero;
            case WM_TIMER when wParam == DotsTimer:
                _tick++;
                InvalidateRect(hwnd, IntPtr.Zero, true);
                return IntPtr.Zero;
            case WM_TIMER when wParam == LongestTimer:
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            case WM_CLOSE:
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            case WM_DESTROY:
                PostQuitMessage(0);
                return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private static void Paint(IntPtr hwnd)
    {
        var dc = BeginPaint(hwnd, out var ps);
        try
        {
            var look = _look!;
            GetClientRect(hwnd, out var r);
            SetBkMode(dc, TRANSPARENT);
            SetTextColor(dc, look.Fore);
            int midX = (r.Left + r.Right) / 2, midY = (r.Top + r.Bottom) / 2;
            double dpi = 96;
            try { var d = GetDpiForWindow(hwnd); if (d > 0) dpi = d; } catch (EntryPointNotFoundException) { }
            double px = dpi / 96.0 * look.Scale;
            int iconSize = (int)Math.Round(96 * px), gap = (int)Math.Round(14 * px);

            var old = SelectObject(dc, _bigFont);
            GetTextExtentPoint32(dc, AppInfo.Name, AppInfo.Name.Length, out var nameSize);
            SelectObject(dc, _font);
            var full = LoadingScreen.Text + "...";
            GetTextExtentPoint32(dc, full, full.Length, out var lineSize);
            int total = (_icon != IntPtr.Zero ? iconSize + gap : 0) + nameSize.cy + gap / 2 + lineSize.cy;
            int y = midY - total / 2;
            if (_icon != IntPtr.Zero)
            {
                DrawIconEx(dc, midX - iconSize / 2, y, _icon, iconSize, iconSize, 0, IntPtr.Zero, DI_NORMAL);
                y += iconSize + gap;
            }
            SelectObject(dc, _bigFont);
            TextOut(dc, midX - nameSize.cx / 2, y, AppInfo.Name, AppInfo.Name.Length);
            y += nameSize.cy + gap / 2;
            // "Loading" stays still; only the dots after it come and go.
            SelectObject(dc, _font);
            var line = LoadingScreen.Text + LoadingScreen.Dots(_tick, look.Motion);
            TextOut(dc, midX - lineSize.cx / 2, y, line, line.Length);
            SelectObject(dc, old);
        }
        finally { EndPaint(hwnd, ref ps); }
    }

    private const string ClassName = "KodiakCleanerLoading";
    private const uint WS_POPUP = 0x80000000, WS_EX_TOOLWINDOW = 0x00000080;
    private const int SW_SHOWNOACTIVATE = 4, IDC_APPSTARTING = 32650, TRANSPARENT = 1, DI_NORMAL = 3, ANTIALIASED_QUALITY = 4;
    private const uint WM_DESTROY = 0x0002, WM_PAINT = 0x000F, WM_CLOSE = 0x0010, WM_TIMER = 0x0113;
    private const int DWMWA_CLOAK = 13, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
    private const uint SWP_NOACTIVATE = 0x0010, SWP_ASYNCWINDOWPOS = 0x4000;
    private static readonly IntPtr DotsTimer = 1, LongestTimer = 2;

    private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PAINTSTRUCT
    {
        public IntPtr hdc;
        public bool fErase;
        public RECT rcPaint;
        public bool fRestore, fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgbReserved;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassEx(ref WNDCLASSEX cls);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr hwnd, IntPtr rect, bool erase);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr hwnd, out PAINTSTRUCT ps);
    [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr hwnd, ref PAINTSTRUCT ps);
    [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr hwnd, IntPtr id, int ms, IntPtr proc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr LoadCursor(IntPtr instance, int id);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[]? ids, uint count, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr dc, uint color);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern bool TextOut(IntPtr dc, int x, int y, string text, int length);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern bool GetTextExtentPoint32(IntPtr dc, string text, int length, out SIZE size);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
        uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);
    [DllImport("gdi32.dll")] private static extern IntPtr AddFontMemResourceEx(byte[] data, uint length, IntPtr reserved, out uint count);
    [DllImport("gdi32.dll")] private static extern bool RemoveFontMemResourceEx(IntPtr handle);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
