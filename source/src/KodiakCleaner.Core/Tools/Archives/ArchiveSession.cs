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
    /// <summary>Renames in the order they were made, applied to the original entries' paths.</summary>
    private readonly List<(string From, string To)> _renames = new();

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
    public bool IsDirty => _added.Count > 0 || _deleted.Count > 0 || _newFolders.Count > 0 || _renames.Count > 0;
    /// <summary>Only formats Kodiak Cleaner can write can be changed in place; others can still be saved as one of those.</summary>
    public bool CanEdit => ArchiveFormats.CanWrite(Format);
    public bool IsBootable => Reader?.IsBootable == true;
    public string DisplayName => FilePath is null ? $"New {ArchiveFormats.Name(Format)}" : Path.GetFileName(FilePath);

    /// <summary>Every file's size, plus the known size of folders not read yet (editions of a Windows image).</summary>
    public long TotalSize => Items.Where(i => !i.IsFolder || Reader?.IsUnread(i.Path) == true).Sum(i => i.Size);
    public int FileCount => Items.Count(i => !i.IsFolder);
    /// <summary>Some folders' files aren't counted yet because they haven't been opened.</summary>
    public bool HasUnread => Reader is not null && NeedsRead("", inside: true);

    /// <summary>Everything directly inside <paramref name="folder"/>: folders first, then files, A to Z.</summary>
    public IEnumerable<ArchiveItem> Children(string folder) =>
        (_children.TryGetValue(folder, out var list) ? list : (IEnumerable<ArchiveItem>)Array.Empty<ArchiveItem>())
            .OrderBy(i => i.IsFolder ? 0 : 1).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase);

    public bool FolderExists(string folder) => folder.Length == 0 || _folders.Contains(folder);

    /// <summary>The folder has folders inside it, or hasn't been read yet (an edition of a Windows image).</summary>
    public bool HasSubfolders(string folder) =>
        IsUnread(folder) || (_children.TryGetValue(folder, out var list) && list.Any(i => i.IsFolder));

    /// <summary>The folder's contents are read when it's first opened (see <see cref="ArchiveReader.IsUnread"/>).</summary>
    public bool IsUnread(string folder) => Reader?.IsUnread(folder) == true;

    /// <summary>Whether <paramref name="folder"/>, a folder above it, or (with <paramref name="inside"/>) one below it still needs reading.</summary>
    public bool NeedsRead(string folder, bool inside = false)
    {
        if (Reader is null) return false;
        for (var p = folder; ; p = p.Contains('/') ? p[..p.LastIndexOf('/')] : "")
        {
            if (Reader.IsUnread(p)) return true;
            if (p.Length == 0) break;
        }
        return inside && UnreadUnder(folder).Any();
    }

    /// <summary>
    /// Reads every unread folder that <paramref name="folder"/> sits in, or (with <paramref name="inside"/>) that sits inside it,
    /// so its files can be listed or extracted. Runs off the main thread; the list is rebuilt once at the end.
    /// </summary>
    public void Read(string folder, bool inside = false, CancellationToken ct = default)
    {
        if (Reader is not { } r) return;
        bool any = false;
        for (var p = folder; ; p = p.Contains('/') ? p[..p.LastIndexOf('/')] : "")
        {
            any |= r.ReadFolder(p, ct);
            if (p.Length == 0) break;
        }
        if (inside) foreach (var f in UnreadUnder(folder).ToList()) any |= r.ReadFolder(f, ct);
        if (any) Rebuild();
    }

    private IEnumerable<string> UnreadUnder(string folder) =>
        Items.Where(i => i.IsFolder && (folder.Length == 0 || i.Path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)) && Reader!.IsUnread(i.Path))
            .Select(i => i.Path);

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

    /// <summary>
    /// Renames a file or folder (a folder takes everything inside along). Returns the new path, or null when the name can't be
    /// used: empty, with a slash or characters Windows doesn't allow, or already taken in that folder.
    /// </summary>
    public string? Rename(ArchiveItem item, string newName)
    {
        RequireEditable();
        newName = newName.Trim();
        if (newName.Length == 0 || newName.Contains('/') || newName.Contains('\\')) return null;
        var parent = item.Parent;
        var to = ArchiveTree.CleanPath((parent.Length == 0 ? "" : parent + "/") + newName);
        if (to is null || !string.Equals(to[(to.LastIndexOf('/') + 1)..], newName, StringComparison.Ordinal)) return null;
        var from = item.Path;
        if (string.Equals(from, to, StringComparison.Ordinal)) return to;
        if (!string.Equals(from, to, StringComparison.OrdinalIgnoreCase) && Items.Any(i => string.Equals(i.Path, to, StringComparison.OrdinalIgnoreCase))) return null;

        string Move(string p) => Under(p, from) ? to + p[from.Length..] : p;
        _renames.Add((from, to));
        for (int i = 0; i < _added.Count; i++)
            if (Under(_added[i].Path, from)) _added[i] = _added[i] with { Path = Move(_added[i].Path) };
        foreach (var f in _newFolders.Where(f => Under(f, from)).ToList()) { _newFolders.Remove(f); _newFolders.Add(Move(f)); }
        foreach (var d in _deleted.Where(d => Under(d, from)).ToList()) { _deleted.Remove(d); _deleted.Add(Move(d)); }
        Rebuild();
        return to;
    }

    private static bool Under(string path, string folder) =>
        string.Equals(path, folder, StringComparison.OrdinalIgnoreCase) || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>An original entry's path after every rename so far.</summary>
    private string Renamed(string path)
    {
        foreach (var (from, to) in _renames)
            if (Under(path, from)) path = to + path[from.Length..];
        return path;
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
        var originals = (Reader?.Items ?? Array.Empty<ArchiveItem>())
            .Select(i => Renamed(i.Path) is var p && p != i.Path ? i with { Path = p, IsRenamed = true } : i)
            .Where(i => !IsDeleted(i.Path))
            .ToList();
        var replaced = new HashSet<string>(originals.Where(i => !i.IsFolder && addedPaths.Contains(i.Path)).Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
        var kept = originals
            .Where(i => !(replaced.Contains(i.Path) && !i.IsFolder))
            .Where(i => !i.IsFolder || !_deleted.Contains(i.Path))
            // An unread folder keeps the size its reader already knows; every other folder adds up what's in it.
            .Select(i => i.IsFolder && Reader?.IsUnread(i.Path) != true ? i with { Size = 0, PackedSize = 0 } : i);
        var added = _added.Select(a => replaced.Contains(a.Path) ? a with { IsReplacement = true } : a);
        var folders = _newFolders.Select(f => new ArchiveItem(f, true, 0, 0, null));
        Items = ArchiveTree.Complete(kept.Concat(added).Concat(folders));
        // One pass to index the list, so opening a folder of a 100,000-file image doesn't scan everything again.
        _children = Items.GroupBy(i => i.Parent, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        _folders = new HashSet<string>(Items.Where(i => i.IsFolder).Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, List<ArchiveItem>> _children = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Writes the archive as it now looks to <paramref name="target"/> in <paramref name="format"/> (Save, Save As, Convert).
    /// A disc or disk image hands its files' bytes straight to the new file; other archives are first copied to a private
    /// temporary folder. The new file is built beside the target and only replaces it once it's finished and checked, so the
    /// original is never harmed. Afterwards the session shows the saved file. <paramref name="keepBoot"/> carries an ISO's boot
    /// images and file systems over when saving as ISO.
    /// </summary>
    public void SaveAs(string target, ArchiveFormat format, bool keepBoot, IProgress<double>? progress, CancellationToken ct, ArchiveLog? log = null)
    {
        log ??= ArchiveLog.None;
        var work = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", "save-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            log.Line($"Source: {FilePath ?? "(new, not saved yet)"} ({ArchiveFormats.Name(Format)}), {(IsDirty ? "with changes" : "no changes")}");
            log.Line($"Target: {target} ({ArchiveFormats.Name(format)})");
            if (Reader is { } r)
                log.Line($"Original disc: name '{r.VolumeName}', file systems {r.FileSystems}, boot entries {string.Join(", ", r.BootImages.Select(b => $"{b.Platform} {b.Data.Length:N0} bytes"))}");
            Read("", inside: true, ct); // every edition of a Windows image, so all of it is saved
            var files = Items.Where(i => !i.IsFolder).ToList();
            log.Line($"{files.Count:N0} files ({files.Count(f => f.IsAdded):N0} added, {files.Count(f => f.IsRenamed):N0} renamed), {_deleted.Count:N0} deletions");
            var streamed = files.Where(i => !i.IsAdded && Reader?.StreamOf(i) is not null).ToList();
            var fromArchive = files.Where(i => !i.IsAdded && !streamed.Contains(i)).ToList();
            long readBytes = fromArchive.Sum(i => i.Size), writeBytes = files.Sum(i => i.Size);
            double total = Math.Max(1, readBytes + writeBytes);
            long read = 0;
            if (fromArchive.Count > 0 && Reader is not null)
            {
                log.Line($"Copying {fromArchive.Count:N0} files ({readBytes:N0} bytes) out to {work} first");
                ArchiveWriter.RequireSpace(Path.GetTempPath(), readBytes + (16L << 20), "the temporary copy", log);
                Reader.Extract(fromArchive, work, "", overwrite: true, new Progress<long>(n => progress?.Report(Math.Min(1, (read = n) / total))), ct);
            }
            else if (streamed.Count > 0) log.Line($"Copying {streamed.Count:N0} files straight from the original image");
            // The extraction progress is reported on a thread-pool thread; take the final figure directly.
            read = readBytes;

            var content = new ArchiveContent { VolumeName = VolumeName ?? ArchiveWriter.VolumeNameFromFile(target) };
            foreach (var f in files)
            {
                if (!f.IsAdded && Reader?.StreamOf(f) is { } open)
                {
                    content.Files.Add(new SourceFile(f.Path, "") { Open = open, Length = f.Size, Modified = f.Modified });
                    continue;
                }
                var disk = f.DiskPath ?? ArchiveTree.SafeTarget(work, f.Path);
                if (disk is not null && File.Exists(disk))
                    content.Files.Add(new SourceFile(f.Path, disk) { Modified = f.IsAdded ? null : f.Modified });
                else log.Line($"Skipped '{f.Path}': its copy wasn't found");
            }
            content.Folders.AddRange(Items.Where(i => i.IsFolder).Select(i => i.Path));
            if (keepBoot && format == ArchiveFormat.Iso && Reader is not null)
            {
                content.BootImages.AddRange(Reader.BootImages);
                content.FileSystems = Reader.FileSystems;
            }

            // The open file may be the target: it stays open (its files are read from it) until the new one is finished.
            bool sameFile = FilePath is not null && string.Equals(Path.GetFullPath(FilePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
            var options = new WriteOptions
            {
                Log = log,
                Verify = format == ArchiveFormat.Iso ? temp => VerifyIso(temp, content, log) : null,
                BeforeReplace = () => { if (sameFile) { Reader?.Dispose(); Reader = null; } },
                ReplaceFailed = () => { if (sameFile && Reader is null && FilePath is not null) Reader = ArchiveReader.Open(FilePath); },
            };
            ArchiveWriter.Write(format, target, content, new Progress<long>(n => progress?.Report(Math.Min(1, (read + n) / total))), ct, options);
            if (format == Format)
            {
                Reader?.Dispose();
                Reader = ArchiveReader.Open(target);
                FilePath = target;
                _added.Clear(); _deleted.Clear(); _newFolders.Clear(); _renames.Clear();
                Rebuild();
            }
            log.Line("Saved");
        }
        catch (Exception ex)
        {
            log.Error(ex);
            throw;
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Opens the finished ISO before it replaces anything: every file must be there, and a bootable disc must still have each of
    /// its boot entries (BIOS and UEFI). Otherwise the save stops and the original stays as it was.
    /// </summary>
    private static void VerifyIso(string temp, ArchiveContent content, ArchiveLog log)
    {
        using var check = ArchiveReader.Open(temp);
        int want = content.Files.Select(f => f.EntryPath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        log.Line($"Check: {check.FileCount:N0} of {want:N0} files, file systems {check.FileSystems}, name '{check.VolumeName}', boot entries {string.Join(", ", check.BootImages.Select(b => $"{b.Platform} {b.Data.Length:N0} bytes"))}");
        if (check.FileCount < want)
            throw new ArchiveException($"The new ISO came out with {check.FileCount:N0} of its {want:N0} files, so it wasn't kept. The original wasn't changed.");
        foreach (var platform in content.BootImages.Select(b => b.Platform).Distinct())
            if (!check.BootImages.Any(b => b.Platform == platform))
                throw new ArchiveException($"The new ISO lost its {(platform == BootPlatform.Uefi ? "UEFI" : "BIOS")} boot entry, so it wasn't kept. The original wasn't changed.");
    }

    public void Dispose() { Reader?.Dispose(); Reader = null; }
}
