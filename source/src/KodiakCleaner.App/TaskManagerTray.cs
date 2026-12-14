using System.Globalization;
using System.Windows;
using System.Windows.Media;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Tools.TaskManager;

namespace KodiakCleaner.App;

/// <summary>
/// Show CPU and Memory by the Clock (Task Manager option, Ted 2026-11-27; off by default): a small icon in the notification area
/// with the processor percentage drawn on it and processor and memory use in its tooltip, updated with Resource Watch's
/// samples. Click opens the Task Manager. It's a second icon, separate from the Minimize/Close to System Tray icon. Colors come
/// from the current scheme (Primary and OnPrimary), like everything else.
/// </summary>
public sealed class TaskManagerTray : IDisposable
{
    private readonly NativeTrayIcon _icon;
    private readonly System.Windows.Controls.ContextMenu _menu;
    private readonly SystemUsage _usage = new();
    private int _lastShown = -1;

    public TaskManagerTray()
    {
        _icon = new NativeTrayIcon { Text = $"{AppInfo.Name}: CPU and Memory" };
        _menu = TrayMenu.Create(TrayMenuTheme.Current);
        TrayMenu.Add(_menu, "Open Task Manager", "\uE7C4", Open);
        TrayMenu.Add(_menu, "Turn Off This Readout", "\uE711", () =>
        {
            Settings.Current.TaskManagerTrayReadout = false;
            Settings.Current.Save();
            TaskManagerTools.UpdateListening();
        });
        _icon.Click += Open;
        _icon.RightClick += () => NativeTrayIcon.ShowMenu(_menu);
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
        var theme = TrayMenuTheme.Current();
        var text = percent >= 100 ? "99" : percent.ToString(CultureInfo.InvariantCulture);
        var icon = TrayIconImages.Draw(32, dc =>
        {
            var back = new SolidColorBrush(theme.Primary);
            var fore = new SolidColorBrush(theme.OnPrimary);
            dc.DrawRoundedRectangle(back, null, new Rect(0, 0, 32, 32), 7, 7);
            var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            var shape = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, text.Length > 1 ? 15 : 18, fore, 1.0);
            dc.DrawText(shape, new Point((32 - shape.Width) / 2, (32 - shape.Height) / 2));
        });
        _icon.SetIcon(icon, owned: true);
    }

    public void Dispose()
    {
        TrayMenuWindow.Close(_menu);
        _icon.Dispose();
    }
}
