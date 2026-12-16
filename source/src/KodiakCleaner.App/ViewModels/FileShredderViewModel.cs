using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A file or folder waiting to be shredded, and how it went.</summary>
public sealed class ShredRow(string path, bool isFolder) : ObservableObject
{
    public string Path { get; } = path;
    public string Name => System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path));
    public string Folder => System.IO.Path.GetDirectoryName(System.IO.Path.TrimEndingDirectorySeparator(Path)) ?? "";
    public bool IsFolder { get; } = isFolder;
    public string Kind => IsFolder ? "Folder" : "File";

    private string _size = "";
    public string Size { get => _size; set => Set(ref _size, value); }

    private string _status = "Ready";
    public string Status { get => _status; set => Set(ref _status, value); }
}

/// <summary>
/// File Shredder (Ted, 2026-12-15): add or drop files and folders (or right-click them in Explorer > Shred with Kodiak Cleaner), then one
/// button writes over and deletes them so they can't be brought back. Advanced: how many passes, and the right-click menu switch.
/// Nothing goes to the Recycle Bin: this tool exists to skip it, so the confirmation is the danger kind and lists what goes.
/// </summary>
public sealed class FileShredderViewModel : ObservableObject, IFileDropTarget
{
    public FileShredderViewModel()
    {
        AddFilesCommand = new RelayCommand(AddFiles, () => !IsBusy);
        AddFolderCommand = new RelayCommand(AddFolder, () => !IsBusy);
        RemoveCommand = new RelayCommand(() => { foreach (var r in Highlighted.ToList()) Items.Remove(r); Update(); }, () => !IsBusy && Highlighted.Count > 0);
        ClearCommand = new RelayCommand(() => { Items.Clear(); Update(); }, () => !IsBusy && Items.Count > 0);
        ShredCommand = new RelayCommand(() => _ = ShredAsync(), () => !IsBusy && Items.Any(r => r.Status != "Shredded"));
        StopCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open(Tool));
        _level = Enum.TryParse<ShredLevel>(Settings.Current.ShredLevel, out var l) ? l : ShredLevel.OnePass;
    }

    public ObservableCollection<ShredRow> Items { get; } = new();
    public ICommand AddFilesCommand { get; }
    public ICommand AddFolderCommand { get; }
    public ICommand RemoveCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand ShredCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand OpenReportsCommand { get; }

    /// <summary>Reports\File Shredder (Ted, 2026-12-16: every tool saves a report).</summary>
    public const string Tool = "File Shredder";

    /// <summary>The highlighted rows, set by the view (Remove from List acts on them).</summary>
    public IReadOnlyList<ShredRow> Highlighted { get; set; } = Array.Empty<ShredRow>();

    public string FlashNote => FileShredder.FlashNote;

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    private int _percent;
    public int Percent { get => _percent; private set => Set(ref _percent, value); }

    private string _summary = "Nothing added yet.";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private string _result = "";
    public string Result { get => _result; private set => Set(ref _result, value); }

    private ShredLevel _level;
    public bool OnePass { get => _level == ShredLevel.OnePass; set { if (value) SetLevel(ShredLevel.OnePass); } }
    public bool ThreePasses { get => _level == ShredLevel.Dod3; set { if (value) SetLevel(ShredLevel.Dod3); } }
    public bool SevenPasses { get => _level == ShredLevel.Dod7; set { if (value) SetLevel(ShredLevel.Dod7); } }

    private void SetLevel(ShredLevel level)
    {
        _level = level;
        Settings.Current.ShredLevel = level.ToString();
        Settings.Current.Save();
        OnPropertyChanged(nameof(OnePass));
        OnPropertyChanged(nameof(ThreePasses));
        OnPropertyChanged(nameof(SevenPasses));
    }

    /// <summary>Shred with Kodiak Cleaner on Explorer's right-click menu for files and folders.</summary>
    public bool RightClickMenu
    {
        get => Settings.Current.ShredMenu;
        set
        {
            try
            {
                Integration.SetShredMenu(value, "turned " + (value ? "on" : "off") + " in File Shredder");
                Settings.Current.ShredMenu = value;
                Settings.Current.Save();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                Dialogs.Error("The right-click menu entry couldn't be changed: " + e.Message);
            }
            OnPropertyChanged();
        }
    }

    private CancellationTokenSource? _cts;

    private void AddFiles()
    {
        var dialog = new OpenFileDialog { Title = "Choose Files to Shred", Multiselect = true };
        if (dialog.ShowDialog() == true) Add(dialog.FileNames);
    }

    private void AddFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Choose a Folder to Shred" };
        if (dialog.ShowDialog() == true) Add(new[] { dialog.FolderName });
    }

    public Task DropAsync(IReadOnlyList<string> paths)
    {
        Add(paths);
        return Task.CompletedTask;
    }

    /// <summary>Adds paths (from the pickers, a drop or the right-click menu); refused ones are named once, never added.</summary>
    public void Add(IEnumerable<string> paths)
    {
        var refused = new List<string>();
        var appFolder = Path.GetDirectoryName(Integration.ExePath);
        foreach (var p in paths)
        {
            if (Items.Any(r => string.Equals(r.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
            if (FileShredder.Refusal(p, appFolder: appFolder) is { } why) { refused.Add($"{p}: {why}"); continue; }
            bool folder = Directory.Exists(p);
            if (!folder && !File.Exists(p)) continue;
            var row = new ShredRow(p, folder);
            Items.Add(row);
            _ = SizeAsync(row);
        }
        Result = "";
        Update();
        if (refused.Count > 0) Dialogs.Info("These can't be shredded:\n\n" + string.Join("\n", refused.Take(10)) + (refused.Count > 10 ? $"\n…and {refused.Count - 10} more" : ""), "Not Added");
    }

    private async Task SizeAsync(ShredRow row)
    {
        var (count, bytes) = await Task.Run(() => { var f = FileShredder.FilesIn(row.Path); return (f.Count, FileShredder.SizeOf(f)); });
        row.Size = row.IsFolder ? $"{ByteSize.Format(bytes)} ({count:N0} files)" : ByteSize.Format(bytes);
    }

    private void Update()
    {
        int files = Items.Count(r => !r.IsFolder), folders = Items.Count(r => r.IsFolder);
        Summary = Items.Count == 0 ? "Nothing added yet." :
            string.Join(" and ", new[] { files > 0 ? $"{files:N0} file{(files == 1 ? "" : "s")}" : "", folders > 0 ? $"{folders:N0} folder{(folders == 1 ? "" : "s")}" : "" }.Where(s => s.Length > 0)) + " ready to shred.";
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task ShredAsync()
    {
        var rows = Items.Where(r => r.Status != "Shredded").ToList();
        if (rows.Count == 0) return;
        var names = string.Join("\n", rows.Take(8).Select(r => "•  " + r.Path)) + (rows.Count > 8 ? $"\n…and {rows.Count - 8} more" : "");
        if (!Dialogs.Delete($"Shred these for good?\n\n{names}\n\nThey're written over and deleted, not moved to the Recycle Bin, so they can't be brought back. " +
                            "Folders are shredded with everything inside them.", "Shred Files")) return;

        IsBusy = true;
        Percent = 0;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var passes = FileShredder.Passes(_level);
        using var task = BackgroundTasks.Start(this, "Shredding Files");
        task.Stopper = _cts;
        var results = new List<ShredResult>();
        bool stopped = false;
        try
        {
            var plan = await Task.Run(() => rows.Select(r => (Row: r, Files: FileShredder.FilesIn(r.Path))).ToList());
            long total = Math.Max(1, plan.Sum(p => FileShredder.SizeOf(p.Files)) * passes.Count), done = 0;
            int fileCount = plan.Sum(p => p.Files.Count);
            task.SetStep(new TaskStep("shredder.files", $"Shredding {fileCount:N0} file{(fileCount == 1 ? "" : "s")}", "Each file is written over, renamed, emptied and deleted.",
                StepTime.Range(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(Math.Max(5, total / 80_000_000)))));
            foreach (var (row, files) in plan)
            {
                ct.ThrowIfCancellationRequested();
                row.Status = "Shredding…";
                var mine = await Task.Run(() =>
                {
                    var list = new List<ShredResult>();
                    foreach (var f in files)
                    {
                        ct.ThrowIfCancellationRequested();
                        list.Add(FileShredder.ShredFile(f, passes, n =>
                        {
                            var d = Interlocked.Add(ref done, n);
                            var pct = (int)Math.Min(100, d * 100 / total); // streams can add a little past the files' sizes
                            if (pct != _percent) System.Windows.Application.Current.Dispatcher.BeginInvoke(() => { Percent = pct; task.Percent = pct; });
                        }, ct));
                    }
                    if (row.IsFolder) FileShredder.RemoveFolders(row.Path);
                    return list;
                }, ct);
                results.AddRange(mine);
                int failed = mine.Count(r => !r.Done);
                bool gone = !File.Exists(row.Path) && !Directory.Exists(row.Path);
                row.Status = failed == 0 && gone ? "Shredded" : failed == 0 ? "Shredded, Folder Kept" : $"{failed:N0} Couldn't Be Shredded: {mine.First(r => !r.Done).Problem}";
            }
            Percent = 100;
            Result = FileShredder.Summary(results);
        }
        catch (OperationCanceledException)
        {
            task.Stopped();
            stopped = true;
            Result = "Stopped. " + FileShredder.Summary(results) + " A file being shredded when you stopped may be partly written over.";
            foreach (var r in rows.Where(r => r.Status == "Shredding…")) r.Status = "Stopped";
        }
        finally
        {
            IsBusy = false;
            ActivityLog.Write(Tool, $"{Result} ({FileShredder.LevelName(_level)})");
            ToolReports.Save(Tool, stopped ? "Shred Files (Stopped)" : "Shred Files", FileShredder.ReportLines(FileShredder.LevelName(_level), results, stopped));
        }
    }
}
