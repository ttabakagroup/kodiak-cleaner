namespace KodiakCleaner.Core.Programs;

/// <summary>One program Windows Package Manager can update.</summary>
public sealed record ProgramUpgrade(string Name, string Id, string Version, string Available, string Source);

/// <summary>
/// Program Updates (clarity review feature, 0.9.43): reads what <c>winget upgrade</c> prints. winget has no machine-readable
/// output for this, so the table is read by its header: each column starts where its heading starts. Progress spinners and
/// lines before the header are skipped, and so are the notes after the table.
/// </summary>
public static class WingetUpgrades
{
    /// <summary>The arguments for the list. --include-unknown also lists programs whose installed version winget can't tell.</summary>
    public const string ListArgs = "upgrade --include-unknown --accept-source-agreements --disable-interactivity";

    /// <summary>The arguments that update one program by its exact winget ID, with no questions.</summary>
    public static string UpgradeArgs(string id) =>
        $"upgrade --id \"{id.Replace("\"", "")}\" --exact --silent --accept-source-agreements --accept-package-agreements --disable-interactivity";

    public static List<ProgramUpgrade> Parse(string output)
    {
        var lines = output.Replace("\r\n", "\n").Split('\n').Select(l => l[(l.LastIndexOf('\r') + 1)..]).ToList();
        var header = lines.FindIndex(l => l.Contains("Id", StringComparison.Ordinal) && l.Contains("Version", StringComparison.Ordinal)
                                          && l.Contains("Available", StringComparison.Ordinal) && l.TrimStart().StartsWith("Name", StringComparison.Ordinal));
        if (header < 0) return new();
        var h = lines[header];
        int nameAt = h.IndexOf("Name", StringComparison.Ordinal), idAt = h.IndexOf(" Id", StringComparison.Ordinal) + 1,
            verAt = h.IndexOf(" Version", StringComparison.Ordinal) + 1, availAt = h.IndexOf(" Available", StringComparison.Ordinal) + 1,
            srcAt = h.IndexOf(" Source", StringComparison.Ordinal) + 1;
        var list = new List<ProgramUpgrade>();
        foreach (var line in lines.Skip(header + 1))
        {
            if (line.Trim().Length == 0 || line.TrimStart().StartsWith('-')) { if (list.Count > 0 && line.Trim().Length == 0) break; continue; }
            if (line.Length <= availAt) break; // "3 upgrades available." and other notes
            string Col(int from, int to) => from >= line.Length ? "" : line[from..Math.Min(to <= 0 ? line.Length : to, line.Length)].Trim();
            var id = Col(idAt, verAt);
            if (id.Length == 0 || id.Contains(' ')) continue;
            list.Add(new ProgramUpgrade(Col(nameAt, idAt), id, Col(verAt, availAt), Col(availAt, srcAt > 0 ? srcAt : 0), srcAt > 0 ? Col(srcAt, 0) : ""));
        }
        return list;
    }
}
