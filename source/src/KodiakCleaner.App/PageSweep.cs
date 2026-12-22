using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// The page sweep (audit 2026-12-22, Ted: "go ahead with all the suggestions"; the Windows twin of the Linux edition's
/// tools/ui_check.py): with KODIAK_PAGE_SWEEP set to a report path, the window opens every page once, then again, writes how long
/// each took and every error, failed binding and pop-up to that file, and closes with the number of problems as its exit code.
/// Only for testing builds (tools/page-sweep.sh runs it under Wine); nothing in the app turns it on and nothing is sent.
/// </summary>
public static class PageSweep
{
    public const string Variable = "KODIAK_PAGE_SWEEP";

    public static string? ReportPath => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } p ? p : null;
    public static bool Active => ReportPath is not null;

    /// <summary>Errors that come from parts of Windows Wine doesn't have, never seen on a real PC.</summary>
    private static bool WineGap(ErrorRecord r) =>
        r.Type == nameof(NotImplementedException)
        || (r.Message + string.Join(" ", r.Causes) + string.Join(" ", r.Where)).Contains("System.Management", StringComparison.Ordinal);

    private sealed class BindingErrors : TraceListener
    {
        public readonly List<string> Lines = new();
        private readonly StringBuilder _part = new();
        public override void Write(string? message) => _part.Append(message);
        public override void WriteLine(string? message)
        {
            _part.Append(message);
            lock (Lines) Lines.Add(_part.ToString());
            _part.Clear();
        }
    }

    /// <summary>Starts the sweep a few seconds after the window has drawn itself, when <see cref="ReportPath"/> is set.</summary>
    public static void StartIfAsked(Window window, MainViewModel vm, TimeSpan startUp)
    {
        if (ReportPath is not { } path) return;
        var report = new StringBuilder();
        report.AppendLine($"Kodiak Cleaner {AppInfo.VersionName} page sweep, {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        report.AppendLine($"Window drawn {startUp.TotalMilliseconds:0} ms after the process started");
        int problems = 0;
        var errors = new List<string>();
        bool wine = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"Software\Wine") is not null;
        if (wine) report.AppendLine("Running under Wine: its missing parts (WMI, Windows Update history) are noted, not counted.");
        ErrorLog.Recorded += r =>
        {
            var line = $"{r.Kind} {r.Type}: {r.Message} ({string.Join(" < ", r.Where.Take(3))})";
            if (wine && WineGap(r)) line = "(Wine only) " + line;
            lock (errors) errors.Add(line);
        };
        var bindings = new BindingErrors();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindings);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;

        var keys = vm.SweepKeys.ToList();
        var queue = new Queue<string>(keys);
        int round = 1;
        string? open = null;
        var clock = new Stopwatch();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(4) };

        void Collect()
        {
            if (open is null)
            {
                // Start-up pop-ups (Beta notice, Getting Started) aren't a page's fault: closed and noted.
                foreach (var w in Application.Current.Windows.OfType<Window>().Where(w => w != window && w.IsVisible).ToList())
                {
                    report.AppendLine($"  (start-up pop-up closed: {w.GetType().Name} \"{w.Title}\")");
                    try { w.Close(); } catch (InvalidOperationException) { }
                }
                lock (errors) errors.Clear();
                lock (bindings.Lines) bindings.Lines.Clear();
                return;
            }
            List<string> e, b;
            lock (errors) { e = errors.ToList(); errors.Clear(); }
            // A template being taken down re-reads its bindings once with nothing to read from (error 3, DataItem=null): WPF's own
            // noise, not a broken binding.
            lock (bindings.Lines) { b = bindings.Lines.Where(l => !(l.Contains("Error: 3 :") && l.Contains("DataItem=null"))).ToList(); bindings.Lines.Clear(); }
            // Pop-ups the page opened (an error message, a question): counted, then closed so the sweep goes on.
            var popUps = Application.Current.Windows.OfType<Window>().Where(w => w != window && w.IsVisible).ToList();
            foreach (var w in e) report.AppendLine(w.StartsWith("(Wine only)", StringComparison.Ordinal) ? $"  {w}" : $"  ERROR {w}");
            e = e.Where(w => !w.StartsWith("(Wine only)", StringComparison.Ordinal)).ToList();
            foreach (var w in b) report.AppendLine($"  BINDING {w}");
            foreach (var w in popUps) { report.AppendLine($"  POP-UP {w.GetType().Name} \"{w.Title}\""); try { w.Close(); } catch (InvalidOperationException) { } }
            problems += e.Count + b.Count + popUps.Count;
        }

        timer.Tick += (_, _) =>
        {
            Collect();
            if (queue.Count == 0)
            {
                if (round == 1) { round = 2; queue = new Queue<string>(keys); report.AppendLine("Second visits:"); return; }
                else
                {
                    timer.Stop();
                    GC.Collect();
                    report.AppendLine($"Done: {problems} problem{(problems == 1 ? "" : "s")}, working set {Environment.WorkingSet / 1048576} MB, managed heap {GC.GetTotalMemory(true) / 1048576} MB");
                    try { File.WriteAllText(path, report.ToString()); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    MainWindow.SkipExitQuestion();
                    Environment.Exit(Math.Min(problems, 250));
                    return;
                }
            }
            open = queue.Dequeue();
            clock.Restart();
            vm.Navigate(open);
            var key = open;
            // The page counts as open once WPF has nothing left to draw for it.
            window.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => report.AppendLine($"{key}\t{clock.ElapsedMilliseconds} ms"));
        };
        report.AppendLine(round == 1 ? "First visits:" : "");
        timer.Start();
    }
}
