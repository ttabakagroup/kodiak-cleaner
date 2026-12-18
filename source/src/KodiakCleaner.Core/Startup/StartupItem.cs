namespace KodiakCleaner.Core.Startup;

public enum StartupSource
{
    UserRunKey,
    MachineRunKey,
    MachineRunKey32,
    UserStartupFolder,
    CommonStartupFolder,
    /// <summary>A Task Scheduler task that starts a program at sign-in or when Windows starts (Startup History only; Ted, 0.8.92).</summary>
    ScheduledTask,
    /// <summary>HKCU ...\RunOnce: starts once at the next sign-in, then Windows deletes it. Programs use it to put themselves back (Ted, 2026-12-18).</summary>
    UserRunOnce,
    /// <summary>HKLM ...\RunOnce (needs administrator to change).</summary>
    MachineRunOnce,
    /// <summary>HKCU ...\Policies\Explorer\Run: a policy entry. Task Manager can't turn these off; they can only be removed.</summary>
    UserPolicyRun,
    /// <summary>HKLM ...\Policies\Explorer\Run (needs administrator to change).</summary>
    MachinePolicyRun,
    /// <summary>A Microsoft Store app's own startup task (Settings > Apps > Startup). It can be turned off, never removed.</summary>
    StoreApp,
}

public sealed class StartupItem
{
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required StartupSource Source { get; init; }
    public bool Enabled { get; set; }
    /// <summary>Full path of the shortcut/file for startup-folder entries.</summary>
    public string? FilePath { get; init; }
    public bool FileMissing { get; init; }
    /// <summary>The task's full path in Task Scheduler ("\OneDrive Startup Task"), for <see cref="StartupSource.ScheduledTask"/>.</summary>
    public string? TaskPath { get; init; }

    /// <summary>A Store app's package family name ("Microsoft.WindowsTerminal_8wekyb3d8bbwe") and startup task id, for <see cref="StartupSource.StoreApp"/>.</summary>
    public string? Package { get; init; }
    public string? TaskId { get; init; }

    public bool IsMachineWide => Source is StartupSource.MachineRunKey or StartupSource.MachineRunKey32 or StartupSource.CommonStartupFolder
        or StartupSource.MachineRunOnce or StartupSource.MachinePolicyRun;

    /// <summary>
    /// Windows' own on/off switch works for Run entries, Startup folder shortcuts and Store apps. RunOnce and policy entries have no
    /// switch: they can only be removed.
    /// </summary>
    public bool CanTurnOff => Source is not (StartupSource.UserRunOnce or StartupSource.MachineRunOnce or StartupSource.UserPolicyRun or StartupSource.MachinePolicyRun);

    /// <summary>Store apps' startup tasks belong to the app: they can be turned off, not removed.</summary>
    public bool CanRemove => Source != StartupSource.StoreApp;

    /// <summary>Part of a registry Run, RunOnce or policy key (one value per entry).</summary>
    public bool IsRegistryValue => Source is StartupSource.UserRunKey or StartupSource.MachineRunKey or StartupSource.MachineRunKey32
        or StartupSource.UserRunOnce or StartupSource.MachineRunOnce or StartupSource.UserPolicyRun or StartupSource.MachinePolicyRun;

    public string Location => Source switch
    {
        StartupSource.UserRunKey => @"HKCU\...\Run",
        StartupSource.MachineRunKey => @"HKLM\...\Run",
        StartupSource.MachineRunKey32 => @"HKLM\...\Run (32-bit)",
        StartupSource.UserStartupFolder => "Startup Folder (You)",
        StartupSource.CommonStartupFolder => "Startup Folder (All Users)",
        StartupSource.ScheduledTask => "Scheduled Task",
        StartupSource.UserRunOnce => @"HKCU\...\RunOnce",
        StartupSource.MachineRunOnce => @"HKLM\...\RunOnce",
        StartupSource.UserPolicyRun => "Policy (You)",
        StartupSource.MachinePolicyRun => "Policy (All Users)",
        StartupSource.StoreApp => "Store App",
        _ => Source.ToString(),
    };

    /// <summary>Exactly where the entry lives: the full Run key and value name, or the startup folder file.</summary>
    public string FullLocation => Source switch
    {
        StartupSource.UserRunKey => $@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run : {Name}",
        StartupSource.MachineRunKey => $@"HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\Run : {Name}",
        StartupSource.MachineRunKey32 => $@"HKEY_LOCAL_MACHINE\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run : {Name}",
        StartupSource.ScheduledTask => $"Task Scheduler: {TaskPath}",
        StartupSource.UserRunOnce => $@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\RunOnce : {Name}",
        StartupSource.MachineRunOnce => $@"HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\RunOnce : {Name}",
        StartupSource.UserPolicyRun => $@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run : {Name}",
        StartupSource.MachinePolicyRun => $@"HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run : {Name}",
        StartupSource.StoreApp => $"Store app {Package} (startup task {TaskId})",
        _ => FilePath ?? Location,
    };
}
