using System.Security.Cryptography;

namespace KodiakCleaner.Core.Tools;

/// <summary>How many times a shredded file is written over before it's deleted.</summary>
public enum ShredLevel
{
    /// <summary>One pass of random data: enough for any modern drive (NIST SP 800-88 Clear).</summary>
    OnePass,
    /// <summary>DoD 5220.22-M: zeros, ones, random.</summary>
    Dod3,
    /// <summary>DoD 5220.22-M ECE: seven passes.</summary>
    Dod7,
}

/// <summary>What happened to one shredded file.</summary>
/// <param name="Note">Shredded, but worth knowing: the file was compressed or encrypted by Windows, so older pieces may remain.</param>
public sealed record ShredResult(string Path, bool Done, string? Problem, long Bytes, string? Note = null);

/// <summary>
/// File Shredder (Ted, 2026-12-15): writes over a file's contents, renames it to random letters, empties it and then deletes it, so
/// undelete programs (and Kodiak Cleaner's own Deleted File Recovery) find nothing. Folders are shredded file by file, then removed.
/// Windows, program and profile folders are refused outright. Flash drives (SSD, NVMe, USB sticks) move writes around to spread wear,
/// so an old copy can survive in a spare cell; <see cref="FlashNote"/> says so and points to Drive Wiper for a whole drive.
/// </summary>
public static class FileShredder
{
    /// <summary>The right-click menu's argument: KodiakCleaner.exe --shred="C:\path".</summary>
    public const string Arg = "--shred=";

    public const string FlashNote =
        "On an SSD or flash drive the drive itself may keep an old copy in a spare cell that no program can reach. For a drive you're giving away, use Drive Wiper, which runs the drive's built-in secure erase.";

    public static IReadOnlyList<WipePass> Passes(ShredLevel level) => level switch
    {
        ShredLevel.Dod3 => WipeMethods.Passes(WipeMethod.Dod3),
        ShredLevel.Dod7 => WipeMethods.Passes(WipeMethod.Dod7),
        _ => [new WipePass(null)],
    };

    public static string LevelName(ShredLevel level) => level switch
    {
        ShredLevel.Dod3 => "3 Passes (DoD 5220.22-M)",
        ShredLevel.Dod7 => "7 Passes (DoD 5220.22-M ECE)",
        _ => "1 Pass of Random Data (Recommended)",
    };

    /// <summary>The paths from a --shred= argument (one path, quotes allowed).</summary>
    public static string? ParseArg(string arg)
    {
        if (!arg.StartsWith(Arg, StringComparison.OrdinalIgnoreCase)) return null;
        var path = arg[Arg.Length..].Trim().Trim('"');
        return path.Length > 0 && Path.IsPathFullyQualified(path) ? path : null;
    }

    /// <summary>
    /// Why a file or folder can't be shredded, or null when it can. Drive roots, Windows, the program folders, the profile folders
    /// themselves (Documents, Desktop...) and anything Kodiak Cleaner runs from are refused; the files inside the profile folders are fine.
    /// </summary>
    public static string? Refusal(string path, IEnumerable<string>? keepFolders = null, string? appFolder = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.Contains('%'))
            return "That isn't a full path.";
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var root = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? "");
        if (full.Equals(root, StringComparison.OrdinalIgnoreCase)) return "A whole drive can't be shredded here. Use Drive Wiper.";
        // A folder that is a link or junction: shredding "through" it would write over the folder it points to (audit 2026-12-24).
        if (IsLinkedFolder(full)) return "That folder is a link to another folder. Shred the real folder instead.";
        foreach (var system in SystemFolders())
            if (Same(full, system) || Util.PathSafety.IsInside(full, system))
                return "Windows and program files can't be shredded.";
        if (appFolder is not null && (Same(full, appFolder) || Util.PathSafety.IsInside(appFolder, full) || Util.PathSafety.IsInside(full, appFolder)))
            return "Kodiak Cleaner's own files can't be shredded.";
        foreach (var keep in (keepFolders ?? KeepFolders()).Where(k => !string.IsNullOrEmpty(k)))
            if (Same(full, keep) || Util.PathSafety.IsInside(keep, full))
                return $"{Path.GetFileName(Path.TrimEndingDirectorySeparator(keep))} itself can't be shredded, only the files inside it.";
        return null;
    }

    private static bool IsLinkedFolder(string path)
    {
        try { return Directory.Exists(path) && new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool Same(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> SystemFolders()
    {
        if (!OperatingSystem.IsWindows()) yield break;
        foreach (var f in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var p = Environment.GetFolderPath(f);
            if (!string.IsNullOrEmpty(p)) yield return p;
        }
    }

    /// <summary>Folders that must stay, though their files can go: the profile and its well-known folders.</summary>
    public static IEnumerable<string> KeepFolders() => new[]
    {
        Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments,
        Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
        Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.CommonApplicationData,
    }.Select(Environment.GetFolderPath).Append(Downloads()).Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase);

    private static string Downloads()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return string.IsNullOrEmpty(home) ? "" : Path.Combine(home, "Downloads");
    }

    /// <summary>Every file under a path (the path itself for a file). Links and junctions are never followed into.</summary>
    public static List<string> FilesIn(string path)
    {
        if (File.Exists(path)) return [path];
        var list = new List<string>();
        if (!Directory.Exists(path) || IsLinkedFolder(path)) return list; // never walk into a linked folder picked directly
        var pending = new Stack<string>();
        pending.Push(path);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            try
            {
                foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                {
                    if (e.Attributes.HasFlag(FileAttributes.ReparsePoint)) { if (e is FileInfo) list.Add(e.FullName); continue; } // the link, not its target
                    if (e is DirectoryInfo d) pending.Push(d.FullName);
                    else list.Add(e.FullName);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }

    /// <summary>The total size of the files, for the progress bar.</summary>
    public static long SizeOf(IEnumerable<string> files) => files.Sum(f => { try { return new FileInfo(f).Length; } catch (IOException) { return 0L; } });

    /// <summary>
    /// Writes over the file with each pass (flushed to the drive), renames it to random letters, cuts it to nothing and deletes it.
    /// A link is only deleted, never written through. <paramref name="written"/> gets the bytes written since its last call.
    /// </summary>
    public static ShredResult ShredFile(string path, IReadOnlyList<WipePass> passes, Action<long>? written = null, CancellationToken ct = default)
    {
        long size = 0;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return new(path, false, "It's no longer there.", 0);
            if (info.Attributes.HasFlag(FileAttributes.ReadOnly)) info.Attributes &= ~FileAttributes.ReadOnly;
            // A OneDrive file kept online only would be downloaded just to be written over, and its cloud copy would stay (audit 2026-12-15).
            if (IsOnlineOnly(info.Attributes))
                return new(path, false, "It's kept online only (OneDrive). Open it once so it downloads, then shred it.", 0);
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                info.Delete();
                return new(path, true, null, 0);
            }
            size = info.Length;
            // NTFS-compressed, encrypted or sparse files may keep older pieces elsewhere on the drive: say so (audit 2026-12-15).
            string? note = (info.Attributes & (FileAttributes.Compressed | FileAttributes.Encrypted | FileAttributes.SparseFile)) != 0 ? PackedNote : null;
            // Extra data Windows keeps with a file (alternate data streams, like the "downloaded from the internet" mark) goes first.
            foreach (var stream in OtherStreams(path))
                Overwrite(path + ":" + stream, passes, written, ct);
            Overwrite(path, passes, written, ct);
            var renamed = path;
            for (int i = 0; i < 3; i++) renamed = RenameRandomly(renamed);
            var old = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            try { File.SetCreationTimeUtc(renamed, old); File.SetLastWriteTimeUtc(renamed, old); File.SetLastAccessTimeUtc(renamed, old); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            File.Delete(renamed);
            return new(path, true, null, size, note);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new(path, false, Problem(e), size);
        }
    }

    public const string PackedNote =
        "Windows stored this file compressed or encrypted, so older pieces of it may still be on the drive. Drive Wiper's Wipe Free Space clears them.";

    /// <summary>OneDrive (and other cloud) placeholders: the contents aren't on this PC.</summary>
    public static bool IsOnlineOnly(FileAttributes a) =>
        (a & FileAttributes.Offline) != 0 || ((int)a & (RecallOnOpen | RecallOnDataAccess)) != 0;

    private const int RecallOnOpen = 0x40000, RecallOnDataAccess = 0x400000;

    /// <summary>Writes over one stream of a file with every pass, then cuts it to nothing.</summary>
    private static void Overwrite(string streamPath, IReadOnlyList<WipePass> passes, Action<long>? written, CancellationToken ct)
    {
        using var fs = new FileStream(streamPath, FileMode.Open, FileAccess.Write, FileShare.None, 1, FileOptions.WriteThrough);
        long size = fs.Length;
        var buffer = new byte[(int)Math.Min(Math.Max(size, 1), 1024 * 1024)];
        foreach (var pass in passes)
        {
            fs.Position = 0;
            if (!pass.IsRandom) Array.Fill(buffer, pass.Fill!.Value);
            for (long left = size; left > 0;)
            {
                ct.ThrowIfCancellationRequested();
                int n = (int)Math.Min(buffer.Length, left);
                if (pass.IsRandom) RandomNumberGenerator.Fill(buffer.AsSpan(0, n));
                fs.Write(buffer, 0, n);
                left -= n;
                written?.Invoke(n);
            }
            fs.Flush(true);
        }
        fs.SetLength(0);
        fs.Flush(true);
    }

    /// <summary>A file's named streams as "Zone.Identifier:$DATA" (Windows only; empty elsewhere or when they can't be read).</summary>
    public static List<string> OtherStreams(string path)
    {
        var list = new List<string>();
        if (!OperatingSystem.IsWindows()) return list;
        var data = new Win32StreamData();
        using var find = FindFirstStream(path, 0, ref data, 0);
        if (find.IsInvalid) return list;
        do
        {
            var name = data.StreamName.TrimStart(':');
            if (name.Length > 0 && !name.Equals("$DATA", StringComparison.OrdinalIgnoreCase) && name.EndsWith(":$DATA", StringComparison.OrdinalIgnoreCase))
                list.Add(name);
        } while (FindNextStream(find, ref data));
        return list;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private struct Win32StreamData
    {
        public long StreamSize;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 296)]
        public string StreamName;
    }

    private sealed class FindHandle() : Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid(true)
    {
        protected override bool ReleaseHandle() => FindClose(handle);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true, EntryPoint = "FindFirstStreamW")]
    private static extern FindHandle FindFirstStream(string fileName, int infoLevel, ref Win32StreamData data, int flags);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true, EntryPoint = "FindNextStreamW")]
    private static extern bool FindNextStream(FindHandle find, ref Win32StreamData data);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FindClose(IntPtr find);

    private static string Problem(Exception e) => e switch
    {
        UnauthorizedAccessException => "Windows didn't allow it (the file may need administrator rights).",
        IOException io when io.HResult == unchecked((int)0x80070020) => "Another program has it open. Close that program and try again.",
        _ => e.Message,
    };

    private static string RenameRandomly(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        for (int tries = 0; tries < 5; tries++)
        {
            var name = RandomName(Math.Max(8, Path.GetFileName(path).Length));
            var target = Path.Combine(dir, name);
            if (File.Exists(target) || Directory.Exists(target)) continue;
            try { File.Move(path, target); return target; }
            catch (IOException) { }
        }
        return path;
    }

    /// <summary>Random letters, so the old name isn't left in the folder's index.</summary>
    public static string RandomName(int length)
    {
        const string letters = "abcdefghijklmnopqrstuvwxyz0123456789";
        length = Math.Clamp(length, 8, 64);
        return new string(Enumerable.Range(0, length).Select(_ => letters[RandomNumberGenerator.GetInt32(letters.Length)]).ToArray());
    }

    /// <summary>
    /// After its files are shredded, removes a folder and the folders inside it (deepest first, each renamed first so the names go too).
    /// Folders that still hold something are left.
    /// </summary>
    public static int RemoveFolders(string folder)
    {
        if (!Directory.Exists(folder)) return 0;
        int removed = 0;
        var dirs = new List<string>();
        try { dirs.AddRange(Directory.EnumerateDirectories(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true })); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        dirs.Add(folder);
        foreach (var d in dirs.OrderByDescending(d => d.Length))
        {
            try
            {
                if (Directory.EnumerateFileSystemEntries(d).Any()) continue;
                var target = Path.Combine(Path.GetDirectoryName(d)!, RandomName(12));
                try { Directory.Move(d, target); } catch (IOException) { target = d; }
                Directory.Delete(target);
                removed++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return removed;
    }

    /// <summary>
    /// The saved report's lines (Ted, 2026-12-16: File Shredder saves a report like the other tools). Only counts, the level and the
    /// files that couldn't be shredded are named: listing every shredded name would leave behind the very trace shredding removes.
    /// </summary>
    public static IReadOnlyList<string> ReportLines(string level, IReadOnlyCollection<ShredResult> results, bool stopped)
    {
        var lines = new List<string>
        {
            "Result: " + (stopped ? "Stopped. " : "") + Summary(results),
            "Passes: " + level,
            "Names of shredded files aren't saved, so this report leaves no trace of them.",
        };
        var failed = results.Where(r => !r.Done).ToList();
        if (failed.Count > 0)
        {
            lines.Add("");
            lines.Add($"Couldn't Be Shredded ({failed.Count:N0}):");
            lines.AddRange(failed.Select(r => $"  {r.Path}: {r.Problem}"));
        }
        return lines;
    }

    /// <summary>One line for the result: "Shredded 12 files (340 MB)." plus any that couldn't be.</summary>
    public static string Summary(IReadOnlyCollection<ShredResult> results)
    {
        int done = results.Count(r => r.Done), failed = results.Count - done;
        var bytes = results.Where(r => r.Done).Sum(r => r.Bytes);
        var text = done == 0 ? "Nothing was shredded." : $"Shredded {done:N0} file{(done == 1 ? "" : "s")} ({Util.ByteSize.Format(bytes)}).";
        int packed = results.Count(r => r.Done && r.Note is not null);
        if (packed > 0) text += $" {packed:N0} {(packed == 1 ? "was" : "were")} stored compressed or encrypted by Windows: run Drive Wiper's Wipe Free Space to clear any older pieces.";
        return failed == 0 ? text : text + $" {failed:N0} couldn't be shredded; see the list.";
    }
}
