namespace KodiakCleaner.Core.Util;

/// <summary>Which view a tool opens in (Ted, 2026-12-06: every tool one click, with an Advanced section for the rest).</summary>
public enum OpenToolsIn { LastUsed, Simple, Advanced }

/// <summary>
/// Simple and Advanced views (one-click audit, Ted 2026-12-06). Tools with many settings show Simple (one main button, safe
/// defaults) or Advanced (every setting, starting from Simple's picks), like USB Writer. Settings › General › Open Tools In picks
/// Simple, Advanced or the view each tool was last left in (<c>[Layout] OpenToolsIn</c>; the last views are
/// <c>[Layout] ToolViews</c> as <c>key=Simple,key=Advanced</c>).
/// </summary>
public static class ToolViews
{
    /// <summary>The tools that have the switch (page keys).</summary>
    public static readonly string[] Keys = { "duplicates", "wiper", "drivers", "rename", "usbwriter", "drivehealth", "resources", "troubleshoot" };

    /// <summary>True when the tool should open in Simple.</summary>
    public static bool StartsSimple(string key, OpenToolsIn openIn, IReadOnlyDictionary<string, bool> lastSimple) => openIn switch
    {
        OpenToolsIn.Simple => true,
        OpenToolsIn.Advanced => false,
        _ => !lastSimple.TryGetValue(key, out var simple) || simple, // never opened yet: Simple
    };

    public static Dictionary<string, bool> Parse(string? text)
    {
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0) continue;
            var key = part[..eq].Trim().ToLowerInvariant();
            var value = part[(eq + 1)..].Trim();
            if (key.Length == 0 || key.Any(c => !char.IsAsciiLetterOrDigit(c))) continue;
            if (value.Equals("Simple", StringComparison.OrdinalIgnoreCase)) map[key] = true;
            else if (value.Equals("Advanced", StringComparison.OrdinalIgnoreCase)) map[key] = false;
        }
        return map;
    }

    public static string Format(IReadOnlyDictionary<string, bool> map) =>
        string.Join(",", map.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={(p.Value ? "Simple" : "Advanced")}"));

    /// <summary>
    /// Settings offers Last Used or Recommended (= Simple; Ted, 2026-12-06: "keep it simple"). An older Advanced choice reads as
    /// Last Used, so each tool opens the way it was left.
    /// </summary>
    public static OpenToolsIn ParseOpenIn(string? text) =>
        Enum.TryParse<OpenToolsIn>(text, true, out var v) && Enum.IsDefined(v) && v != OpenToolsIn.Advanced ? v : OpenToolsIn.LastUsed;

    /// <summary>The line beside each tool's Simple/Advanced switch: what's recommended and what was used last time.</summary>
    public static string Hint(string key, IReadOnlyDictionary<string, bool> lastSimple) =>
        "Recommended: Simple" + (lastSimple.TryGetValue(key, out var simple) ? $" · Last used: {(simple ? "Simple" : "Advanced")}" : "");
}
