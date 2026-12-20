using KodiakCleaner.Core.Guards;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>
/// Kodiak Lock in the window (Core <see cref="KodiakLock"/>): a locked tool opens only after the PIN (or Windows Hello). One unlock opens
/// every locked tool until Lock Again After runs out; Right Away locks again as soon as you leave a locked tool. Turning the lock off,
/// changing the PIN or what it locks always asks for the PIN first. Command-line runs of a locked tool that change something are refused.
/// </summary>
public static class LockGate
{
    private static DateTime? _unlockedAt;

    private static Settings S => Settings.Current;

    /// <summary>True when <paramref name="key"/> (a page key) is locked right now.</summary>
    public static bool IsLocked(string key) =>
        KodiakLock.Covers(S.LockOn, S.LockHash, S.LockTools, key) && !KodiakLock.StillOpen(_unlockedAt, S.LockRelock, DateTime.Now);

    /// <summary>Covered by the lock at all (locked or unlocked for now).</summary>
    public static bool Covers(string key) => KodiakLock.Covers(S.LockOn, S.LockHash, S.LockTools, key);

    public static string TitleOf(string key) => KodiakLock.Tools.FirstOrDefault(t => t.Key == key)?.Title ?? key;

    /// <summary>Asks for the PIN to open a locked tool. True when it may open.</summary>
    public static bool Open(string key)
    {
        if (!IsLocked(key)) return true;
        if (!LockWindow.Unlock(TitleOf(key), "open " + TitleOf(key))) return false;
        _unlockedAt = DateTime.Now;
        return true;
    }

    /// <summary>A locked tool was left: Right Away locks again now.</summary>
    public static void Left(string key)
    {
        if (S.LockRelock == 0 && Covers(key)) _unlockedAt = null;
    }

    /// <summary>Lock Now: every locked tool asks again.</summary>
    public static void LockNow()
    {
        _unlockedAt = null;
        ActivityLog.Write("Kodiak Lock", "Locked again.");
    }

    /// <summary>Asks for the PIN before a change to the lock itself (always, even while unlocked). True when there's no lock yet.</summary>
    public static bool ConfirmChange(string why)
    {
        if (!S.LockOn || string.IsNullOrEmpty(S.LockHash)) return true;
        return LockWindow.Unlock("Kodiak Lock", why);
    }
}
