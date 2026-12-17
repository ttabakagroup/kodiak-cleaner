namespace KodiakCleaner.Core.Util;

/// <summary>A main button runs what's ticked and says which set that is (Ted, 2026-12-16): Windows Update Repair, Network Repair.</summary>
public static class TickedSet
{
    /// <summary>Default, All, Custom, or None when nothing is ticked.</summary>
    public static string Name(IReadOnlyCollection<string> ticked, IReadOnlyCollection<string> all, IEnumerable<string> recommended) =>
        ticked.Count == 0 ? "None" : ticked.Count == all.Count ? "All" : ticked.ToHashSet().SetEquals(recommended) ? "Default" : "Custom";

    /// <summary>The button's tooltip: the set in words, then exactly what will run.</summary>
    public static string Tip(string name, string before, IReadOnlyList<string> titles) => name switch
    {
        "None" => "None: no steps are ticked. Tick some under Advanced.",
        "All" => "All: every step.",
        "Default" => "Default: the recommended steps.",
        _ => "Custom: the steps you ticked under Advanced.",
    } + (titles.Count == 0 ? "" : $"\n\n{before}, then runs:\n" + string.Join("\n", titles.Select((t, i) => $"{i + 1}. {t}")) + "\n\nIt asks before it starts.");
}
