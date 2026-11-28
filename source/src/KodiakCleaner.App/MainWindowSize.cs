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
            var place = new WindowSize.Placement(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, maximized);
            if (place.Width < WindowSize.Placement.Smallest || place.Height < WindowSize.Placement.Smallest) return;
            var text = place.ToString();
            if (text == Settings.Current.WindowPlacement) return;
            Settings.Current.WindowPlacement = text;
            Settings.Current.Save();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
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
        return saved.KeptOn(work.Left - dx, work.Top - dy, work.Right - work.Left, work.Bottom - work.Top);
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
}
