using System.Runtime.InteropServices;
using System.Windows.Threading;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.App.Views;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Ready Tools (Ted, 2026-12-10: "a tool should be ready for use rather than waiting to load after being launched"). The rules are
/// in Core <see cref="ReadyTools"/>; this runs them:
/// - A few seconds after the window is first shown, the likely tools are got ready one at a time, only when Kodiak Cleaner has
///   nothing else to do: <see cref="PageHost.Prepare"/> builds the page hidden and the page's <c>EnsureLoaded</c> reads its list
///   quietly (<see cref="BackgroundTasks.Quietly"/>: no corner card, no close warning). Optimized Mode does every shown tool.
/// - Resting the mouse on a tool in the sidebar gets it ready before the click (<see cref="Hovered"/>).
/// - Once a minute: tools not used for Unused Tools Give Back Memory's time (and not likely, open or working) are let go
///   (<see cref="PageHost.DropPage"/>, <see cref="IUnloadWhenIdle.Unload"/>) and the memory handed back; in Optimized Mode, lists are
///   read again on its schedule (not on battery).
/// Started in the tray, lists are read but pages are built only once the window is shown.
/// - Hidden in the tray for <see cref="IdleMemory.Delay"/>: every tool but Open To's page and the two most used is let go
///   (<see cref="LetGoWhileHidden"/>) and nothing is got ready until the window is shown again; then the likely tools are got
///   ready most used first. The memory stays low without being forced out (Ted, 2026-12-11).
/// </summary>
public static class ReadyToolsService
{
    /// <summary>How long after the window is first shown the likely tools are got ready.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(4);

    /// <summary>How long the mouse rests on a sidebar entry before that tool is got ready.</summary>
    public static readonly TimeSpan HoverDelay = TimeSpan.FromMilliseconds(180);

    private static MainViewModel? _vm;
    private static PageHost? _host;
    private static bool _started, _pumping, _resting;
    private static readonly Dictionary<string, DateTime> LastUsed = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, DateTime> LastRead = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<string> Queue = new();
    private static DispatcherTimer? _tick, _saveUses;

    /// <summary>Raised when a tool is got ready or let go (Settings shows the list).</summary>
    public static event Action? Changed;

    private static Settings S => Settings.Current;

    /// <summary>Starts Ready Tools for the main window (once).</summary>
    public static void Start(MainViewModel vm, PageHost host)
    {
        if (_started) return;
        _started = true;
        _vm = vm;
        _host = host;
        var first = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = StartDelay };
        first.Tick += (_, _) => { first.Stop(); PlanNow(); };
        first.Start();
        _tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        _tick.Tick += (_, _) => Tick();
        _tick.Start();
        // Started in the tray: the lists were read, the pages are built the first time the window is shown.
        host.IsVisibleChanged += (_, e) => { if (e.NewValue is true) { _resting = false; PlanNow(); } };
    }

    /// <summary>Ready Tools' settings changed: get ready what the new settings ask for now; letting go waits for the next minute.</summary>
    public static void SettingsChanged()
    {
        PlanNow();
        Changed?.Invoke();
    }

    /// <summary>The tools most likely to be opened next (keys).</summary>
    public static IReadOnlyList<string> Likely() => _vm is null ? Array.Empty<string>()
        : ReadyTools.Predict(_vm.OpenToKey, S.LastPage, S.PageUses, _vm.FavoriteKeys, _vm.ShownTools.Select(t => t.Key));

    /// <summary>Settings › Tools › Ready Tools' line: which tools are ready now, likely ones first.</summary>
    public static string Summary
    {
        get
        {
            if (_vm is null || _host is null) return ReadyTools.Summary(Array.Empty<string>(), S.OptimizedMode, S.ReadyAhead);
            var likely = Likely();
            var ready = _vm.ShownTools.Where(t => _vm.PageIfMade(t.Key) is { } p && _host.IsBuilt(p))
                .OrderBy(t => likely.Contains(t.Key) ? likely.ToList().IndexOf(t.Key) : int.MaxValue).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(t => t.Title).ToList();
            return ReadyTools.Summary(ready, S.OptimizedMode, S.ReadyAhead);
        }
    }

    /// <summary>Queues the tools the settings ask for (Optimized Mode: all; otherwise the likely ones) and starts on them.</summary>
    public static void PlanNow()
    {
        if (_vm is null || _resting) return; // hidden in the tray after letting go: wait for the window
        if (_firstPlan == default) _firstPlan = DateTime.UtcNow;
        foreach (var key in ReadyTools.Plan(S.OptimizedMode, S.ReadyAhead, Likely(), _vm.ShownTools.Select(t => t.Key)))
            Enqueue(key, front: false);
        Pump();
    }

    /// <summary>The mouse rested on a tool in the sidebar: get it ready next, so the click shows it at once.</summary>
    public static void Hovered(string key)
    {
        if (_vm is null || key.Length == 0 || !(S.ReadyAhead || S.OptimizedMode)) return;
        Enqueue(key, front: true);
        Pump();
    }

    /// <summary>A page was opened: counts toward the likely tools (saved a little later, so a click never waits on the settings file).</summary>
    public static void Visited(string key)
    {
        LastUsed[key] = DateTime.UtcNow;
        ReadyTools.Count(S.PageUses, key);
        if (_saveUses is null)
        {
            _saveUses = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(20) };
            _saveUses.Tick += (_, _) => { _saveUses.Stop(); S.Save(); };
        }
        _saveUses.Stop();
        _saveUses.Start();
        Changed?.Invoke();
    }

    private static void Enqueue(string key, bool front)
    {
        key = key.ToLowerInvariant();
        // A page that isn't made yet can't be built, so it's queued without making it (pages are made when used, audit 2026-12-22).
        if (_vm is null || !_vm.HasPage(key) || (_vm.PageIfMade(key) is { } page && _host is not null && _host.IsBuilt(page))) return;
        if (Queue.Contains(key))
        {
            if (!front) return;
            Queue.Remove(key);
        }
        if (front) Queue.AddFirst(key);
        else Queue.AddLast(key);
    }

    private static async void Pump()
    {
        if (_pumping || _vm is null || _host is null) return;
        _pumping = true;
        try
        {
            while (Queue.First is { } node)
            {
                Queue.RemoveFirst();
                // One tool at a time, only when the window has nothing else to do, so clicks and keys always come first.
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var page = _vm.PageFor(node.Value);
                if (page is null) continue;
                Ready(node.Value, page);
                // Its quiet read finishes before the next one starts (at most 20 s), so reads never pile up.
                for (int i = 0; i < 100 && BackgroundTasks.IsQuietlyBusy(page); i++) await Task.Delay(200);
            }
        }
        finally { _pumping = false; }
        if (!_loggedFirst && _host.IsVisible)
        {
            _loggedFirst = true;
            ActivityLog.Write("Ready Tools", $"Ready {(DateTime.UtcNow - _firstPlan).TotalSeconds:0.0} s after starting to get them ready: {Summary}");
        }
    }

    private static bool _loggedFirst;
    private static DateTime _firstPlan;

    private static void Ready(string key, object page)
    {
        try
        {
            if (_host!.IsVisible) _host.Prepare(page);
            if (!ReferenceEquals(_host.CurrentPage, page) && ReadyTools.ReadsLists(key, S.OptimizedMode) && page is ILoadOnFirstVisit load)
                BackgroundTasks.Quietly(page, load.EnsureLoaded);
            LastRead[key] = DateTime.UtcNow;
            LastUsed.TryAdd(key, DateTime.UtcNow);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            ActivityLog.Error("Ready Tools", e);
        }
        Changed?.Invoke();
    }

    /// <summary>Once a minute: let go of tools nobody uses, read Optimized Mode's lists again, and get likely tools back.</summary>
    private static void Tick()
    {
        if (_vm is null || _host is null) return;
        var now = DateTime.UtcNow;
        var likely = Likely().ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool optimized = S.OptimizedMode;
        var freed = new List<string>();
        foreach (var page in _host.BuiltPages)
        {
            if (_vm.ToolKeyOf(page) is not { Length: > 0 } key) continue; // Settings, System Information and About stay
            bool open = ReferenceEquals(_host.CurrentPage, page), busy = BackgroundTasks.IsBusy(page);
            if (ReadyTools.ShouldFree(LastUsed.GetValueOrDefault(key, now), now, S.ReadyFreeAfterMinutes, optimized, likely.Contains(key), open, busy))
            {
                if (page is IUnloadWhenIdle { CanUnload: true } u) u.Unload();
                if (_host.DropPage(page)) freed.Add(_vm.TitleOf(key));
                LastRead.Remove(key);
                LastUsed.Remove(key);
            }
            else if (page is IUnloadWhenIdle { CanUnload: true } r && !OnBattery() &&
                     ReadyTools.RefreshDue(LastRead.GetValueOrDefault(key, now), now, S.ReadyRefreshMinutes, optimized, open, busy))
            {
                r.Unload();
                BackgroundTasks.Quietly(page, r.EnsureLoaded);
                LastRead[key] = now;
            }
        }
        if (freed.Count > 0)
        {
            ActivityLog.Write("Ready Tools", $"Let go of tools not used for {S.ReadyFreeAfterMinutes} minutes: {string.Join(", ", freed)}.");
            if (!BackgroundTasks.Any) IdleMemory.Trim("letting go of tools not used for a while");
            Changed?.Invoke();
        }
        PlanNow(); // a likely tool that was let go (or a new likely one) is got ready again
    }

    /// <summary>
    /// The window has been hidden in the tray for a while: lets go of every tool but the page it comes back to (and the open one or
    /// one that's working), and stops getting tools ready until the window is shown. Returns the titles let go.
    /// </summary>
    public static IReadOnlyList<string> LetGoWhileHidden()
    {
        if (_vm is null || _host is null || _host.IsVisible) return Array.Empty<string>();
        _resting = true;
        Queue.Clear();
        var keep = ReadyTools.KeepWhileHidden(_vm.ReturnPageKey, Likely());
        var freed = new List<string>();
        // Built pages, and tools whose lists were read quietly while the window was hidden (started in the tray).
        var pages = _host.BuiltPages.Concat(LastRead.Keys.Select(k => _vm.PageIfMade(k)).OfType<object>()).Distinct().ToList();
        foreach (var page in pages)
        {
            if (_vm.ToolKeyOf(page) is not { Length: > 0 } key) continue; // Settings, System Information and About stay
            bool open = ReferenceEquals(_host.CurrentPage, page), busy = BackgroundTasks.IsBusy(page);
            if (!ReadyTools.FreeWhileHidden(S.OptimizedMode, S.ReadyFreeAfterMinutes, keep.Contains(key.ToLowerInvariant()), open, busy))
                continue;
            bool unloaded = page is IUnloadWhenIdle { CanUnload: true } u && Unload(u);
            if (_host.DropPage(page) || unloaded) freed.Add(_vm.TitleOf(key));
            LastRead.Remove(key);
            LastUsed.Remove(key);
        }
        if (freed.Count > 0)
        {
            ActivityLog.Write("Ready Tools", $"In the system tray: let go of {string.Join(", ", freed)} (kept {string.Join(", ", keep.Select(_vm.TitleOf))}).");
            Changed?.Invoke();
        }
        return freed;
    }

    private static bool Unload(IUnloadWhenIdle page)
    {
        page.Unload();
        return true;
    }

    // ---------- power ----------

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    /// <summary>Running on battery (Optimized Mode's re-reads wait for mains power).</summary>
    private static bool OnBattery()
    {
        try { return GetSystemPowerStatus(out var s) && s.ACLineStatus == 0; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }
}
