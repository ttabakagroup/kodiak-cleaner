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
    private static volatile DispatcherOperation? _now;

    public static void Start(Dispatcher dispatcher)
    {
        if (_thread is not null) return;
        // Which job holds the thread (Ted, 2026-12-13: "busy for 2.1 s" didn't say what was busy). Only a reference is kept per job;
        // the name is worked out on the watch thread, and only when the thread was slow.
        dispatcher.Hooks.OperationStarted += (_, e) => _now = e.Operation;
        dispatcher.Hooks.OperationCompleted += (_, e) => { if (ReferenceEquals(_now, e.Operation)) _now = null; };
        dispatcher.Hooks.OperationAborted += (_, e) => { if (ReferenceEquals(_now, e.Operation)) _now = null; };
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
                var before = _now;
                bool shown = false;
                var op = dispatcher.InvokeAsync(() => shown = System.Windows.Application.Current?.MainWindow?.IsVisible == true, DispatcherPriority.Send);
                op.Wait();
                clock.Stop();
                if (clock.Elapsed >= NoteFrom)
                    ActivityLog.Write("Speed", $"Kodiak Cleaner's window was busy for {clock.Elapsed.TotalSeconds:0.0} s" +
                                               (shown ? "" : " (hidden in the system tray)") + Running() + Doing(before));
            }
            catch (Exception e) when (e is InvalidOperationException or TaskCanceledException or OperationCanceledException) { return; }
        }
    }

    /// <summary>", doing MainWindow.AfterStart" for the job that was running when the watch asked, or "" when none was (a Windows message).</summary>
    private static string Doing(DispatcherOperation? op)
    {
        try { return op is not null && JobName(op) is { Length: > 0 } name ? ", doing " + name : ""; }
        catch (Exception e) when (e is not OutOfMemoryException) { return ""; }
    }

    private const System.Reflection.BindingFlags Inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    private static readonly System.Reflection.FieldInfo? MethodField = typeof(DispatcherOperation).GetField("_method", Inside);
    private static readonly System.Reflection.FieldInfo? ArgsField = typeof(DispatcherOperation).GetField("_args", Inside);
    private static readonly System.Reflection.FieldInfo? TickField = typeof(DispatcherTimer).GetField("Tick", Inside);

    /// <summary>
    /// The job's own method. A timer names the methods its Tick runs, and the rest of an async method names that method (both are
    /// posted through helpers whose own names say nothing).
    /// </summary>
    internal static string? JobName(DispatcherOperation op)
    {
        if (MethodField?.GetValue(op) is not Delegate job) return null;
        var args = ArgsField?.GetValue(op);
        foreach (var o in new[] { job.Target, args })
        {
            if (o is DispatcherTimer timer) return "timer " + (TickField?.GetValue(timer) is Delegate tick ? string.Join(" + ", tick.GetInvocationList().Select(Describe)) : "?");
            if (AsyncMethod(o) is { } name) return name;
            if (o is Delegate inner && AsyncMethod(inner.Target) is { } innerName) return innerName;
        }
        return Describe(job);
    }

    /// <summary>"DueToolsWatch.CheckAsync" for the box .NET keeps an async method's state in.</summary>
    private static string? AsyncMethod(object? o)
    {
        var machine = o?.GetType().GetGenericArguments().LastOrDefault(t => typeof(System.Runtime.CompilerServices.IAsyncStateMachine).IsAssignableFrom(t));
        if (machine is null) return null;
        var name = machine.Name; // <CheckAsync>d__12
        var bare = name.TrimStart('<'); // a lambda's is <<Hook>b__1_2>d
        var method = bare.IndexOf('>') is > 0 and var end ? bare[..end] : name;
        var type = machine.DeclaringType;
        while (type is { DeclaringType: not null } && type.Name.StartsWith('<')) type = type.DeclaringType;
        return $"{type?.Name}.{method}";
    }

    private static string Describe(Delegate d)
    {
        var m = d.Method;
        var type = m.DeclaringType;
        // Lambdas live in compiler-made classes (<>c, <>c__DisplayClass); name the class they were written in.
        while (type is { DeclaringType: not null } && type.Name.StartsWith('<')) type = type.DeclaringType;
        return $"{type?.Name}.{m.Name}";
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
