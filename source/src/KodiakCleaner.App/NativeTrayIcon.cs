using System.Windows;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace KodiakCleaner.App;

/// <summary>
/// One icon by the clock, through Windows' own Shell_NotifyIcon (size review, Ted 2026-12-09). It replaces Windows Forms' NotifyIcon,
/// which was the only reason the whole Windows Forms library (about 9 MB of the download) shipped with Kodiak Cleaner. It lives on
/// the thread that makes it (a WPF Dispatcher thread): a hidden window there receives the icon's clicks. When Explorer restarts,
/// the icon is put back. Menus are WPF menus from <see cref="TrayMenu"/>.
/// </summary>
public sealed class NativeTrayIcon : IDisposable
{
    private const int CallbackMessage = 0x8000 + 0x4B43; // WM_APP + a number of our own
    private static readonly int TaskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private static int _nextId;

    private readonly HwndSource _window;
    private readonly int _id = Interlocked.Increment(ref _nextId);
    private IntPtr _icon;
    private bool _ownsIcon;
    private string _text = "";
    private bool _visible;
    private bool _added;

    public NativeTrayIcon()
    {
        // A plain window that is never shown: Windows sends the icon's mouse messages to it, and a menu can take the foreground from it.
        _window = new HwndSource(new HwndSourceParameters("Kodiak Cleaner Tray") { Width = 0, Height = 0, WindowStyle = 0 });
        _window.AddHook(Hook);
    }

    public Dispatcher Dispatcher => _window.Dispatcher;

    /// <summary>Left click (button released).</summary>
    public event Action? Click;
    public event Action? DoubleClick;
    /// <summary>
    /// When the button of the click being handled now was pressed (a tick count, like <see cref="Environment.TickCount"/>), so the
    /// time before Kodiak Cleaner heard of it counts too. Taken from Windows' last-input time when the press arrives (the mouse
    /// rarely moves while a button is down); GetMessageTime isn't used because Explorer's icon messages don't set it.
    /// </summary>
    public int LastClickTick { get; private set; } = Environment.TickCount;

    /// <summary>When the press reached Kodiak Cleaner.</summary>
    public int LastPressArrived { get; private set; } = Environment.TickCount;

    /// <summary>Right click: show the menu here (<see cref="ShowMenu"/>).</summary>
    public event Action? RightClick;
    public event Action? BalloonClicked;
    public event Action? BalloonClosed;

    /// <summary>The hover text (Windows shows 127 characters at most).</summary>
    public string Text
    {
        get => _text;
        set { _text = value.Length > 127 ? value[..127] : value; Update(); }
    }

    /// <summary>Sets the picture. With <paramref name="owned"/> the handle is destroyed when it's replaced or the icon goes.</summary>
    public void SetIcon(IntPtr icon, bool owned)
    {
        var old = _ownsIcon ? _icon : IntPtr.Zero;
        _icon = icon;
        _ownsIcon = owned;
        Update();
        if (old != IntPtr.Zero && old != icon) DestroyIcon(old);
    }

    public bool Visible
    {
        get => _visible;
        set
        {
            if (_visible == value) return;
            _visible = value;
            if (value) Add(); else Remove();
        }
    }

    /// <summary>
    /// A Windows notification from this icon. Its picture follows <paramref name="kind"/> (Ted, 2026-12-10): good news gets a green
    /// circle with a white checkmark, a note Kodiak Cleaner's own icon, and only a problem the warning sign.
    /// </summary>
    public void ShowBalloon(string title, string text, KodiakCleaner.Core.Util.NoticeKind kind)
    {
        if (!_added) return;
        var data = Data(NIF_INFO);
        data.szInfoTitle = Cut(title, 63);
        data.szInfo = Cut(text, 255);
        data.dwInfoFlags = kind switch
        {
            KodiakCleaner.Core.Util.NoticeKind.Warning => NIIF_WARNING,
            KodiakCleaner.Core.Util.NoticeKind.Good when GoodIcon() is var good && good != IntPtr.Zero => UseBalloonIcon(ref data, good),
            _ => NIIF_NONE,
        };
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    /// <summary>Takes down this icon's notification if it is still showing.</summary>
    public void HideBalloon()
    {
        if (!_added) return;
        var data = Data(NIF_INFO);
        Shell_NotifyIcon(NIM_MODIFY, ref data); // empty text removes it
    }

    private static int UseBalloonIcon(ref NOTIFYICONDATAW data, IntPtr icon)
    {
        data.hBalloonIcon = icon;
        return NIIF_USER | NIIF_LARGE_ICON;
    }

    private static IntPtr _goodIcon;

    /// <summary>The green checkmark, drawn once at the large notification size (kept for the life of Kodiak Cleaner).</summary>
    private static IntPtr GoodIcon()
    {
        if (_goodIcon != IntPtr.Zero) return _goodIcon;
        try { _goodIcon = TrayIconImages.GoodCheck(GetSystemMetrics(SM_CXICON)); }
        catch (Exception e) when (e is InvalidOperationException or ExternalException or ResourceReferenceKeyNotFoundException) { }
        return _goodIcon;
    }

    /// <summary>
    /// Opens <paramref name="menu"/> at the mouse in front of everything, so a click anywhere else closes it. It shows in Kodiak Cleaner's
    /// own menu window, made once and kept (<see cref="TrayMenuWindow"/>), not a pop-up made from nothing each time (Ted, 2026-12-14).
    /// </summary>
    public static void ShowMenu(System.Windows.Controls.ContextMenu menu) => TrayMenuWindow.Open(menu);

    private void Add()
    {
        var data = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP);
        _added = Shell_NotifyIcon(NIM_ADD, ref data);
    }

    private void Remove()
    {
        if (!_added) return;
        var data = Data(0);
        Shell_NotifyIcon(NIM_DELETE, ref data);
        _added = false;
    }

    private void Update()
    {
        if (!_added) return;
        var data = Data(NIF_ICON | NIF_TIP);
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    private NOTIFYICONDATAW Data(int flags) => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _window.Handle,
        uID = _id,
        uFlags = flags,
        uCallbackMessage = CallbackMessage,
        hIcon = _icon,
        szTip = _text,
        szInfo = "",
        szInfoTitle = "",
    };

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == TaskbarCreated && _visible) { _added = false; Add(); } // Explorer restarted: the icon has to be added again
        if (msg != CallbackMessage) return IntPtr.Zero;
        switch ((int)lParam & 0xFFFF)
        {
            case WM_LBUTTONDOWN or WM_RBUTTONDOWN:
                LastPressArrived = Environment.TickCount;
                LastClickTick = LastInputTick() is int input && KodiakCleaner.Core.Util.SlowOpen.Elapsed(input, LastPressArrived) < 60_000 ? input : LastPressArrived;
                break;
        }
        switch ((int)lParam & 0xFFFF)
        {
            case WM_LBUTTONUP: Click?.Invoke(); break;
            case WM_LBUTTONDBLCLK: DoubleClick?.Invoke(); break;
            case WM_RBUTTONUP: RightClick?.Invoke(); break;
            case NIN_BALLOONUSERCLICK: BalloonClicked?.Invoke(); break;
            case NIN_BALLOONHIDE or NIN_BALLOONTIMEOUT: BalloonClosed?.Invoke(); break;
        }
        handled = true;
        return IntPtr.Zero;
    }

    private static string Cut(string s, int max) => s.Length > max ? s[..max] : s;

    public void Dispose()
    {
        Remove();
        _visible = false;
        _window.RemoveHook(Hook);
        _window.Dispose();
        if (_ownsIcon && _icon != IntPtr.Zero) DestroyIcon(_icon);
        _icon = IntPtr.Zero;
    }

    private const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    private const int NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_INFO = 0x10;
    private const int NIIF_NONE = 0, NIIF_WARNING = 2, NIIF_USER = 4, NIIF_LARGE_ICON = 0x20;
    private const int SM_CXICON = 11;
    private const int WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204;
    private const int WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONUP = 0x0205;
    private const int NIN_BALLOONHIDE = 0x0403, NIN_BALLOONTIMEOUT = 0x0404, NIN_BALLOONUSERCLICK = 0x0405;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int message, ref NOTIFYICONDATAW data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public int cbSize; public int dwTime; }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

    private static int? LastInputTick()
    {
        var info = new LASTINPUTINFO { cbSize = Marshal.SizeOf<LASTINPUTINFO>() };
        return GetLastInputInfo(ref info) ? info.dwTime : null;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    /// <summary>Windows' double-click time in ms (500 unless the person changed it), so a double-click on the icon counts as one click.</summary>
    public static int DoubleClickTime => (int)Math.Clamp(GetDoubleClickTime(), 200u, 900u);

    [DllImport("user32.dll")]
    internal static extern bool DestroyIcon(IntPtr handle);
}
