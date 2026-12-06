using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Tools;

/// <summary>One address line of the hosts file. <see cref="Line"/> is its line number (from 0) in the file.</summary>
public sealed record HostsEntry(int Line, string Address, string Hosts, string Comment, bool IsOn)
{
    /// <summary>0.0.0.0 or 127.0.0.1 (or ::1, ::): the line blocks the names rather than sending them somewhere else.</summary>
    public bool Blocks => Address is "0.0.0.0" or "127.0.0.1" or "::1" or "::";
    public string What => Hosts.Equals("localhost", StringComparison.OrdinalIgnoreCase) ? "This PC" : Blocks ? "Blocked" : $"Goes to {Address}";
}

/// <summary>
/// Hosts File Editor (clarity review feature, 0.9.43): reads and changes Windows' hosts file line by line, keeping every other line
/// (comments, blank lines, spacing) exactly as it was. Turning an entry off comments it out with "# ", the way people do by hand.
/// </summary>
public static class HostsFile
{
    public static string DefaultPath => Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");

    private static readonly Regex EntryLine = new(@"^(?<off>\s*#\s*)?(?<addr>[0-9A-Fa-f:.%]+)\s+(?<hosts>[^#]+?)\s*(#\s*(?<comment>.*))?$");

    /// <summary>Address lines, on or commented out. A commented line counts only when it starts with a valid address and a name.</summary>
    public static List<HostsEntry> Parse(string text)
    {
        var list = new List<HostsEntry>();
        var lines = SplitLines(text);
        for (int i = 0; i < lines.Count; i++)
        {
            var m = EntryLine.Match(lines[i]);
            if (!m.Success || !IPAddress.TryParse(m.Groups["addr"].Value, out _)) continue;
            var hosts = Regex.Replace(m.Groups["hosts"].Value.Trim(), @"\s+", " ");
            if (!hosts.Split(' ').All(IsHostName)) continue; // prose in a comment, not an entry
            // Windows' own examples and its commented-out localhost lines (DNS handles localhost itself).
            if (m.Groups["off"].Success && (hosts.EndsWith(".acme.com", StringComparison.OrdinalIgnoreCase) || hosts.Equals("localhost", StringComparison.OrdinalIgnoreCase))) continue;
            list.Add(new HostsEntry(i, m.Groups["addr"].Value, hosts, m.Groups["comment"].Value.Trim(), !m.Groups["off"].Success));
        }
        return list;
    }

    public static List<string> SplitLines(string text) => text.Replace("\r\n", "\n").Split('\n').ToList();

    private static string Join(List<string> lines) => string.Join("\r\n", lines);

    /// <summary>A name the hosts file can hold: letters, digits, hyphens and dots (an underscore too), up to 253 characters.</summary>
    public static bool IsHostName(string s) =>
        s.Length is > 0 and <= 253 && Regex.IsMatch(s, @"^[A-Za-z0-9_]([A-Za-z0-9_-]{0,62})(\.[A-Za-z0-9_]([A-Za-z0-9_-]{0,62}))*\.?$");

    /// <summary>Why a new entry can't be added, or null.</summary>
    public static string? Problem(string address, string hosts)
    {
        if (!IPAddress.TryParse(address.Trim(), out _)) return "Type an address such as 0.0.0.0 (to block) or 192.168.1.20.";
        var names = Regex.Split(hosts.Trim(), @"[\s,]+").Where(n => n.Length > 0).ToList();
        if (names.Count == 0) return "Type at least one name, such as ads.example.com.";
        var bad = names.FirstOrDefault(n => !IsHostName(n));
        return bad is null ? null : $"\"{bad}\" isn't a name the hosts file can hold.";
    }

    public static string Add(string text, string address, string hosts, string comment)
    {
        var names = string.Join(" ", Regex.Split(hosts.Trim(), @"[\s,]+").Where(n => n.Length > 0));
        var line = $"{address.Trim()}\t{names}" + (string.IsNullOrWhiteSpace(comment) ? "" : $"\t# {comment.Trim()}");
        var lines = SplitLines(text);
        if (lines.Count > 0 && lines[^1].Length == 0) lines.Insert(lines.Count - 1, line); // keep the final line break
        else lines.Add(line);
        if (lines[^1].Length != 0) lines.Add("");
        return Join(lines);
    }

    /// <summary>Turns entries on (uncomments) or off ("# " in front); other lines stay as they are.</summary>
    public static string SetOn(string text, IEnumerable<HostsEntry> entries, bool on)
    {
        var lines = SplitLines(text);
        foreach (var e in entries)
        {
            if (e.Line >= lines.Count) continue;
            var l = lines[e.Line];
            if (on) lines[e.Line] = Regex.Replace(l, @"^\s*#\s*", "");
            else if (!l.TrimStart().StartsWith('#')) lines[e.Line] = "# " + l;
        }
        return Join(lines);
    }

    /// <summary>Takes the entries' lines out.</summary>
    public static string Remove(string text, IEnumerable<HostsEntry> entries)
    {
        var lines = SplitLines(text);
        foreach (var line in entries.Select(e => e.Line).Distinct().OrderByDescending(i => i))
            if (line < lines.Count) lines.RemoveAt(line);
        return Join(lines);
    }

    /// <summary>The hosts file is plain ASCII/UTF-8 without a byte order mark; Windows reads it so.</summary>
    public static readonly Encoding FileEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
}
