using System.IO.Compression;
using System.Text.RegularExpressions;

namespace KodiakCleaner.Core.Updates;

/// <summary>
/// Puts a downloaded, verified Portable ZIP in place of the running portable copy (Ted, 2026-11-28). Runs as Kodiak Cleaner
/// closes: Windows lets a running exe be renamed but not overwritten, so each file being replaced is first renamed to
/// <c>name.kodiak-old</c> and the new one moved in beside it, all on the same drive (from a staging folder inside the
/// portable folder). If any step fails, everything done so far is put back, so the folder is never left half updated.
/// The next start deletes the .kodiak-old files (<see cref="CleanUp"/>).
/// <para>Only what a Portable ZIP holds is ever written: files at its top level and in Docs\. KodiakCleaner.ini and the
/// Backups, Logs and Reports folders are never touched, so settings and history stay.</para>
/// </summary>
public static class PortableUpdate
{
    public const string ExeName = "KodiakCleaner.exe";
    public const string SettingsName = "KodiakCleaner.ini";
    public const string OldSuffix = ".kodiak-old";
    public const string StagingName = ".kodiak-update";
    private const string DocsFolder = "Docs";

    /// <summary>The version-named file at the ZIP's top level (0.9.13.txt, 0.9.13.1.txt); an older one is removed by an update.</summary>
    public static bool IsVersionFile(string name) => Regex.IsMatch(name, @"^\d+\.\d+\.\d+(\.\d+)?\.txt$");

    /// <summary>
    /// The ZIP entries an update writes, as paths relative to the portable folder (with \ on Windows). Only top-level files and
    /// files directly in Docs\; anything else (other folders, "..", drive letters, KodiakCleaner.ini) is left out.
    /// Throws <see cref="InvalidDataException"/> when the ZIP has no KodiakCleaner.exe at its top level.
    /// </summary>
    public static IReadOnlyList<(ZipArchiveEntry Entry, string Relative)> Plan(ZipArchive zip)
    {
        var list = new List<(ZipArchiveEntry, string)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in zip.Entries)
        {
            var parts = e.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) continue; // a folder entry
            if (parts.Length > 2 || (parts.Length == 2 && !parts[0].Equals(DocsFolder, StringComparison.OrdinalIgnoreCase))) continue;
            if (parts.Any(p => !IsPlainName(p))) continue;
            if (parts.Length == 1 && parts[0].Equals(SettingsName, StringComparison.OrdinalIgnoreCase)) continue;
            var rel = Path.Combine(parts);
            if (seen.Add(rel)) list.Add((e, rel));
        }
        if (!list.Any(x => x.Item2.Equals(ExeName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"The update has no {ExeName}, so nothing was changed.");
        return list;
    }

    private static bool IsPlainName(string p) =>
        p != "." && p != ".." && p.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && p.IndexOfAny([':', '\\', '/', '*', '?', '"', '<', '>', '|']) < 0
        && !p.EndsWith(OldSuffix, StringComparison.OrdinalIgnoreCase) && p.Trim().Length == p.Length && !p.EndsWith('.');

    /// <summary>Whether files can be created and renamed in the portable folder (false on a read-only drive or a locked-down folder).</summary>
    public static bool CanWrite(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, StagingName + "-" + Path.GetRandomFileName());
            File.WriteAllBytes(probe, []);
            var moved = probe + "-moved";
            File.Move(probe, moved);
            File.Delete(moved);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Replaces the portable copy in <paramref name="folder"/> with the files in <paramref name="zipPath"/> (already checked
    /// against its SHA-256 by the caller). Returns the relative paths written. On any failure the folder is put back as it
    /// was and the error is thrown.
    /// </summary>
    public static IReadOnlyList<string> Apply(string zipPath, string folder)
    {
        var staging = Path.Combine(folder, StagingName);
        DeleteFolder(staging);
        Directory.CreateDirectory(staging);
        var done = new List<(string Target, string? Old, bool Placed)>();
        try
        {
            List<string> written;
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var plan = Plan(zip);
                foreach (var (entry, rel) in plan)
                {
                    var staged = Path.Combine(staging, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
                    entry.ExtractToFile(staged, overwrite: true);
                }
                written = plan.Select(p => p.Relative).ToList();
            }

            foreach (var rel in written)
            {
                var target = Path.Combine(folder, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string? old = null;
                if (File.Exists(target))
                {
                    old = FreeOldName(target);
                    File.Move(target, old);
                }
                done.Add((target, old, false));
                File.Move(Path.Combine(staging, rel), target);
                done[^1] = (target, old, true);
            }

            // An older version-named file at the top level goes too, so only the new one is left.
            var names = new HashSet<string>(written, StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.GetFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (!IsVersionFile(name) || names.Contains(name)) continue;
                var old = FreeOldName(file);
                File.Move(file, old);
                done.Add((file, old, false));
            }
            DeleteFolder(staging);
            return written;
        }
        catch
        {
            for (int i = done.Count - 1; i >= 0; i--)
            {
                var (target, old, placed) = done[i];
                try
                {
                    if (placed && File.Exists(target)) File.Delete(target);
                    if (old is not null && File.Exists(old)) File.Move(old, target);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            DeleteFolder(staging);
            throw;
        }
    }

    /// <summary>A free name.kodiak-old for <paramref name="target"/>: a leftover one is deleted first, or (still locked) a numbered name is used.</summary>
    private static string FreeOldName(string target)
    {
        var old = target + OldSuffix;
        if (!File.Exists(old)) return old;
        try { File.Delete(old); return old; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        for (int n = 2; ; n++)
        {
            var next = $"{target}.{n}{OldSuffix}";
            if (!File.Exists(next)) return next;
        }
    }

    /// <summary>
    /// Deletes what an update left behind: the replaced files (*.kodiak-old at the top level and in Docs\) and the staging
    /// folder. A file still in use (the copy that just closed) is left for next time. Returns how many files are still there.
    /// </summary>
    public static int CleanUp(string folder)
    {
        int left = 0;
        foreach (var dir in new[] { folder, Path.Combine(folder, DocsFolder) })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.GetFiles(dir, "*" + OldSuffix))
            {
                try { File.Delete(file); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { left++; }
            }
        }
        DeleteFolder(Path.Combine(folder, StagingName));
        return left;
    }

    private static void DeleteFolder(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
