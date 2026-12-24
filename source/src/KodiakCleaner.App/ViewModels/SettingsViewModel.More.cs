using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Cleaning;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One Your Own Folders row: the folder, what it cleans, and its Remove button.</summary>
public sealed record OwnFolderRow(OwnFolder Folder)
{
    public string Path => OwnFolders.Normalize(Folder.Path);
    public string Pattern => Folder.ShownPattern;
    public string Shown => OwnFolders.IsAll(Folder.Pattern) ? Path : $"{Path}  ({Folder.Pattern.Trim()})";
}

/// <summary>The settings added by the missing-settings audit (Ted, 2026-12-19).</summary>
public sealed partial class SettingsViewModel
{
    // ---- Your Own Folders: Also Clean and Never Clean ----

    public ObservableCollection<OwnFolderRow> AlsoCleanFolders { get; } = new();
    public ObservableCollection<string> NeverCleanFolders { get; } = new();
    public ICommand AddAlsoCleanCommand => _addAlsoClean ??= new RelayCommand(AddAlsoClean);
    public ICommand RemoveAlsoCleanCommand => _removeAlsoClean ??= new RelayCommand<OwnFolderRow>(RemoveAlsoClean);
    public ICommand AddNeverCleanCommand => _addNeverClean ??= new RelayCommand(AddNeverClean);
    public ICommand RemoveNeverCleanCommand => _removeNeverClean ??= new RelayCommand<string>(RemoveNeverClean);
    private ICommand? _addAlsoClean, _removeAlsoClean, _addNeverClean, _removeNeverClean;

    private string _alsoCleanPattern = "";
    /// <summary>Only Files Matching (optional): a pattern such as *.log for the next folder added.</summary>
    public string AlsoCleanPattern { get => _alsoCleanPattern; set { Set(ref _alsoCleanPattern, value); OwnFoldersNote = ""; } }

    private string _ownFoldersNote = "";
    public string OwnFoldersNote { get => _ownFoldersNote; private set { Set(ref _ownFoldersNote, value); OnPropertyChanged(nameof(HasOwnFoldersNote)); } }
    public bool HasOwnFoldersNote => OwnFoldersNote.Length > 0;

    private void LoadOwnFolders()
    {
        AlsoCleanFolders.Clear();
        foreach (var f in S.AlsoClean.OrderBy(f => OwnFolders.Normalize(f.Path), StringComparer.CurrentCultureIgnoreCase)) AlsoCleanFolders.Add(new OwnFolderRow(f));
        NeverCleanFolders.Clear();
        foreach (var p in S.NeverClean.Order(StringComparer.CurrentCultureIgnoreCase)) NeverCleanFolders.Add(p);
    }

    private static string? PickFolder(string title)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    private void AddAlsoClean()
    {
        var pattern = AlsoCleanPattern.Trim();
        if (pattern.IndexOfAny(['|', '>', '\\', '/', ':']) >= 0)
        {
            OwnFoldersNote = "A pattern is a file name with * for any letters, such as *.log or old-*.txt.";
            return;
        }
        if (PickFolder("Choose a Folder to Clean") is not { } path) return;
        if (OwnFolders.Refusal(path, AppContext.BaseDirectory, Settings.Data.Root) is { } why) { OwnFoldersNote = why; return; }
        if (OwnFolders.RunningAsAdmin && OwnFolders.AdminRefusal(path) is { } adminWhy) { OwnFoldersNote = adminWhy; return; }
        if (OwnFolders.IsProtected(path, S.NeverClean))
        {
            OwnFoldersNote = "That folder is in Never Clean below. Remove it there first.";
            return;
        }
        var folder = new OwnFolder(OwnFolders.Normalize(path), pattern.Length == 0 ? "*" : pattern);
        if (S.AlsoClean.Any(f => OwnFolders.Id(f) == OwnFolders.Id(folder))) { OwnFoldersNote = "That folder is in the list already."; return; }
        S.AlsoClean.Add(folder);
        // Ticked in the Cleaner straight away: adding a folder means "clean this".
        if (S.CheckedTargets is { } ticks && !ticks.Contains(OwnFolders.Id(folder))) ticks.Add(OwnFolders.Id(folder));
        S.Save();
        ActivityLog.Write("Cleaner", $"Your Own Folders: added {folder.Path} ({folder.ShownPattern}) to Also Clean.");
        AlsoCleanPattern = "";
        LoadOwnFolders();
        _cleanerOptionsChanged();
    }

    private void RemoveAlsoClean(OwnFolderRow? row)
    {
        if (row is null) return;
        S.AlsoClean.RemoveAll(f => OwnFolders.Id(f) == OwnFolders.Id(row.Folder));
        S.CheckedTargets?.Remove(OwnFolders.Id(row.Folder));
        S.Save();
        ActivityLog.Write("Cleaner", $"Your Own Folders: removed {row.Path} from Also Clean.");
        LoadOwnFolders();
        _cleanerOptionsChanged();
    }

    private void AddNeverClean()
    {
        OwnFoldersNote = "";
        if (PickFolder("Choose a Folder the Cleaner Never Touches") is not { } path) return;
        if (OwnFolders.NeverRefusal(path) is { } why) { OwnFoldersNote = why; return; }
        var full = OwnFolders.Normalize(path);
        if (S.NeverClean.Contains(full, StringComparer.OrdinalIgnoreCase)) { OwnFoldersNote = "That folder is in the list already."; return; }
        S.NeverClean.Add(full);
        S.Save();
        ActivityLog.Write("Cleaner", $"Your Own Folders: added {full} to Never Clean.");
        LoadOwnFolders();
        _cleanerOptionsChanged();
    }

    private void RemoveNeverClean(string? path)
    {
        if (path is null) return;
        S.NeverClean.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        S.Save();
        ActivityLog.Write("Cleaner", $"Your Own Folders: removed {path} from Never Clean.");
        LoadOwnFolders();
        _cleanerOptionsChanged();
    }

    // ---- Cleaning: Skip Programs That Are Open, Keep Recent Files For ----

    public bool SkipOpenPrograms
    {
        get => S.SkipOpenPrograms;
        set => Apply(value, v => S.SkipOpenPrograms = v);
    }

    public IReadOnlyList<KeepDaysOption> KeepRecentChoices { get; } = RecentFiles.Choices.Select(d => new KeepDaysOption(d, RecentFiles.Label(d))).ToList();

    public int KeepRecentDays
    {
        get => S.KeepRecentDays;
        set
        {
            value = RecentFiles.Normalize(value);
            if (S.KeepRecentDays == value) return;
            S.KeepRecentDays = value;
            S.Save();
            _cleanerOptionsChanged();
            OnPropertyChanged();
        }
    }

    /// <summary>Keep Recent Files For only matters while one of the two Keep switches is on.</summary>
    public bool KeepsRecentFiles => S.TempOlderThan24h || S.RecycleBinOlderThan24h;

    // ---- Backups: Keep Backups For, Where They're Kept › Change ----

    public IReadOnlyList<KeepDaysOption> KeepBackupsChoices { get; } = BackupRetention.Choices.Select(d => new KeepDaysOption(d, BackupRetention.Label(d))).ToList();

    public int KeepBackupsDays
    {
        get => S.KeepBackupsDays;
        set
        {
            value = BackupRetention.Normalize(value);
            if (S.KeepBackupsDays == value) return;
            if (value != BackupRetention.Forever && !Dialogs.Delete(
                    $"Delete backups older than {BackupRetention.Label(value).ToLowerInvariant()}? The newest backup in each folder is always kept.",
                    "Keep Backups For", "Undo Center can't undo a change whose backup is gone."))
            {
                OnPropertyChanged();
                return;
            }
            S.KeepBackupsDays = value;
            S.Save();
            _ = Task.Run(BackupKeep.PruneNow);
            OnPropertyChanged();
        }
    }

    public ICommand ChangeDataFolderCommand => _changeDataFolder ??= new RelayCommand(() => MoveDataFolder(null), () => !IsMovingData);
    public ICommand DefaultDataFolderCommand => _defaultDataFolder ??= new RelayCommand(() => MoveDataFolder(Settings.DefaultDataRoot()), () => !IsMovingData && IsDataFolderMoved);
    private ICommand? _changeDataFolder, _defaultDataFolder;
    public bool IsDataFolderMoved => S.DataFolder.Length > 0;

    private bool _isMovingData;
    public bool IsMovingData { get => _isMovingData; private set { Set(ref _isMovingData, value); CommandManager.InvalidateRequerySuggested(); } }
    private string _dataFolderStatus = "";
    public string DataFolderStatus { get => _dataFolderStatus; private set { Set(ref _dataFolderStatus, value); OnPropertyChanged(nameof(HasDataFolderStatus)); } }
    public bool HasDataFolderStatus => DataFolderStatus.Length > 0;

    /// <summary>
    /// Moves Backups, Logs, Reports and the rest to a new folder (null: ask where), then restarts so every part of Kodiak Cleaner uses it.
    /// The usual place is chosen by passing it; Kodiak Cleaner then forgets the moved folder.
    /// </summary>
    private async void MoveDataFolder(string? target)
    {
        DataFolderStatus = "";
        var defaultRoot = Settings.DefaultDataRoot();
        if (target is null)
        {
            if (PickFolder("Choose Where to Keep Backups, Logs and Reports") is not { } picked) return;
            // A picked parent folder gets its own Kodiak Cleaner folder inside, so the files never mix with others.
            target = string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(picked)), Core.Util.DataFolders.FolderName, StringComparison.OrdinalIgnoreCase)
                ? picked : Path.Combine(picked, Core.Util.DataFolders.FolderName);
        }
        var from = Settings.Data.Root;
        if (Core.Util.DataFolders.MoveRefusal(from, target) is { } why) { DataFolderStatus = why; return; }
        if (!Settings.CanWrite(target)) { DataFolderStatus = $"Kodiak Cleaner can't write to {target}."; return; }
        if (!Dialogs.Confirm($"Move backups, logs and reports from {from} to {target}? Kodiak Cleaner restarts when they're moved.")) return;
        if (!MainWindow.ConfirmExit("Restart")) return;
        IsMovingData = true;
        DataFolderStatus = "Moving...";
        var to = target;
        var (moved, stayed) = await Task.Run(() => Core.Util.DataFolders.MoveAll(from, to));
        S.DataFolder = string.Equals(Path.GetFullPath(to), Path.GetFullPath(defaultRoot), StringComparison.OrdinalIgnoreCase) ? "" : to;
        S.Save();
        ActivityLog.Folder = Path.Combine(to, "Logs");
        ActivityLog.Write("Backups", $"Moved {moved:N0} file(s) from {from} to {to}" + (stayed > 0 ? $"; {stayed:N0} stayed behind (in use or already there)." : "."));
        try
        {
            Settings.HoldSaves = true;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Integration.LaunchPath,
                $"{Elevation.RestartedArg} {Integration.PageArgPrefix}backups") { UseShellExecute = true });
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Settings.HoldSaves = false;
            MainWindow.ExitCancelled();
            IsMovingData = false;
            DataFolderStatus = $"Moved. Close and open Kodiak Cleaner to use the new folder ({e.Message}).";
        }
    }

    // ---- General: Remember How Lists Are Sorted ----

    public bool RememberSorts
    {
        get => S.RememberSorts;
        set => Apply(value, v => { S.RememberSorts = v; if (!v) S.Sorts.Clear(); });
    }

    /// <summary>Use Defaults (Ted, 2026-12-19): the always-visible button under the Settings sidebar; the same reset as Reset to Default.</summary>
    public ICommand UseDefaultsCommand => ResetCommand;
}
