using System.Globalization;

namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>A remembered priority and/or set of processor cores for one program (by its full path).</summary>
public sealed record ProcessRule(string Path, ProcessPriority? Priority, ulong? Affinity)
{
    public bool IsEmpty => Priority is null && Affinity is null;
}

/// <summary>
/// Remember for This Program (Task Manager, Ted 2026-11-27): a priority or core choice kept in KodiakCleaner.ini and put back
/// whenever that program starts while Kodiak Cleaner is open (it runs no background service, so nothing is applied while it's
/// closed). Saved as [Task Manager] Rule1=path|priority|affinity, numbered so paths with spaces and commas survive the ini.
/// </summary>
public static class ProcessRules
{
    public static string Format(ProcessRule r) =>
        $"{r.Path}|{r.Priority?.ToString() ?? ""}|{(r.Affinity is { } a ? a.ToString("X", CultureInfo.InvariantCulture) : "")}";

    public static ProcessRule? Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        var parts = line.Split('|');
        if (parts.Length != 3 || parts[0].Trim().Length == 0) return null;
        ProcessPriority? priority = Enum.TryParse<ProcessPriority>(parts[1], true, out var p) && p != ProcessPriority.Realtime &&
                                    Enum.IsDefined(p) ? p : null;
        ulong? affinity = ulong.TryParse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var a) && a != 0 ? a : null;
        var rule = new ProcessRule(parts[0].Trim(), priority, affinity);
        return rule.IsEmpty ? null : rule;
    }

    /// <summary>Sets or clears one part of a program's rule; an empty rule is dropped.</summary>
    public static List<ProcessRule> With(IEnumerable<ProcessRule> rules, string path, ProcessPriority? priority, ulong? affinity, bool setPriority, bool setAffinity)
    {
        var list = rules.ToList();
        var old = list.FirstOrDefault(r => r.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (old is not null) list.Remove(old);
        var rule = new ProcessRule(path, setPriority ? priority : old?.Priority, setAffinity ? affinity : old?.Affinity);
        if (!rule.IsEmpty) list.Add(rule);
        list.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    public static ProcessRule? For(IEnumerable<ProcessRule> rules, string? path) =>
        string.IsNullOrEmpty(path) ? null : rules.FirstOrDefault(r => r.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>"Cores 1-4, 7" for a mask (bit 0 = core 1).</summary>
    public static string CoresText(ulong mask, int coreCount)
    {
        var on = Enumerable.Range(0, Math.Min(coreCount, 64)).Where(i => (mask & (1UL << i)) != 0).Select(i => i + 1).ToList();
        if (on.Count == Math.Min(coreCount, 64)) return "All Cores";
        var ranges = new List<string>();
        for (int i = 0; i < on.Count;)
        {
            int j = i;
            while (j + 1 < on.Count && on[j + 1] == on[j] + 1) j++;
            ranges.Add(j == i ? $"{on[i]}" : $"{on[i]}-{on[j]}");
            i = j + 1;
        }
        return on.Count == 1 ? $"Core {ranges[0]}" : "Cores " + string.Join(", ", ranges);
    }

    public static string PriorityName(ProcessPriority p) => p switch
    {
        ProcessPriority.Low => "Low",
        ProcessPriority.BelowNormal => "Below Normal",
        ProcessPriority.Normal => "Normal",
        ProcessPriority.AboveNormal => "Above Normal",
        ProcessPriority.High => "High",
        ProcessPriority.Realtime => "Realtime",
        _ => p.ToString(),
    };
}
