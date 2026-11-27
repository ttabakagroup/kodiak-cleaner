namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>
/// Open Kodiak Cleaner's Task Manager with Ctrl+Shift+Esc (Ted, 2026-11-27; off by default). Windows' documented "Image File
/// Execution Options" Debugger value on taskmgr.exe starts another program instead of Windows Task Manager, wherever it is
/// started from: Ctrl+Shift+Esc, Ctrl+Alt+Del, the taskbar menu. Windows adds Task Manager's own path and switches after our
/// command, which Kodiak Cleaner recognizes and ignores. Turning it off deletes the value (or puts back one that was there before).
/// Only for the installed copy (a moved or deleted portable copy would leave Ctrl+Shift+Esc doing nothing) and never the
/// Store copy; needs administrator rights (the value is under HKEY_LOCAL_MACHINE).
/// </summary>
public static class TaskManagerKey
{
    public const string SubKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\taskmgr.exe";
    public const string ValueName = "Debugger";
    public const string PageKey = "taskmanager";

    /// <summary>The Debugger value that opens <paramref name="exe"/> on the Task Manager page.</summary>
    public static string ValueFor(string exe) => $"\"{exe}\" --page={PageKey}";

    /// <summary>True when <paramref name="value"/> is a Kodiak Cleaner value (this copy's or another channel's), so turning the
    /// switch off or uninstalling may delete it. Anything else belongs to another program and is left alone.</summary>
    public static bool IsOurs(string? value) =>
        value is { Length: > 0 } && value.Contains("KodiakCleaner", StringComparison.OrdinalIgnoreCase) &&
        value.Contains($"--page={PageKey}", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the value points at <paramref name="exe"/> (so the switch shows on).</summary>
    public static bool PointsAt(string? value, string exe) =>
        IsOurs(value) && value!.Contains(exe, StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the extra arguments Windows passes when it starts us in Task Manager's place: its own path (any case,
    /// quoted or not) and its switches such as /4 or /0 /startup.</summary>
    public static bool IsTaskManagerArg(string arg)
    {
        var a = arg.Trim().Trim('"');
        if (a.EndsWith("taskmgr.exe", StringComparison.OrdinalIgnoreCase) || a.Equals("taskmgr", StringComparison.OrdinalIgnoreCase)) return true;
        return a.Length is > 1 and <= 9 && a[0] == '/' && a[1..].All(c => char.IsDigit(c) || char.IsLetter(c)) && (char.IsDigit(a[1]) || a.Equals("/startup", StringComparison.OrdinalIgnoreCase));
    }
}
