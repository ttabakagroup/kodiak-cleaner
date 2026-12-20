using System.IO;
using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Guards;
using KodiakCleaner.Core.Programs;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Guard My Choices (Ted, 2026-12-20, Core <see cref="ChoiceGuards"/>): while Kodiak Cleaner is open or in the tray it looks a minute after
/// start and then every 10 minutes (Built-In Apps every 6 hours) for choices you made here that something else undid.
/// Privacy Guard turns your privacy switches back on (administrator ones only when running as administrator; otherwise it says so),
/// Built-In Apps Guard removes again an app you removed, Hosts File Guard asks Put It Back or Keep the Change, and Browser Guard tells you
/// about new extensions and changed home pages, start pages and search engines. Each guard's first look only records what's there.
/// Notifications are the Guard My Choices kind (Settings › General › Notifications).
/// </summary>
public static class ChoiceGuard
{
    public const string Tool = "Guard My Choices";
    private static readonly object Gate = new();
    private static GuardState? _state;
    private static DispatcherTimer? _timer;
    private static DateTime _appsLast = DateTime.MinValue;
    private static bool _busy, _hostsAsking;

    private static string Folder => Settings.Data.Guards;
    private static GuardState State { get { lock (Gate) return _state ??= GuardState.Load(Folder); } }

    private static void SaveState()
    {
        lock (Gate)
        {
            try { State.Save(Folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ActivityLog.Write("Guard My Choices", "Couldn't save what the guards remember: " + e.Message); }
        }
    }

    public static void Start()
    {
        if (_timer is not null) return;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = ChoiceGuards.Every };
        _timer.Tick += (_, _) => _ = CheckAsync();
        _timer.Start();
        var first = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        first.Tick += (_, _) => { first.Stop(); _ = CheckAsync(); };
        first.Start();
    }

    /// <summary>A switch on the Privacy Switches page was changed by you: Privacy Guard keeps that choice.</summary>
    public static void ChosePrivacy(string id, bool on)
    {
        lock (Gate) State.ChosePrivacy(id, on);
        SaveState();
    }

    /// <summary>Kodiak Cleaner wrote the hosts file itself: that's the copy Hosts File Guard compares with.</summary>
    public static void HostsSaved(string text)
    {
        lock (Gate) State.Hosts = text;
        SaveState();
    }

    /// <summary>Guard My Choices was turned on: every guard starts fresh, so nothing done while it was off raises a question.</summary>
    public static void TurnedOn()
    {
        lock (Gate) { var privacy = State.Privacy; _state = new GuardState { Privacy = privacy }; }
        SaveState();
    }

    public static async Task CheckAsync()
    {
        var s = Settings.Current;
        if (_busy || !s.GuardMyChoices || Settings.LoadProblem is not null) return;
        _busy = true;
        try
        {
            if (s.GuardOn(GuardKind.Privacy)) await Task.Run(CheckPrivacy);
            if (s.GuardOn(GuardKind.HostsFile)) await CheckHostsAsync();
            if (s.GuardOn(GuardKind.Browser)) await CheckBrowsersAsync();
            if (s.GuardOn(GuardKind.BuiltInApps) && DateTime.Now - _appsLast >= ChoiceGuards.AppsEvery)
            {
                _appsLast = DateTime.Now;
                await CheckAppsAsync();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
        {
            ActivityLog.Write("Guard My Choices", "A guard couldn't look: " + e.Message);
        }
        finally { _busy = false; }
    }

    private static void Notify(string text, string page, NoticeKind kind = NoticeKind.Info) =>
        Application.Current?.Dispatcher.Invoke(() => (Application.Current as App)?.Notify(text, page, NoticeTopic.Guards, kind));

    // ---- Privacy Guard ----

    private static void CheckPrivacy()
    {
        List<string> chosen;
        lock (Gate)
        {
            if (State.Privacy is null)
            {
                State.Privacy = GuardChecks.OnNow(PrivacySwitchesViewModel.Read); // first look: what's on now is your choice
                chosen = [];
            }
            else chosen = State.Privacy.ToList();
        }
        if (chosen.Count == 0) { SaveState(); return; }
        var back = GuardChecks.TurnedBack(chosen, PrivacySwitchesViewModel.Read);
        if (back.Count == 0) return;
        var put = new List<string>();
        var needAdmin = new List<string>();
        foreach (var sw in back)
        {
            if (sw.NeedsAdmin && !Elevation.IsAdministrator) { needAdmin.Add(sw.Title); continue; }
            if (PrivacySwitchesViewModel.Write(sw, true, byGuard: true)) put.Add(sw.Title);
        }
        if (put.Count > 0)
        {
            ToolReports.Save(Tool, "Privacy Guard",
                ["Something turned these privacy switches off, so Privacy Guard turned them back on:", .. put.Select(p => "  " + p)]);
            Notify($"Privacy Guard turned {ChoiceGuards.JoinNames(put)} back on after something turned {(put.Count == 1 ? "it" : "them")} off.", "privacyswitches", NoticeKind.Good);
        }
        if (needAdmin.Count > 0)
        {
            ActivityLog.Write("Privacy Guard", "Turned off by something else, needs administrator rights to put back: " + string.Join(", ", needAdmin));
            Notify($"Something turned {ChoiceGuards.JoinNames(needAdmin)} off. Open Privacy Switches as administrator to turn {(needAdmin.Count == 1 ? "it" : "them")} back on.",
                "privacyswitches", NoticeKind.Warning);
        }
    }

    // ---- Hosts File Guard ----

    private static async Task CheckHostsAsync()
    {
        if (_hostsAsking) return;
        var now = await Task.Run(() => { try { return HostsFileViewModel.ReadText(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } });
        if (now is null) return;
        string? before;
        lock (Gate) before = State.Hosts;
        if (before is null) { HostsSaved(now); return; }
        var change = HostsGuard.Compare(before, now);
        if (!change.Any)
        {
            if (before != now) HostsSaved(now); // only comments or spacing changed
            return;
        }
        ActivityLog.Write("Hosts File Guard", "The hosts file was changed by another program. " + change.Describe(50).Replace("\n", " "));
        _hostsAsking = true;
        void Ask()
        {
            try
            {
                var admin = Elevation.IsAdministrator;
                var message = "Another program changed the hosts file, which decides where some website names go.\n\n" + change.Describe() +
                              (admin ? "" : "\n\nPutting it back needs administrator rights, so Open Hosts File restarts the tab there if you want to change it.");
                var buttons = admin ? new[] { "Keep the Change", "Put It Back" } : new[] { "Keep the Change", "Open Hosts File" };
                var pick = Dialogs.Choose(MessageKind.Warning, "The Hosts File Changed", message, null, buttons, 1, 0);
                if (pick == 1 && admin)
                {
                    try
                    {
                        HostsFileViewModel.WriteFile(HostsFileViewModel.ReadText(), before, "Put back by Hosts File Guard");
                        ToolReports.Save(Tool, "Hosts File Guard", ["Put the hosts file back after another program changed it:", .. change.Describe(200).Split('\n')]);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        Dialogs.Error($"The hosts file couldn't be put back: {e.Message} If your security program protects the hosts file, allow the change there.");
                    }
                }
                else if (pick == 1) (Application.Current as App)?.ShowPage("hosts");
                else
                {
                    HostsSaved(now);
                    ActivityLog.Write("Hosts File Guard", "Kept the change.");
                }
            }
            finally { _hostsAsking = false; }
        }
        ShowOrNotify(Ask, "Another program changed the hosts file. Click to see what changed.");
    }

    /// <summary>Asks now when the window is in view; otherwise a notification by the clock asks when it's clicked.</summary>
    private static void ShowOrNotify(Action ask, string notice)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            if (!Settings.Current.Notices.Shows(NoticeTopic.Guards)) { _hostsAsking = false; return; }
            if (Application.Current.MainWindow is { IsVisible: true, WindowState: not WindowState.Minimized }) ask();
            else (Application.Current as App)?.NotifyFromTray(notice, ask, NoticeTopic.Guards, NoticeKind.Warning);
        });
    }

    // ---- Browser Guard ----

    private static async Task CheckBrowsersAsync()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var (extensions, pages) = await Task.Run(() => (BrowserExtensions.FindAll(local, roaming), BrowserGuard.FindAll(local, roaming)));
        BrowserChange change;
        lock (Gate)
        {
            var first = State.Extensions is null;
            change = first ? new BrowserChange([], []) : BrowserGuard.Compare(State.Extensions!, State.Pages ?? new(), extensions, pages);
            // Keys seen before stay, so an extension switched off and on again isn't new.
            var seen = (State.Extensions ?? []).Concat(extensions.Select(BrowserGuard.ExtensionKey)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            State.Extensions = seen;
            State.Pages = pages.GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First().Value);
        }
        SaveState();
        if (!change.Any) return;
        var lines = change.Lines();
        ActivityLog.Write("Browser Guard", string.Join("; ", lines));
        var text = lines.Count == 1 ? lines[0] + "." : $"{lines.Count} browser changes: {lines[0]}, and more.";
        Notify(text + " If you didn't do this, open Browser Extensions.", "extensions", NoticeKind.Warning);
    }

    // ---- Built-In Apps Guard ----

    private static async Task CheckAppsAsync()
    {
        var removed = Settings.Current.RemovedApps.ToList();
        if (removed.Count == 0) return;
        List<StoreApp> installed;
        try { installed = BuiltInApps.Parse(await PowerShellRunner.RunAsync(BuiltInApps.ListScript)); }
        catch (Exception e) when (e is PowerShellRunner.Failed or System.Text.Json.JsonException) { return; }
        var back = GuardChecks.CameBack(removed.Select(r => r.FamilyName), installed, a => a.FamilyName);
        if (back.Count == 0) return;
        var gone = new List<string>();
        foreach (var app in back)
        {
            try
            {
                await PowerShellRunner.RunAsync(BuiltInApps.RemoveScript(app.FullName));
                gone.Add(app.Title);
                ActivityLog.Write("Built-In Apps Guard", $"{app.Title} came back, so it was removed again ({app.FullName}).");
            }
            catch (PowerShellRunner.Failed e) { ActivityLog.Write("Built-In Apps Guard", $"{app.Title} came back and couldn't be removed again: {e.Message}"); }
        }
        if (gone.Count == 0) return;
        ToolReports.Save(Tool, "Built-In Apps Guard", ["These apps came back, so Built-In Apps Guard removed them again:", .. gone.Select(g => "  " + g)]);
        Notify($"{ChoiceGuards.JoinNames(gone)} came back, so Built-In Apps Guard removed {(gone.Count == 1 ? "it" : "them")} again. Get It Again on the Built-In Apps tab brings {(gone.Count == 1 ? "it" : "them")} back for good.",
            "builtinapps", NoticeKind.Good);
    }
}
