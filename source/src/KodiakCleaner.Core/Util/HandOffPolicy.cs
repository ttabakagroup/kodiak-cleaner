namespace KodiakCleaner.Core.Util;

/// <summary>
/// Which hand-offs an open copy takes from a later start (audit 2026-12-05 item 6, built 2026-12-15). Any program running as the
/// same person can reach the open copy's hand-off pipe. When the open copy runs as administrator, a request from a start without
/// administrator rights that asks it to DO something (a cleaning, a scan, an update check) is declined: the start that asked runs
/// it itself, with its own rights, so nothing without administrator rights can borrow the open copy's. Opening a page or bringing
/// the window back is always taken.
/// </summary>
public static class HandOffPolicy
{
    /// <summary>The start arguments that make Kodiak Cleaner do work (Windows tasks hand these over).</summary>
    public static readonly string[] WorkArgs =
        ["/autoclean", "/schedule:", "/updatehistory", "/kcupdate", Tools.DriveHealthScan.TaskArg];

    /// <summary>True for an argument that starts work: a cleaning, scan or update check.</summary>
    public static bool IsWork(string arg) =>
        WorkArgs.Any(w => w.EndsWith(':') ? arg.StartsWith(w, StringComparison.OrdinalIgnoreCase) : arg.Equals(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the open copy should take these arguments; false = the sender runs them itself.</summary>
    /// <param name="openCopyIsAdmin">The open copy runs as administrator.</param>
    /// <param name="senderIsAdmin">The start that sent them runs as administrator (false when that can't be told).</param>
    public static bool Accept(IEnumerable<string> args, bool openCopyIsAdmin, bool senderIsAdmin) =>
        !openCopyIsAdmin || senderIsAdmin || !args.Any(IsWork);

    /// <summary>Splits a declined hand-off into what the open copy still takes (pages, bring back) and the work the sender runs itself.</summary>
    public static (string[] Send, string[] RunHere) Split(IEnumerable<string> args)
    {
        var all = args.ToArray();
        return (all.Where(a => !IsWork(a)).ToArray(), all.Where(IsWork).ToArray());
    }

    /// <summary>The reply byte: the open copy took the arguments.</summary>
    public const byte Taken = 1;
    /// <summary>The reply byte: the open copy declined; the sender runs them itself.</summary>
    public const byte Declined = 0;
    /// <summary>Ends the arguments a new sender writes, so the open copy can answer on the same pipe (an old sender just closes it).</summary>
    public const byte End = 4;
}
