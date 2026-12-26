using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Safe Mode for the window start (Ted, 2026-12-20: "a safe mode option that disables specific settings that may have caused the crash ...
/// also include a 'Start in Safe Mode' toggle"). Core <see cref="SafeMode"/> decides and pauses; here: the Last Run.ini marker in the data
/// folder's Safe Mode folder (open until a normal close), the copy of the settings from the last normal close, and the restarts.
/// Only a window start takes part: command-line, scheduled and sign-in-task runs never touch the marker.
/// </summary>
public static class SafeModeRun
{
    private static string Folder => Path.Combine(Settings.Data.Root, SafeMode.FolderName);
    private static string StatePath => Path.Combine(Folder, SafeMode.StateFileName);
    private static string WorkedPath => Path.Combine(Folder, SafeMode.WorkedFileName);

    private static SafeRunState _state = SafeRunState.Empty;
    private static bool _started;

    /// <summary>The last window start closed unexpectedly (it never reached a normal close).</summary>
    public static bool LastRunUnclean { get; private set; }

    /// <summary>The last start closed unexpectedly before it got going.</summary>
    public static bool LastRunCrashedWhileStarting { get; private set; }

    /// <summary>
    /// Called once the window start has this PC to itself (after the single-instance claim), before the theme is applied: reads what the last
    /// start left, decides, saves this start's marker and, for Safe Mode, reads the settings again with the risky ones paused.
    /// </summary>
    public static void Begin(bool asked)
    {
        try
        {
            var last = SafeRunState.Parse(File.Exists(StatePath) ? File.ReadAllText(StatePath) : null);
            var decided = SafeMode.Decide(last, DateTime.UtcNow, Settings.Current.StartInSafeMode, asked, Settings.Current.SafeModeAfterCrashes);
            LastRunUnclean = decided.LastRunUnclean;
            LastRunCrashedWhileStarting = decided.LastRunUnclean && !last.Settled;
            _state = decided.Now;
            Save();
            _started = true;
            if (decided.LastRunUnclean)
                ActivityLog.Write("Safe Mode", last.Settled ? "The last start closed unexpectedly." : $"The last start closed unexpectedly while starting ({decided.Now.StartCrashesInARow} in a row).");
            if (!decided.Safe) return;
            IniFile? worked = File.Exists(WorkedPath) ? IniFile.Parse(File.ReadAllText(WorkedPath)) : null;
            var paused = Settings.LoadSafe(worked);
            SafeMode.Begin(decided.Reason, paused);
            ActivityLog.Write("Safe Mode", $"Started with Safe Start ({decided.Reason}); paused: " +
                (paused.Count == 0 ? "nothing" : string.Join(", ", paused.Select(p => p.Item.Name + (p.ChangedRecently ? " (changed recently)" : "")))));
            SafeModeBanner.Current.Refresh();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Safe Mode must never stop Kodiak Cleaner from starting.
            ActivityLog.Write("Safe Mode", "Couldn't read or save the last run's record: " + e.Message);
        }
    }

    /// <summary>A minute in: this start got going, so a later unexpected close doesn't count toward starting in Safe Mode by itself.</summary>
    public static void MarkSettledLater() =>
        _ = Task.Delay(SafeMode.SettleTime).ContinueWith(_ =>
        {
            if (!_started || !_state.Open) return;
            _state = _state with { Settled = true, StartCrashesInARow = 0 };
            TrySave();
        });

    /// <summary>A normal close: the marker says so, and (outside Safe Mode) today's settings become the ones that worked.</summary>
    public static void CleanExit()
    {
        if (!_started) return;
        _state = _state with { Open = false };
        TrySave();
        if (SafeMode.Active) return;
        try
        {
            if (File.Exists(Settings.FilePath)) File.Copy(Settings.FilePath, WorkedPath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Settings › Advanced › Safe Mode › Restart in Safe Mode, the banner and the closed-unexpectedly pop-up.</summary>
    public static void RestartInSafeMode()
    {
        if (!MainWindow.ConfirmExit("Restart")) return;
        _state = _state with { NextStartSafe = true };
        TrySave();
        ActivityLog.Write("Safe Mode", "Restarting with Safe Start.");
        Restart(SafeMode.Args[0]);
    }

    /// <summary>
    /// Restart Normally: what Keep It Off chose is saved first, and Start in Safe Mode is turned off when it was why (the restart would
    /// only come back to Safe Mode otherwise).
    /// </summary>
    public static void RestartNormally()
    {
        if (!MainWindow.ConfirmExit("Restart")) return;
        if (Settings.Current.StartInSafeMode) Settings.Current.StartInSafeMode = false;
        Settings.Current.Save(); // writes Keep It Off choices; the other paused settings go back to their real values
        var kept = SafeMode.Paused.Where(p => p.KeepOff).Select(p => p.Item.Name).ToList();
        ActivityLog.Write("Safe Mode", "Restarting normally" + (kept.Count > 0 ? "; kept off: " + string.Join(", ", kept) : "."));
        _state = _state with { NextStartSafe = false };
        TrySave();
        Restart("");
    }

    private static void Restart(string extra)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Integration.LaunchPath, $"{Elevation.RestartedArg} {extra}".Trim()) { UseShellExecute = true });
            Application.Current.Shutdown();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MainWindow.ExitCancelled();
            Dialogs.Error("Kodiak Cleaner couldn't restart: " + e.Message);
        }
    }

    private static void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(StatePath, _state.Serialize());
    }

    private static void TrySave()
    {
        try { Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>The bar along the top of the window while in Safe Mode: why, how many settings are paused, Restart Normally and Paused Settings.</summary>
public sealed class SafeModeBanner : ObservableObject
{
    public static SafeModeBanner Current { get; } = new();

    public bool Show => SafeMode.Active;
    public string Text => SafeMode.BannerText(SafeMode.Reason, SafeMode.StillPaused.Count, SafeMode.StillPaused.Count(p => p.ChangedRecently));

    public ICommand RestartNormallyCommand => _restart ??= new RelayCommand(SafeModeRun.RestartNormally);
    public ICommand DetailsCommand => _details ??= new RelayCommand(() => SafeModeWindow.Open());
    private ICommand? _restart, _details;

    public void Refresh()
    {
        OnPropertyChanged(nameof(Show));
        OnPropertyChanged(nameof(Text));
    }
}
