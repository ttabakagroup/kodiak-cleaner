namespace KodiakCleaner.Core.Updates;

/// <summary>What the window's close button does.</summary>
public enum CloseAction
{
    /// <summary>Kodiak Cleaner quits.</summary>
    Exit,
    /// <summary>Close to System Tray: the window hides and Kodiak Cleaner keeps running.</summary>
    HideToTray,
    /// <summary>A downloaded update is waiting: Kodiak Cleaner quits so it installs, then opens again.</summary>
    InstallUpdate,
}

public static class CloseActions
{
    /// <summary>
    /// A downloaded update always installs on close, even with Close to System Tray on (Ted, 2026-12-09: 0.9.51 never got
    /// 0.9.54, because "installs when you close Kodiak Cleaner" only hid it in the tray and it never really closed).
    /// </summary>
    public static CloseAction Decide(bool closeToTray, bool updateWaiting) =>
        updateWaiting ? CloseAction.InstallUpdate : closeToTray ? CloseAction.HideToTray : CloseAction.Exit;
}
