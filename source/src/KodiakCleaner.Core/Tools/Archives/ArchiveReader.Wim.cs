using System.Buffers.Binary;
using ManagedWimLib;

namespace KodiakCleaner.Core.Tools.Archives;

public abstract partial class ArchiveReader
{
    // ---------------------------------------------------------------- Windows images: WIM, ESD and split SWM sets, through wimlib

    /// <summary>
    /// install.wim, install.esd and split install.swm sets (Ted, 2026-11-30), read with wimlib (LGPL-3.0-or-later, bundled as its own
    /// library; notice in THIRD-PARTY-NOTICES.txt). Every compression Windows uses (XPRESS, LZX, LZMS and the solid LZMS of ESD files)
    /// and every piece of a split set. A file with one edition shows its files at the top; with more, each edition is a folder
    /// ("1 - Windows 11 Home") read the first time it's opened. Read only: nothing here writes to the image.
    /// </summary>
    private sealed class WimReader : ArchiveReader
    {
        private readonly Wim _wim;
        private readonly int _count;
        private readonly string _compression;
        private readonly int _parts;
        /// <summary>Edition folder → edition number, for the editions not read yet ("" when the file has one edition).</summary>
        private readonly Dictionary<string, int> _unread = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _folders = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _gate = new();

        public WimReader(string path)
        {
            FilePath = path; Format = ArchiveFormat.WindowsImage;
            WimLibrary.Ensure();
            var set = WimParts.Find(path);
            try
            {
                _wim = Wim.OpenWim(set.First, OpenFlags.None);
                if (set.Others.Count > 0) _wim.ReferenceResourceFiles(set.Others, RefFlags.None, OpenFlags.None);
            }
            catch (WimLibException ex) { throw new ArchiveException(WimProblem(path, ex), ex); }
            var info = _wim.GetWimInfo();
            _count = (int)info.ImageCount;
            _parts = info.TotalParts;
            _compression = info.CompressionType switch
            {
                CompressionType.LZMS => "LZMS",
                CompressionType.LZX => "LZX",
                CompressionType.XPRESS => "XPRESS",
                _ => "not compressed",
            };
            if (_count == 0) throw new ArchiveException($"'{Path.GetFileName(path)}' is a Windows image with no editions in it.");

            var editions = new List<ArchiveItem>();
            for (int i = 1; i <= _count; i++)
            {
                var folder = _count == 1 ? "" : WimParts.EditionFolder(i, _wim.GetImageName(i));
                _unread[folder] = i;
                _folders[folder] = i;
                if (folder.Length == 0) continue;
                long.TryParse(_wim.GetImageProperty(i, "TOTALBYTES"), out long bytes);
                editions.Add(new ArchiveItem(folder, true, bytes, 0, EditionTime(i)));
            }
            Items = editions;
            if (_count == 1) ReadFolder("");
        }

        private DateTime? EditionTime(int index)
        {
            // LASTMODIFICATIONTIME holds HIGHPART and LOWPART of a FILETIME in hex.
            ulong Hex(string? s) => s is not null && ulong.TryParse(s.Replace("0x", "", StringComparison.OrdinalIgnoreCase), System.Globalization.NumberStyles.HexNumber, null, out var v) ? v : 0;
            var ft = (Hex(_wim.GetImageProperty(index, "LASTMODIFICATIONTIME/HIGHPART")) << 32) | Hex(_wim.GetImageProperty(index, "LASTMODIFICATIONTIME/LOWPART"));
            try { return ft == 0 ? null : DateTime.FromFileTimeUtc((long)ft).ToLocalTime(); }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        public override string Summary
        {
            get
            {
                var text = _count == 1 ? "1 edition" : $"{_count} editions";
                if (_parts > 1) text += $" in {_parts} pieces";
                return text + ", " + _compression;
            }
        }

        public override bool IsUnread(string folder)
        {
            lock (_gate) return _unread.ContainsKey(folder);
        }

        public override bool ReadFolder(string folder, CancellationToken ct = default)
        {
            int index;
            lock (_gate) if (!_unread.TryGetValue(folder, out index)) return false;
            var prefix = folder.Length == 0 ? "" : folder + "/";
            var found = new List<ArchiveItem>();
            try
            {
                _wim.IterateDirTree(index, WimRoot, IterateDirTreeFlags.Recursive, (d, _) =>
                {
                    if (ct.IsCancellationRequested) return 1;
                    // Links and junctions ("Documents and Settings") point elsewhere in Windows; they hold nothing to copy.
                    if (d.Attributes.HasFlag(FileAttributes.ReparsePoint)) return 0;
                    if (ArchiveTree.CleanPath(d.FullPath) is not { } clean) return 0;
                    bool folderEntry = d.Attributes.HasFlag(FileAttributes.Directory);
                    var data = d.Streams?.FirstOrDefault(s => string.IsNullOrEmpty(s.StreamName))?.Resource;
                    long size = folderEntry || data is null ? 0 : (long)data.UncompressedSize;
                    // Pieces of a solid ESD block share one compressed size, so only plain resources say what a file takes.
                    long packed = data is { Packed: false, IsCompressed: true } ? (long)data.CompressedSize : size;
                    found.Add(new ArchiveItem(prefix + clean, folderEntry, size, packed, d.LastWriteTime.ToLocalTime())
                        { Key = Key(index, d.FullPath) });
                    return 0;
                });
            }
            catch (WimLibException ex) { throw new ArchiveException(WimProblem(FilePath, ex), ex); }
            ct.ThrowIfCancellationRequested();
            lock (_gate)
            {
                if (!_unread.Remove(folder)) return false;
                Items = ArchiveTree.Complete(Items.Concat(found));
            }
            return true;
        }

        private static string WimRoot => Path.DirectorySeparatorChar.ToString();

        /// <summary>An entry's key: the edition number, a bar, then the path inside that edition as wimlib writes it.</summary>
        private static string Key(int index, string wimPath) => $"{index}|{wimPath}";

        private static (int Index, string Path) FromKey(string key)
        {
            int bar = key.IndexOf('|');
            return (int.Parse(key[..bar], System.Globalization.CultureInfo.InvariantCulture), key[(bar + 1)..]);
        }

        /// <summary>
        /// wimlib extracts whole files to a folder (it has no stream for one file), so the wanted files go in batches to a hidden
        /// folder beside the targets (same drive, nothing doubled on C:), are handed over and deleted, and the folder goes at the end.
        /// </summary>
        protected override void WriteOut(Dictionary<string, string> wanted, Action<string, string, Action<Stream>> each, CancellationToken ct)
        {
            if (wanted.Count == 0) return;
            var near = wanted.Values.Select(Path.GetDirectoryName).Where(d => d is not null).OrderBy(d => d!.Length).First()!;
            var temp = Path.Combine(near, ".kodiak-wim-" + Guid.NewGuid().ToString("N")[..8]);
            var sizes = Items.Where(i => !i.IsFolder).GroupBy(i => i.Key).ToDictionary(g => g.Key, g => g.First().Size);
            try
            {
                Directory.CreateDirectory(temp);
                try { File.SetAttributes(temp, File.GetAttributes(temp) | FileAttributes.Hidden); } catch (IOException) { }
                _wim.RegisterCallback((msg, _, _) => ct.IsCancellationRequested ? CallbackStatus.Abort : CallbackStatus.Continue);
                foreach (var edition in wanted.GroupBy(w => FromKey(w.Key).Index))
                {
                    var batch = new List<KeyValuePair<string, string>>();
                    long bytes = 0;
                    foreach (var w in edition)
                    {
                        batch.Add(w);
                        bytes += sizes.GetValueOrDefault(w.Key);
                        if (batch.Count >= 2000 || bytes >= 1L << 30) { Batch(edition.Key, batch); batch.Clear(); bytes = 0; }
                    }
                    if (batch.Count > 0) Batch(edition.Key, batch);
                }
            }
            catch (WimLibException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
            catch (WimLibException ex) { throw new ArchiveException(WimProblem(FilePath, ex), ex); }
            finally
            {
                _wim.RegisterCallback(null!);
                try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }

            void Batch(int index, List<KeyValuePair<string, string>> batch)
            {
                ct.ThrowIfCancellationRequested();
                var paths = batch.Select(b => FromKey(b.Key).Path).Distinct(StringComparer.Ordinal).ToList();
                _wim.ExtractPaths(index, temp, paths, ExtractFlags.NoAcls | ExtractFlags.NoRpFix | ExtractFlags.ReplaceInvalidFileNames);
                foreach (var (key, target) in batch)
                {
                    var rel = FromKey(key).Path.TrimStart('/', '\\').Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
                    var file = Path.Combine(temp, rel);
                    if (!File.Exists(file)) continue;
                    each(key, target, output => { using var s = File.OpenRead(file); s.CopyTo(output, 1 << 16); });
                    try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            }
        }

        public override void Dispose() => _wim.Dispose();
    }

    /// <summary>wimlib's reason in plain words, with the encrypted-ESD case (Windows Update's own 2015-16 files) named.</summary>
    internal static string WimProblem(string path, WimLibException ex)
    {
        var name = Path.GetFileName(path);
        var why = ex.Message ?? "";
        if (why.Contains("encrypt", StringComparison.OrdinalIgnoreCase))
            return $"'{name}' is an encrypted ESD from Windows Update, which only Windows Setup itself can read.";
        if (why.Contains("split", StringComparison.OrdinalIgnoreCase) || why.Contains("part", StringComparison.OrdinalIgnoreCase))
            return $"'{name}' is one piece of a split image and the other pieces couldn't be read. ({why})";
        return $"'{name}' looks damaged or unfinished, so part of it can't be read. ({why})";
    }
}

/// <summary>Loads wimlib once from the copy bundled with Kodiak Cleaner (never one from elsewhere on the PC).</summary>
public static class WimLibrary
{
    private static readonly object Gate = new();
    private static bool _loaded;

    public static void Ensure()
    {
        lock (Gate)
        {
            if (_loaded) return;
            var path = Find() ?? throw new ArchiveException("Kodiak Cleaner's Windows image reader (wimlib) is missing from this copy, so .wim, .esd and .swm files can't be opened.");
            try { Wim.GlobalInit(path, InitFlags.None); }
            catch (InvalidOperationException) { } // already set up by an earlier call in this process
            catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
            {
                throw new ArchiveException($"Kodiak Cleaner's Windows image reader (wimlib) couldn't start: {ex.Message}", ex);
            }
            _loaded = true;
        }
    }

    private static string? Find()
    {
        bool windows = OperatingSystem.IsWindows();
        var file = windows ? "libwim-15.dll" : OperatingSystem.IsMacOS() ? "libwim.dylib" : "libwim.so";
        var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        var os = windows ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        var baseDir = AppContext.BaseDirectory;
        foreach (var candidate in new[] { Path.Combine(baseDir, file), Path.Combine(baseDir, "runtimes", $"{os}-{arch}", "native", file) })
            if (File.Exists(candidate)) return candidate;
        // A single-file build unpacks its native libraries to a folder of its own: let .NET find it, then ask Windows where it is.
        if (windows && System.Runtime.InteropServices.NativeLibrary.TryLoad(file, typeof(WimLibrary).Assembly, null, out var handle))
        {
            var buffer = new char[1024];
            int n = GetModuleFileNameW(handle, buffer, buffer.Length);
            if (n > 0 && n < buffer.Length) return new string(buffer, 0, n);
        }
        return null;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern int GetModuleFileNameW(IntPtr module, char[] name, int size);
}

/// <summary>The pieces of a split Windows image (install.swm, install2.swm, …), found beside the one that was opened.</summary>
public static class WimParts
{
    public sealed record PartSet(string First, IReadOnlyList<string> Others);

    /// <summary>The header facts that tie the pieces together: the set's GUID, this piece's number and how many there are.</summary>
    public sealed record Header(Guid Guid, int Part, int TotalParts, int Images);

    public static Header? ReadHeader(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var h = new byte[48];
            if (fs.Read(h, 0, h.Length) < h.Length || !h.AsSpan(0, 8).SequenceEqual("MSWIM\0\0\0"u8)) return null;
            return new Header(new Guid(h.AsSpan(24, 16)), BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(40)),
                BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(42)), (int)BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(44)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// For a piece of a split set, piece 1 (which wimlib must open) and every other piece, matched by the set's GUID in each
    /// header among the .swm files in the same folder; any piece can be the one picked. A plain WIM or ESD is its own set.
    /// Throws, naming the missing pieces, when the set isn't all there.
    /// </summary>
    public static PartSet Find(string path)
    {
        var head = ReadHeader(path);
        if (head is null || head.TotalParts <= 1) return new PartSet(path, Array.Empty<string>());
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var byPart = new Dictionary<int, string>();
        foreach (var f in Directory.EnumerateFiles(folder, "*.swm").Append(path))
        {
            if (ReadHeader(f) is not { } h || h.Guid != head.Guid || h.TotalParts != head.TotalParts) continue;
            byPart.TryAdd(h.Part, f);
        }
        var missing = Enumerable.Range(1, head.TotalParts).Where(p => !byPart.ContainsKey(p)).ToList();
        if (missing.Count > 0)
            throw new ArchiveException($"'{Path.GetFileName(path)}' is piece {head.Part} of a Windows image split into {head.TotalParts} pieces, and "
                + (missing.Count == 1 ? $"piece {missing[0]} isn't" : $"pieces {string.Join(", ", missing)} aren't")
                + " in the same folder. Put every piece (install.swm, install2.swm, …) together and open it again.");
        return new PartSet(byPart[1], byPart.Where(p => p.Key != 1).OrderBy(p => p.Key).Select(p => p.Value).ToList());
    }

    /// <summary>"1 - Windows 11 Home": the number first, so editions keep their order and two with one name stay apart.</summary>
    public static string EditionFolder(int index, string? name)
    {
        var clean = ArchiveTree.CleanPath((name ?? "").Replace('/', ' ').Replace('\\', ' '));
        return clean is null ? $"Edition {index}" : $"{index} - {clean}";
    }

    /// <summary>The DISM /SWMFile pattern for a set ("…\install*.swm" from "…\install.swm").</summary>
    public static string DismPattern(string firstPiece) =>
        Path.Combine(Path.GetDirectoryName(firstPiece) ?? "", Path.GetFileNameWithoutExtension(firstPiece) + "*.swm");
}
