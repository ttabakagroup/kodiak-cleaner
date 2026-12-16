using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A deleted file in the list, with its tick box.</summary>
public sealed class DeletedFileRow(DeletedFile file) : ObservableObject
{
    public DeletedFile File { get; } = file;
    public string Name => File.Name;
    public string Folder => File.Folder;
    public string Kind => File.Extension;
    public long Size => File.Size;
    public string SizeText => ByteSize.Format(File.Size);
    public string Modified => File.ModifiedUtc > DateTime.MinValue ? File.ModifiedUtc.ToLocalTime().ToString("g") : "";
    public string Chance => File.ChanceText;
    public bool CanRecover => File.Chance != RecoveryChance.Overwritten;

    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set { if (CanRecover || !value) Set(ref _isChecked, value); } }

    private string _status = "";
    public string Status { get => _status; set => Set(ref _status, value); }

    public bool Matches(string search) => search.Length == 0 ||
        Name.Contains(search, StringComparison.OrdinalIgnoreCase) || Folder.Contains(search, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A drive Deleted File Recovery can read (NTFS, FAT32 or exFAT, on this PC).</summary>
public sealed record RecoveryDrive(string Root, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Deleted File Recovery (Ted, 2026-12-15): pick an NTFS drive and click Find Deleted Files; the drive's file table is read (administrator,
/// read-only) and deleted files are listed with their chance of coming back. Tick files and Recover Ticked Files saves copies to a folder on
/// another drive. Advanced: show files that are already overwritten. Never writes to the drive being searched.
/// </summary>
public sealed class RecoveryViewModel : ObservableObject, ILoadOnFirstVisit, ITickRows
{
    public RecoveryViewModel()
    {
        View = CollectionViewSource.GetDefaultView(Files);
        View.Filter = o => o is DeletedFileRow r && r.Matches(Search.Trim()) && (ShowOverwritten || r.CanRecover);
        View.SortDescriptions.Add(new SortDescription(nameof(DeletedFileRow.Folder), ListSortDirection.Ascending));
        ScanCommand = new RelayCommand(() => _ = ScanAsync(), () => !IsBusy && Drive is not null);
        RecoverCommand = new RelayCommand(() => _ = RecoverAsync(), () => !IsBusy && Tally.Checked > 0);
        StopCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
        RefreshDrivesCommand = new RelayCommand(LoadDrives, () => !IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open("Deleted File Recovery"));
    }

    public bool SetTicks(IReadOnlyList<object> rows, Func<object, bool> want) =>
        TickRows.Set<DeletedFileRow>(rows, want, (r, on) => r.IsChecked = on, Tally.Bulk);

    public ObservableCollection<DeletedFileRow> Files { get; } = new();
    public ICollectionView View { get; }
    public ObservableCollection<RecoveryDrive> Drives { get; } = new();

    public ICommand ScanCommand { get; }
    public ICommand RecoverCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand RefreshDrivesCommand { get; }
    public ICommand OpenReportsCommand { get; }

    private CheckTally<DeletedFileRow>? _tally;
    private CheckTally<DeletedFileRow> Tally => _tally ??= new(Files, r => r.IsChecked, nameof(DeletedFileRow.IsChecked), () =>
    {
        OnPropertyChanged(nameof(AllChecked));
        OnPropertyChanged(nameof(TickedText));
    });

    public bool? AllChecked
    {
        get => Tally.State;
        set
        {
            bool on = value == true;
            Tally.Bulk(() => { foreach (var r in View.Cast<DeletedFileRow>()) r.IsChecked = on; });
        }
    }

    public string TickedText => Tally.Checked == 0 ? "Tick the files to bring back." : $"{Tally.Checked:N0} ticked.";

    private RecoveryDrive? _drive;
    public RecoveryDrive? Drive { get => _drive; set { Set(ref _drive, value); CommandManager.InvalidateRequerySuggested(); } }

    private string _search = "";
    public string Search { get => _search; set { Set(ref _search, value); View.Refresh(); } }

    private bool _showOverwritten;
    /// <summary>Also list files whose space is already used by other files (only their names are left).</summary>
    public bool ShowOverwritten { get => _showOverwritten; set { Set(ref _showOverwritten, value); View.Refresh(); } }

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private int _percent;
    public int Percent { get => _percent; private set => Set(ref _percent, value); }

    private string _summary = "Pick a drive and click Find Deleted Files. The sooner you look, the more comes back: every new file can take a deleted one's place.";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private string _result = "";
    public string Result { get => _result; private set => Set(ref _result, value); }

    private CancellationTokenSource? _cts;
    private string? _scannedRoot;

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        LoadDrives();
    }

    private void LoadDrives()
    {
        Drives.Clear();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.DriveType is not (DriveType.Fixed or DriveType.Removable) || !DeletedFileRecovery.CanRead(d.DriveFormat)) continue;
                var name = string.IsNullOrWhiteSpace(d.VolumeLabel) ? (d.DriveType == DriveType.Removable ? "USB Drive" : "Local Disk") : d.VolumeLabel;
                Drives.Add(new RecoveryDrive(d.RootDirectory.FullName, $"{name} ({d.Name.TrimEnd('\\')})  ·  {ByteSize.Format(d.TotalSize)}"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        Drive ??= Drives.FirstOrDefault();
    }

    private async Task ScanAsync()
    {
        if (Drive is not { } drive || DeletedFileRecovery.VolumeOf(drive.Root) is not { } volume) return;
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Reading a drive's file table to find deleted files needs administrator rights.");
            return;
        }
        IsBusy = true;
        Percent = 0;
        Result = "";
        _cts = new CancellationTokenSource();
        using var task = BackgroundTasks.Start(this, "Finding Deleted Files");
        task.Stopper = _cts;
        task.SetStep(new TaskStep("recovery.scan", "Reading the drive's file table", "Every entry in the drive's list of files (NTFS), or every folder (FAT32 and exFAT cards and sticks), is checked for ones marked deleted.",
            StepTime.Range(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(3))));
        try
        {
            var progress = new Progress<int>(p => { Percent = p; task.Percent = p; });
            var ct = _cts.Token;
            var found = await Task.Run(() => DeletedFileRecovery.Scan(volume, progress, ct), ct);
            if (found is null) { Summary = "This drive's file table couldn't be read."; ActivityLog.Write("Deleted File Recovery", $"Searched {drive.Root}: {Summary}"); return; }
            var rows = found.Select(f => new DeletedFileRow(f)).ToList();
            Files.Clear();
            using (View.DeferRefresh()) foreach (var r in rows) Files.Add(r);
            _scannedRoot = drive.Root;
            Summary = DeletedFileRecovery.Summary(found);
            ActivityLog.Write("Deleted File Recovery", $"Searched {drive.Root}: {found.Count} deleted files found");
        }
        catch (OperationCanceledException)
        {
            task.Stopped();
            Summary = "Stopped before the search finished.";
            ActivityLog.Write("Deleted File Recovery", $"Searched {drive.Root}: {Summary}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Summary = "The drive couldn't be read: " + e.Message;
            ActivityLog.Write("Deleted File Recovery", $"Searched {drive.Root}: {Summary}");
        }
        finally { IsBusy = false; }
    }

    private async Task RecoverAsync()
    {
        var ticked = Files.Where(r => r.IsChecked).ToList();
        if (ticked.Count == 0 || _scannedRoot is null || DeletedFileRecovery.VolumeOf(_scannedRoot) is not { } volume) return;
        var dialog = new OpenFolderDialog { Title = "Choose a Folder on Another Drive for the Recovered Files" };
        if (dialog.ShowDialog() != true) return;
        if (DeletedFileRecovery.TargetProblem(dialog.FolderName, _scannedRoot) is { } problem)
        {
            Dialogs.Error(problem, "Choose Another Drive");
            return;
        }
        IsBusy = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        using var task = BackgroundTasks.Start(this, "Recovering Files");
        task.Stopper = _cts;
        int done = 0, failed = 0;
        try
        {
            for (int i = 0; i < ticked.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var row = ticked[i];
                task.Step(i, ticked.Count);
                task.SetStep(new TaskStep("recovery.copy", $"File {i + 1} of {ticked.Count}: {row.Name}", "Its clusters are copied from the drive into a new file.",
                    StepTime.Range(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(Math.Max(2, row.Size / 50_000_000)))));
                var target = DeletedFileRecovery.FreeName(dialog.FolderName, row.Name);
                try
                {
                    await Task.Run(() => DeletedFileRecovery.Recover(volume, row.File, target, ct), ct);
                    row.Status = row.File.Chance == RecoveryChance.Good ? "Recovered" : "Recovered, May Be Damaged";
                    row.IsChecked = false;
                    done++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    row.Status = "Didn't Work: " + e.Message;
                    failed++;
                }
            }
            task.Step(ticked.Count, ticked.Count);
        }
        catch (OperationCanceledException) { task.Stopped(); }
        finally
        {
            IsBusy = false;
            Result = $"Recovered {done:N0} file{(done == 1 ? "" : "s")} to {dialog.FolderName}." + (failed > 0 ? $" {failed:N0} couldn't be recovered." : "");
            ActivityLog.Write("Deleted File Recovery", $"Recovered {done} files to {dialog.FolderName}" + (failed > 0 ? $", {failed} failed" : ""));
            // The files you picked and how each went (Ted, 2026-12-15); the search's full list of deleted files is never saved.
            ToolReports.Save("Deleted File Recovery", "Recover Files", new[] { Result, $"From: {_scannedRoot}", "" }
                .Concat(ticked.Select(r => $"  {Path.Combine(r.Folder, r.Name)}: {(r.Status.Length > 0 ? r.Status : "Not Reached")}")));
        }
        if (done > 0) Elevation.OpenFolder(dialog.FolderName);
    }
}
