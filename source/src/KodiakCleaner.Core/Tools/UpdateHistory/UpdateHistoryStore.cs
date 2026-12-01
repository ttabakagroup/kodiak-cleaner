using System.Text.Json;
using System.Text.Json.Serialization;

namespace KodiakCleaner.Core.Tools.UpdateHistory;

/// <summary>
/// Update History's files (Ted, 2026-12-01), in Kodiak Cleaner\Update History: history.json keeps every record found, so the
/// history outlives Windows' own logs (the Application log rolls over in weeks or months), and programs.json is the last
/// version check, to compare the next one with.
/// </summary>
public sealed class UpdateHistoryStore
{
    public const string HistoryFile = "history.json", SnapshotFile = "programs.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    public UpdateHistoryStore(string folder) => Folder = folder;

    public string Folder { get; }

    public List<HistoryEntry> Entries { get; private set; } = new();
    public ProgramSnapshot? Last { get; private set; }

    /// <summary>When the last version check ran (null before the first).</summary>
    public DateTime? LastChecked => Last?.Taken;

    public static UpdateHistoryStore Load(string folder)
    {
        var store = new UpdateHistoryStore(folder);
        store.Entries = Read<List<HistoryEntry>>(Path.Combine(folder, HistoryFile)) ?? new();
        store.Last = Read<ProgramSnapshot>(Path.Combine(folder, SnapshotFile));
        return store;
    }

    /// <summary>
    /// Adds a version check and the records read from Windows. The first check (nothing to compare with) records install dates;
    /// later ones record what changed since the one before. Records already kept (same id) are skipped. Returns how many were new.
    /// </summary>
    public int Record(ProgramSnapshot now, IEnumerable<HistoryEntry> found)
    {
        var fromCheck = Last is null ? UpdateHistoryReader.FirstHistory(now) : UpdateHistoryReader.Compare(Last, now);
        var known = Entries.Select(e => e.Id).ToHashSet();
        int added = 0;
        foreach (var e in fromCheck.Concat(found))
        {
            if (e.Id.Length == 0 || !known.Add(e.Id)) continue;
            Entries.Add(e);
            added++;
        }
        Last = now;
        Save();
        return added;
    }

    /// <summary>Forgets everything; the next check starts again from the install dates.</summary>
    public void Clear()
    {
        Entries = new();
        Last = null;
        foreach (var f in new[] { HistoryFile, SnapshotFile })
        {
            var path = Path.Combine(Folder, f);
            if (File.Exists(path)) File.Delete(path);
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        Write(Path.Combine(Folder, HistoryFile), Entries);
        if (Last is not null) Write(Path.Combine(Folder, SnapshotFile), Last);
    }

    private static void Write<T>(string path, T value)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Json));
        File.Move(temp, path, overwrite: true);
    }

    private static T? Read<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }
}
