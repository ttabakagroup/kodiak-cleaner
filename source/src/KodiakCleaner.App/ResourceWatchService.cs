using System.Windows;
using KodiakCleaner.Core.Tools.ResourceWatch;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Resource Watch inside Kodiak Cleaner (Ted, 2026-11-27): the app's one <see cref="ResourceWatcher"/>, recording only while Kodiak
/// Cleaner is open or in the tray (Ted's choice; no service, nothing else starts with Windows unless Start Kodiak Cleaner When
/// Windows Starts is on), and the alert when a flagged program starts. Pages that want live numbers (Task Manager) call
/// <c>Watcher.Subscribe</c>; it samples while anyone listens, recording or not.
/// </summary>
public static class ResourceWatchService
{
    private static ResourceWatcher? _watcher;
    private static List<LimitEvent> _events = new();
    private static DateTime _eventsRead;

    /// <summary>Shows Windows notifications (the tray icon); set at startup.</summary>
    public static TrayIcon? Notifier { get; set; }

    public static ResourceWatcher Watcher
    {
        get
        {
            if (_watcher is not null) return _watcher;
            _watcher = new ResourceWatcher(new ResourceHistory(Settings.Data.ResourceWatch), FileSignature.Check);
            Apply();
            _watcher.ProgramsStarted += OnProgramsStarted;
            _watcher.LimitsPassed += e => { lock (_events) _events.AddRange(e); };
            // Kodiak Cleaner's own guard asked for memory back (over its budget or climbing for hours).
            _watcher.TrimRequested += () => IdleMemory.Trim("over Resource Watch's memory budget");
            return _watcher;
        }
    }

    /// <summary>Raised on the UI thread when the history gained limits gone over (the page refreshes its flags).</summary>
    public static event Action? FlagsChanged;

    /// <summary>Trust changed outside the page (Is This Normal? > Trust This Program): the page reads its flags again.</summary>
    public static void RaiseFlagsChanged() => FlagsChanged?.Invoke();

    /// <summary>Puts the current settings (limits, history length) into the watcher.</summary>
    public static void Apply()
    {
        if (_watcher is null) return;
        _watcher.Limits = Settings.Current.ResourceLimits;
        _watcher.KeepDays = Settings.Current.ResourceKeepDays;
    }

    public static void StartIfOn()
    {
        if (!Settings.Current.ResourceWatch) return;
        try { Watcher.SetRecording(true); HiddenActivityService.Start(); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            ActivityLog.Write("Resource Watch", "Couldn't start: " + e.Message);
        }
    }

    public static void SetOn(bool on)
    {
        Settings.Current.ResourceWatch = on;
        Settings.Current.Save();
        Watcher.SetRecording(on);
        HiddenActivityService.Apply();
        ActivityLog.Write("Resource Watch", on ? "Turned on" : "Turned off");
    }

    public static void Stop()
    {
        HiddenActivityService.Stop();
        _watcher?.Dispose();
    }

    /// <summary>The limits gone over in the last 7 days, read from the history at most once a minute (and added to as they happen).</summary>
    public static List<LimitEvent> RecentEvents()
    {
        var now = DateTime.UtcNow;
        lock (_events)
        {
            if (now - _eventsRead > TimeSpan.FromMinutes(1))
            {
                _events = Watcher.History.ReadFlags(now - ResourceLimits.Window, now.AddMinutes(1));
                _eventsRead = now;
            }
            return _events.ToList();
        }
    }

    public static FlagResult Judge(WatchedApp app, List<LimitEvent> events) =>
        ResourceFlags.Judge(app, events, Settings.Current.ResourceLimits, Settings.Current.ResourceTrusted.Contains(app.Id), DateTime.UtcNow);

    /// <summary>How long after one alert the same program can alert again.</summary>
    public static readonly TimeSpan AlertAgainAfter = TimeSpan.FromHours(1);

    private static void OnProgramsStarted(IReadOnlyList<WatchedApp> apps, bool atStart)
    {
        if (!Settings.Current.ResourceAlerts) return;
        var events = RecentEvents();
        var now = DateTime.UtcNow;
        var flagged = apps
            .Where(a => a.LastAlertUtc is not { } last || now - last >= AlertAgainAfter)
            .Select(a => (App: a, Flag: Judge(a, events)))
            .Where(x => x.Flag.Flagged)
            .OrderBy(x => x.App.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (flagged.Count == 0) return;
        foreach (var (a, _) in flagged) Watcher.MarkAlerted(a.Id, now);
        var (title, text) = AlertText(flagged.Select(x => (x.App.Name, x.Flag)).ToList(), atStart);
        ActivityLog.Write("Resource Watch", $"Alert: {string.Join(", ", flagged.Select(x => x.App.Name))}");
        var first = flagged[0].App.Id;
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            Notifier?.Notify(title, text, () => (Application.Current as App)?.ShowPage("resources", first), KodiakCleaner.Core.Util.NoticeTopic.ResourceWatch);
            FlagsChanged?.Invoke();
        });
    }

    /// <summary>The notification's wording: one program with its main reason, or several by name.</summary>
    public static (string Title, string Text) AlertText(IReadOnlyList<(string Name, FlagResult Flag)> flagged, bool atStart)
    {
        if (flagged.Count == 1)
        {
            var (name, flag) = flagged[0];
            var tags = string.Join(", ", new[] { flag.IsNew ? "new" : null, flag.IsUnsigned ? "unsigned" : null }.Where(t => t is not null));
            var title = atStart ? $"Flagged Program Running: {name}" : $"Flagged Program Started: {name}";
            var reason = flag.Reasons.FirstOrDefault() ?? "It went over a Resource Watch limit.";
            return (title, (tags.Length > 0 ? $"This {tags} program was flagged. " : "") + reason + ". Click to see it in Resource Watch.");
        }
        var names = string.Join(", ", flagged.Select(f => f.Name).Take(4)) + (flagged.Count > 4 ? $" and {flagged.Count - 4} more" : "");
        return ($"{flagged.Count} Flagged Programs {(atStart ? "Running" : "Started")}", names + ". Click to see them in Resource Watch.");
    }
}
