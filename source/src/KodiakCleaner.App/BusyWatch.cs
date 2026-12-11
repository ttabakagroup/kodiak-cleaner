using System.Diagnostics;
using System.Windows.Threading;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Notes in the activity log when the window's thread was busy for 2 seconds or more (Ted, 2026-12-11: the tray menu and window
/// were still slow sometimes). Every second a background thread asks the window's thread to do nothing and times how long the
/// answer takes; a slow answer means something held the thread, and the log line says when, for how long and whether the window
/// was showing, so the cause can be found from a real PC's log. It only reads a clock: no work is added to the window's thread.
/// </summary>
public static class BusyWatch
{
    /// <summary>Anything shorter isn't noted.</summary>
    public static readonly TimeSpan NoteFrom = TimeSpan.FromSeconds(2);

    private static Thread? _thread;

    public static void Start(Dispatcher dispatcher)
    {
        if (_thread is not null) return;
        _thread = new Thread(() => Watch(dispatcher)) { IsBackground = true, Name = "Kodiak Cleaner busy watch", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    private static void Watch(Dispatcher dispatcher)
    {
        var clock = new Stopwatch();
        while (!dispatcher.HasShutdownStarted)
        {
            Thread.Sleep(1000);
            try
            {
                clock.Restart();
                bool shown = false;
                var op = dispatcher.InvokeAsync(() => shown = System.Windows.Application.Current?.MainWindow?.IsVisible == true, DispatcherPriority.Send);
                op.Wait();
                clock.Stop();
                if (clock.Elapsed >= NoteFrom)
                    ActivityLog.Write("Speed", $"Kodiak Cleaner's window was busy for {clock.Elapsed.TotalSeconds:0.0} s" +
                                               (shown ? "" : " (hidden in the system tray)") + Running());
            }
            catch (Exception e) when (e is InvalidOperationException or TaskCanceledException or OperationCanceledException) { return; }
        }
    }

    private static string Running()
    {
        try
        {
            var titles = BackgroundTasks.Running.ToArray().Select(t => t.Title).ToList();
            return titles.Count == 0 ? "" : $" while running {string.Join(", ", titles)}";
        }
        catch (InvalidOperationException) { return ""; }
    }
}
