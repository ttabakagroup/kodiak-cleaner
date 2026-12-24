using System.Windows;
using System.Windows.Threading;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

public partial class App : Application
{
    private TrayIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        // Crashes off the main thread (pre-Beta review, 2026-10-25): logged too, so a report can say what went wrong.
        AppDomain.CurrentDomain.UnhandledException += OnBackgroundCrash;
        TaskScheduler.UnobservedTaskException += OnUnobservedTask;
        base.OnStartup(e);
        try
        {
            Start(e.Args);
        }
        catch (Exception ex) when (MainWindow is null)
        {
            LoadingSplash.Done();
            // Nothing is on screen yet, so report it and exit rather than leave a hidden process behind.
            // Never during an uninstall: an error box there would hold up Windows Installer.
            if (!UninstallCleanup.IsCleanupArg(e.Args)) Dialogs.Error($"{AppInfo.Name} couldn't start:\n\n" + ex.Message);
            Shutdown();
        }
    }

    private void Start(string[] startArgs)
    {

        Settings.Load();
        Supporter.Refresh();
        // Run by the MSI while Kodiak Cleaner is being removed: clean up, no window.
        if (UninstallCleanup.TryRun(startArgs))
        {
            Shutdown();
            return;
        }
        Settings.PrepareDataFolders();
        ErrorReports.Start(); // every error from here on can become an error report (Ted, 2026-12-20)
        RegistryBackup.BackupFolder = Settings.Data.Registry;
        // Reports, cleaning records and run logs older than Keep Reports and Logs For go (Ted, 2026-12-05), off the start-up path.
        _ = Task.Run(CleanReports.PruneNow);
        _ = Task.Run(BackupKeep.PruneNow);
        var args = startArgs;
        // Safe Mode's switch (/safemode, Ted 2026-12-20) belongs to the window start only; taken off so no command sees it.
        bool safeAsked = args.Any(SafeMode.IsArg);
        args = args.Where(a => !SafeMode.IsArg(a)).ToArray();
        // Started by the no-prompt task (Skip UAC or Start as Administrator Without Asking): Task Scheduler can't pass arguments,
        // so the start that ran it left them in a file (Ted, 2026-12-14). Only window-opening ones are ever taken.
        if (Elevation.IsAdministrator && args.Contains(Integration.ElevatedArg, StringComparer.OrdinalIgnoreCase))
            args = [.. args, .. Integration.TakeTaskStartArgs()];

        // Startup / jump-list clean: no window at all.
        if (args.Any(a => a.Equals(Integration.AutoCleanArg, StringComparison.OrdinalIgnoreCase)))
        {
            try { AutoClean.Run(); }
            finally { Shutdown(); }
            return;
        }

        // Command-line switches (/clean, /registry, /uninstall, /help): no window; the exit code says how it went.
        if (Cli.IsCommand(args))
        {
            int code = Cli.BadArgs;
            try { code = Cli.Run(args); }
            finally { Shutdown(code); }
            return;
        }

        // A scheduled cleaning started by Windows Task Scheduler: no window either.
        // When Kodiak Cleaner is already open, that copy runs it, so both don't write the settings file.
        if (args.FirstOrDefault(a => a.StartsWith(ScheduledCleaning.Arg, StringComparison.OrdinalIgnoreCase)) is { } scheduled)
        {
            try
            {
                // An administrator copy declines this from a start without the rights (HandOffPolicy): it runs here instead.
                // Game Mode (Ted, 2026-12-20): a scheduled run waits while a game plays (Core GameMode.LongestWait at most).
                if ((!SingleInstance.IsRunning || SingleInstance.Send(new[] { scheduled }) == SingleInstance.HandOff.Declined)
                    && GameModeWatch.WaitWhilePlaying("Scheduled cleaning"))
                    ScheduledCleaning.Run(scheduled[ScheduledCleaning.Arg.Length..]);
            }
            finally { Shutdown(); }
            return;
        }

        // Update History's daily check (a Windows task): no window; an open copy does it instead.
        if (args.Any(a => a.Equals(UpdateHistoryService.Arg, StringComparison.OrdinalIgnoreCase)))
        {
            try { UpdateHistoryService.RunFromTask(); }
            finally { Shutdown(); }
            return;
        }

        // Scheduled Update Check (a Windows task, Ted 2026-12-01): no window. Kodiak Cleaner closes again unless a new version is
        // waiting for the person, which it says from the system tray. An open copy does the check instead.
        string? scheduledNotice = null;
        string scheduledPage = "updates";
        var scheduledKind = NoticeKind.Info;
        var scheduledTopic = NoticeTopic.Updates;
        // Drive Health's scheduled quick or deep scan (Ted, 2026-12-06): no window; the system tray speaks up only when a drive
        // needs attention. An open copy scans instead.
        if (args.Select(KodiakCleaner.Core.Tools.DriveHealthScan.ParseArg).FirstOrDefault(k => k is not null) is { } driveScan)
        {
            try { scheduledNotice = GameModeWatch.WaitWhilePlaying("Drive Health's scheduled scan") ? DriveHealthScanner.RunFromTask(driveScan) : null; }
            catch (Exception e) { ActivityLog.Write("Drive Health", "Scheduled scan failed: " + e.Message); }
            if (scheduledNotice is null) { Shutdown(); return; }
            scheduledPage = "drivehealth";
            scheduledKind = NoticeKind.Warning;
            scheduledTopic = NoticeTopic.DriveHealth;
            args = ["--tray"];
        }
        // Move to a New PC's automatic kit (Ted, 2026-12-17): no window; the system tray speaks up only when the kit couldn't be made.
        else if (args.Any(a => a.Equals(MoveKitSchedule.Arg, StringComparison.OrdinalIgnoreCase)))
        {
            try { scheduledNotice = GameModeWatch.WaitWhilePlaying("The automatic move kit") ? MoveKitSchedule.RunFromTask() : null; }
            catch (Exception e) { ActivityLog.Write("Move to a New PC", "Automatic kit failed: " + e.Message); }
            if (scheduledNotice is null) { Shutdown(); return; }
            scheduledPage = "movepc";
            scheduledKind = NoticeKind.Warning;
            scheduledTopic = NoticeTopic.DueTools;
            args = ["--tray"];
        }
        // Startup Guard (Ted, 2026-12-18): at sign-in, no window; turns blocked programs off again and speaks up only when one had come back.
        else if (args.Any(a => a.Equals(StartupGuard.Arg, StringComparison.OrdinalIgnoreCase)))
        {
            try { scheduledNotice = StartupGuard.RunFromTask(); }
            catch (Exception e) { ActivityLog.Write("Startup Guard", "Sign-in check failed: " + e.Message); }
            if (scheduledNotice is null) { Shutdown(); return; }
            scheduledPage = "startup";
            scheduledTopic = NoticeTopic.StartupReview;
            args = ["--tray"];
        }
        else if (args.Any(a => a.Equals(ScheduledUpdateCheck.Arg, StringComparison.OrdinalIgnoreCase)))
        {
            try { scheduledNotice = GameModeWatch.WaitWhilePlaying("Scheduled Update Check") ? ScheduledUpdateCheck.RunFromTask() : null; }
            catch (Exception e) { ActivityLog.Write("Updates", "Scheduled check failed: " + e.Message); }
            if (scheduledNotice is null) { Shutdown(); return; }
            args = ["--tray"];
        }

        // "Skip UAC": hand over to the elevated scheduled task. Start as Administrator Without Asking (Ted, 2026-12-14) does the
        // same for the sign-in start only. Window-opening arguments (--startup, --page=, --updated...) go through a file, since Task
        // Scheduler can't pass them; until 0.9.74 any of them skipped the task, so the sign-in start showed Windows' prompt.
        // Never while a copy is open: that copy takes this start over (a third copy through Task Scheduler only cost seconds, Ted 2026-12-13).
        bool signInStart = args.Contains(Integration.StartupArg, StringComparer.OrdinalIgnoreCase);
        if (scheduledNotice is null && !Elevation.IsAdministrator && Integration.CanSkipUac &&
            ((Settings.Current.SkipUac && Settings.Current.AlwaysAdmin) || (signInStart && Settings.Current.StartAsAdminAtSignIn)) &&
            KodiakCleaner.Core.Util.ElevatedStartArgs.AllSafe(args) && !SingleInstance.IsRunning && Integration.TryLaunchViaTask(args))
        {
            Shutdown();
            return;
        }

        // "Always Start as Administrator": ask Windows for an elevated copy. If the prompt is declined, keep starting normally.
        if (scheduledNotice is null && !Elevation.IsAdministrator && Settings.Current.AlwaysAdmin && !args.Contains(Elevation.ElevatedArg) &&
            !SingleInstance.IsRunning && Elevation.TryStartElevated(args))
        {
            Shutdown();
            return;
        }
        // Counted before the restart and update flags are taken off: a copy Kodiak Cleaner reopens itself isn't a new start.
        // Started by Start Kodiak Cleaner When Windows Starts: in the tray, minimized or as a window (Start As), and not counted as a start.
        bool atSignIn = args.Contains(Integration.StartupArg, StringComparer.OrdinalIgnoreCase);
        bool countStart = LaunchCounter.CountsAsStart(args) && !atSignIn;
        bool restarted = args.Contains(Elevation.RestartedArg);
        bool updated = args.Contains(UpdateService.UpdatedArg);
        args = args.Where(a => a != Elevation.ElevatedArg && a != Elevation.RestartedArg && a != UpdateService.UpdatedArg &&
                               !a.Equals(Integration.StartupArg, StringComparison.OrdinalIgnoreCase)).ToArray();
        // How this start opens (Ted, 2026-12-01): --tray/--silent, --minimized or --window first, then Start As for a sign-in
        // start, then Open Kodiak Cleaner As. A start that opens a page or a file shows the window.
        var (asked, rest) = OpenSwitches.Take(args);
        args = rest;
        var openMode = OpenSwitches.Decide(asked, atSignIn, ToOpenMode(Settings.Current.StartAs), ToOpenMode(Settings.Current.OpenAs), args.Length > 0);
        if (openMode == OpenMode.Tray) countStart = false; // a hidden start isn't counted, like a sign-in start

        // A copy reopened after an update waits for the closing one too: a portable update starts it before that copy has exited.
        if (!SingleInstance.Claim(waitForPrevious: restarted || updated))
        {
            if (atSignIn || (asked is not null && args.Length == 0)) { Shutdown(); return; } // already open: leave it where it is
            var handed = args.Length > 0 ? args : new[] { "--activate" };
            if (SingleInstance.Send(handed) == SingleInstance.HandOff.Declined)
                RunDeclinedHere(handed); // the open copy runs as administrator and this start doesn't (HandOffPolicy)
            Shutdown();
            return;
        }

        // Safe Mode (Ted, 2026-12-20): decided now that this start has the PC to itself, before the theme is read from the settings.
        SafeModeRun.Begin(safeAsked);
        ActivityLog.Write("Start", $"{AppInfo.Name} {AppInfo.VersionName} started" +
            $" ({(Elevation.IsAdministrator ? "as administrator" : "as a standard user")}, {KodiakCleaner.Core.Util.InstallKinds.Describe(Integration.Kind)})");
        UpdateHistoryService.NoteStart(); // Kodiak Cleaner's own updates for Update History (Ted, 2026-12-01)
        ThemeManager.Apply();
        // The loading screen in the accent color (Ted, 2026-12-14: "immediately say loading with the accent color instead of white"),
        // up before the window is built, which is most of a start's wait. The window takes it down once it has drawn itself.
        if (scheduledNotice is null && openMode == OpenMode.Window && MainWindowSize.Opening() is { } opening) LoadingSplash.Show(opening);
        // Screen readers get a name for every control that has none of its own (WCAG 2.1, 2026-10-24 audit).
        Views.AccessibleNames.Register();
        Views.ColumnHeaderMenu.Register();
        TextScale.Register();
        Views.CardLight.Register(); // Liquid Glass light that follows the pointer (Window Style, Ted 2026-12-19)
        Views.MotionFx.Register(); // page, pop-up, switch and button motion (Ted, 2026-12-06), gated by Motion.Enabled
        WindowMenu.Register(); // the title bar's menu in the scheme (Ted, 2026-12-06)
        Donation.CountLaunch(countStart);
        UpdateService.CleanUpAfterPortableUpdate();
        UpdateService.CleanUpOldDownloads(); // installers earlier updates left in Temp (Ted, 2026-12-05)
        UpdateService.CleanUpOldUnpackedCopies(); // Temp\.net folders earlier versions unpacked to (Ted, 2026-12-09)
        var window = new MainWindow { BringToFront = updated };
        MainWindow = window;
        _tray = new TrayIcon(window);
        SessionEnding += (_, _) => KodiakCleaner.App.MainWindow.SkipExitQuestion();
        if (openMode == OpenMode.Tray) _tray.StartHidden();
        if (openMode == OpenMode.Tray) window.PrepareWhileHidden(); // the first opening from the tray took ~10 s on Ted's PC (2026-12-11)
        if (scheduledNotice is not null && Settings.Current.Notices.Shows(scheduledTopic))
            _tray.Notify(AppInfo.Name, scheduledNotice, () => ShowPage(scheduledPage), scheduledTopic, scheduledKind);
        else if (openMode == OpenMode.Tray) window.StartInTray(); // nothing on screen until the tray icon is clicked
        else
        {
            if (openMode == OpenMode.Minimized) window.WindowState = WindowState.Minimized;
            window.Show();
        }
        QuietUpdateWatch.NoticeAfterStart(_tray); // "updated itself to 0.9.x" after Install Right Away When Running as Administrator
        ResourceWatchService.Notifier = _tray;
        ErrorReports.CheckAfterStart(Dispatcher); // Windows' own crash records + "closed unexpectedly" offer (Ted, 2026-12-20)
        WindowStatus.Start(); // /status can see the window and what its tools are doing (Ted, 2026-12-03)
        // Resource Watch records only while Kodiak Cleaner runs (Ted, 2026-11-27); started once the window is drawn.
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, ResourceWatchService.StartIfOn);
        // Update History checks at start and hourly while Kodiak Cleaner runs, when that's on (Ted, 2026-12-01).
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, UpdateHistoryService.StartIfOn);

        // Windows registrations (startup entry, Recycle Bin menu, jump list, scheduled cleanings) are checked once the
        // window is drawn, so they never hold up the first paint (0.8.47).
        // Never in Safe Mode: it changes nothing outside Kodiak Cleaner, and the paused settings must not reach Windows.
        if (!SafeMode.Active) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, Integration.SyncAll);
        SafeModeRun.MarkSettledLater();
        // One line with the memory in use once start-up has settled, so a PC's own numbers can be read from its log (review, 2026-12-06).
        _ = Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(_ => IdleMemory.LogNow("Memory 30 s after start"));
        // Once per version: tries the newer tools' reading parts and saves the results (Ted, 2026-12-16).
        _ = Task.Delay(TimeSpan.FromSeconds(45)).ContinueWith(_ => FirstRunCheck.RunIfNew());
        BusyWatch.Start(Dispatcher); // notes in the log when the window's thread was held for 2 s or more (Ted, 2026-12-11)
        SingleInstance.Listen(a =>
        {
            a = StartHandOff.TakeLaunched(a, out var launched); // when that start began, so a slow opening is timed from the click

            // A scheduled cleaning or Update History's daily check runs quietly; anything else brings the window back.
            if (!a.All(x => x.StartsWith(ScheduledCleaning.Arg, StringComparison.OrdinalIgnoreCase) ||
                            x.Equals(UpdateHistoryService.Arg, StringComparison.OrdinalIgnoreCase) ||
                            x.Equals(ScheduledUpdateCheck.Arg, StringComparison.OrdinalIgnoreCase) ||
                            x.Equals(MoveKitSchedule.Arg, StringComparison.OrdinalIgnoreCase) ||
                            x.Equals(StartupGuard.Arg, StringComparison.OrdinalIgnoreCase) ||
                            KodiakCleaner.Core.Tools.DriveHealthScan.ParseArg(x) is not null))
            {
                // Started again with nothing to open (Start menu, desktop shortcut): like a click on the tray icon, Open To applies.
                if (a.All(x => x == "--activate")) _tray.Reopen(launched ?? Environment.TickCount);
                else _tray.Restore();
            }
            window.HandleArgs(a);
        });
        window.HandleArgs(args);
    }

    /// <summary>Work the administrator copy declined from this start without the rights: done here, with this start's own rights.</summary>
    private static void RunDeclinedHere(string[] args)
    {
        foreach (var a in args.Where(KodiakCleaner.Core.Util.HandOffPolicy.IsWork))
        {
            if (a.Equals(Integration.AutoCleanArg, StringComparison.OrdinalIgnoreCase)) AutoClean.Run();
            else if (a.StartsWith(ScheduledCleaning.Arg, StringComparison.OrdinalIgnoreCase) && GameModeWatch.WaitWhilePlaying("Scheduled cleaning"))
                ScheduledCleaning.Run(a[ScheduledCleaning.Arg.Length..]);
            else if (a.Equals(UpdateHistoryService.Arg, StringComparison.OrdinalIgnoreCase)) UpdateHistoryService.CheckNow();
        }
    }

    private static OpenMode ToOpenMode(StartMode m) => m switch
    {
        StartMode.Tray => OpenMode.Tray,
        StartMode.Minimized => OpenMode.Minimized,
        _ => OpenMode.Window,
    };

    /// <summary>
    /// A notice from a background job: on the page when the window is open, from the system tray when it isn't. Its kind picks the icon
    /// (green checkmark, info or warning sign) and Settings › General › Notifications decides whether its <paramref name="topic"/>
    /// shows; <paramref name="asked"/> (an answer to something the person just clicked) always shows.
    /// </summary>
    public void Notify(string text, string page, NoticeTopic topic, NoticeKind kind = NoticeKind.Info, bool asked = false)
    {
        if (!Settings.Current.Notices.Shows(topic, asked))
        {
            ActivityLog.Write("Notifications", $"Not shown ({Notices.Info(topic).Label} turned off): {text}");
            return;
        }
        // Game Mode (Ted, 2026-12-20): a notice that wasn't asked for waits until the game ends (the same notice replaces itself).
        if (!asked && GameModeWatch.Hold("Notice: " + text, () => Notify(text, page, topic, kind, asked))) return;
        if (MainWindow is { IsVisible: true, WindowState: not WindowState.Minimized } w) (w as MainWindow)?.ShowNotice(text, kind);
        else _tray?.Notify(AppInfo.Name, text, () => ShowPage(page), topic, kind, asked);
    }

    /// <summary>A notification by the clock; clicking it brings the window back and does <paramref name="onClick"/> (Tools That Are Due).</summary>
    public void NotifyFromTray(string text, Action onClick, NoticeTopic topic, NoticeKind kind = NoticeKind.Info)
    {
        if (!Settings.Current.Notices.Shows(topic)) return;
        if (GameModeWatch.Hold("Notice: " + text, () => NotifyFromTray(text, onClick, topic, kind))) return;
        _tray?.Notify(AppInfo.Name, text, () => { _tray?.Restore(); onClick(); }, topic, kind);
    }

    /// <summary>Brings the window back (from the tray too) on a page such as "startup".</summary>
    public void ShowPage(string key)
    {
        _tray?.Restore();
        (MainWindow as MainWindow)?.OpenSettings(key);
    }

    /// <summary>Opens Resource Watch on one program (a Resource Watch alert was clicked).</summary>
    public void ShowPage(string key, string programId)
    {
        ShowPage(key);
        (MainWindow as MainWindow)?.ShowProgram(programId);
    }

    /// <summary>Startup entries changed outside the Startup page; it reads the list again.</summary>
    public void StartupChanged() => (MainWindow as MainWindow)?.RefreshStartup();

    protected override void OnExit(ExitEventArgs e)
    {
        WindowStatus.Stop();
        ResourceWatchService.Stop();
        _tray?.Dispose();
        TaskManagerTools.Stop();
        UpdateService.InstallPendingOnExit();
        SafeModeRun.CleanExit();
        base.OnExit(e);
    }

    // Show unexpected errors instead of closing the app; nothing is sent anywhere.
    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Dialogs.Problem(e.Exception);
        e.Handled = true;
    }

    /// <summary>A background thread crashed; .NET ends the process after this, so it can only be logged.</summary>
    private static void OnBackgroundCrash(object sender, UnhandledExceptionEventArgs e)
    {
        try
        {
            // Recorded as a closing, so the next start offers the error report (Ted, 2026-12-20).
            if (e.ExceptionObject is Exception ex) ActivityLog.Error("Error", ex, KodiakCleaner.Core.Util.ErrorKind.Crash);
            else ActivityLog.Write("Error", "A background task stopped with an unknown error.");
        }
        catch (Exception) { } // the process is ending anyway; never throw from here
    }

    /// <summary>A task's error that nothing waited for: marked as seen so it never takes Kodiak Cleaner down, and logged.</summary>
    private static void OnUnobservedTask(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        foreach (var ex in e.Exception.Flatten().InnerExceptions) ActivityLog.Error("Error", ex, KodiakCleaner.Core.Util.ErrorKind.Caught);
    }
}
