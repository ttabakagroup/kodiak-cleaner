using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Guards;

/// <summary>What another program changed in the hosts file: lines that now send or block a name, and lines that stopped.</summary>
public sealed record HostsChange(IReadOnlyList<string> Added, IReadOnlyList<string> Removed)
{
    public bool Any => Added.Count > 0 || Removed.Count > 0;

    /// <summary>The lines for the pop-up and the activity log, at most <paramref name="most"/> of each.</summary>
    public string Describe(int most = 8)
    {
        static IEnumerable<string> Some(IReadOnlyList<string> lines, int most) =>
            lines.Take(most).Select(l => "  " + l).Concat(lines.Count > most ? [$"  and {lines.Count - most:N0} more"] : []);
        var parts = new List<string>();
        if (Added.Count > 0) parts.Add("Added:\n" + string.Join("\n", Some(Added, most)));
        if (Removed.Count > 0) parts.Add("Removed:\n" + string.Join("\n", Some(Removed, most)));
        return string.Join("\n\n", parts);
    }
}

/// <summary>
/// Hosts File Guard: compares the hosts file with the copy recorded the last time Kodiak Cleaner looked (or changed it itself). Only lines
/// that do something count, so spacing, blank lines and comments never raise a question. Put It Back writes the recorded copy again,
/// after the current one is backed up.
/// </summary>
public static class HostsGuard
{
    /// <summary>The lines that send or block names, spacing tidied, comments left out, in file order without repeats.</summary>
    public static IReadOnlyList<string> ActiveLines(string? text)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw;
            var hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash];
            line = Regex.Replace(line.Trim(), @"\s+", " ");
            if (line.Length == 0 || !line.Contains(' ')) continue;
            if (seen.Add(line)) list.Add(line);
        }
        return list;
    }

    public static HostsChange Compare(string? before, string? after)
    {
        var was = ActiveLines(before);
        var now = ActiveLines(after);
        var wasSet = was.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nowSet = now.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new HostsChange(now.Where(l => !wasSet.Contains(l)).ToList(), was.Where(l => !nowSet.Contains(l)).ToList());
    }
}
