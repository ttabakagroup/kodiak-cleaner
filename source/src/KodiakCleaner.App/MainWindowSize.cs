using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// The main window's size (Ted, 2026-11-28, <see cref="WindowSize"/>). The first start opens at the comfortable size every tool
/// was laid out for, or maximized when the screen is too small for it. Closing saves the window's place, size and whether it
/// was maximized (<c>[Layout] Window</c>); the next start puts it back through Windows' own window placement, moved onto the
/// screen it was on (or the nearest one, if that screen is gone) and never bigger than that screen.
/// While it is open (Ted, 2026-11-28, <see cref="Guard"/>): it can never be made bigger than the screen it is on, its smallest
/// size is 960 x 640 or, on a screen too small for that, a quarter of the screen, and its title bar can't be dragged off the
/// screens. All of it is worked out again when it moves to another screen, the display or its scaling changes, the taskbar
/// moves or Text Size changes.
/// Snap to Screen Edges (Ted, 2026-12-11, Settings › General › Window, on by default): while the window is dragged or resized, an
/// edge that comes within a few pixels of its screen's edge snaps to it and is held there, so the window doesn't slide over the
/// edge onto the next screen by accident; pushing well past lets it go, and Shift turns it off for one drag (<see cref="WindowSnap"/>).
/// </summary>
internal static class MainWindowSize
{
    /// <summary>Before the window has a handle: the first start's size (in the window's units before Text Size).</summary>
    public static void ApplyDefault(Window w)
    {
        // A saved place is put back once the window has a handle; centering would move it again.
        if (WindowSize.Placement.Parse(Settings.Current.WindowPlacement) is not null)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            return;
        }
        var area = SystemParameters.WorkArea;
        var (width, height, maximized) = WindowSize.Default(area.Width, area.Height, TextScale.Factor);
        w.Width = width;
        w.Height = height;
        if (!maximized) return;
        TextScale.KeepSize(w); // already the final size, Text Size included
        if (w.WindowState == WindowState.Normal) w.WindowState = WindowState.Maximized;
    }

    /// <summary>Once the window has a handle (SourceInitialized), before it is shown: the saved place and size.</summary>
    public static void Restore(Window w)
    {
        if (WindowSize.Placement.Parse(Settings.Current.WindowPlacement) is not { } saved) return;
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        try
        {
            var place = OnScreen(saved);
            var wp = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
            if (!GetWindowPlacement(hwnd, ref wp)) return;
            wp.flags = 0;
            wp.showCmd = SW_HIDE; // not shown yet: Show() shows it, at this place
            wp.normalPosition = new RECT { Left = place.Left, Top = place.Top, Right = place.Left + place.Width, Bottom = place.Top + place.Height };
            if (!SetWindowPlacement(hwnd, ref wp)) return;
            // The size is already the one the person chose, Text Size included: it isn't grown again.
            TextScale.KeepSize(w);
            if (place.Maximized && w.WindowState == WindowState.Normal) w.WindowState = WindowState.Maximized;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    /// <summary>The Fit to Screen button (Ted, 2026-12-06): the size a first start would pick for the screen the window is on now,
    /// Text Size included, centered on that screen; maximized when the comfortable size doesn't fit it.</summary>
    public static void FitToScreen(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        try
        {
            if (!WorkAreaOf(hwnd, out var work)) return;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(w);
            var areaW = work.Right - work.Left;
            var areaH = work.Bottom - work.Top;
            var scale = TextScale.Factor;
            var (width, height, maximized) = WindowSize.Default(areaW / dpi.DpiScaleX, areaH / dpi.DpiScaleY, scale);
            if (!maximized) { width *= scale; height *= scale; }
            if (w.WindowState != WindowState.Normal) w.WindowState = WindowState.Normal;
            var pxW = Math.Min(areaW, (int)Math.Round(width * dpi.DpiScaleX));
            var pxH = Math.Min(areaH, (int)Math.Round(height * dpi.DpiScaleY));
            var left = work.Left + (areaW - pxW) / 2;
            var top = work.Top + (areaH - pxH) / 2;
            SetWindowPos(hwnd, IntPtr.Zero, left, top, pxW, pxH, SWP_NOZORDER);
            if (maximized) w.WindowState = WindowState.Maximized;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    /// <summary>
    /// Where the window is about to open, in screen pixels and as it will be seen (the invisible resize edges left out), worked out
    /// before the window exists: for the loading screen (Ted, 2026-12-14). The saved place put on screen as <see cref="Restore"/>
    /// does, or the first start's size centered on the main screen; maximized = that screen's work area. Null if it can't be told.
    /// </summary>
    public static (int Left, int Top, int Width, int Height)? Opening()
    {
        try
        {
            RECT r;
            IntPtr monitor;
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (WindowSize.Placement.Parse(Settings.Current.WindowPlacement) is { } saved)
            {
                var place = OnScreen(saved);
                var (dx, dy) = WorkspaceOffset();
                r = new RECT { Left = place.Left + dx, Top = place.Top + dy, Right = place.Left + dx + place.Width, Bottom = place.Top + dy + place.Height };
                monitor = MonitorFromRect(ref r, MONITOR_DEFAULTTONEAREST);
                if (place.Maximized) return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) ? Box(info.rcWork) : Box(r);
            }
            else
            {
                monitor = MonitorFromPoint(new POINT(), MONITOR_DEFAULTTOPRIMARY);
                if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return null;
                var work = info.rcWork;
                double s = DpiOf(monitor) / 96.0, scale = TextScale.Factor;
                int areaW = work.Right - work.Left, areaH = work.Bottom - work.Top;
                var (width, height, maximized) = WindowSize.Default(areaW / s, areaH / s, scale);
                if (maximized) return Box(work);
                int w = Math.Min(areaW, (int)Math.Round(width * scale * s)), h = Math.Min(areaH, (int)Math.Round(height * scale * s));
                r = new RECT { Left = work.Left + (areaW - w) / 2, Top = work.Top + (areaH - h) / 2 };
                r.Right = r.Left + w; r.Bottom = r.Top + h;
            }
            var dpi = DpiOf(monitor);
            var pad = GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi);
            int fx = GetSystemMetricsForDpi(SM_CXSIZEFRAME, dpi) + pad, fy = GetSystemMetricsForDpi(SM_CYSIZEFRAME, dpi) + pad;
            return (r.Left + fx, r.Top, r.Right - r.Left - 2 * fx, r.Bottom - r.Top - fy);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    /// <summary>Where the window is on screen now, as it is seen (maximized: its screen's work area), in pixels.</summary>
    public static (int Left, int Top, int Width, int Height)? Shown(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return null;
        try
        {
            if (w.WindowState == WindowState.Maximized) return WorkAreaOf(hwnd, out var work) ? Box(work) : null;
            if (!GetWindowRect(hwnd, out var r)) return null;
            var (fx, fy) = Frame(hwnd);
            return (r.Left + fx, r.Top, r.Right - r.Left - 2 * fx, r.Bottom - r.Top - fy);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    private static (int Left, int Top, int Width, int Height) Box(RECT r) => (r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);

    private static uint DpiOf(IntPtr monitor)
    {
        try { return monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0, out var x, out _) == 0 && x > 0 ? x : 96; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return 96; }
    }

    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    /// <summary>When the window closes (or hides to the tray): its place, its restored size and whether it is maximized.</summary>
    public static void Save(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        try
        {
            var wp = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
            if (!GetWindowPlacement(hwnd, ref wp)) return;
            var r = wp.normalPosition;
            // Minimized to the taskbar: whether it goes back maximized decides (WPF keeps that in its own state).
            var maximized = wp.showCmd == SW_SHOWMAXIMIZED || (wp.showCmd == SW_SHOWMINIMIZED && (wp.flags & WPF_RESTORETOMAXIMIZED) != 0);
            // Its real place as a normal window (Windows Snap keeps the size from before in normalPosition), in workspace coordinates.
            if (!maximized && Guarded.TryGetValue(w, out var limits) && limits.HasLastNormal)
            {
                var (ox, oy) = WorkspaceOffset();
                r = limits.LastNormal;
                r.Left -= ox; r.Right -= ox; r.Top -= oy; r.Bottom -= oy;
            }
            var place = new WindowSize.Placement(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, maximized);
            if (place.Width < WindowSize.Placement.Smallest || place.Height < WindowSize.Placement.Smallest) return;
            var text = place.ToString();
            if (text == Settings.Current.WindowPlacement) return;
            Settings.Current.WindowPlacement = text;
            Settings.Current.Save();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    private sealed class Limits
    {
        /// <summary>The smallest size as designed (XAML, then Text Size), before it is fitted to a screen.</summary>
        public double DesignedWidth, DesignedHeight;
        /// <summary>What was last written to MinWidth/MinHeight here, to tell it apart from a new designed size.</summary>
        public double WrittenWidth = double.NaN, WrittenHeight = double.NaN;
        public bool Pending;
        /// <summary>Snap to Screen Edges: the work area of the screen the drag or resize started on, and how far the invisible
        /// resize edges reach past what shows (left, top, right, bottom), both read once at WM_ENTERSIZEMOVE.</summary>
        public RECT Home;
        public bool HasHome;
        public int InLeft, InTop, InRight, InBottom;
        /// <summary>Where the window really was the last time it showed as a normal window (screen pixels), and which of what
        /// shows touched its screen's work-area edges then (Ted, 2026-12-15). Windows' own "normal place" isn't enough: a window
        /// arranged by Windows Snap keeps its size from before, and comes back at that size after the tray.</summary>
        public RECT LastNormal;
        public bool HasLastNormal;
        public SnapEdges Flush;
        /// <summary>Set while the window is hidden in the tray, so showing it again doesn't record the place it is put back from.</summary>
        public bool Away;
    }

    [Flags]
    private enum SnapEdges { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8 }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, Limits> Guarded = new();

    /// <summary>Once the window has a handle (SourceInitialized): keeps its size and title bar on the screen from then on.</summary>
    public static void Guard(Window w)
    {
        if (HwndSource.FromVisual(w) is not HwndSource source || Guarded.TryGetValue(w, out _)) return;
        var limits = new Limits { DesignedWidth = w.MinWidth, DesignedHeight = w.MinHeight };
        Guarded.Add(w, limits);
        TextScale.LimitsChanged += scaled =>
        {
            if (scaled != w) return;
            limits.DesignedWidth = w.MinWidth;
            limits.DesignedHeight = w.MinHeight;
            limits.WrittenWidth = limits.WrittenHeight = double.NaN;
            Fit(w, limits);
        };
        source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            switch (msg)
            {
                case WM_ENTERSIZEMOVE:
                    try { StartSnap(hwnd, limits); }
                    catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { limits.HasHome = false; }
                    break;
                case WM_MOVING:
                    try
                    {
                        if (SnapMove(hwnd, limits, lParam)) handled = true;
                        if (KeepTitleBar(hwnd, lParam)) handled = true;
                    }
                    catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
                    return handled ? (IntPtr)1 : IntPtr.Zero;
                case WM_SIZING:
                    try
                    {
                        if (SnapResize(hwnd, limits, (int)wParam, lParam)) handled = true;
                        if (HoldToScreen(hwnd, (int)wParam, lParam)) handled = true;
                    }
                    catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
                    return handled ? (IntPtr)1 : IntPtr.Zero;
                case WM_WINDOWPOSCHANGED:
                    try { Note(hwnd, limits); }
                    catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
                    break;
                case WM_EXITSIZEMOVE:
                    limits.HasHome = false;
                    Later(w, limits);
                    break;
                case WM_DPICHANGED:
                case WM_DISPLAYCHANGE:
                case WM_SETTINGCHANGE when wParam == (IntPtr)SPI_SETWORKAREA || wParam == IntPtr.Zero:
                    Later(w, limits);
                    break;
            }
            return IntPtr.Zero;
        });
        Fit(w, limits);
    }

    /// <summary>Once the message that changed things has finished (WPF is still handling a DPI change then).</summary>
    private static void Later(Window w, Limits limits)
    {
        if (limits.Pending) return;
        limits.Pending = true;
        w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { limits.Pending = false; Fit(w, limits); });
    }

    /// <summary>The smallest and largest size for the screen the window is on now, then the window moved so its title bar is on it.</summary>
    private static void Fit(Window w, Limits limits)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        try
        {
            // A new designed minimum (XAML or Text Size) replaces the remembered one; our own writes don't.
            if (!w.MinWidth.Equals(limits.WrittenWidth)) limits.DesignedWidth = w.MinWidth;
            if (!w.MinHeight.Equals(limits.WrittenHeight)) limits.DesignedHeight = w.MinHeight;
            if (!WorkAreaOf(hwnd, out var work)) return;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(w);
            var (gapX, gapY) = Gaps(hwnd, dpi.DpiScaleX);
            var areaW = work.Right - work.Left;
            var areaH = work.Bottom - work.Top;
            // Sizes in pixels of what shows (the window's own rectangle has invisible resize edges around it).
            var minW = WindowSize.SmallestOn((int)Math.Ceiling(limits.DesignedWidth * dpi.DpiScaleX) - gapX, areaW) + gapX;
            var minH = WindowSize.SmallestOn((int)Math.Ceiling(limits.DesignedHeight * dpi.DpiScaleY) - gapY, areaH) + gapY;
            var newMinW = Math.Min(limits.DesignedWidth, minW / dpi.DpiScaleX);
            var newMinH = Math.Min(limits.DesignedHeight, minH / dpi.DpiScaleY);
            // Maximized, Windows makes a window a little bigger than the work area (its edges hang over); a smaller maximum
            // would leave a gap, so the maximum allows that much and dragging an edge is held to the screen in WM_SIZING.
            var (frameX, frameY) = Frame(hwnd);
            var maxW = (areaW + 2 * frameX) / dpi.DpiScaleX;
            var maxH = (areaH + 2 * frameY) / dpi.DpiScaleY;
            limits.WrittenWidth = newMinW;
            limits.WrittenHeight = newMinH;
            if (!w.MinWidth.Equals(newMinW)) w.MinWidth = newMinW;
            if (!w.MinHeight.Equals(newMinH)) w.MinHeight = newMinH;
            if (!w.MaxWidth.Equals(maxW)) w.MaxWidth = maxW;
            if (!w.MaxHeight.Equals(maxH)) w.MaxHeight = maxH;
            if (w.WindowState == WindowState.Normal && GetWindowRect(hwnd, out var rect))
            {
                // Never bigger than the screen it is on now (moved to a smaller screen, or the taskbar grew), then the title bar on it.
                var r = rect;
                var width = Math.Min(r.Right - r.Left, areaW + gapX);
                var height = Math.Min(r.Bottom - r.Top, areaH + gapY);
                r.Right = r.Left + width; r.Bottom = r.Top + height;
                KeepTitleBar(hwnd, ref r);
                if (!r.Equals(rect))
                    SetWindowPos(hwnd, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    /// <summary>After every move or resize while the window shows as a normal window: where it is, and which edges are on the work area's.</summary>
    private static void Note(IntPtr hwnd, Limits limits)
    {
        if (limits.Away || !IsWindowVisible(hwnd) || IsIconic(hwnd) || IsZoomed(hwnd) || !GetWindowRect(hwnd, out var r)) return;
        limits.LastNormal = r;
        limits.HasLastNormal = true;
        limits.Flush = SnapEdges.None;
        if (!WorkAreaOf(hwnd, out var work)) return;
        var shown = r;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var dwm, Marshal.SizeOf<RECT>()) == 0 && dwm.Right > dwm.Left) shown = dwm;
        if (Math.Abs(shown.Left - work.Left) <= 1) limits.Flush |= SnapEdges.Left;
        if (Math.Abs(shown.Top - work.Top) <= 1) limits.Flush |= SnapEdges.Top;
        if (Math.Abs(shown.Right - work.Right) <= 1) limits.Flush |= SnapEdges.Right;
        if (Math.Abs(shown.Bottom - work.Bottom) <= 1) limits.Flush |= SnapEdges.Bottom;
    }

    /// <summary>Just before the window hides in the tray (Close or Minimize to System Tray): its place is kept as it is now.</summary>
    public static void Hiding(Window w)
    {
        if (Guarded.TryGetValue(w, out var limits)) limits.Away = true;
    }

    /// <summary>
    /// Once the window shows again from the tray (Ted, 2026-12-15: "The window snap doesn't reset when you reopen the app from the
    /// tray ... retain the window dimensions and also keep the snap position at the edges"): it goes back to exactly the place and
    /// size it had, and an edge that was on the screen's edge is put on it again, even if the taskbar moved meanwhile.
    /// </summary>
    public static void Returned(Window w)
    {
        if (!Guarded.TryGetValue(w, out var limits)) return;
        limits.Away = false;
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero || !limits.HasLastNormal || w.WindowState != WindowState.Normal) return;
        try
        {
            var r = limits.LastNormal;
            var monitor = MonitorFromRect(ref r, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (limits.Flush != SnapEdges.None && monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) && GetWindowRect(hwnd, out var outer)
                && DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var dwm, Marshal.SizeOf<RECT>()) == 0)
            {
                // The invisible resize edges, so what shows is what goes on the edge.
                int il = dwm.Left - outer.Left, it = dwm.Top - outer.Top, ir = outer.Right - dwm.Right, ib = outer.Bottom - dwm.Bottom;
                if (il is >= 0 and <= 40 && it is >= 0 and <= 40 && ir is >= 0 and <= 40 && ib is >= 0 and <= 40)
                {
                    var work = info.rcWork;
                    int w0 = r.Right - r.Left, h0 = r.Bottom - r.Top;
                    if (limits.Flush.HasFlag(SnapEdges.Left)) { r.Left = work.Left - il; if (!limits.Flush.HasFlag(SnapEdges.Right)) r.Right = r.Left + w0; }
                    if (limits.Flush.HasFlag(SnapEdges.Right)) { r.Right = work.Right + ir; if (!limits.Flush.HasFlag(SnapEdges.Left)) r.Left = r.Right - w0; }
                    if (limits.Flush.HasFlag(SnapEdges.Top)) { r.Top = work.Top - it; if (!limits.Flush.HasFlag(SnapEdges.Bottom)) r.Bottom = r.Top + h0; }
                    if (limits.Flush.HasFlag(SnapEdges.Bottom)) { r.Bottom = work.Bottom + ib; if (!limits.Flush.HasFlag(SnapEdges.Top)) r.Top = r.Bottom - h0; }
                }
            }
            if (GetWindowRect(hwnd, out var now) && now.Equals(r)) { Note(hwnd, limits); return; }
            SetWindowPos(hwnd, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, SWP_NOZORDER | SWP_NOACTIVATE);
            Note(hwnd, limits);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    /// <summary>Snap to Screen Edges (Ted, 2026-12-11, Core <see cref="WindowSnap"/>): when a drag or resize starts, the screen it
    /// starts on becomes "home" and the invisible resize edges are measured, so what snaps is the edge you see.</summary>
    private static void StartSnap(IntPtr hwnd, Limits limits)
    {
        limits.HasHome = false;
        if (!Settings.Current.SnapToEdges || !WorkAreaOf(hwnd, out var work) || !GetWindowRect(hwnd, out var outer)) return;
        limits.Home = work;
        limits.InLeft = limits.InTop = limits.InRight = limits.InBottom = 0;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var shown, Marshal.SizeOf<RECT>()) == 0)
        {
            var l = shown.Left - outer.Left; var t = shown.Top - outer.Top; var r = outer.Right - shown.Right; var b = outer.Bottom - shown.Bottom;
            if (l is >= 0 and <= 40 && t is >= 0 and <= 40 && r is >= 0 and <= 40 && b is >= 0 and <= 40)
            { limits.InLeft = l; limits.InTop = t; limits.InRight = r; limits.InBottom = b; }
        }
        limits.HasHome = true;
    }

    /// <summary>Holding Shift while dragging moves the window freely for that drag.</summary>
    private static bool SnapAllowed(Limits limits) => limits.HasHome && Settings.Current.SnapToEdges && (GetKeyState(VK_SHIFT) & 0x8000) == 0;

    private static (int Distance, int Hold) SnapPixels(IntPtr hwnd)
    {
        var scale = GetDpiForWindowSafe(hwnd) / 96.0;
        return (WindowSnap.Scaled(WindowSnap.NormalizeDistance(Settings.Current.SnapDistance), scale),
                WindowSnap.Scaled(WindowSnap.HoldPixels(Settings.Current.SnapHold), scale));
    }

    private static WindowSnap.Box Shown(Limits limits, RECT r) =>
        new(r.Left + limits.InLeft, r.Top + limits.InTop, r.Right - limits.InRight, r.Bottom - limits.InBottom);

    private static WindowSnap.Box BoxOf(RECT r) => new(r.Left, r.Top, r.Right, r.Bottom);

    /// <summary>While the window is dragged: its edges snap to its home screen's edges and are held there until pushed well past;
    /// once let go, it snaps (without holding) to the screen under the pointer.</summary>
    private static bool SnapMove(IntPtr hwnd, Limits limits, IntPtr rectPtr)
    {
        if (!SnapAllowed(limits)) return false;
        var r = Marshal.PtrToStructure<RECT>(rectPtr);
        var shown = Shown(limits, r);
        var (distance, hold) = SnapPixels(hwnd);
        var (dx, dy, freeX, freeY) = WindowSnap.Move(shown, BoxOf(limits.Home), distance, hold);
        if ((freeX || freeY) && GetCursorPos(out var cursor))
        {
            var monitor = MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) && !info.rcWork.Equals(limits.Home))
            {
                var (ox, oy) = WindowSnap.SnapOnto(shown, BoxOf(info.rcWork), distance, freeX, freeY);
                if (freeX) dx = ox;
                if (freeY) dy = oy;
            }
        }
        if (dx == 0 && dy == 0) return false;
        r.Left += dx; r.Right += dx; r.Top += dy; r.Bottom += dy;
        Marshal.StructureToPtr(r, rectPtr, false);
        return true;
    }

    /// <summary>While an edge is dragged to resize: the moving edges snap and hold to the home screen's edges.</summary>
    private static bool SnapResize(IntPtr hwnd, Limits limits, int edge, IntPtr rectPtr)
    {
        if (!SnapAllowed(limits)) return false;
        var r = Marshal.PtrToStructure<RECT>(rectPtr);
        var shown = Shown(limits, r);
        var (distance, hold) = SnapPixels(hwnd);
        var to = WindowSnap.Resize(shown, edge, BoxOf(limits.Home), distance, hold);
        if (to == shown) return false;
        r.Left = to.Left - limits.InLeft; r.Top = to.Top - limits.InTop; r.Right = to.Right + limits.InRight; r.Bottom = to.Bottom + limits.InBottom;
        Marshal.StructureToPtr(r, rectPtr, false);
        return true;
    }

    /// <summary>While the window is dragged: the rectangle Windows is about to use, moved so the title bar stays grabbable.</summary>
    private static bool KeepTitleBar(IntPtr hwnd, IntPtr rectPtr)
    {
        var r = Marshal.PtrToStructure<RECT>(rectPtr);
        if (!KeepTitleBar(hwnd, ref r)) return false;
        Marshal.StructureToPtr(r, rectPtr, false);
        return true;
    }

    private static bool KeepTitleBar(IntPtr hwnd, ref RECT r)
    {
        var dpi = GetDpiForWindowSafe(hwnd) / 96.0;
        var (gapX, _) = Gaps(hwnd, dpi);
        // The middle of the title bar, 15 px down from the top of what shows.
        var grab = new POINT { X = r.Left + (r.Right - r.Left) / 2, Y = r.Top + (int)(15 * dpi) };
        var monitor = MonitorFromPoint(grab, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
        var w = info.rcWork;
        var (dx, dy) = WindowSize.KeepGrabbable(grab.X, grab.Y, (w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top), (int)(8 * dpi));
        if (dx == 0 && dy == 0) return false;
        r.Left += dx; r.Right += dx; r.Top += dy; r.Bottom += dy;
        return true;
    }

    /// <summary>While an edge is dragged: the window never gets bigger than the work area of its screen (Ted, 2026-11-28);
    /// the edge being dragged stops, the other side stays where it is.</summary>
    private static bool HoldToScreen(IntPtr hwnd, int edge, IntPtr rectPtr)
    {
        var r = Marshal.PtrToStructure<RECT>(rectPtr);
        var monitor = MonitorFromRect(ref r, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
        var (gapX, gapY) = Gaps(hwnd, GetDpiForWindowSafe(hwnd) / 96.0);
        var maxW = info.rcWork.Right - info.rcWork.Left + gapX;
        var maxH = info.rcWork.Bottom - info.rcWork.Top + gapY;
        var changed = false;
        if (r.Right - r.Left > maxW)
        {
            if (edge is WMSZ_LEFT or WMSZ_TOPLEFT or WMSZ_BOTTOMLEFT) r.Left = r.Right - maxW; else r.Right = r.Left + maxW;
            changed = true;
        }
        if (r.Bottom - r.Top > maxH)
        {
            if (edge is WMSZ_TOP or WMSZ_TOPLEFT or WMSZ_TOPRIGHT) r.Top = r.Bottom - maxH; else r.Bottom = r.Top + maxH;
            changed = true;
        }
        if (changed) Marshal.StructureToPtr(r, rectPtr, false);
        return changed;
    }

    /// <summary>How far Windows lets a maximized window hang over each edge of the work area (its resize frame).</summary>
    private static (int X, int Y) Frame(IntPtr hwnd)
    {
        var dpi = GetDpiForWindowSafe(hwnd);
        try
        {
            var padded = GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi);
            return (GetSystemMetricsForDpi(SM_CXSIZEFRAME, dpi) + padded, GetSystemMetricsForDpi(SM_CYSIZEFRAME, dpi) + padded);
        }
        catch (EntryPointNotFoundException) { var f = (int)Math.Round(8 * dpi / 96.0); return (f, f); }
    }

    private static bool WorkAreaOf(IntPtr hwnd, out RECT work)
    {
        work = default;
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
        work = info.rcWork;
        return work.Right > work.Left && work.Bottom > work.Top;
    }

    /// <summary>The invisible resize edges in pixels (both sides together, across and down): the window's rectangle minus what
    /// Windows draws. About 7 px a side at 100% on Windows 10 and 11, none on top.</summary>
    private static (int X, int Y) Gaps(IntPtr hwnd, double dpi)
    {
        if (GetWindowRect(hwnd, out var outer) && DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var shown, Marshal.SizeOf<RECT>()) == 0)
        {
            var x = (shown.Left - outer.Left) + (outer.Right - shown.Right);
            var y = (shown.Top - outer.Top) + (outer.Bottom - shown.Bottom);
            if (x is >= 0 and <= 80 && y is >= 0 and <= 80 && shown.Right > shown.Left) return (x, y);
        }
        return ((int)Math.Round(14 * dpi), (int)Math.Round(7 * dpi));
    }

    private static uint GetDpiForWindowSafe(IntPtr hwnd)
    {
        try { var d = GetDpiForWindow(hwnd); return d == 0 ? 96 : d; }
        catch (EntryPointNotFoundException) { return 96; }
    }

    /// <summary>The saved place moved onto the screen it overlaps most, or the nearest one, inside that screen's work area.
    /// Window placements are in workspace coordinates (the primary screen's work area starts at 0,0), screens in screen
    /// coordinates, so the primary screen's taskbar offset is taken off before comparing.</summary>
    private static WindowSize.Placement OnScreen(WindowSize.Placement saved)
    {
        var (dx, dy) = WorkspaceOffset();
        var rect = new RECT { Left = saved.Left + dx, Top = saved.Top + dy, Right = saved.Left + dx + saved.Width, Bottom = saved.Top + dy + saved.Height };
        var monitor = MonitorFromRect(ref rect, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return saved;
        var work = info.rcWork;
        // The invisible resize edge (about 7 px at 100%) may hang past the sides and bottom, so a window snapped to the edges
        // opens exactly there (Ted, 2026-12-15).
        var hang = (int)Math.Round(7 * DpiOf(monitor) / 96.0);
        return saved.KeptOn(work.Left - dx, work.Top - dy, work.Right - work.Left, work.Bottom - work.Top, hang, hang);
    }

    private static (int X, int Y) WorkspaceOffset()
    {
        var origin = new POINT();
        var primary = MonitorFromPoint(origin, MONITOR_DEFAULTTOPRIMARY);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (primary == IntPtr.Zero || !GetMonitorInfo(primary, ref info)) return (0, 0);
        return (info.rcWork.Left - info.rcMonitor.Left, info.rcWork.Top - info.rcMonitor.Top);
    }

    private const int SW_HIDE = 0, SW_SHOWMINIMIZED = 2, SW_SHOWMAXIMIZED = 3, WPF_RESTORETOMAXIMIZED = 2;
    private const int MONITOR_DEFAULTTOPRIMARY = 1, MONITOR_DEFAULTTONEAREST = 2;
    private const int WM_SETTINGCHANGE = 0x001A, WM_DISPLAYCHANGE = 0x007E, WM_MOVING = 0x0216, WM_WINDOWPOSCHANGED = 0x0047, WM_ENTERSIZEMOVE = 0x0231, WM_EXITSIZEMOVE = 0x0232, WM_DPICHANGED = 0x02E0;
    private const int WM_SIZING = 0x0214, WMSZ_LEFT = 1, WMSZ_TOP = 3, WMSZ_TOPLEFT = 4, WMSZ_TOPRIGHT = 5, WMSZ_BOTTOMLEFT = 7;
    private const int SM_CXSIZEFRAME = 32, SM_CYSIZEFRAME = 33, SM_CXPADDEDBORDER = 92;
    private const int SPI_SETWORKAREA = 0x002F, DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int VK_SHIFT = 0x10;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT
    {
        public int length, flags, showCmd;
        public POINT minPosition, maxPosition;
        public RECT normalPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor, rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref RECT lprc, int dwFlags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, int dwFlags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int dwFlags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] private static extern short GetKeyState(int key);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);
}
