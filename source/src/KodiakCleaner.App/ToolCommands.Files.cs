using System.IO;
using System.IO.Enumeration;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>Tool commands for files and folders: Disk Analyzer, Large Files, Empty Folders, Duplicate Finder, Hash Checker, Mass Rename, Archives.</summary>
public static partial class Cli
{
    // ---------- Disk Analyzer ----------

    private static int DiskAnalyzerReport(ToolArgs t)
    {
        var top = t.Int("top", 20, 1, 1000);
        if (top is null) return Fail(BadArgs, "/top: takes a number from 1 to 1000.");
        var where = t.Words.Count > 0 ? FullPath(string.Join(" ", t.Words)) : Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        if (!Directory.Exists(where)) return Fail(BadArgs, $"'{where}' isn't a folder or drive.");
        BeginRun("Disk Analyzer " + where, t.Has, t.Value, t.Silent);
        var progress = new DiskScanProgress();
        using var ticker = new Timer(_ => _run?.Step(0, 0, $"Reading {progress.Files:N0} files, {ByteSize.Format(progress.Bytes)}"), null, 1000, 1000);
        var scan = DiskAnalyzer.Scan(new[] { (where, where) }, top.Value, progress, RunToken);
        var root = scan.Root.Children.Count == 1 && scan.Root.IsGroup ? scan.Root.Children[0] : scan.Root;
        Output.Line($"{where}: {ByteSize.Format(root.Bytes)} in {root.Files:N0} files and {root.Folders:N0} folders (read in {scan.Took.TotalSeconds:0.#} s).");
        if (root.Skipped > 0) Output.Line($"{root.Skipped:N0} folders couldn't be read" + (Elevation.IsAdministrator ? "." : " (run as administrator to read them)."));
        Output.Line("");
        // The biggest folders at any depth, without listing a folder and the one folder inside it that holds nearly all of it.
        var folders = new List<DiskNode>();
        void Walk(DiskNode n) { foreach (var c in n.Children) { folders.Add(c); Walk(c); } }
        Walk(root);
        var biggest = folders.OrderByDescending(f => f.Bytes).Take(top.Value).ToList();
        if (t.Json)
        {
            Output.Line(CliTable.Json(new[] { "Kind", "Path", "Size", "Bytes" },
                biggest.Select(f => (IReadOnlyList<string>)Row("Folder", f.Path, ByteSize.Format(f.Bytes), f.Bytes.ToString()))
                    .Concat(scan.LargestFiles.Take(top.Value).Select(f => (IReadOnlyList<string>)Row("File", f.Path, ByteSize.Format(f.Bytes), f.Bytes.ToString())))
                    .Concat(FileKinds.All.Select(k => (IReadOnlyList<string>)Row("Kind of File", k.ToString(), ByteSize.Format(root.KindBytes[(int)k]), root.KindBytes[(int)k].ToString())))
                    .ToList()));
            return Ok;
        }
        Output.Line("Biggest folders:");
        Output.Line(CliTable.Text(new[] { "Size", "Folder" }, biggest.Select(f => (IReadOnlyList<string>)Row(ByteSize.Format(f.Bytes), f.Path)).ToList()));
        Output.Line("");
        Output.Line("Biggest files:");
        Output.Line(CliTable.Text(new[] { "Size", "File" }, scan.LargestFiles.Take(top.Value).Select(f => (IReadOnlyList<string>)Row(ByteSize.Format(f.Bytes), f.Path)).ToList()));
        Output.Line("");
        Output.Line("Space by kind of file:");
        Output.Line(CliTable.Text(new[] { "Size", "Kind" }, FileKinds.All.OrderByDescending(k => root.KindBytes[(int)k])
            .Select(k => (IReadOnlyList<string>)Row(ByteSize.Format(root.KindBytes[(int)k]), k.ToString())).ToList()));
        return Ok;
    }

    // ---------- Large Files ----------

    private static int LargeFiles(ToolArgs t)
    {
        var top = t.Int("top", 100, 1, 100000);
        if (top is null) return Fail(BadArgs, "/top: takes a number.");
        var min = t.Value("min") is { } m ? ByteSize.Parse(m) : 100L << 20;
        if (min is null) return Fail(BadArgs, $"'{t.Value("min")}' isn't a size. Try /min:500MB or /min:1GB.");
        var where = t.Words.Count > 0 ? FullPath(string.Join(" ", t.Words)) : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!Directory.Exists(where)) return Fail(BadArgs, $"'{where}' isn't a folder or drive.");
        if (LargeFileFinder.IsProtected(where, LargeFilesViewModel.ProtectedFolders()))
            return Fail(BadArgs, "Windows and program folders aren't searched: their big files belong to Windows and programs.");
        var list = LargeFileFinder.Find(where, min.Value, top.Value, LargeFilesViewModel.ProtectedFolders(), RunToken);
        ActivityLog.Write("Large Files", $"Command line: {list.Count} files of {ByteSize.Format(min.Value)} or more in {where}");
        return Table(t, new[] { "Size", "Modified", "File" },
            list.Select(f => Row(ByteSize.Format(f.Size), f.Modified.ToString("d"), f.Path)),
            $"No files of {ByteSize.Format(min.Value)} or more in {where}.",
            $"{list.Count:N0} files, {ByteSize.Format(list.Sum(f => f.Size))} in all.");
    }

    // ---------- Empty Folders ----------

    private static int EmptyFolders(ToolArgs t)
    {
        if (t.Words.Count == 0) return Fail(BadArgs, "Name a folder or drive: /emptyfolders FOLDER.");
        var roots = t.Words.Select(FullPath).ToList();
        var guarded = EmptyFoldersViewModel.ProtectedFolders().ToList();
        var kept = EmptyFoldersViewModel.KeptFolders().ToList();
        foreach (var r in roots)
        {
            if (!Directory.Exists(r)) return Fail(BadArgs, $"'{r}' isn't a folder or drive.");
            if (EmptyFolderFinder.WhyNotAllowed(r, guarded, allowDrive: true) is { } why) return Fail(BadArgs, $"{r}: {why}");
        }
        var recycle = t.Has("recycle");
        if (recycle) BeginRun("Empty Folders", t.Has, t.Value, t.Silent);
        var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in roots)
        {
            if (roots.Any(o => o != r && PathSafety.IsInside(r, o))) continue;
            foreach (var p in EmptyFolderFinder.Find(r, guarded, kept, RunToken)) found.Add(p);
        }
        if (!recycle)
            return Table(t, new[] { "Empty Folder" }, found.Select(p => Row(p)), "No empty folders found.",
                $"{found.Count:N0} empty folders. Add /recycle to send them to the Recycle Bin.");
        int moved = 0, skipped = 0, n = 0;
        foreach (var p in found.Reverse())
        {
            if (Stopping) break;
            Step(n++, found.Count, p);
            if (!EmptyFolderFinder.IsStillEmpty(p, guarded, kept)) { skipped++; continue; }
            if (Recycle(p, folder: true) is { } why) { Problem($"{p}: {why}"); continue; }
            moved++;
        }
        ActivityLog.Write("Empty Folders", $"Command line: moved {moved} empty folder(s) to the Recycle Bin" + (skipped > 0 ? $", {skipped} weren't empty any more" : ""));
        Output.Line($"Moved {moved:N0} empty folders to the Recycle Bin." + (skipped > 0 ? $" {skipped:N0} weren't empty any more and stayed." : ""));
        Finished("Empty Folders");
        return ProblemList.Count > 0 ? Partly : Ok;
    }

    // ---------- Duplicate Finder ----------

    private static int Duplicates(ToolArgs t)
    {
        if (t.Words.Count == 0) return Fail(BadArgs, "Name a folder or drive: /duplicates FOLDER.");
        var folders = t.Words.Select(FullPath).ToList();
        foreach (var f in folders) if (!Directory.Exists(f)) return Fail(BadArgs, $"'{f}' isn't a folder or drive.");
        var min = t.Value("min") is { } m ? ByteSize.Parse(m) : 1;
        if (min is null) return Fail(BadArgs, $"'{t.Value("min")}' isn't a size. Try /min:100KB.");
        BeginRun("Duplicate Finder", t.Has, t.Value, t.Silent);
        var options = new DuplicateSearchOptions
        {
            Folders = folders,
            MinSize = Math.Max(1, min.Value),
            MatchName = t.Has("samename"),
            IncludeHidden = t.Has("hidden"),
            Protected = DuplicatesViewModel.ProtectedFolders().ToList(),
        };
        var progress = new Reporter<DuplicateProgress>(p => _run?.Step(p.Done, p.Total, p.Stage == "Comparing" ? "Comparing contents" : $"Scanning: {p.FilesScanned:N0} files"));
        var results = DuplicateFinder.Search(options, progress, RunToken);
        var sets = results.Identical.OrderByDescending(g => g.WastedBytes).ToList();
        if (!t.Has("recycle"))
        {
            var rows = new List<IReadOnlyList<string>>();
            int set = 0;
            foreach (var g in sets)
            {
                set++;
                var keep = DuplicateFinder.SuggestKeep(g.Files);
                rows.AddRange(g.Files.OrderBy(f => f != keep).Select(f => (IReadOnlyList<string>)Row(set.ToString(), ByteSize.Format(g.Size), f == keep ? "Keep" : "Copy", f.Path)));
            }
            return Table(t, new[] { "Set", "Size", "Suggested", "File" }, rows, $"No duplicates among {results.FilesScanned:N0} files.",
                $"{sets.Count:N0} sets; removing the copies would free {ByteSize.Format(sets.Sum(g => g.WastedBytes))}. Add /recycle to send every copy marked Copy to the Recycle Bin.");
        }
        int moved = 0, done = 0, total = sets.Sum(g => g.Files.Count - 1);
        long freed = 0;
        foreach (var g in sets)
        {
            var keep = DuplicateFinder.SuggestKeep(g.Files);
            if (!File.Exists(keep.Path)) { Problem($"{keep.Path} is gone, so its set was left alone"); continue; }
            foreach (var f in g.Files.Where(f => f != keep))
            {
                if (Stopping) break;
                Step(done++, total, f.Path);
                // The copy must still be the same size as the one kept (nothing saved into it since the search).
                if (!File.Exists(f.Path) || new FileInfo(f.Path).Length != g.Size) continue;
                if (Recycle(f.Path, folder: false) is { } why) { Problem($"{f.Path}: {why}"); continue; }
                moved++;
                freed += g.Size;
            }
        }
        ActivityLog.Write("Duplicate Finder", $"Command line: moved {moved} duplicate(s), {ByteSize.Format(freed)}, to the Recycle Bin");
        Output.Line($"Moved {moved:N0} copies ({ByteSize.Format(freed)}) to the Recycle Bin; one of each set was kept.");
        Finished("Duplicate Finder");
        return ProblemList.Count > 0 ? Partly : Ok;
    }

    // ---------- Hash Checker ----------

    private static int Hash(ToolArgs t)
    {
        if (t.Words.Count == 0) return Fail(BadArgs, "Name a file: /hash FILE.");
        var algorithm = (t.Value("algorithm") ?? "sha256").ToLowerInvariant().Replace("-", "");
        HashKind[] kinds = algorithm switch
        {
            "all" => HashChecker.Kinds.ToArray(),
            "md5" => new[] { HashKind.Md5 },
            "sha1" => new[] { HashKind.Sha1 },
            "sha256" => new[] { HashKind.Sha256 },
            "sha384" => new[] { HashKind.Sha384 },
            "sha512" => new[] { HashKind.Sha512 },
            _ => Array.Empty<HashKind>(),
        };
        if (kinds.Length == 0) return Fail(BadArgs, $"'{algorithm}' isn't a hash Kodiak Cleaner makes. Use md5, sha1, sha256, sha384, sha512 or all.");
        IReadOnlyList<ExpectedHash>? list = null;
        string? listFolder = null;
        if (t.Value("verify") is { Length: > 0 } verify)
        {
            if (File.Exists(verify)) { list = HashChecker.ParseList(File.ReadAllText(verify)); listFolder = Path.GetDirectoryName(Path.GetFullPath(verify)); }
            else list = HashChecker.ParseList(verify);
            if (list.Count == 0) return Fail(BadArgs, "/verify: needs a hash or a checksum file Kodiak Cleaner can read.");
        }
        var files = t.Words.Select(FullPath).ToList();
        foreach (var f in files) if (!File.Exists(f)) return Fail(BadArgs, $"'{f}' isn't a file.");
        if (files.Sum(f => new FileInfo(f).Length) > 256L << 20) BeginRun("Hash Checker", t.Has, t.Value, t.Silent);
        var rows = new List<IReadOnlyList<string>>();
        bool mismatch = false;
        int n = 0;
        foreach (var f in files)
        {
            Step(n++, files.Count, Path.GetFileName(f));
            var result = HashChecker.ComputeFile(f, null, RunToken);
            var verdict = "";
            if (list is not null)
            {
                var check = HashChecker.Check(result, list, listFolder);
                verdict = check.Verdict switch
                {
                    HashVerdict.Verified => $"Verified ({HashChecker.Name(check.Kind!.Value)})",
                    HashVerdict.Mismatch => "Doesn't Match",
                    HashVerdict.NotInList => "Not in the List",
                    _ => "",
                };
                if (check.Verdict != HashVerdict.Verified) mismatch = true;
            }
            foreach (var k in kinds)
            {
                if (!result.Hashes.TryGetValue(k, out var h)) continue;
                rows.Add(Row(Path.GetFileName(f), HashChecker.Name(k), h, verdict));
                if (t.Has("save"))
                {
                    try { Output.Line("Saved " + HashChecker.WriteHashFile(f, k, h)); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem($"{f}: the hash file couldn't be saved ({e.Message})"); }
                }
            }
        }
        Table(t, list is null ? new[] { "File", "Kind", "Hash" } : new[] { "File", "Kind", "Hash", "Check" },
            rows.Select(r => list is null ? (IReadOnlyList<string>)r.Take(3).ToArray() : r), "Nothing was read.");
        return mismatch || ProblemList.Count > 0 ? Partly : Ok;
    }

    // ---------- Mass Rename ----------

    private static int Rename(ToolArgs t)
    {
        if (t.Words.Count == 1 && t.Words[0].Equals("undo", StringComparison.OrdinalIgnoreCase))
        {
            var journal = RenameJournal.Load(MassRenameViewModel.JournalPath);
            if (journal is null || journal.Moves.Count == 0) return Fail(BadArgs, "There's no rename to undo.");
            var back = MassRenamer.Undo(journal, MassRenameViewModel.JournalPath);
            ActivityLog.Write("Mass Rename", $"Command line undo put back {back.Done.Count} name(s)" + (back.Failed.Count > 0 ? $", {back.Failed.Count} couldn't be put back" : ""));
            Output.Line($"Put back {back.Done.Count:N0} names from the rename of {journal.When:g}.");
            foreach (var (path, reason) in back.Failed) { Output.Line($"  {path}: {reason}"); Problem($"{path}: {reason}"); }
            return back.Failed.Count > 0 ? Partly : Ok;
        }
        if (t.Words.Count == 0) return Fail(BadArgs, "Name the folder: /rename FOLDER /pattern:\"...\" (add /apply to rename).");
        var folder = FullPath(string.Join(" ", t.Words));
        if (MassRenameViewModel.WhyNotAllowed(folder) is { } why) return Fail(BadArgs, why);
        var rules = new RenameRules
        {
            Pattern = t.Value("pattern") ?? RenameRules.DefaultPattern,
            Find = t.Value("find") ?? "",
            Replace = t.Value("replace") ?? "",
            MatchCase = t.Has("matchcase"),
            UseRegex = t.Has("regex"),
        };
        if (t.Value("case") is { } c)
        {
            if (!Enum.TryParse<RenameCase>(c, true, out var rc)) return Fail(BadArgs, "/case: takes lower, upper, title or sentence.");
            rules.Case = rc;
        }
        if (t.Value("order") is { } o)
        {
            RenameOrder? ro = o.ToLowerInvariant() switch
            {
                "name" => RenameOrder.Name, "modified" => RenameOrder.DateModified, "created" => RenameOrder.DateCreated, "size" => RenameOrder.Size, _ => null,
            };
            if (ro is null) return Fail(BadArgs, "/order: takes name, modified, created or size.");
            rules.Order = ro.Value;
        }
        if (t.Int("start", 1, 0, int.MaxValue) is not { } start || t.Int("digits", 1, 1, 9) is not { } digits)
            return Fail(BadArgs, "/start: and /digits: take a number (digits 1 to 9).");
        rules.Start = start;
        rules.Digits = digits;
        var guarded = MassRenameViewModel.ProtectedFolders().Where(p => !string.IsNullOrEmpty(p)).ToList();
        var patterns = (t.Value("filter") ?? "*").Split(new[] { ';', ',', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Contains('*') || p.Contains('?') ? p : p.StartsWith('.') ? "*" + p : "*." + p).ToList();
        var (files, existing, more) = MassRenameViewModel.Read(folder, t.Has("subfolders"), patterns, guarded, RunToken);
        if (more) return Fail(BadArgs, $"The folder has more than {MassRenameViewModel.Limit:N0} files. Pick a smaller folder or a /filter:.");
        if (MassRenamer.UsesTaken(rules.Pattern)) files = files.Select(f => f with { Taken = PictureDates.Taken(f.Path) }).ToList();
        var plan = MassRenamer.Plan(files, rules, existing);
        var ready = plan.Where(p => p.State == RenameState.Ready).ToList();
        if (!t.Has("apply"))
        {
            Table(t, new[] { "Name Now", "New Name", "Status" },
                plan.Select(p => Row(p.File.Name, p.NewName, p.State == RenameState.Ready ? "Ready" : p.State == RenameState.Problem ? p.Note : p.State.ToString())),
                "No files found.");
            if (!t.Json) Output.Line($"\n{ready.Count:N0} of {plan.Count:N0} files would be renamed. Add /apply to rename them.");
            return Ok;
        }
        if (ready.Count == 0) { Output.Line("Nothing to rename."); return Ok; }
        BeginRun("Mass Rename " + folder, t.Has, t.Value, t.Silent);
        var outcome = MassRenamer.Rename(ready.Select(p => new RenameMove(p.File.Path, p.NewPath)).ToList(), MassRenameViewModel.JournalPath, RunToken);
        ActivityLog.Write("Mass Rename", $"Command line: renamed {outcome.Done.Count} file(s) in {folder}" + (outcome.Failed.Count > 0 ? $", {outcome.Failed.Count} couldn't be renamed" : ""));
        Output.Line($"Renamed {outcome.Done.Count:N0} files. /rename undo puts the old names back.");
        foreach (var (path, reason) in outcome.Failed) Problem($"{path}: {reason}");
        Finished("Mass Rename");
        return outcome.Failed.Count > 0 ? Partly : Ok;
    }

    // ---------- Archives and Discs ----------

    private static int Archives(ToolArgs t)
    {
        var action = t.Action("", "list", "extract", "create");
        if (action == "") return Fail(BadArgs, "Say what to do: /archives list FILE, /archives extract FILE or /archives create NEW-FILE FILES.");
        var targets = t.Targets(action);
        if (targets.Count == 0) return Fail(BadArgs, $"Name the file: /archives {action} FILE.");
        if (action == "create")
        {
            if (targets.Count < 2) return Fail(BadArgs, "Name the new file and what goes in it: /archives create NEW.zip FILE-OR-FOLDER [...].");
            var target = FullPath(targets[0]);
            var format = Path.GetFileName(target).ToLowerInvariant() switch
            {
                var n when n.EndsWith(".tar.gz") || n.EndsWith(".tgz") => ArchiveFormat.TarGz,
                var n when n.EndsWith(".tar") => ArchiveFormat.Tar,
                var n when n.EndsWith(".iso") => ArchiveFormat.Iso,
                var n when n.EndsWith(".zip") => ArchiveFormat.Zip,
                _ => ArchiveFormat.Unknown,
            };
            if (format == ArchiveFormat.Unknown) return Fail(BadArgs, "The new file must end in .zip, .tar, .tar.gz or .iso.");
            if (File.Exists(target) && !t.Has("overwrite")) return Fail(BadArgs, $"'{target}' already exists. Add /overwrite to replace it.");
            var content = new ArchiveContent();
            if (format == ArchiveFormat.Iso) content.VolumeName = ArchiveWriter.VolumeNameFromFile(target);
            foreach (var source in targets.Skip(1).Select(FullPath))
            {
                if (!File.Exists(source) && !Directory.Exists(source)) return Fail(BadArgs, $"'{source}' isn't a file or folder.");
                content.AddFromDisk(source, "");
            }
            BeginRun("Archives " + Path.GetFileName(target), t.Has, t.Value, t.Silent);
            using var log = ArchiveLog.Start("Create " + Path.GetFileName(target));
            long total = Math.Max(1, content.TotalBytes);
            ArchiveWriter.Write(format, target, content, new Reporter<long>(n => _run?.Step((int)(100 * n / total), 100, "Writing " + Path.GetFileName(target))), RunToken,
                new WriteOptions { Log = log });
            ActivityLog.Write("Archives and Discs", $"Command line: made {target} ({content.Files.Count} files)");
            Output.Line($"Made {target}: {content.Files.Count:N0} files, {ByteSize.Format(new FileInfo(target).Length)}.");
            return Ok;
        }
        var path = FullPath(targets[0]);
        using var reader = ArchiveReader.Open(path, t.Value("password"));
        foreach (var folder in reader.Items.Where(i => i.IsFolder).Select(i => i.Path).ToList())
            if (reader.IsUnread(folder) && (action == "extract" || reader.Items.Count < 50_000)) reader.ReadFolder(folder, RunToken);
        if (action == "list")
            return Table(t, new[] { "Size", "Modified", "Path" },
                reader.Items.Where(i => !i.IsFolder).Select(i => Row(ByteSize.Format(i.Size), i.Modified?.ToString("g") ?? "", i.Path)),
                "It's empty.", $"{reader.FileCount:N0} files, {ByteSize.Format(reader.TotalSize)}" + (reader.Summary is { } s ? $" ({s})" : "") + ".");
        var to = t.Value("to") is { Length: > 0 } dest ? FullPath(dest)
            : Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path).Replace(".tar", "", StringComparison.OrdinalIgnoreCase));
        BeginRun("Extract " + Path.GetFileName(path), t.Has, t.Value, t.Silent);
        long all = Math.Max(1, reader.TotalSize);
        var written = reader.Extract(reader.Items.Where(i => !i.IsFolder).ToList(), to, "", t.Has("overwrite"),
            new Reporter<long>(n => _run?.Step((int)(100 * n / all), 100, "Extracting " + Path.GetFileName(path))), RunToken);
        ActivityLog.Write("Archives and Discs", $"Command line: extracted {written.Count} files from {path} to {to}");
        var skipped = reader.FileCount - written.Count;
        Output.Line($"Extracted {written.Count:N0} files to {to}." + (skipped > 0 ? $" {skipped:N0} were already there and were kept (add /overwrite to replace them)." : ""));
        return Ok;
    }
}
