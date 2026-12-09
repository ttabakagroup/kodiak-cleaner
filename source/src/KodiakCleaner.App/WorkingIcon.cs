using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using KodiakCleaner.Core.Util;
using WinForms = System.Windows.Forms;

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
    private readonly Icon[] _frames;
    private readonly TrayMenuTheme _menuTheme;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private WinForms.NotifyIcon? _icon;
    private WinForms.Timer? _timer;
    private SynchronizationContext? _loop;
    private int _frame;

    private WorkingIcon(RunLog run, Icon[] frames, TrayMenuTheme menuTheme)
    {
        _run = run;
        _frames = frames;
        _menuTheme = menuTheme with { Font = (Font)menuTheme.Font.Clone(), IconFont = (Font)menuTheme.IconFont.Clone() }; // its own copies for its own thread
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
            Icon[] frames;
            TrayMenuTheme menu;
            if (System.Windows.Application.Current is not { } app) (frames, menu) = (Draw(), TrayMenuTheme.Current());
            else if (app.Dispatcher.CheckAccess())
            {
                if (app.MainWindow is null) ThemeManager.Apply(); // a run with no window: load the scheme's colors first
                (frames, menu) = (Draw(), TrayMenuTheme.Current());
            }
            else (frames, menu) = app.Dispatcher.Invoke(() => (Draw(), TrayMenuTheme.Current())); // a scheduled cleaning in the open copy: the colors live on the window's thread
            return new WorkingIcon(run, frames, menu);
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
            WinForms.Application.SetHighDpiMode(WinForms.HighDpiMode.PerMonitorV2);
            _loop = new WinForms.WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(_loop);
            // The menu is drawn in the scheme's colors (Ted, 2026-12-06), taken on the window's thread before this one started.
            _icon = new WinForms.NotifyIcon { Icon = _frames[0], Text = Tip(_run.Status), ContextMenuStrip = TrayMenu.Create(() => _menuTheme) };
            var open = TrayMenu.Add(_icon.ContextMenuStrip, "Open Log", "\uE8A5", () => { if (_run.Status.LogFile is { } f) Shell.OpenFile(f); });
            open.Enabled = _run.Status.LogFile is not null;
            TrayMenu.Line(_icon.ContextMenuStrip);
            var stop = TrayMenu.Add(_icon.ContextMenuStrip, "Stop After This Item", "\uE71A", null);
            stop.Click += (_, _) => { _run.Stop(); stop.Enabled = false; stop.Text = "Stopping After This Item"; };
            _icon.DoubleClick += (_, _) => { if (_run.Status.LogFile is { } f) Shell.OpenFile(f); };
            _icon.Visible = true;
            _timer = new WinForms.Timer { Interval = FrameMs };
            _timer.Tick += (_, _) => { _frame = (_frame + 1) % _frames.Length; if (_icon is not null) _icon.Icon = _frames[_frame]; };
            _timer.Start();
        }
        catch (Exception e) when (e is ExternalException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            ActivityLog.Write("Cleaner", "The moving icon couldn't be shown: " + e.Message);
            _ready.Set();
            return;
        }
        _ready.Set();
        WinForms.Application.Run();
    }

    private void OnChanged(RunStatusEntry s) => _loop?.Post(_ => { if (_icon is not null) _icon.Text = Tip(s); }, null);

    /// <summary>"Kodiak Cleaner: Clean Everything" and the current item, cut to Windows' 127 characters.</summary>
    public static string Tip(RunStatusEntry s)
    {
        var where = s.Total > 0 ? $"{Math.Min(s.Done + 1, s.Total)} of {s.Total}: " : "";
        var text = $"{AppInfo.Name}: {s.Title}\n{where}{s.Now}";
        return text.Length <= 127 ? text : text[..126] + "…";
    }

    /// <summary>The frames: the app's icon with a ring a quarter-turn long going round in its bottom-right corner.</summary>
    private static Icon[] Draw()
    {
        var back = ThemeColor("Primary", SystemColors.Highlight);
        var fore = ThemeColor("OnPrimary", SystemColors.HighlightText);
        using var appIcon = Icon.ExtractAssociatedIcon(Integration.ExePath) ?? throw new InvalidOperationException("No app icon.");
        using var baseBitmap = new Icon(appIcon, 32, 32).ToBitmap();
        var frames = new Icon[Frames];
        for (int i = 0; i < Frames; i++)
        {
            using var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                // The dance (Ted, 2026-12-03): the bear sways side to side and hops a little at each sway, the whole time it works.
                var (angle, hop) = DancePose(i);
                var state = g.Save();
                g.TranslateTransform(16, 30);
                g.RotateTransform(angle);
                g.TranslateTransform(-16, -30 + hop);
                g.DrawImage(baseBitmap, 0, 0, 32, 32);
                g.Restore(state);
                var badge = new RectangleF(17.5f, 17.5f, 14, 14);
                using var bg = new SolidBrush(back);
                g.FillEllipse(bg, badge);
                var ring = RectangleF.Inflate(badge, -3.6f, -3.6f);
                using var track = new Pen(Color.FromArgb(90, fore), 2.2f);
                g.DrawEllipse(track, ring);
                using var pen = new Pen(fore, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawArc(pen, ring, i * (360f / Frames) - 90, 110);
            }
            var handle = bmp.GetHicon();
            frames[i] = (Icon)Icon.FromHandle(handle).Clone();
            DestroyIcon(handle);
        }
        return frames;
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

    private static Color ThemeColor(string key, Color fallback)
    {
        var brush = System.Windows.Application.Current?.TryFindResource(key) as System.Windows.Media.SolidColorBrush;
        if (brush is null) return fallback;
        var c = brush.Color;
        return Color.FromArgb(c.A, c.R, c.G, c.B);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        _run.Changed -= OnChanged;
        var loop = _loop;
        if (loop is not null)
        {
            using var done = new ManualResetEventSlim();
            loop.Post(_ =>
            {
                _timer?.Stop();
                _timer?.Dispose();
                if (_icon is not null) { _icon.Visible = false; _icon.Dispose(); }
                WinForms.Application.ExitThread();
                done.Set();
            }, null);
            done.Wait(TimeSpan.FromSeconds(3));
        }
        foreach (var f in _frames) f.Dispose();
        _ready.Dispose();
    }
}
