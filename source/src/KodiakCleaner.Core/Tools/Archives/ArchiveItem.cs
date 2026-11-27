namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>One file or folder inside an archive or image. <see cref="Path"/> uses '/' and never starts or ends with one.</summary>
public sealed record ArchiveItem(string Path, bool IsFolder, long Size, long PackedSize, DateTime? Modified)
{
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];
    public string Parent => Path.Contains('/') ? Path[..Path.LastIndexOf('/')] : "";
    /// <summary>The key the reader uses to find it again (the archive's own entry name, or the image's path).</summary>
    public string Key { get; init; } = Path;
    /// <summary>Set for a file added since the archive was opened: the file on disk it will be copied from on Save.</summary>
    public string? DiskPath { get; init; }
    public bool IsAdded => DiskPath is not null;
    /// <summary>Renamed (or moved with a renamed folder) since the archive was opened; the new name is written on Save.</summary>
    public bool IsRenamed { get; init; }
    /// <summary>An added file that takes the place of one already in the archive (Edit, or adding a file with the same name).</summary>
    public bool IsReplacement { get; init; }
}

/// <summary>Turns a flat list of entries into folders: missing parent folders are filled in and folder sizes add up.</summary>
public static class ArchiveTree
{
    /// <summary>Cleans an entry name into a safe relative '/'-path, or null when it can't be one (absolute, "..", device names).</summary>
    public static string? CleanPath(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var parts = new List<string>();
        foreach (var part in raw.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim();
            if (p == ".") continue;
            if (p == ".." ) return null;
            if (p.EndsWith(':') || p.Contains(':')) return null; // C: or an alternate data stream
            // ISO 9660 version suffix (FILE.TXT;1) and characters Windows can't hold in a name.
            int semi = p.IndexOf(';');
            if (semi > 0 && p[(semi + 1)..].All(char.IsDigit)) p = p[..semi];
            p = new string(p.Select(c => c < 32 || "<>\"|?*".Contains(c) ? '_' : c).ToArray()).TrimEnd('.', ' ');
            if (p.Length == 0) return null;
            parts.Add(p);
        }
        return parts.Count == 0 ? null : string.Join('/', parts);
    }

    /// <summary>Where an entry lands under a folder; null if it would land outside it (the "zip slip" trick).</summary>
    public static string? SafeTarget(string folder, string relativePath)
    {
        var root = System.IO.Path.GetFullPath(folder.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar);
        var clean = CleanPath(relativePath);
        if (clean is null) return null;
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, clean.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    /// <summary>Adds the folders that only exist as part of a file's path, drops duplicates (the last one wins) and sums folder sizes.</summary>
    public static List<ArchiveItem> Complete(IEnumerable<ArchiveItem> entries)
    {
        var byPath = new Dictionary<string, ArchiveItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries) byPath[e.Path] = e;
        foreach (var e in byPath.Values.ToList())
        {
            var parent = e.Parent;
            while (parent.Length > 0 && !byPath.ContainsKey(parent))
            {
                byPath[parent] = new ArchiveItem(parent, true, 0, 0, null);
                parent = parent.Contains('/') ? parent[..parent.LastIndexOf('/')] : "";
            }
        }
        var sizes = new Dictionary<string, (long Size, long Packed)>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in byPath.Values.Where(i => !i.IsFolder))
        {
            var parent = f.Parent;
            while (parent.Length > 0)
            {
                sizes.TryGetValue(parent, out var s);
                sizes[parent] = (s.Size + f.Size, s.Packed + f.PackedSize);
                parent = parent.Contains('/') ? parent[..parent.LastIndexOf('/')] : "";
            }
        }
        return byPath.Values
            .Select(i => i.IsFolder && sizes.TryGetValue(i.Path, out var s) ? i with { Size = s.Size, PackedSize = s.Packed } : i)
            .OrderBy(i => i.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The files an extraction of <paramref name="picked"/> covers: picked files, and every file under a picked folder.</summary>
    public static List<ArchiveItem> FilesUnder(IReadOnlyList<ArchiveItem> all, IEnumerable<ArchiveItem> picked)
    {
        var folders = picked.Where(p => p.IsFolder).Select(p => p.Path + "/").ToList();
        var files = new HashSet<string>(picked.Where(p => !p.IsFolder).Select(p => p.Path), StringComparer.OrdinalIgnoreCase);
        return all.Where(i => !i.IsFolder && (files.Contains(i.Path)
            || folders.Any(f => i.Path.StartsWith(f, StringComparison.OrdinalIgnoreCase)))).ToList();
    }
}
