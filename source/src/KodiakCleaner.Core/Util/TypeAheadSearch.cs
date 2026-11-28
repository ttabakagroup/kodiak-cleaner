namespace KodiakCleaner.Core.Util;

/// <summary>
/// Type to find (Ted, 2026-11-28), the way File Explorer does it: with a list or table focused, typing jumps to the first entry whose
/// name starts with what was typed. Letters typed within <see cref="Pause"/> of each other build up a word ("pro" finds "Programs");
/// after a pause the next letter starts a new word. Typing the same letter again ("s", "s", "s") steps through every entry starting
/// with it, wrapping round at the end. It never filters or hides anything: it only moves the highlight.
/// One instance per list; the app's Views/TypeAhead feeds it the list's names in the order they are shown.
/// </summary>
public sealed class TypeAheadSearch
{
    /// <summary>Longest gap between two letters of the same word (File Explorer's is about a second).</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);

    private string _typed = "";
    private DateTime _last;

    /// <summary>What has been typed so far in the current word.</summary>
    public string Typed => _typed;

    /// <summary>A word is being typed (so a Space belongs to it, rather than ticking the row).</summary>
    public bool IsTyping(DateTime now) => _typed.Length > 0 && now - _last < Pause;

    public void Reset() => _typed = "";

    /// <summary>Whether <paramref name="c"/> is a key for the search: any printable character, and Space only in the middle of a word
    /// (on its own, Space keeps ticking the highlighted rows).</summary>
    public bool Takes(char c, DateTime now) => !char.IsControl(c) && (c != ' ' || IsTyping(now));

    /// <summary>
    /// Adds <paramref name="c"/> to the word and returns the index of the entry to jump to, or -1 when nothing matches (the highlight
    /// then stays where it is). <paramref name="current"/> is the highlighted entry's index, or -1 for none.
    /// </summary>
    public int Next(char c, int count, Func<int, string?> nameAt, int current, DateTime now)
    {
        if (!IsTyping(now)) _typed = "";
        _typed += c;
        _last = now;
        if (count <= 0) return -1;

        // A new word, or the same letter again: look from the entry after the current one, so each press moves on.
        // A longer word: the current entry may still match ("p" found Paint, "pa" keeps it).
        var stepping = _typed.Length == 1 || IsOneLetterRepeated(_typed);
        var prefix = stepping ? _typed[..1] : _typed;
        var start = stepping ? current + 1 : Math.Max(current, 0);
        for (var n = 0; n < count; n++)
        {
            var i = ((start + n) % count + count) % count;
            if (Matches(nameAt(i), prefix)) return i;
        }
        return -1;
    }

    /// <summary>Same test File Explorer makes: the name, ignoring leading spaces and letter case, starts with the typed text.</summary>
    public static bool Matches(string? name, string typed) =>
        !string.IsNullOrEmpty(name) && name.TrimStart().StartsWith(typed, StringComparison.CurrentCultureIgnoreCase);

    private static bool IsOneLetterRepeated(string typed)
    {
        for (var i = 1; i < typed.Length; i++)
            if (string.Compare(typed, i, typed, 0, 1, StringComparison.CurrentCultureIgnoreCase) != 0) return false;
        return true;
    }
}
