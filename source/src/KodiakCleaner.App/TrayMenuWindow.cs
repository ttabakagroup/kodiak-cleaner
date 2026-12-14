using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace KodiakCleaner.App;

/// <summary>
/// Shows a tray menu (<see cref="TrayMenu.Create"/>) in a window of Kodiak Cleaner's own that is made once and then only shown and
/// hidden (Ted, 2026-12-14: the tray menu still took 2.9 s to appear on 0.9.72, all of it "laying out", with nothing else keeping
/// Kodiak Cleaner busy). A WPF ContextMenu opens in a see-through pop-up window that Windows makes from nothing on every right-click
/// and throws away when it closes, and drawing that kind of window the first time is slow on some graphics cards. This window is a
/// plain one (not see-through), kept with its drawing surface ready, with Windows 11's rounded corners.
/// The <see cref="ContextMenu"/> stays the list of items: each row shows its item's icon, text and enabled state as they change, a
/// click on a row is the item's Click, and the menu's Opened event still runs just before it shows (Check for Updates' label).
/// One window per menu, on the menu's own thread (the moving icon's menu lives on a thread of its own).
/// </summary>
public sealed class TrayMenuWindow : Window
{
    private static readonly ConditionalWeakTable<ContextMenu, TrayMenuWindow> Windows = new();

    private readonly ContextMenu _menu;
    private readonly Border _frame;
    private readonly StackPanel _rows;
    private bool _warm;

    private TrayMenuWindow(ContextMenu menu)
    {
        _menu = menu;
        Title = "Kodiak Cleaner Menu";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = false; // a plain window: drawn straight away, no see-through layer
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Resources = menu.Resources; // the same colors, fonts and radius, updated each time it opens
        SetResourceReference(BackgroundProperty, "TraySurface");
        UseLayoutRounding = true;
        TextScale.KeepSize(this); // placed at the mouse each time; Text Size comes from the menu, never re-centred
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        _rows = new StackPanel();
        KeyboardNavigation.SetDirectionalNavigation(_rows, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetTabNavigation(_rows, KeyboardNavigationMode.Cycle);
        _frame = new Border { BorderThickness = new Thickness(1), Padding = new Thickness(4), MinWidth = 190, Child = _rows };
        _frame.SetResourceReference(Border.BorderBrushProperty, "TrayLine");
        _frame.SetResourceReference(Border.BackgroundProperty, "TraySurface");
        _frame.SetResourceReference(TextElement.ForegroundProperty, "TrayText");
        _frame.SetResourceReference(TextElement.FontFamilyProperty, "TrayFont");
        TextElement.SetFontSize(_frame, 14);
        Typography.SetNumeralAlignment(_frame, FontNumeralAlignment.Tabular);
        Content = _frame;
        System.Windows.Automation.AutomationProperties.SetName(this, "Kodiak Cleaner menu");
        BuildRows();
        Deactivated += (_, _) => Hide();
        PreviewKeyDown += OnKey;
        PreviewMouseDown += OnMouseDown;
        LostMouseCapture += (_, _) => { if (IsVisible && !IsActive && Mouse.Captured is null) Hide(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible && Mouse.Captured is Visual held && (held == this || IsAncestorOf(held))) Mouse.Capture(null); };
        SourceInitialized += (_, _) => LookLikeAMenu();
    }

    /// <summary>The window for <paramref name="menu"/>, made the first time it's asked for (on the menu's thread).</summary>
    public static TrayMenuWindow For(ContextMenu menu) => Windows.GetValue(menu, m => new TrayMenuWindow(m));

    /// <summary>Opens <paramref name="menu"/> at the mouse, in front, with the keyboard on it; a click anywhere else closes it.</summary>
    public static void Open(ContextMenu menu) => For(menu).ShowAtMouse();

    /// <summary>Closes <paramref name="menu"/> if it's showing.</summary>
    public static void Close(ContextMenu menu)
    {
        if (Windows.TryGetValue(menu, out var w) && w.IsVisible) w.Hide();
    }

    /// <summary>Whether <paramref name="menu"/> is showing now.</summary>
    public static bool IsShowing(ContextMenu menu) => Windows.TryGetValue(menu, out var w) && w.IsVisible;

    /// <summary>
    /// Makes the window, lays it out and draws it once far off screen (never seen, never takes the focus), so the first right-click only
    /// has to move it and show it.
    /// </summary>
    public static void Prepare(ContextMenu menu)
    {
        var w = For(menu);
        if (w._warm || w.IsVisible) return;
        w._warm = true;
        w.FollowMenu();
        w.Left = -32000;
        w.Top = -32000;
        w.ShowActivated = false;
        w.Show();
        w.Hide();
        w.ShowActivated = true;
    }

    private void BuildRows()
    {
        _rows.Children.Clear();
        foreach (var entry in _menu.Items)
        {
            if (entry is Separator)
            {
                var line = new Border { Height = 1, Margin = new Thickness(8, 4, 8, 4) };
                line.SetResourceReference(Border.BackgroundProperty, "TrayLine");
                _rows.Children.Add(line);
                continue;
            }
            if (entry is not MenuItem item) continue;
            var glyph = new TextBlock
            {
                Text = (item.Icon as TextBlock)?.Text ?? "",
                FontSize = 14,
                Width = 18,
                Margin = new Thickness(0, 0, 10, 0),
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            glyph.SetResourceReference(TextBlock.FontFamilyProperty, "TrayIconFont");
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "TrayAccent");
            var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            text.SetBinding(TextBlock.TextProperty, new Binding(nameof(MenuItem.Header)) { Source = item });
            var row = new Button { Content = new DockPanel { Children = { glyph, text } } };
            DockPanel.SetDock(glyph, Dock.Left);
            row.SetResourceReference(StyleProperty, "TrayRow");
            row.SetBinding(IsEnabledProperty, new Binding(nameof(MenuItem.IsEnabled)) { Source = item });
            row.SetBinding(VisibilityProperty, new Binding(nameof(MenuItem.Visibility)) { Source = item });
            row.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new Binding(nameof(MenuItem.Header)) { Source = item });
            row.Click += (_, _) =>
            {
                Hide();
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
            };
            _rows.Children.Add(row);
        }
    }

    /// <summary>The menu's own Opened (its colors and Text Size, Check for Updates' label), then the same size as the menu would be.</summary>
    private void FollowMenu()
    {
        if (_rows.Children.Count != _menu.Items.Count) BuildRows();
        _menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent, _menu));
        _frame.LayoutTransform = _menu.LayoutTransform;
        _frame.CornerRadius = Resources["TrayRadius"] is CornerRadius r && !RoundedByWindows ? r : new CornerRadius(0);
    }

    private void ShowAtMouse()
    {
        FollowMenu();
        new WindowInteropHelper(this).EnsureHandle();
        // Size and place it in screen pixels: at the mouse, above it when the taskbar is below (like Windows' own tray menus), kept
        // inside the work area of the screen the mouse is on.
        GetCursorPos(out var mouse);
        var monitor = MonitorFromPoint(mouse, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        var work = GetMonitorInfo(monitor, ref info) ? info.rcWork : new RECT { Right = 1 << 15, Bottom = 1 << 15 };
        var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1.0;
        _frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = (int)Math.Ceiling(_frame.DesiredSize.Width * scale);
        var height = (int)Math.Ceiling(_frame.DesiredSize.Height * scale);
        var x = mouse.X + width <= work.Right ? mouse.X : mouse.X - width;
        var y = mouse.Y - height >= work.Top ? mouse.Y - height : mouse.Y;
        x = Math.Max(work.Left, Math.Min(x, work.Right - width));
        y = Math.Max(work.Top, Math.Min(y, work.Bottom - height));
        Left = x / scale;
        Top = y / scale;
        Show();
        var handle = new WindowInteropHelper(this).Handle;
        SetWindowPos(handle, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE);
        SetForegroundWindow(handle);
        Activate();
        // The keyboard starts on the window, not a row (like a menu opened with the mouse); the arrow keys go to the first row.
        Keyboard.Focus(this);
        // Should Windows not let it come to the front, a click outside still closes it: the menu holds the mouse, as a pop-up menu does.
        if (!IsActive) Mouse.Capture(this, CaptureMode.SubTree);
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(this);
        if (at.X >= 0 && at.Y >= 0 && at.X < ActualWidth && at.Y < ActualHeight) return;
        e.Handled = true;
        Hide();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Hide();
                e.Handled = true;
                break;
            case Key.Up or Key.Down when Keyboard.FocusedElement is not Button:
                var rows = _rows.Children.OfType<Button>().Where(b => b.IsEnabled && b.IsVisible).ToList();
                (e.Key == Key.Down ? rows.FirstOrDefault() : rows.LastOrDefault())?.Focus();
                e.Handled = true;
                break;
        }
    }

    private bool RoundedByWindows { get; set; }

    /// <summary>No Alt+Tab entry, and Windows 11's own rounded corners and edge where Windows offers them.</summary>
    private void LookLikeAMenu()
    {
        var handle = new WindowInteropHelper(this).Handle;
        SetWindowLongPtr(handle, GWL_EXSTYLE, (IntPtr)((long)GetWindowLongPtr(handle, GWL_EXSTYLE) | WS_EX_TOOLWINDOW));
        try
        {
            var round = DWMWCP_ROUNDSMALL;
            RoundedByWindows = DwmSetWindowAttribute(handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)) == 0
                               && Environment.OSVersion.Version.Build >= 22000;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { RoundedByWindows = false; }
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUNDSMALL = 3;
    private const int MONITOR_DEFAULTTONEAREST = 2;
    private const uint SWP_NOSIZE = 0x1;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT point, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
