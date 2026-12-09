using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// The moving (dancing) icon by the clock while Kodiak Cleaner cleans without a window (Ted, 2026-12-03): a command-line job, a scheduled
/// cleaning, Clean When Windows Starts or the jump list's Run Cleaner. The Kodiak Cleaner icon with a small spinning ring in its
/// corner, drawn in the scheme's Primary and OnPrimary colors. Hovering shows what it's on ("12 of 48: Microsoft Edge: Cache");
/// right-click has Open Log and Stop After This Item. It goes as soon as the run ends. Settings > Cleaning > Show a Moving Icon While
/// Cleaning Without a Window (on by default) and /silent or /noicon leave it out for a fully silent run.
/// The icon lives on a thread of its own with its own message loop, because a command-line run keeps the main thread busy.
/// </summary>
public sealed class WorkingIcon : IDisposable
{
    public const int Frames = 12;
    private const int FrameMs = 90;

    private readonly RunLog _run;
    private readonly TrayMenuTheme _menuTheme;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private IntPtr[] _frames = [];
    private NativeTrayIcon? _icon;
    private DispatcherTimer? _timer;
    private Dispatcher? _loop;
    private int _frame;

    private WorkingIcon(RunLog run, TrayMenuTheme menuTheme)
    {
        _run = run;
        _menuTheme = menuTheme; // colors and fonts only, so its own thread can use them
        _thread = new Thread(Loop) { IsBackground = true, Name = "Kodiak Cleaner moving icon" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(5));
        _run.Changed += OnChanged;
    }

    /// <summary>Shows the icon for <paramref name="run"/>, or returns null when it's turned off or can't be drawn.</summary>
    public static WorkingIcon? Show(RunLog run)
    {
        if (!Settings.Current.WorkingIcon) return null;
        try
        {
            TrayMenuTheme menu;
            if (System.Windows.Application.Current is not { } app) menu = TrayMenuTheme.Current();
            else if (app.Dispatcher.CheckAccess())
            {
                if (app.MainWindow is null) ThemeManager.Apply(); // a run with no window: load the scheme's colors first
                menu = TrayMenuTheme.Current();
            }
            else menu = app.Dispatcher.Invoke(TrayMenuTheme.Current); // a scheduled cleaning in the open copy: the colors live on the window's thread
            var icon = new WorkingIcon(run, menu);
            if (icon._icon is null) { icon.Dispose(); return null; }
            return icon;
        }
        // Never let an icon stop the cleaning (no desktop to draw on, e.g. a task that runs whether or not anyone is signed in).
        catch (Exception e) when (e is ExternalException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            ActivityLog.Write("Cleaner", "The moving icon couldn't be shown: " + e.Message);
            return null;
        }
    }

    private void Loop()
    {
        try
        {
            _loop = Dispatcher.CurrentDispatcher;
            _frames = Draw(_menuTheme);
            // The menu is drawn in the scheme's colors (Ted, 2026-12-06), taken on the window's thread before this one started.
            var menu = TrayMenu.Create(() => _menuTheme);
            _icon = new NativeTrayIcon { Text = Tip(_run.Status) };
            _icon.SetIcon(_frames[0], owned: false);
            var open = TrayMenu.Add(menu, "Open Log", "\uE8A5", () => { if (_run.Status.LogFile is { } f) Shell.OpenFile(f); });
            open.IsEnabled = _run.Status.LogFile is not null;
            TrayMenu.Line(menu);
            var stop = TrayMenu.Add(menu, "Stop After This Item", "\uE71A", null);
            stop.Click += (_, _) => { _run.Stop(); stop.IsEnabled = false; stop.Header = "Stopping After This Item"; };
            _icon.RightClick += () => NativeTrayIcon.ShowMenu(menu);
            _icon.DoubleClick += () => { if (_run.Status.LogFile is { } f) Shell.OpenFile(f); };
            _icon.Visible = true;
            _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(FrameMs) };
            _timer.Tick += (_, _) => { _frame = (_frame + 1) % _frames.Length; _icon?.SetIcon(_frames[_frame], owned: false); };
            _timer.Start();
        }
        catch (Exception e) when (e is ExternalException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            ActivityLog.Write("Cleaner", "The moving icon couldn't be shown: " + e.Message);
            _icon?.Dispose();
            _icon = null;
            _loop = null; // this thread ends here, so nothing is left to shut down
            _ready.Set();
            return;
        }
        _ready.Set();
        Dispatcher.Run();
    }

    private void OnChanged(RunStatusEntry s) => _loop?.BeginInvoke(() => { if (_icon is not null) _icon.Text = Tip(s); });

    /// <summary>"Kodiak Cleaner: Clean Everything" and the current item, cut to Windows' 127 characters.</summary>
    public static string Tip(RunStatusEntry s)
    {
        var where = s.Total > 0 ? $"{Math.Min(s.Done + 1, s.Total)} of {s.Total}: " : "";
        var text = $"{AppInfo.Name}: {s.Title}\n{where}{s.Now}";
        return text.Length <= 127 ? text : text[..126] + "…";
    }

    /// <summary>The frames: the app's icon with a ring a quarter-turn long going round in its bottom-right corner.</summary>
    private static IntPtr[] Draw(TrayMenuTheme theme)
    {
        var bear = TrayIconImages.AppBitmap();
        var back = new SolidColorBrush(theme.Primary);
        var fore = theme.OnPrimary;
        var frames = new IntPtr[Frames];
        for (int i = 0; i < Frames; i++)
        {
            int frame = i;
            frames[i] = TrayIconImages.Draw(32, dc =>
            {
                // The dance (Ted, 2026-12-03): the bear sways side to side and hops a little at each sway, the whole time it works.
                var (angle, hop) = DancePose(frame);
                dc.PushTransform(new RotateTransform(angle, 16, 30));
                dc.PushTransform(new TranslateTransform(0, hop));
                dc.DrawImage(bear, new Rect(0, 0, 32, 32));
                dc.Pop();
                dc.Pop();
                var center = new Point(24.5, 24.5);
                dc.DrawEllipse(back, null, center, 7, 7);
                const double ring = 3.4; // 7 minus the 3.6 inset
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(90, fore.R, fore.G, fore.B)), 2.2), center, ring, ring);
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(fore), 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                    Arc(center, ring, frame * (360.0 / Frames) - 90, 110));
            });
        }
        return frames;
    }

    private static Geometry Arc(Point center, double radius, double startDegrees, double sweepDegrees)
    {
        Point At(double degrees) => new(center.X + radius * Math.Cos(degrees * Math.PI / 180), center.Y + radius * Math.Sin(degrees * Math.PI / 180));
        var figure = new PathFigure { StartPoint = At(startDegrees), IsClosed = false };
        figure.Segments.Add(new ArcSegment(At(startDegrees + sweepDegrees), new Size(radius, radius), 0, sweepDegrees > 180, SweepDirection.Clockwise, true));
        return new PathGeometry([figure]);
    }

    /// <summary>
    /// The bear's pose in frame <paramref name="frame"/>: a sway of up to 9 degrees each way about its feet, and a hop of up to 2 pixels
    /// at the far end of each sway. Two sways per turn of the ring (about once a second).
    /// </summary>
    public static (float Angle, float Hop) DancePose(int frame)
    {
        var t = 2 * Math.PI * (frame % Frames) / (Frames / 2.0);
        return ((float)(9 * Math.Sin(t)), (float)(-2 * Math.Abs(Math.Sin(t))));
    }

    public void Dispose()
    {
        _run.Changed -= OnChanged;
        var loop = _loop;
        if (loop is not null && !loop.HasShutdownStarted)
        {
            try
            {
                loop.Invoke(() =>
                {
                    _timer?.Stop();
                    _icon?.Dispose();
                    _icon = null;
                }, DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(3));
            }
            catch (Exception e) when (e is TimeoutException or TaskCanceledException or OperationCanceledException) { }
            loop.InvokeShutdown();
        }
        foreach (var f in _frames) if (f != IntPtr.Zero) NativeTrayIcon.DestroyIcon(f);
        _frames = [];
        _ready.Dispose();
    }
}
