using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

public sealed class DuplicateFileItem : ObservableObject
{
    public DuplicateFileItem(DuplicateFile file, DuplicateGroupItem group, SimilarFile? similar = null)
    {
        File = file;
        Group = group;
        if (similar is not null)
        {
            Likeness = similar.Score * 100;
            LikenessText = group.Pattern is null ? KodiakCleaner.Core.Tools.Likeness.Pct(similar.Score) : "";
            Why = similar.Why;
            // The search's own hash check (Ted, 2026-10-26): exact copies inside a similar set can be ticked straight away.
            FullHash = similar.Hash;
            Match = similar.Match;
            _sameAsAnother = similar.Match == HashMatch.Identical;
            CopiesElsewhere = similar.CopiesElsewhere;
            _hashTip = similar.Match switch
            {
                HashMatch.Identical => $"Same SHA-256 as another file in this set, so it's an exact copy. SHA-256: {similar.Hash}",
                HashMatch.DifferentContents => "Another file here has the same size, but its SHA-256 differs, so this isn't an exact copy." +
                                               (similar.Hash is { } h ? $" SHA-256: {h}" : ""),
                HashMatch.DifferentSize => "No other file in this set has this size, so it can't be an exact copy.",
                HashMatch.Unreadable => "This file couldn't be read for the hash check (it may be open in another program).",
                _ => "",
            };
        }
    }

    public DuplicateFile File { get; }
    public DuplicateGroupItem Group { get; }
    public string Name => System.IO.Path.GetFileName(File.Path);
    public string Folder => System.IO.Path.GetDirectoryName(File.Path) ?? "";
    public string Modified => File.LastWriteUtc.ToLocalTime().ToString("g");
    public string Size => ByteSize.Format(File.Size);
    /// <summary>The line under the name: why it's similar (similar sets), size and date.</summary>
    public string Details => string.Join(" · ", new[] { Why, Size, Modified }.Where(s => s.Length > 0));

    /// <summary>Identical sets: the copy Keep Original keeps (no copy mark, outside Downloads, oldest). Listed first in its set.</summary>
    public bool IsLikelyOriginal { get; internal set; }

    /// <summary>
    /// The table's Notes column: the hash check once Verify Hashes has run, else (similar sets) what the search's hash check
    /// found, how alike it is and why, or "Likely the original" for the copy Keep Original keeps.
    /// </summary>
    public string Note => Hash.Length > 0 ? Hash
        : Group.IsSimilar ? string.Join(" · ", new[] { MatchText, ElsewhereText, LikenessText, Why }.Where(s => s.Length > 0))
        : IsLikelyOriginal ? "Likely the original" : "";

    /// <summary>Similar sets: what the search's SHA-256 check found.</summary>
    public HashMatch Match { get; }
    /// <summary>True for a file in a similar set with the same SHA-256 as another file there (shown in the accent color).</summary>
    public bool IsHashIdentical => Group.IsSimilar && _sameAsAnother;
    private string MatchText => Match switch
    {
        HashMatch.Identical => "Identical (SHA-256)",
        HashMatch.DifferentContents => "SHA-256 differs",
        HashMatch.Unreadable => "Couldn't be hashed",
        _ => "",
    };
    /// <summary>Exact copies of this file listed under Identical, not in this similar set.</summary>
    public int CopiesElsewhere { get; }
    private string ElsewhereText => CopiesElsewhere == 0 ? ""
        : $"{CopiesElsewhere:N0} identical {(CopiesElsewhere == 1 ? "copy" : "copies")} under Identical";

    /// <summary>Similar sets only: how alike this file is to its closest match (0 to 100), and why.</summary>
    public double Likeness { get; }
    public string LikenessText { get; } = "";
    public string Why { get; } = "";

    private string _hash = "";
    /// <summary>The whole file's SHA-256 after Verify Hashes, shortened for the list; the full value is in <see cref="HashTip"/>.</summary>
    public string Hash { get => _hash; private set => Set(ref _hash, value); }
    private string _hashTip = "";
    public string HashTip { get => _hashTip; private set => Set(ref _hashTip, value); }
    private bool _hashMismatch;
    /// <summary>True when the file's contents no longer match its set.</summary>
    public bool HashMismatch { get => _hashMismatch; private set => Set(ref _hashMismatch, value); }

    internal string? FullHash { get; private set; }

    internal void ShowHash(string? hash, bool mismatch, string note, bool sameAsAnother = false)
    {
        FullHash = hash;
        Hash = hash is null ? note : $"SHA-256 {hash[..12]}… · {note}";
        HashTip = hash is null ? note : $"SHA-256: {hash}";
        HashMismatch = mismatch;
        _sameAsAnother = sameAsAnother;
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(IsHashIdentical));
        if (!CanTick) IsChecked = false;
        OnPropertyChanged(nameof(CanTick));
        OnPropertyChanged(nameof(TickTip));
    }

    private bool _sameAsAnother;
    /// <summary>
    /// Only files whose SHA-256 matches another file can be ticked (Ted, 2026-10-23): every copy in an identical set until a hash
    /// check finds it changed, and in a similar set only the files whose SHA-256 matches another one there (found by the search's
    /// own hash check, or by Verify Hashes).
    /// </summary>
    public bool CanTick => Group.IsSimilar ? _sameAsAnother : !HashMismatch;
    public string TickTip => CanTick ? File.Path
        : Group.IsSimilar ? "This file's SHA-256 doesn't match any other file in this set, so it isn't an exact copy and can't be ticked."
        : "This copy no longer has the same SHA-256 as the others, so it can't be ticked.";

    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            var was = _isChecked;
            if (Set(ref _isChecked, value && CanTick)) Group.Owner.Ticked(this, was);
        }
    }
}

/// <summary>One set in the results: identical copies, or (in-depth) files that are alike.</summary>
public sealed class DuplicateGroupItem : ObservableObject
{
    public DuplicateGroupItem(DuplicateGroup group, DuplicatesViewModel owner)
    {
        Owner = owner;
        Hash = group.Hash;
        Header = $"{group.Files.Count} copies of {System.IO.Path.GetFileName(group.Files[0].Path)} · {ByteSize.Format(group.Size)} each · {ByteSize.Format(group.WastedBytes)} extra";
        // The likely original first, then the copies A to Z by folder, so each set reads "keep this, these are the copies".
        var keep = DuplicateFinder.SuggestKeep(group.Files);
        Files = group.Files.OrderBy(f => f != keep).ThenBy(f => f.Path, StringComparer.CurrentCultureIgnoreCase)
            .Select(f => new DuplicateFileItem(f, this) { IsLikelyOriginal = f == keep }).ToList();
        _badge = "SHA-256 Match";
        BadgeTip = $"Every copy has the same SHA-256: {group.Hash}";
    }

    public DuplicateGroupItem(SimilarGroup group, DuplicatesViewModel owner)
    {
        Owner = owner;
        IsSimilar = true;
        Pattern = group.Pattern; // before the files, which leave out the percent for pattern sets
        Likeness = group.Score * 100;
        Header = $"{group.Files.Count} similar files · {ByteSize.Format(group.Files.Sum(f => f.File.Size))} in all";
        Files = group.Files.Select(f => new DuplicateFileItem(f.File, this, f)).ToList();
        _badge = $"Up to {KodiakCleaner.Core.Tools.Likeness.Pct(group.Score)} Alike";
        BadgeTip = "How alike the closest two files in this set are. Similar files aren't exact copies, so check them before removing any.";
        if (group.Pattern is { } pattern)
        {
            Header = $"{group.Files.Count} files matching \"{pattern}\" · {ByteSize.Format(group.Files.Sum(f => f.File.Size))} in all";
            _badge = "Name Pattern";
            BadgeTip = "Every file here matches a name pattern you typed. Only their SHA-256 hashes were compared, so check the others before removing any.";
        }
        // Exact copies found by the search's hash check: said in the heading and the badge, so they stand out from files only alike.
        if (group.IdenticalFiles > 0)
        {
            IdenticalFiles = group.IdenticalFiles;
            Header += $" · {group.IdenticalFiles:N0} identical (same SHA-256)";
            _badge = $"{group.IdenticalFiles:N0} Identical";
            BadgeTip = $"{group.IdenticalFiles:N0} of these files have the same SHA-256 as another file here, so they are exact copies and can be ticked. " +
                       "The others are only alike. At least one copy of each always stays.";
        }
    }

    public DuplicatesViewModel Owner { get; }
    public bool IsSimilar { get; }
    /// <summary>Similar sets: files the search's hash check found identical to another file in the set.</summary>
    public int IdenticalFiles { get; }
    /// <summary>Identical sets: the SHA-256 every copy had when searched.</summary>
    public string? Hash { get; }
    public double Likeness { get; }
    /// <summary>The name pattern that made this set, for a set made by a pattern.</summary>
    public string? Pattern { get; }
    /// <summary>The likeness meter is shown for similar sets made by comparing files, not for pattern sets.</summary>
    public bool ShowMeter => IsSimilar && Pattern is null;
    public string Header { get; }
    public List<DuplicateFileItem> Files { get; }

    private string _badge;
    public string Badge { get => _badge; set => Set(ref _badge, value); }
    private string _badgeTip = "";
    public string BadgeTip { get => _badgeTip; set => Set(ref _badgeTip, value); }
    private bool _badgeWarn;
    /// <summary>True when a hash check found a copy that no longer matches.</summary>
    public bool BadgeWarn { get => _badgeWarn; set => Set(ref _badgeWarn, value); }
}

/// <summary>A drive offered as a place to search: its name, how full it is and whether Windows is on it.</summary>
public sealed class DriveChoice : ObservableObject
{
    public DriveChoice(string root, string label, string detail, double usedPercent, bool isWindows, Action changed)
    {
        Root = root;
        Label = label;
        Detail = detail;
        UsedPercent = usedPercent;
        IsWindows = isWindows;
        _changed = changed;
    }

    private readonly Action _changed;
    public string Root { get; }
    public string Label { get; }
    public string Detail { get; }
    public double UsedPercent { get; }
    public bool IsWindows { get; }

    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set { if (Set(ref _isChecked, value)) _changed(); }
    }
}

public sealed class DuplicatesViewModel : ObservableObject, ILoadOnFirstVisit, ITickRows, IPausableTask
{
    /// <summary>Ticks many rows as one change (right-click menu, Shift-click, Space): see <see cref="ITickRows"/>.</summary>
    public bool SetTicks(IReadOnlyList<object> rows, Func<object, bool> want) =>
        TickRows.Set<DuplicateFileItem>(rows, want, (r, on) => r.IsChecked = on, Bulk);

    private CancellationTokenSource? _cts;
    private bool _drivesLoaded;

    /// <summary>How long one drive gets to answer before it's left out (a sleeping disk or an empty card reader).</summary>
    private static readonly TimeSpan DriveWait = TimeSpan.FromSeconds(5);

    public DuplicatesViewModel()
    {
        foreach (var (name, folder) in new[]
                 {
                     ("Documents", Environment.SpecialFolder.MyDocuments),
                     ("Pictures", Environment.SpecialFolder.MyPictures),
                     ("Music", Environment.SpecialFolder.MyMusic),
                     ("Videos", Environment.SpecialFolder.MyVideos),
                     ("Desktop", Environment.SpecialFolder.Desktop),
                 })
        {
            var path = Environment.GetFolderPath(folder);
            if (!string.IsNullOrEmpty(path)) Folders.Add(new CheckItem(path, isChecked: name is "Documents" or "Pictures"));
        }
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(downloads)) Folders.Add(new CheckItem(downloads, isChecked: true));

        AddFolderCommand = new RelayCommand(AddFolder, () => !IsBusy);
        SearchCommand = new RelayCommand(() => SearchAsync(), () => !IsBusy && SearchFolders().Count > 0);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
        KeepOriginalCommand = new RelayCommand(KeepOriginal, () => !IsBusy && ShownGroups.Count > 0);
        SelectAllButNewestCommand = new RelayCommand(() => AutoSelect(keepNewest: true), () => !IsBusy && !ShowSimilar && Groups.Count > 0);
        SelectAllButOldestCommand = new RelayCommand(() => AutoSelect(keepNewest: false), () => !IsBusy && !ShowSimilar && Groups.Count > 0);
        ChooseMoveFolderCommand = new RelayCommand(ChooseMoveFolder, () => !IsBusy);
        RestoreCommand = new RelayCommand(() => { if (DuplicateRestoreWindow.Show(null, MoveFolder)) Summary = "Restored files are back where they were. Search again to see them in the results."; }, () => !IsBusy);
        ClearSelectionCommand = new RelayCommand(() => Bulk(() => { foreach (var f in AllFiles) f.IsChecked = false; }), () => _checkedCount > 0);
        VerifyCommand = new RelayCommand(VerifyAsync, () => !IsBusy && ShownGroups.Count > 0);
        DeleteCommand = new RelayCommand(DeleteAsync, () => !IsBusy && _checkedCount > 0);
        PickSimpleFolderCommand = new RelayCommand(PickSimpleFolder, () => !IsBusy);
        OpenFolderCommand = new RelayCommand<DuplicateFileItem>(f => Elevation.ShowInExplorer(f.File.Path));
    }

    public ObservableCollection<DriveChoice> Drives { get; } = new();
    public ObservableCollection<CheckItem> Folders { get; } = new();
    public ObservableCollection<DuplicateGroupItem> Groups { get; private set; } = new();
    public ObservableCollection<DuplicateGroupItem> SimilarGroups { get; private set; } = new();

    private System.ComponentModel.ICollectionView _shownFiles = new System.Windows.Data.ListCollectionView(new List<DuplicateFileItem>());
    /// <summary>The results table (Ted, 2026-10-24): every file of the shown sets, one row each, grouped under its set.</summary>
    public System.ComponentModel.ICollectionView ShownFiles { get => _shownFiles; private set => Set(ref _shownFiles, value); }

    /// <summary>Rebuilds the table from the shown sets, keeping their order (most space to gain first).</summary>
    private void RefreshTable()
    {
        var view = new System.Windows.Data.ListCollectionView(ShownGroups.SelectMany(g => g.Files).ToList());
        view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(DuplicateFileItem.Group)));
        ShownFiles = view;
        OnPropertyChanged(nameof(ShownGroups));
    }
    private IEnumerable<DuplicateFileItem> AllFiles => Groups.Concat(SimilarGroups).SelectMany(g => g.Files);

    public ICommand AddFolderCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand KeepOriginalCommand { get; }
    public ICommand SelectAllButNewestCommand { get; }
    public ICommand SelectAllButOldestCommand { get; }
    public ICommand ClearSelectionCommand { get; }
    public ICommand VerifyCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand ChooseMoveFolderCommand { get; }
    public ICommand RestoreCommand { get; }
    public ICommand PickSimpleFolderCommand { get; }

    // ------------------------------------------------------------------ Simple and Advanced (one-click audit, Ted 2026-12-06)

    /// <summary>Beside the Simple/Advanced switch: the recommended view and the one used last time (Ted, 2026-12-06).</summary>
    public string ViewHint { get; } = ToolView.Hint("duplicates");
    private bool _simple = ToolView.StartsSimple("duplicates");
    /// <summary>
    /// Simple: pick where (your files, every drive or one folder), Scan Now, then Remove Extra Copies. It searches for
    /// identical files only (same SHA-256), 1 MB and up, no hidden files, ticks every copy but the likely original and removes to
    /// the Recycle Bin. Advanced has every setting, starting from those.
    /// </summary>
    public bool IsSimple
    {
        get => _simple;
        set
        {
            if (!Set(ref _simple, value)) return;
            OnPropertyChanged(nameof(IsAdvanced));
            OnPropertyChanged(nameof(ShowSimpleActions));
            OnPropertyChanged(nameof(ShowAdvancedActions));
            OnPropertyChanged(nameof(SearchLabel));
            OnPropertyChanged(nameof(ResultsPlaceholder));
            ToolView.Remember("duplicates", value);
            CommandManager.InvalidateRequerySuggested();
        }
    }
    public bool IsAdvanced { get => !_simple; set => IsSimple = !value; }
    /// <summary>The big glass Scan Now in both views (Ted, 2026-12-24: every scan tool laid out as the Troubleshooter).</summary>
    public string SearchLabel => "Scan Now";

    private bool _hasSearched;
    /// <summary>A search has run, so the actions and results show (nothing below Scan Now until then, as the Troubleshooter).</summary>
    public bool HasSearched
    {
        get => _hasSearched;
        private set { if (Set(ref _hasSearched, value)) { OnPropertyChanged(nameof(ShowSimpleActions)); OnPropertyChanged(nameof(ShowAdvancedActions)); } }
    }
    public bool ShowSimpleActions => IsSimple && HasSearched;
    public bool ShowAdvancedActions => IsAdvanced && HasSearched;

    /// <summary>The empty results table names the button that is on screen.</summary>
    public string ResultsPlaceholder => $"Sets of duplicate files show here after you click {SearchLabel}.";

    private DuplicatePlace _simplePlace = RememberedPlace();

    /// <summary>Where Simple looked last time (Ted, 2026-12-19); A Folder only while that folder still exists.</summary>
    private static DuplicatePlace RememberedPlace()
    {
        var place = ToolMemory.Get("duplicates.place", DuplicatePlace.MyFiles);
        return place == DuplicatePlace.Folder && !Directory.Exists(ToolMemory.Get("duplicates.folder", "")) ? DuplicatePlace.MyFiles : place;
    }
    public DuplicatePlace SimplePlace
    {
        get => _simplePlace;
        set
        {
            if (!Set(ref _simplePlace, value)) return;
            ToolMemory.Put("duplicates.place", value);
            foreach (var n in new[] { nameof(LookInMyFiles), nameof(LookInAllDrives), nameof(LookInFolder) }) OnPropertyChanged(n);
            if (value == DuplicatePlace.Folder && string.IsNullOrEmpty(SimpleFolder)) PickSimpleFolder();
            CommandManager.InvalidateRequerySuggested();
        }
    }
    public bool LookInMyFiles { get => SimplePlace == DuplicatePlace.MyFiles; set { if (value) SimplePlace = DuplicatePlace.MyFiles; } }
    public bool LookInAllDrives { get => SimplePlace == DuplicatePlace.AllDrives; set { if (value) SimplePlace = DuplicatePlace.AllDrives; } }
    public bool LookInFolder { get => SimplePlace == DuplicatePlace.Folder; set { if (value) SimplePlace = DuplicatePlace.Folder; } }

    private string _simpleFolder = Directory.Exists(ToolMemory.Get("duplicates.folder", "")) ? ToolMemory.Get("duplicates.folder", "") : "";
    public string SimpleFolder { get => _simpleFolder; private set { if (Set(ref _simpleFolder, value)) { ToolMemory.Put("duplicates.folder", value); OnPropertyChanged(nameof(SimplePlaceText)); OnPropertyChanged(nameof(SimpleFolderCaption)); } } }

    /// <summary>The A Folder card's caption: the picked folder, or what the choice means before one is picked.</summary>
    public string SimpleFolderCaption => string.IsNullOrEmpty(SimpleFolder) ? "One folder you pick, and the folders inside it." : SimpleFolder;

    /// <summary>One line saying exactly where Simple looks.</summary>
    public string SimplePlaceText => SimplePlace switch
    {
        DuplicatePlace.AllDrives => "Every drive on this PC, except the folders Windows and programs keep their own files in.",
        DuplicatePlace.Folder => string.IsNullOrEmpty(SimpleFolder) ? "Pick a folder." : SimpleFolder,
        _ => "Documents, Pictures, Music, Videos, Desktop and Downloads.",
    };

    private void PickSimpleFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a Folder to Search" };
        if (Directory.Exists(SimpleFolder)) dialog.InitialDirectory = SimpleFolder;
        if (dialog.ShowDialog() == true) SimpleFolder = dialog.FolderName;
        else if (string.IsNullOrEmpty(SimpleFolder)) SimplePlace = DuplicatePlace.MyFiles;
        OnPropertyChanged(nameof(SimplePlaceText));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>The folders and drive roots a search goes through, in Simple or Advanced.</summary>
    private List<string> SearchFolders()
    {
        if (IsAdvanced)
            return Drives.Where(d => d.IsChecked).Select(d => d.Root).Concat(Folders.Where(f => f.IsChecked).Select(f => f.Name)).ToList();
        return SimplePlace switch
        {
            DuplicatePlace.AllDrives => Drives.Select(d => d.Root).ToList(),
            DuplicatePlace.Folder => Directory.Exists(SimpleFolder) ? new List<string> { SimpleFolder } : new List<string>(),
            _ => MyFiles(),
        };
    }

    private static List<string> MyFiles()
    {
        var list = new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic,
                           Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.Desktop }
            .Select(Environment.GetFolderPath).Where(p => !string.IsNullOrEmpty(p)).ToList();
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(downloads)) list.Add(downloads);
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Simple's second click: "Remove 12 Extra Copies (3.4 GB)".</summary>
    public string SimpleRemoveLabel => _checkedCount == 0 ? "Remove Extra Copies"
        : $"Remove {_checkedCount:N0} Extra {(_checkedCount == 1 ? "Copy" : "Copies")} ({ByteSize.Format(_checkedBytes)})";

    /// <summary>Remove Selected moves files to <see cref="MoveFolder"/> instead of the Recycle Bin (Ted, 2026-10-23).</summary>
    public bool MoveToFolder
    {
        get => Settings.Current.DuplicatesMoveToFolder;
        set
        {
            if (Settings.Current.DuplicatesMoveToFolder == value) return;
            Settings.Current.DuplicatesMoveToFolder = value;
            Settings.Current.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ToRecycleBin));
            OnPropertyChanged(nameof(RemoveLabel));
        }
    }
    public bool ToRecycleBin { get => !MoveToFolder; set => MoveToFolder = !value; }
    public string RemoveLabel => MoveToFolder ? "Move Selected" : "Remove Selected";

    /// <summary>Where moved duplicates go: a dated folder per move inside it, with a report.</summary>
    public string MoveFolder
    {
        get => string.IsNullOrWhiteSpace(Settings.Current.DuplicatesMoveFolder) ? DefaultMoveFolder : Settings.Current.DuplicatesMoveFolder;
        private set
        {
            Settings.Current.DuplicatesMoveFolder = value;
            Settings.Current.Save();
            OnPropertyChanged();
        }
    }
    public static string DefaultMoveFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Kodiak Cleaner Duplicates");

    private void ChooseMoveFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose Where Moved Duplicates Go" };
        if (Directory.Exists(MoveFolder)) dialog.InitialDirectory = MoveFolder;
        if (dialog.ShowDialog() != true) return;
        if (ProtectedFolders().Where(p => p.Length > 0).Any(p => IsInside(dialog.FolderName, p)))
        {
            Dialogs.Error("Windows or a program keeps its own files there. Choose another folder, for example one in your user folder or on another drive.");
            return;
        }
        MoveFolder = dialog.FolderName;
        MoveToFolder = true;
    }

    private static bool IsInside(string path, string folder)
    {
        var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var f = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return p.Equals(f, StringComparison.OrdinalIgnoreCase) || p.StartsWith(f + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private string _minSizeMb = ToolMemory.Get("duplicates.minsize", "1");
    public string MinSizeMb { get => _minSizeMb; set { if (Set(ref _minSizeMb, value)) ToolMemory.Put("duplicates.minsize", value); } }

    private bool _matchName = ToolMemory.Get("duplicates.matchname", false);
    public bool MatchName { get => _matchName; set { if (Set(ref _matchName, value)) ToolMemory.Put("duplicates.matchname", value); } }

    private bool _includeHidden = ToolMemory.Get("duplicates.hidden", false);
    public bool IncludeHidden { get => _includeHidden; set { if (Set(ref _includeHidden, value)) ToolMemory.Put("duplicates.hidden", value); } }

    private bool _inDepth = ToolMemory.Get("duplicates.indepth", false);
    /// <summary>In-depth search: also find files that are alike without being identical.</summary>
    public bool InDepth
    {
        get => _inDepth;
        set { if (Set(ref _inDepth, value)) { OnPropertyChanged(nameof(Identical)); ToolMemory.Put("duplicates.indepth", value); } }
    }
    /// <summary>The other segment of the mode switch.</summary>
    public bool Identical { get => !InDepth; set => InDepth = !value; }

    private bool _matchNames = ToolMemory.Get("duplicates.matchnames", false);
    /// <summary>In-depth: files with alike names count as similar even when their contents differ.</summary>
    public bool MatchNames { get => _matchNames; set { if (Set(ref _matchNames, value)) ToolMemory.Put("duplicates.matchnames", value); } }

    private string _minNameLikeness = ToolMemory.Get("duplicates.namelikeness", "80");
    /// <summary>Lowest name likeness, in percent, for Match Similar Names.</summary>
    public string MinNameLikeness { get => _minNameLikeness; set { if (Set(ref _minNameLikeness, value)) ToolMemory.Put("duplicates.namelikeness", value); } }

    private bool _anyFileType = ToolMemory.Get("duplicates.anytype", false);
    public bool AnyFileType { get => _anyFileType; set { if (Set(ref _anyFileType, value)) ToolMemory.Put("duplicates.anytype", value); } }

    private bool _ignoreCopyMarks = ToolMemory.Get("duplicates.ignorecopymarks", true);
    public bool IgnoreCopyMarks { get => _ignoreCopyMarks; set { if (Set(ref _ignoreCopyMarks, value)) ToolMemory.Put("duplicates.ignorecopymarks", value); } }

    private bool _ignoreDates = ToolMemory.Get("duplicates.ignoredates", false);
    public bool IgnoreDates { get => _ignoreDates; set { if (Set(ref _ignoreDates, value)) ToolMemory.Put("duplicates.ignoredates", value); } }

    private bool _ignoreNumbers = ToolMemory.Get("duplicates.ignorenumbers", false);
    public bool IgnoreNumbers { get => _ignoreNumbers; set { if (Set(ref _ignoreNumbers, value)) ToolMemory.Put("duplicates.ignorenumbers", value); } }

    private bool _ignoreVersionWords = ToolMemory.Get("duplicates.ignoreversionwords", true);
    public bool IgnoreVersionWords { get => _ignoreVersionWords; set { if (Set(ref _ignoreVersionWords, value)) ToolMemory.Put("duplicates.ignoreversionwords", value); } }

    private string _extraWords = ToolMemory.Get("duplicates.extrawords", "");
    /// <summary>The person's own words to leave out of names, separated by commas.</summary>
    public string ExtraWords { get => _extraWords; set { if (Set(ref _extraWords, value)) ToolMemory.Put("duplicates.extrawords", value); } }

    private string _namePatterns = ToolMemory.Get("duplicates.namepatterns", "");
    /// <summary>Name patterns, one per line (or separated by semicolons).</summary>
    public string NamePatterns { get => _namePatterns; set { if (Set(ref _namePatterns, value)) ToolMemory.Put("duplicates.namepatterns", value); } }

    private string _minLikeness = ToolMemory.Get("duplicates.likeness", "60");
    /// <summary>Lowest likeness, in percent, for a pair of files to be listed as similar.</summary>
    public string MinLikeness { get => _minLikeness; set { if (Set(ref _minLikeness, value)) ToolMemory.Put("duplicates.likeness", value); } }

    private bool _showSimilar;
    /// <summary>Which results are shown: identical sets or similar sets.</summary>
    public bool ShowSimilar
    {
        get => _showSimilar;
        set
        {
            if (!Set(ref _showSimilar, value)) return;
            OnPropertyChanged(nameof(ShowIdentical));
            RefreshTable();
            OnPropertyChanged(nameof(ResultsHint));
        }
    }
    public bool ShowIdentical { get => !ShowSimilar; set => ShowSimilar = !value; }
    public ObservableCollection<DuplicateGroupItem> ShownGroups => ShowSimilar ? SimilarGroups : Groups;

    private bool _hasSimilarResults;
    /// <summary>True after an in-depth search, so the Identical | Similar switch is shown.</summary>
    public bool HasSimilarResults { get => _hasSimilarResults; private set => Set(ref _hasSimilarResults, value); }

    public string IdenticalLabel => $"Identical ({Groups.Count:N0})";
    public string SimilarLabel => $"Similar ({SimilarGroups.Count:N0})";
    public string ResultsHint => ShowSimilar
        ? "Similar files are usually not exact copies: an edited version, a re-saved picture or an older draft. Every set was hash checked: files with the same SHA-256 as another file in their set are marked Identical and can be ticked; the others can't."
        : "";

    public bool? AllDrives
    {
        get => Drives.Count > 0 && Drives.All(d => d.IsChecked) ? true : Drives.Any(d => d.IsChecked) ? null : false;
        set
        {
            var on = value != false;
            foreach (var d in Drives) d.IsChecked = on;
        }
    }

    private string _drivesNote = "Looking for drives…";
    public string DrivesNote { get => _drivesNote; private set => Set(ref _drivesNote, value); }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    private string _summary = "Finds files with identical contents. Choose drives or folders, then click Scan Now.";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private string _selection = "";
    public string Selection { get => _selection; private set => Set(ref _selection, value); }

    public void EnsureLoaded()
    {
        if (_drivesLoaded) return;
        _drivesLoaded = true;
        _ = LoadDrivesAsync();
    }

    /// <summary>Reads the drives in the background, each given <see cref="DriveWait"/>, so a sleeping disk never freezes the page.</summary>
    private async Task LoadDrivesAsync()
    {
        var windowsRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "";
        DriveInfo[] all;
        try { all = await Task.Run(DriveInfo.GetDrives).WaitAsync(DriveWait); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException) { all = Array.Empty<DriveInfo>(); }

        var found = await Task.WhenAll(all.Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable).Select(async d =>
        {
            try { return await Task.Run(() => Describe(d, windowsRoot)).WaitAsync(DriveWait); }
            catch (TimeoutException) { return null; }
        }));
        foreach (var d in found.Where(d => d is not null).OrderBy(d => d!.Root, StringComparer.OrdinalIgnoreCase))
            Drives.Add(d!);
        DrivesNote = Drives.Count == 0
            ? "No drives answered. Folders below can still be searched."
            : "Windows, program folders and every user's AppData are skipped, so Windows and your programs keep their files.";
        OnPropertyChanged(nameof(AllDrives));
    }

    private DriveChoice? Describe(DriveInfo d, string windowsRoot)
    {
        try
        {
            if (!d.IsReady) return null;
            var letter = d.Name.TrimEnd('\\');
            var name = string.IsNullOrWhiteSpace(d.VolumeLabel) ? (d.DriveType == DriveType.Removable ? "USB Drive" : "Local Disk") : d.VolumeLabel;
            var used = d.TotalSize > 0 ? 100.0 * (d.TotalSize - d.TotalFreeSpace) / d.TotalSize : 0;
            return new DriveChoice(d.RootDirectory.FullName, $"{name} ({letter})",
                $"{ByteSize.Format(d.AvailableFreeSpace)} free of {ByteSize.Format(d.TotalSize)}", used,
                string.Equals(d.RootDirectory.FullName, windowsRoot, StringComparison.OrdinalIgnoreCase),
                () => OnPropertyChanged(nameof(AllDrives)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    // Ticked files are counted as they change, so ticking stays instant with tens of thousands of files listed (Ted, 2026-10-24:
    // Keep Newest froze the window when every tick re-counted the whole list).
    private int _checkedCount;
    private long _checkedBytes;
    private bool _bulk;

    internal void Ticked(DuplicateFileItem file, bool was)
    {
        if (was == file.IsChecked) return;
        _checkedCount += file.IsChecked ? 1 : -1;
        _checkedBytes += file.IsChecked ? file.File.Size : -file.File.Size;
        if (!_bulk) UpdateSelection();
    }

    /// <summary>Ticks or unticks many files at once, with one count and one refresh at the end.</summary>
    private void Bulk(Action change)
    {
        _bulk = true;
        try { change(); }
        finally
        {
            _bulk = false;
            UpdateSelection();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    internal void UpdateSelection()
    {
        Selection = _checkedCount == 0 ? "" : $"{_checkedCount:N0} selected · {ByteSize.Format(_checkedBytes)}";
        OnPropertyChanged(nameof(SimpleRemoveLabel));
    }

    private void AddFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Add a Folder to Search", Multiselect = true };
        if (dialog.ShowDialog() != true) return;
        foreach (var path in dialog.FolderNames)
            if (!Folders.Any(f => string.Equals(f.Name, path, StringComparison.OrdinalIgnoreCase)))
                Folders.Add(new CheckItem(path));
    }

    /// <summary>Where duplicates can matter to Windows or a program, never searched (whole drives included).</summary>
    internal static IEnumerable<string> ProtectedFolders()
    {
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return AppContext.BaseDirectory;
        // Where .NET unpacks single-file programs (Kodiak Cleaner included) while they run.
        yield return Path.Combine(Path.GetTempPath(), ".net");
        // Duplicates already moved aside, so they aren't found again as copies of the files that stayed.
        yield return string.IsNullOrWhiteSpace(Settings.Current.DuplicatesMoveFolder) ? DefaultMoveFolder : Settings.Current.DuplicatesMoveFolder;
    }

    private void ShowResults(IReadOnlyList<DuplicateGroup> identical, IReadOnlyList<SimilarGroup> similar, bool inDepth)
    {
        // New collections, filled before anyone sees them: adding thousands of sets one by one to a shown list is slow.
        Groups = new ObservableCollection<DuplicateGroupItem>(identical.Select(g => new DuplicateGroupItem(g, this)));
        SimilarGroups = new ObservableCollection<DuplicateGroupItem>(similar.Select(g => new DuplicateGroupItem(g, this)));
        _checkedCount = 0;
        _checkedBytes = 0;
        HasSimilarResults = inDepth;
        if (!inDepth) ShowSimilar = false;
        else if (Groups.Count == 0 && SimilarGroups.Count > 0) ShowSimilar = true;
        RefreshTable();
        OnPropertyChanged(nameof(IdenticalLabel));
        OnPropertyChanged(nameof(SimilarLabel));
        UpdateSelection();
    }

    // ---------- Pause and Resume Later (Ted, 2026-12-16): the search starts again on the same folders ----------

    public PausedTask? SaveForLater(RunningTask task)
    {
        if (task.Title != "Scanning for Files" || _searching is not { Count: > 0 } folders) return null;
        return new PausedTask
        {
            Page = "duplicates", Title = task.Title, PicksUp = false, SavedUtc = DateTime.UtcNow, Items = folders.ToList(),
            Progress = Summary.StartsWith("Comparing", StringComparison.Ordinal) ? "comparing files" : "",
        };
    }

    public Task ResumeAsync(PausedTask saved)
    {
        if (IsBusy) return Task.CompletedTask;
        var folders = saved.Items.Where(Directory.Exists).ToList();
        if (folders.Count == 0) { Summary = "The paused search's folders aren't there any more."; return Task.CompletedTask; }
        return SearchAsync(folders);
    }

    /// <summary>The folders of the search running now (what Pause and Resume Later saves).</summary>
    private List<string>? _searching;

    private async Task SearchAsync(List<string>? folders = null)
    {
        IsBusy = true;
        HasSearched = true;
        using var task = BackgroundTasks.Start(this, "Scanning for Files");
        ShowResults(Array.Empty<DuplicateGroup>(), Array.Empty<SimilarGroup>(), inDepth: false);
        _cts = new CancellationTokenSource();
        task.Stopper = _cts;
        var simple = IsSimple;
        var inDepth = InDepth && !simple;
        var options = new DuplicateSearchOptions
        {
            Folders = _searching = folders ?? SearchFolders(),
            MinSize = simple ? 1024 * 1024 : (long)(double.TryParse(MinSizeMb, out var mb) && mb > 0 ? mb * 1024 * 1024 : 1),
            MatchName = MatchName && !simple,
            IncludeHidden = IncludeHidden && !simple,
            Protected = ProtectedFolders().ToList(),
            FindSimilar = inDepth,
            MinSimilarity = double.TryParse(MinLikeness, out var pct) ? Math.Clamp(pct, 30, 99) / 100 : 0.6,
            MatchNames = MatchNames,
            MinNameSimilarity = double.TryParse(MinNameLikeness, out var namePct) ? Math.Clamp(namePct, 50, 100) / 100 : 0.8,
            Names = new NameRules
            {
                AnyFileType = AnyFileType,
                IgnoreCopyMarks = IgnoreCopyMarks,
                IgnoreDates = IgnoreDates,
                IgnoreNumbers = IgnoreNumbers,
                IgnoreVersionWords = IgnoreVersionWords,
                ExtraWords = ExtraWords.Split(',', ';').Select(w => w.Trim()).Where(w => w.Length > 0).ToList(),
                Patterns = NamePatterns.Split('\n', '\r', ';').Select(p => p.Trim()).Where(p => p.Length > 0).ToList(),
            },
            PictureHash = PictureHasher.Hash,
        };
        var progress = new Progress<DuplicateProgress>(p =>
        {
            Summary = p.Stage switch
            {
                "FileTable" => $"Listing files in {p.Folder}… {p.FilesScanned:N0} files so far",
                "Scanning" => $"Scanning… {p.FilesScanned:N0} files so far",
                "Comparing" => $"Comparing contents… {p.Done:N0} of {p.Total:N0} candidate files",
                "Pictures" => $"Looking at pictures… {p.Done:N0} of {p.Total:N0}",
                "Hashing" => $"Checking SHA-256 hashes of similar files… {p.Done:N0} of {p.Total:N0}",
                _ => $"Comparing similar files… {p.Done:N0} of {p.Total:N0} likely pairs",
            };
            task.Title = p.Stage switch
            {
                "FileTable" or "Scanning" => "Scanning for Files",
                "Comparing" => "Comparing Files",
                "Pictures" => "Comparing Pictures",
                "Hashing" => "Checking Hashes",
                _ => "Comparing Similar Files",
            };
            // No total while the folders or the file table are still being listed.
            if (p.Stage is "FileTable" or "Scanning") task.Percent = null;
            else task.Step(p.Done, p.Total);
        });
        try
        {
            var found = await Task.Run(() => DuplicateFinder.Search(options, progress, _cts.Token));
            ShowResults(found.Identical, found.Similar, inDepth);
            var identical = found.Identical.Count == 0
                ? "No identical files found"
                : $"Found {found.Identical.Count:N0} {(found.Identical.Count == 1 ? "set" : "sets")} of identical files using {ByteSize.Format(found.Identical.Sum(g => g.WastedBytes))} of extra space";
            var copies = found.Similar.Sum(g => g.IdenticalFiles);
            var similar = !inDepth ? "" : found.Similar.Count == 0
                ? ", and no similar files."
                : $", and {found.Similar.Count:N0} {(found.Similar.Count == 1 ? "set" : "sets")} of similar files" +
                  (copies == 0 ? " (none of them identical by SHA-256)." : $" with {copies:N0} {(copies == 1 ? "file" : "files")} identical to another by SHA-256.");
            var skipped = found.SkippedRoots > 0 ? $" {TargetRun.Plural(found.SkippedRoots, "chosen folder")} {(found.SkippedRoots == 1 ? "was" : "were")} skipped because Windows or a program keeps its own files there." : "";
            var fast = found.FastDrives > 0 ? $" {found.FastDrives} {(found.FastDrives == 1 ? "drive was" : "drives were")} read straight from the drive's file table." : "";
            var slow = found.SlowDrives > 0 && !Elevation.IsAdministrator ? " Restart as Administrator to read whole drives straight from their file table, which is much faster." : "";
            Summary = $"{identical}{(inDepth ? similar : ".")} Searched {found.FilesScanned:N0} files.{fast} Tick the copies to remove, or click Keep Original.{skipped}{slow}";
            if (simple && found.Identical.Count > 0)
            {
                KeepOriginal(); // Simple's results come ticked: every copy but the likely original
                Summary = $"{identical}. Searched {found.FilesScanned:N0} files.{fast} Every copy but the likely original in each set is ticked " +
                          $"(the one without \"Copy\" or (1) in its name, outside Downloads, and the oldest). Click {SimpleRemoveLabel} to send them to the Recycle Bin, or untick any you want to keep.{skipped}{slow}";
            }
        }
        catch (OperationCanceledException)
        {
            task.Stopped();
            Summary = "Search cancelled.";
        }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// Keep Original (was Check All; Ted, 2026-10-23/24): in each identical set ticks every copy but the likely original
    /// (<see cref="DuplicateFinder.SuggestKeep"/>: no copy mark, outside Downloads, the oldest), and in similar sets only files
    /// the hash check found identical, again keeping one of each. Nothing is removed until Remove Selected.
    /// </summary>
    private void KeepOriginal()
    {
        int ticked = 0, sets = 0;
        Bulk(() =>
        {
            foreach (var g in Groups.Concat(SimilarGroups))
            {
                var tickable = g.Files.Where(f => f.CanTick).ToList();
                var same = g.IsSimilar ? tickable.GroupBy(f => f.FullHash).Where(h => h.Key is not null && h.Count() > 1).Select(h => h.ToList()).ToList()
                    : tickable.Count > 1 ? new List<List<DuplicateFileItem>> { tickable } : new List<List<DuplicateFileItem>>();
                foreach (var f in g.Files) f.IsChecked = false;
                foreach (var copies in same)
                {
                    var keep = DuplicateFinder.SuggestKeep(copies.Select(f => f.File).ToList());
                    foreach (var f in copies.Where(f => f.File != keep)) { f.IsChecked = true; ticked++; }
                    sets++;
                }
            }
        });
        Summary = ticked == 0 ? "Nothing to tick: no set has two copies with the same SHA-256."
            : $"Ticked {ticked:N0} {(ticked == 1 ? "copy" : "copies")} in {sets:N0} {(sets == 1 ? "set" : "sets")}, keeping the likely original in each: the one without \"Copy\" or (1) in its name, outside Downloads, and the oldest. " +
              $"Nothing is removed until you click {RemoveLabel}.";
    }

    private void AutoSelect(bool keepNewest)
    {
        // Identical sets only: which similar file to keep is always the person's call. Only ticks; nothing is removed here.
        int ticked = 0;
        Bulk(() =>
        {
            foreach (var g in Groups)
            {
                var tickable = g.Files.Where(f => f.CanTick).ToList();
                var keep = keepNewest ? tickable.MaxBy(f => f.File.LastWriteUtc) : tickable.MinBy(f => f.File.LastWriteUtc);
                foreach (var f in g.Files)
                {
                    f.IsChecked = tickable.Count > 1 && f.CanTick && f != keep;
                    if (f.IsChecked) ticked++;
                }
            }
        });
        Summary = $"Ticked {ticked:N0} {(ticked == 1 ? "copy" : "copies")}, keeping the {(keepNewest ? "newest" : "oldest")} one in each set. Nothing is removed until you click {RemoveLabel}.";
    }

    /// <summary>
    /// Hash check on request: reads every file in the shown sets again in full and compares SHA-256s, so a set is confirmed
    /// identical (or shown as changed since the search). A copy that no longer matches is unticked. In similar sets it shows
    /// whether any of the files are in fact identical.
    /// </summary>
    private async Task VerifyAsync()
    {
        var sets = ShownGroups.ToList();
        var files = sets.SelectMany(g => g.Files).ToList();
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Verifying Hashes");
        _cts = new CancellationTokenSource();
        task.Stopper = _cts;
        var token = _cts.Token;
        var bytes = files.Sum(f => f.File.Size);
        long read = 0;
        var progress = new Progress<long>(r =>
        {
            Summary = $"Checking SHA-256 hashes… {ByteSize.Format(r)} of {ByteSize.Format(bytes)}";
            task.Step(r, bytes);
        });
        try
        {
            var hashes = await Task.Run(() =>
            {
                var result = new Dictionary<DuplicateFileItem, string?>();
                foreach (var f in files)
                {
                    token.ThrowIfCancellationRequested();
                    result[f] = DuplicateFinder.FullHash(f.File.Path);
                    ((IProgress<long>)progress).Report(read += f.File.Size);
                }
                return result;
            }, token);

            int confirmed = 0, changed = 0;
            foreach (var g in sets)
            {
                if (!g.IsSimilar)
                {
                    foreach (var f in g.Files)
                    {
                        var h = hashes[f];
                        var match = h is not null && h == g.Hash;
                        f.ShowHash(h, !match, h is null ? "Couldn't be read" : match ? "Matches" : "Changed since the search");
                        if (!match) f.IsChecked = false;
                    }
                    var matching = g.Files.Count(f => !f.HashMismatch);
                    var ok = matching == g.Files.Count;
                    g.Badge = ok ? "SHA-256 Verified" : matching >= 2 ? $"{matching} of {g.Files.Count} Still Match" : "No Longer Identical";
                    g.BadgeTip = ok ? $"Read again just now: every copy has SHA-256 {g.Hash}" : "Some copies changed since the search; they were unticked. Search again for an up-to-date list.";
                    g.BadgeWarn = !ok;
                    if (ok) confirmed++; else changed++;
                }
                else
                {
                    var same = g.Files.Where(f => hashes[f] is not null).GroupBy(f => hashes[f]).Where(s => s.Count() > 1).SelectMany(s => s).ToHashSet();
                    foreach (var f in g.Files)
                        f.ShowHash(hashes[f], false, hashes[f] is null ? "Couldn't be read" : same.Contains(f) ? "Identical to another file here" : "Unique contents", same.Contains(f));
                    if (same.Count > 0)
                    {
                        g.Badge = $"{same.Count} Identical";
                        g.BadgeTip = "Some of these files have the same SHA-256, so they are exact copies of each other and can be ticked.";
                        g.BadgeWarn = false;
                    }
                    else if (g.IdenticalFiles > 0)
                    {
                        g.Badge = "No Longer Identical";
                        g.BadgeTip = "Files here had the same SHA-256 when searched, but changed since; they were unticked. Search again for an up-to-date list.";
                        g.BadgeWarn = true;
                    }
                    confirmed++;
                }
            }
            Summary = ShowSimilar
                ? $"Checked {files.Count:N0} files in {sets.Count:N0} similar {(sets.Count == 1 ? "set" : "sets")}. Each file's SHA-256 is shown beside it."
                : changed == 0
                    ? $"Verified: all {confirmed:N0} {(confirmed == 1 ? "set is" : "sets are")} identical, byte for byte (SHA-256)."
                    : $"{confirmed:N0} {(confirmed == 1 ? "set is" : "sets are")} identical (SHA-256). {changed:N0} changed since the search; their changed copies were unticked.";
        }
        catch (OperationCanceledException)
        {
            task.Stopped();
            Summary = "Hash check cancelled.";
        }
        finally { IsBusy = false; }
    }

    private static bool StillThere(DuplicateFile f)
    {
        try
        {
            var info = new FileInfo(f.Path);
            return info.Exists && info.Length == f.Size && info.LastWriteTimeUtc == f.LastWriteUtc;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>
    /// The copies of one SHA-256 inside a set: the whole set for identical files, and in a similar set each group of files Verify
    /// Hashes found identical. At least one copy of each always stays.
    /// </summary>
    private IEnumerable<(List<DuplicateFileItem> Copies, string Hash)> CopySets() =>
        Groups.Select(g => (g.Files, g.Hash ?? ""))
            .Concat(SimilarGroups.SelectMany(g => g.Files.Where(f => f.CanTick && f.FullHash is not null)
                .GroupBy(f => f.FullHash!).Select(h => (h.ToList(), h.Key))));

    private async Task DeleteAsync()
    {
        var sets = CopySets().Where(s => s.Copies.Any(f => f.IsChecked)).ToList();
        // Never let every copy go. The copy that stays must still be there: one deleted or changed since the search doesn't count.
        var wipedOut = sets.Where(s => !s.Copies.Any(f => !f.IsChecked && StillThere(f.File))).ToList();
        if (wipedOut.Count > 0)
        {
            Dialogs.Error($"No unticked copy is left in {TargetRun.Plural(wipedOut.Count, "set")}, for example \"{wipedOut[0].Copies[0].Group.Header}\". Leave at least one copy unticked in each set, or search again if files changed since.");
            return;
        }
        // Only ticked files with a matching SHA-256 are ever removed (Ted, 2026-10-23).
        var chosen = sets.SelectMany(s => s.Copies.Where(f => f.IsChecked && f.CanTick).Select(f =>
            (Item: f, Kept: DuplicateFinder.SuggestKeep(s.Copies.Where(k => !k.IsChecked && StillThere(k.File)).Select(k => k.File).ToList()).Path, s.Hash))).ToList();
        if (chosen.Count == 0) return;
        var size = ByteSize.Format(chosen.Sum(c => c.Item.File.Size));
        var toFolder = MoveToFolder && !IsSimple; // Simple always uses the Recycle Bin
        var folder = MoveFolder;
        if (toFolder)
        {
            if (!Dialogs.Delete($"Move {TargetRun.Plural(chosen.Count, "file")} ({size}) to {folder}?\n\nEach file keeps its old drive and folders inside a dated folder there, " +
                                 $"with {DuplicateMover.ReportName} listing the copy that stayed and where each one was. Restore puts any of them back."))
                return;
        }
        else if (!Dialogs.Delete($"Move {TargetRun.Plural(chosen.Count, "file")} ({size}) to the Recycle Bin?",
                     caution: KodiakCleaner.Core.Util.RecycleBinSupport.Caution(chosen.Select(c => c.Item.File.Path)))) return;

        IsBusy = true;
        using var task = BackgroundTasks.Start(this, toFolder ? "Moving Duplicates" : "Moving Files to the Recycle Bin");
        int failed = 0;
        string? batchFolder = null;
        try
        {
            await Task.Run(() =>
            {
                if (toFolder)
                {
                    var (batch, problems) = DuplicateMover.Move(folder, chosen.Select(c => (c.Item.File, c.Kept, c.Hash)).ToList(), DateTime.Now,
                        done => task.Step(done, chosen.Count));
                    batchFolder = batch.Folder;
                    failed = problems.Count;
                    return;
                }
                int done = 0;
                foreach (var (f, _, _) in chosen)
                {
                    task.Step(done++, chosen.Count);
                    try
                    {
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f.File.Path,
                            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
                    {
                        Interlocked.Increment(ref failed);
                    }
                }
            });
            // Files that went are dropped (with their ticks), and sets left with one file leave the list.
            Bulk(() =>
            {
                foreach (var g in Groups.Concat(SimilarGroups))
                    foreach (var f in g.Files.Where(f => f.IsChecked && !System.IO.File.Exists(f.File.Path)).ToList())
                        f.IsChecked = false;
            });
            foreach (var g in Groups.Concat(SimilarGroups)) g.Files.RemoveAll(f => !System.IO.File.Exists(f.File.Path));
            Groups = new ObservableCollection<DuplicateGroupItem>(Groups.Where(g => g.Files.Count >= 2));
            SimilarGroups = new ObservableCollection<DuplicateGroupItem>(SimilarGroups.Where(g => g.Files.Count >= 2));
            RefreshTable();
            OnPropertyChanged(nameof(IdenticalLabel));
            OnPropertyChanged(nameof(SimilarLabel));
            UpdateSelection();
            var where = toFolder ? batchFolder ?? folder : "the Recycle Bin";
            ActivityLog.Write("Duplicate Finder", $"Moved {chosen.Count - failed} file(s) ({size}) to {where}");
            Summary = $"Moved {TargetRun.Plural(chosen.Count - failed, "file")} to {where}." + (failed > 0 ? $" {failed} could not be moved." : "") +
                      (toFolder ? $" {DuplicateMover.ReportName} there lists each one, and Restore puts any of them back." : "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Dialogs.Error($"The files couldn't be moved to {folder}: {e.Message}");
        }
        finally { IsBusy = false; }
    }
}

/// <summary>Where Duplicate Finder's Simple view looks.</summary>
public enum DuplicatePlace { MyFiles, AllDrives, Folder }
