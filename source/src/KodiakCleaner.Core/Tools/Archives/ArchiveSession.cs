namespace KodiakCleaner.Core.Tools.Archives;

/// <summary>
/// The archive or image open in Archives and Discs, with the changes made since it was opened: files added from disk, new folders
/// and deletions. Nothing touches the file until Save; Save and Save As rebuild it into a temporary file and swap it in at the end.
/// </summary>
public sealed class ArchiveSession : IDisposable
{
    private readonly List<ArchiveItem> _added = new();
    private readonly HashSet<string> _deleted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _newFolders = new(StringComparer.OrdinalIgnoreCase);

    private ArchiveSession(ArchiveReader? reader, ArchiveFormat format, string? path)
    {
        Reader = reader; Format = format; FilePath = path;
        VolumeName = reader?.VolumeName ?? (path is null ? null : ArchiveWriter.VolumeNameFromFile(path));
        Rebuild();
    }

    /// <summary>Opens a file; see <see cref="ArchiveReader.Open"/> for the errors it gives.</summary>
    public static ArchiveSession Open(string path, string? password = null)
    {
        var reader = ArchiveReader.Open(path, password);
        return new ArchiveSession(reader, reader.Format, path);
    }

    /// <summary>A new, empty archive of a writable format; it gets its file name on the first Save.</summary>
    public static ArchiveSession New(ArchiveFormat format) =>
        ArchiveFormats.CanWrite(format) ? new ArchiveSession(null, format, null) : throw new ArchiveException("That format can't be created.");

    public ArchiveReader? Reader { get; private set; }
    public ArchiveFormat Format { get; }
    /// <summary>Null until a new archive is saved.</summary>
    public string? FilePath { get; private set; }
    public string? VolumeName { get; set; }
    public IReadOnlyList<ArchiveItem> Items { get; private set; } = Array.Empty<ArchiveItem>();
    public bool IsDirty => _added.Count > 0 || _deleted.Count > 0 || _newFolders.Count > 0;
    /// <summary>Only formats Kodiak Cleaner can write can be changed in place; others can still be saved as one of those.</summary>
    public bool CanEdit => ArchiveFormats.CanWrite(Format);
    public bool IsBootable => Reader?.IsBootable == true;
    public string DisplayName => FilePath is null ? $"New {ArchiveFormats.Name(Format)}" : Path.GetFileName(FilePath);

    public long TotalSize => Items.Where(i => !i.IsFolder).Sum(i => i.Size);
    public int FileCount => Items.Count(i => !i.IsFolder);

    /// <summary>Everything directly inside <paramref name="folder"/>: folders first, then files, A to Z.</summary>
    public IEnumerable<ArchiveItem> Children(string folder) =>
        Items.Where(i => string.Equals(i.Parent, folder, StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => i.IsFolder ? 0 : 1).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase);

    public bool FolderExists(string folder) => folder.Length == 0 || Items.Any(i => i.IsFolder && string.Equals(i.Path, folder, StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds files and folders from disk into <paramref name="into"/>. A file with the same path replaces the old one on Save.</summary>
    public int Add(IEnumerable<string> diskPaths, string into)
    {
        RequireEditable();
        var content = new ArchiveContent();
        foreach (var p in diskPaths) content.AddFromDisk(p, into);
        foreach (var f in content.Folders) { _newFolders.Add(f); _deleted.Remove(f); }
        foreach (var f in content.Files)
        {
            _added.RemoveAll(a => string.Equals(a.Path, f.EntryPath, StringComparison.OrdinalIgnoreCase));
            var info = new FileInfo(f.DiskPath);
            _added.Add(new ArchiveItem(f.EntryPath, false, info.Length, info.Length, info.LastWriteTime) { DiskPath = f.DiskPath });
            _deleted.Remove(f.EntryPath);
        }
        Rebuild();
        return content.Files.Count;
    }

    /// <summary>Makes an empty folder; returns its path, or null when the name can't be used.</summary>
    public string? NewFolder(string into, string name)
    {
        RequireEditable();
        var path = ArchiveTree.CleanPath((into.Length == 0 ? "" : into + "/") + name);
        if (path is null || name.Contains('/') || name.Contains('\\')) return null;
        if (Items.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))) return null;
        _newFolders.Add(path);
        Rebuild();
        return path;
    }

    /// <summary>Removes files and folders (with everything inside) from the archive on the next Save.</summary>
    public void Delete(IEnumerable<ArchiveItem> items)
    {
        RequireEditable();
        foreach (var item in items)
        {
            bool Under(string p) => string.Equals(p, item.Path, StringComparison.OrdinalIgnoreCase)
                || p.StartsWith(item.Path + "/", StringComparison.OrdinalIgnoreCase);
            _added.RemoveAll(a => Under(a.Path));
            _newFolders.RemoveWhere(Under);
            _deleted.Add(item.Path);
        }
        Rebuild();
    }

    private void RequireEditable()
    {
        if (!CanEdit) throw new ArchiveException($"{ArchiveFormats.Name(Format)} files can be opened and extracted, but not changed. Use Save As to make a ZIP or ISO copy you can change.");
    }

    private bool IsDeleted(string path)
    {
        foreach (var d in _deleted)
            if (string.Equals(path, d, StringComparison.OrdinalIgnoreCase) || path.StartsWith(d + "/", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private void Rebuild()
    {
        var addedPaths = new HashSet<string>(_added.Select(a => a.Path), StringComparer.OrdinalIgnoreCase);
        var kept = (Reader?.Items ?? Array.Empty<ArchiveItem>())
            .Where(i => !IsDeleted(i.Path) && !(addedPaths.Contains(i.Path) && !i.IsFolder))
            .Where(i => !i.IsFolder || !_deleted.Contains(i.Path))
            .Select(i => i.IsFolder ? i with { Size = 0, PackedSize = 0 } : i);
        var folders = _newFolders.Select(f => new ArchiveItem(f, true, 0, 0, null));
        Items = ArchiveTree.Complete(kept.Concat(_added).Concat(folders));
    }

    /// <summary>
    /// Writes the archive as it now looks to <paramref name="target"/> in <paramref name="format"/> (Save, Save As, Convert).
    /// Kept entries are first copied to a private temporary folder, so the source can be replaced safely. Afterwards the session
    /// shows the saved file. <paramref name="keepBoot"/> carries an ISO's boot images over when saving as ISO.
    /// </summary>
    public void SaveAs(string target, ArchiveFormat format, bool keepBoot, IProgress<double>? progress, CancellationToken ct)
    {
        var work = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", "save-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var files = Items.Where(i => !i.IsFolder).ToList();
            var fromArchive = files.Where(i => !i.IsAdded).ToList();
            long readBytes = fromArchive.Sum(i => i.Size), writeBytes = files.Sum(i => i.Size);
            double total = Math.Max(1, readBytes + writeBytes);
            long read = 0;
            if (fromArchive.Count > 0 && Reader is not null)
                Reader.Extract(fromArchive, work, "", overwrite: true, new Progress<long>(n => progress?.Report((read = n) / total)), ct);
            // The extraction progress is reported on a thread-pool thread; take the final figure directly.
            read = readBytes;

            var content = new ArchiveContent { VolumeName = VolumeName ?? ArchiveWriter.VolumeNameFromFile(target) };
            foreach (var f in files)
            {
                var disk = f.DiskPath ?? ArchiveTree.SafeTarget(work, f.Path);
                if (disk is not null && File.Exists(disk)) content.Files.Add(new SourceFile(f.Path, disk));
            }
            content.Folders.AddRange(Items.Where(i => i.IsFolder).Select(i => i.Path));
            if (keepBoot && format == ArchiveFormat.Iso && Reader is not null) content.BootImages.AddRange(Reader.BootImages);

            // The open file may be the target: let it go before it's replaced.
            bool sameFile = FilePath is not null && string.Equals(Path.GetFullPath(FilePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
            if (sameFile) { Reader?.Dispose(); Reader = null; }
            try
            {
                ArchiveWriter.Write(format, target, content, new Progress<long>(n => progress?.Report((read + n) / total)), ct);
            }
            catch when (sameFile && FilePath is not null)
            {
                // The original was never touched (the writer swaps in a finished temp file): open it again as it was.
                Reader = ArchiveReader.Open(FilePath);
                throw;
            }
            if (format == Format)
            {
                Reader?.Dispose();
                Reader = ArchiveReader.Open(target);
                FilePath = target;
                _added.Clear(); _deleted.Clear(); _newFolders.Clear();
                Rebuild();
            }
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public void Dispose() { Reader?.Dispose(); Reader = null; }
}
