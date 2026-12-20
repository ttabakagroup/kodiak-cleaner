using System.Text.Json;
using System.Text.Json.Serialization;
using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.Core.Guards;

/// <summary>
/// What the guards remember, in Backups\Guards\guards.json: the privacy switches you turned on, the hosts file as Kodiak Cleaner last
/// saw (or wrote) it, and each browser's extensions and pages. A null list or copy means that guard hasn't looked yet, so its first
/// look only records what's there.
/// </summary>
public sealed class GuardState
{
    public const string FileName = "guards.json";

    [JsonPropertyName("privacy")] public List<string>? Privacy { get; set; }
    [JsonPropertyName("hosts")] public string? Hosts { get; set; }
    [JsonPropertyName("extensions")] public List<string>? Extensions { get; set; }
    [JsonPropertyName("pages")] public Dictionary<string, string>? Pages { get; set; }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static GuardState Load(string folder)
    {
        try
        {
            var path = Path.Combine(folder, FileName);
            return File.Exists(path) ? JsonSerializer.Deserialize<GuardState>(File.ReadAllText(path)) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Options));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>The privacy switch is your choice now (turned on) or not (turned off) on the Privacy Switches page.</summary>
    public void ChosePrivacy(string id, bool on)
    {
        Privacy ??= [];
        Privacy.RemoveAll(p => string.Equals(p, id, StringComparison.OrdinalIgnoreCase));
        if (on) Privacy.Add(id);
        Privacy.Sort(StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>Privacy Guard and Built-In Apps Guard: which of your choices something else undid.</summary>
public static class GuardChecks
{
    /// <summary>The switches you turned on that are off now, A to Z.</summary>
    public static IReadOnlyList<PrivacySwitch> TurnedBack(IEnumerable<string> chosen, Func<PrivacyValue, object?> read)
    {
        var ids = chosen.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return PrivacySwitches.All.Where(s => ids.Contains(s.Id) && !s.IsOn(read)).ToList();
    }

    /// <summary>The ids of the switches that are on now (Privacy Guard's first look takes them as your choices).</summary>
    public static List<string> OnNow(Func<PrivacyValue, object?> read) =>
        PrivacySwitches.All.Where(s => s.IsOn(read)).Select(s => s.Id).ToList();

    /// <summary>The apps you removed (by package family name) that are installed again.</summary>
    public static IReadOnlyList<T> CameBack<T>(IEnumerable<string> removedFamilies, IEnumerable<T> installed, Func<T, string> family)
    {
        var removed = removedFamilies.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return installed.Where(a => removed.Contains(family(a))).ToList();
    }
}
