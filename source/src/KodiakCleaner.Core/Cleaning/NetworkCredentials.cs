using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Cleaning;

/// <summary>Reads the output of Windows' cmdkey /list for the Network Passwords cleaning item.</summary>
public static class NetworkCredentials
{
    /// <summary>
    /// The targets of cmdkey's "Domain Password" entries (shared folders, network drives, remote PCs), in the form cmdkey /delete
    /// takes. Generic web and app credentials and certificates are left out.
    /// </summary>
    public static List<string> Parse(string cmdkeyList)
    {
        var result = new List<string>();
        string? target = null;
        foreach (var raw in cmdkeyList.Split('\n'))
        {
            var line = raw.Trim();
            var t = Regex.Match(line, @"^Target:\s*(?:Domain:target=)?(.+)$", RegexOptions.IgnoreCase);
            if (t.Success) { target = t.Groups[1].Value.Trim(); continue; }
            if (target is not null && Regex.IsMatch(line, @"^Type:\s*Domain Password", RegexOptions.IgnoreCase))
            {
                result.Add(target);
                target = null;
            }
        }
        return result;
    }
}
