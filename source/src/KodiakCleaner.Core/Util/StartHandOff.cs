namespace KodiakCleaner.Core.Util;

/// <summary>
/// Which starts an open Kodiak Cleaner can take over before the new copy loads anything (Ted, 2026-12-13: opening it from the Start
/// menu while it sat in the system tray took several seconds). A plain start only opens the window, so the new copy hands it over
/// straight away; anything else (command-line jobs, scheduled runs, restarts, updates, a file to open) starts as usual.
/// </summary>
public static class StartHandOff
{
    /// <summary>Start Kodiak Cleaner When Windows Starts.</summary>
    public const string StartupArg = "--startup";
    /// <summary>Open one page, e.g. --page=startup (jump list, Restart as Administrator).</summary>
    public const string PageArgPrefix = "--page=";
    /// <summary>A start with nothing to open: the open copy comes back as from a tray click.</summary>
    public const string ActivateArg = "--activate";
    /// <summary>Added to a hand-off: the system tick count the start began at, so the open copy times the window from there.</summary>
    public const string LaunchedArg = "--launched=";

    /// <summary>A start that only opens the window: no arguments, open switches, --startup, --activate or --page=.</summary>
    public static bool IsPlainStart(IEnumerable<string> args) => args.All(a =>
        OpenSwitches.Parse(a) is not null ||
        a.Equals(StartupArg, StringComparison.OrdinalIgnoreCase) ||
        a.Equals(ActivateArg, StringComparison.OrdinalIgnoreCase) ||
        (a.StartsWith(PageArgPrefix, StringComparison.OrdinalIgnoreCase) && a.Length > PageArgPrefix.Length));

    /// <summary>
    /// What a plain start hands over, decided as the app does after its own single-instance check: a sign-in start or a lone open
    /// switch leaves the open copy where it is; otherwise its page, or --activate.
    /// </summary>
    public static (string[] Send, bool Leave) Decide(string[] args)
    {
        bool atSignIn = args.Contains(StartupArg, StringComparer.OrdinalIgnoreCase);
        var (asked, rest) = OpenSwitches.Take(args.Where(a => !a.Equals(StartupArg, StringComparison.OrdinalIgnoreCase)));
        if (atSignIn || (asked is not null && rest.Length == 0)) return ([], true);
        return (rest.Length > 0 ? rest : [ActivateArg], false);
    }

    /// <summary>The hand-off with when this start began added.</summary>
    public static string[] WithLaunched(string[] send, int launchTick) => [.. send, LaunchedArg + launchTick];

    /// <summary>Takes <see cref="LaunchedArg"/> off a hand-off; <paramref name="launched"/> is the tick count the start began at.</summary>
    public static string[] TakeLaunched(string[] args, out int? launched)
    {
        launched = null;
        var rest = new List<string>();
        foreach (var a in args)
        {
            if (a.StartsWith(LaunchedArg, StringComparison.Ordinal) && int.TryParse(a.AsSpan(LaunchedArg.Length), out var tick)) launched = tick;
            else rest.Add(a);
        }
        return rest.ToArray();
    }
}
