namespace KodiakCleaner.Core.Util;

/// <summary>How a start opens the window (Ted, 2026-12-01): Window, Minimized on the taskbar, or hidden in the system Tray.</summary>
public enum OpenMode { Window, Minimized, Tray }

/// <summary>
/// The switches that choose how one start opens (Ted, 2026-12-01: "start immediately to the tray or minimized ... run silently"):
/// --tray (or --silent: nothing on screen, only the tray icon), --minimized and --window. They beat the Open Kodiak Cleaner As setting
/// for that start. Either dash or slash works.
/// </summary>
public static class OpenSwitches
{
    public static readonly IReadOnlyList<(string Name, OpenMode Mode)> All =
    [
        ("minimized", OpenMode.Minimized), ("silent", OpenMode.Tray), ("tray", OpenMode.Tray), ("window", OpenMode.Window),
    ];

    /// <summary>The mode a switch asks for, or null.</summary>
    public static OpenMode? Parse(string arg)
    {
        if (arg.Length < 2 || (arg[0] != '/' && arg[0] != '-')) return null;
        var name = arg.TrimStart('/', '-').ToLowerInvariant();
        foreach (var (n, m) in All) if (n == name) return m;
        return null;
    }

    /// <summary>The last open switch in <paramref name="args"/> (null when none), and the other arguments.</summary>
    public static (OpenMode? Mode, string[] Others) Take(IEnumerable<string> args)
    {
        OpenMode? mode = null;
        var rest = new List<string>();
        foreach (var a in args)
        {
            if (Parse(a) is { } m) mode = m;
            else rest.Add(a);
        }
        return (mode, rest.ToArray());
    }

    /// <summary>
    /// How this start opens: a switch first; a start from Start Kodiak Cleaner When Windows Starts follows Start With Windows As;
    /// a start that opens a page or a file always shows the window; any other start follows Open Kodiak Cleaner As.
    /// </summary>
    public static OpenMode Decide(OpenMode? asked, bool atSignIn, OpenMode signInMode, OpenMode everyStart, bool hasOtherArgs) =>
        asked ?? (atSignIn ? signInMode : hasOtherArgs ? OpenMode.Window : everyStart);
}
