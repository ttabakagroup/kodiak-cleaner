using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Tools.TaskManager;
using WinForms = System.Windows.Forms;

namespace KodiakCleaner.App;

/// <summary>
/// Show CPU and Memory by the Clock (Task Manager option, Ted 2026-11-27; off by default): a small icon in the notification area
/// with the processor percentage drawn on it and processor and memory use in its tooltip, updated with Resource Watch's
/// samples. Click opens the Task Manager. It's a second icon, separate from the Minimize/Close to System Tray icon. Colors come
/// from the current scheme (Primary and OnPrimary), like everything else.
/// </summary>
public sealed class TaskManagerTray : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly SystemUsage _usage = new();
    private Icon? _drawn;
    private int _lastShown = -1;

    public TaskManagerTray()
    {
        _icon = new WinForms.NotifyIcon { Text = $"{AppInfo.Name}: CPU and Memory", ContextMenuStrip = TrayMenu.Create(TrayMenuTheme.Current) };
        TrayMenu.Add(_icon.ContextMenuStrip, "Open Task Manager", "\uE7C4", Open);
        TrayMenu.Add(_icon.ContextMenuStrip, "Turn Off This Readout", "\uE711", () =>
        {
            Settings.Current.TaskManagerTrayReadout = false;
            Settings.Current.Save();
            TaskManagerTools.UpdateListening();
        });
        _icon.Click += (_, e) => { if (e is WinForms.MouseEventArgs { Button: WinForms.MouseButtons.Left }) Open(); };
        _usage.CpuPercent(); // primes the first reading
        Draw(0, "");
    }

    public void Show() => _icon.Visible = true;

    private static void Open() => Application.Current?.Dispatcher.BeginInvoke(() => (Application.Current as App)?.ShowPage(TaskManagerKey.PageKey));

    /// <summary>Called from the sampler's thread; drawing happens on the window's thread.</summary>
    public void Update(LiveSnapshot _)
    {
        var cpu = _usage.CpuPercent();
        var memory = SystemUsage.Memory();
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (cpu is null) return;
            var percent = (int)Math.Round(cpu.Value);
            var tip = $"CPU {percent}%" + (memory is { } m ? $" · Memory {m.Percent}% ({KodiakCleaner.Core.Util.ByteSize.Format((long)m.Used)} of {KodiakCleaner.Core.Util.ByteSize.Format((long)m.Total)})" : "");
            Draw(percent, tip.Length > 63 ? tip[..63] : tip);
        });
    }

    private void Draw(int percent, string tip)
    {
        if (tip.Length > 0) _icon.Text = tip;
        if (percent == _lastShown) return;
        _lastShown = percent;
        var back = ThemeColor("Primary", System.Drawing.SystemColors.Highlight);
        var fore = ThemeColor("OnPrimary", System.Drawing.SystemColors.HighlightText);
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var bg = new SolidBrush(back);
            using var path = Rounded(new Rectangle(0, 0, 31, 31), 7);
            g.FillPath(bg, path);
            var text = percent >= 100 ? "99" : percent.ToString();
            using var font = new Font("Segoe UI", text.Length > 1 ? 15f : 18f, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
            using var fg = new SolidBrush(fore);
            var size = g.MeasureString(text, font);
            g.DrawString(text, font, fg, (32 - size.Width) / 2 + 0.5f, (32 - size.Height) / 2 + 1);
        }
        var handle = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(handle).Clone();
        DestroyIcon(handle);
        _icon.Icon = icon;
        _drawn?.Dispose();
        _drawn = icon;
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static System.Drawing.Color ThemeColor(string key, System.Drawing.Color fallback)
    {
        var brush = Application.Current?.TryFindResource(key) as System.Windows.Media.SolidColorBrush;
        if (brush is null) return fallback; // before a theme is loaded: Windows' own
        var c = brush.Color;
        return System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _drawn?.Dispose();
    }
}
