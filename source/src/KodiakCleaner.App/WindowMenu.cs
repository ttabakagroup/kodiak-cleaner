using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace KodiakCleaner.App;

/// <summary>
/// The window menu (right-click the title bar, click the window's icon, or Alt+Space) in the app's own scheme (Ted, 2026-12-06:
/// every menu in the same theme). Windows draws that menu in its own plain style, so it's replaced with a themed right-click menu
/// holding the same commands: Restore, Move, Size, Minimize, Maximize and Close. Each sends Windows the same command its own menu
/// would, so Move and Size still work with the arrow keys and snapping is unchanged. Registered once for every window.
/// </summary>
public static class WindowMenu
{
    private const int WM_SYSCOMMAND = 0x0112, WM_NCRBUTTONUP = 0x00A5, HTCAPTION = 2, HTSYSMENU = 3;
    private const int SC_SIZE = 0xF000, SC_MOVE = 0xF010, SC_MINIMIZE = 0xF020, SC_MAXIMIZE = 0xF030, SC_CLOSE = 0xF060,
        SC_MOUSEMENU = 0xF090, SC_KEYMENU = 0xF100, SC_RESTORE = 0xF120;

    private static bool _registered;
    private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
        "Hooked", typeof(bool), typeof(WindowMenu), new PropertyMetadata(false));

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        // SizeChanged, as in TextScale: a class handler for Loaded never runs. By the first SizeChanged the window has its handle.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((s, _) =>
        {
            if (s is not Window w || (bool)w.GetValue(HookedProperty)) return;
            if (PresentationSource.FromVisual(w) is not HwndSource source) return;
            w.SetValue(HookedProperty, true);
            source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                handled = Handle(w, hwnd, msg, wParam, lParam);
                return IntPtr.Zero;
            });
        }));
    }

    private static bool Handle(Window w, IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam)
    {
        if (w.WindowStyle == WindowStyle.None) return false;
        if (msg == WM_NCRBUTTONUP && (wParam.ToInt32() == HTCAPTION || wParam.ToInt32() == HTSYSMENU))
        {
            ShowAt(w, hwnd, new Point((short)(lParam.ToInt64() & 0xFFFF), (short)((lParam.ToInt64() >> 16) & 0xFFFF)), keyboard: false);
            return true;
        }
        if (msg != WM_SYSCOMMAND) return false;
        var command = wParam.ToInt32() & 0xFFF0;
        // Alt+Space (lParam is the space key) and a click on the window's icon. Alt alone (lParam 0) still goes to Windows.
        if ((command == SC_KEYMENU && lParam.ToInt32() == ' ') || command == SC_MOUSEMENU)
        {
            GetWindowRect(hwnd, out var r);
            var caption = GetSystemMetrics(4 /* SM_CYCAPTION */) + GetSystemMetrics(33 /* SM_CYFRAME */) + GetSystemMetrics(92 /* SM_CXPADDEDBORDER */);
            ShowAt(w, hwnd, new Point(r.Left + 8, r.Top + caption), keyboard: command == SC_KEYMENU);
            return true;
        }
        return false;
    }

    private static void ShowAt(Window w, IntPtr hwnd, Point pixels, bool keyboard)
    {
        var resizable = w.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        var canMinimize = w.ResizeMode != ResizeMode.NoResize;
        var normal = w.WindowState == WindowState.Normal;
        var menu = new ContextMenu { Placement = PlacementMode.AbsolutePoint, PlacementTarget = w };
        void Add(string text, string glyph, int command, bool enabled, bool shown = true, string keys = "")
        {
            if (!shown) return;
            var item = new MenuItem
            {
                Header = text,
                IsEnabled = enabled,
                InputGestureText = keys,
                Icon = new TextBlock { Text = glyph, Style = (Style)w.FindResource("Icon"), FontSize = 14 },
            };
            // After the menu has closed: Move and Size start Windows' own keyboard loop, which must not run inside the menu's.
            item.Click += (_, _) => w.Dispatcher.BeginInvoke(() => PostMessage(hwnd, WM_SYSCOMMAND, (IntPtr)command, IntPtr.Zero));
            menu.Items.Add(item);
        }
        Add("Restore", "", SC_RESTORE, !normal, shown: canMinimize);
        Add("Move", "", SC_MOVE, normal);
        Add("Size", "", SC_SIZE, normal && resizable, shown: resizable);
        Add("Minimize", "", SC_MINIMIZE, w.WindowState != WindowState.Minimized, shown: canMinimize);
        Add("Maximize", "", SC_MAXIMIZE, w.WindowState != WindowState.Maximized && resizable, shown: canMinimize);
        menu.Items.Add(new Separator());
        Add("Close", "", SC_CLOSE, true, keys: "Alt+F4");
        // Screen pixels to the window's own units (AbsolutePoint works in those).
        var dips = PresentationSource.FromVisual(w)?.CompositionTarget?.TransformFromDevice.Transform(pixels) ?? pixels;
        menu.HorizontalOffset = dips.X;
        menu.VerticalOffset = dips.Y;
        menu.IsOpen = true;
        if (keyboard && menu.Items.OfType<MenuItem>().FirstOrDefault(i => i.IsEnabled) is { } first)
            menu.Dispatcher.BeginInvoke(() => first.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
}
