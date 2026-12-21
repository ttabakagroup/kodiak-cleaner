using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Tools › Disc Burner (Ted, 0.9.37: each tool stays separate, so the disc tabs of Archives and Discs became tools of their own).
/// Two parts picked with segments: Disc Image (burn an ISO, erase a rewritable disc, save a disc as an ISO) and Audio CD (make a
/// music CD, copy the songs from one). Both are the same view models the Archives tabs used; their work shows in the corner card
/// as this page's.
/// </summary>
public sealed class DiscBurnerViewModel : ObservableObject, ILoadOnFirstVisit
{
    public DiscBurnerViewModel(Func<string?> openImage)
    {
        Burn = new BurnViewModel(this, openImage);
        Audio = new AudioCdViewModel(this);
    }

    public BurnViewModel Burn { get; }
    public AudioCdViewModel Audio { get; }

    private bool _showAudio;
    /// <summary>Audio CD is open (Disc Image otherwise).</summary>
    public bool ShowAudio
    {
        get => _showAudio;
        set
        {
            if (!Set(ref _showAudio, value)) return;
            OnPropertyChanged(nameof(ShowBurn));
            OnPropertyChanged(nameof(Blurb));
            EnsureLoaded();
        }
    }
    public bool ShowBurn { get => !_showAudio; set => ShowAudio = !value; }

    /// <summary>What the open part does, under the segments.</summary>
    public string Blurb => _showAudio
        ? "Make a music CD that plays in any CD player from your audio files, or copy the songs from a music CD to your PC as MP3, AAC, WMA or WAV files."
        : "Write a disc image (an ISO file) onto a blank CD, DVD or Blu-ray with your PC's disc drive. The disc becomes an exact copy, so a bootable image makes a bootable disc. It also erases rewritable discs and saves a disc as an ISO.";

    public void EnsureLoaded()
    {
        if (_showAudio) Audio.EnsureLoaded();
        else Burn.EnsureLoaded();
    }

    /// <summary>Archives and Discs' Burn button: this page on Disc Image, with the open image picked.</summary>
    public void BurnImage(string? path)
    {
        ShowAudio = false;
        if (path is not null) Burn.ImagePath = path;
    }
}

/// <summary>
/// Tools › Virtual Drives (Ted, 0.9.37; was a tab of Archives and Discs): use an ISO, VHD or VHDX file as if it were a real disc or
/// drive, with Windows' own mounting. The list is read only when Refresh is clicked (Ted, 2026-11-27): opening the page starts nothing.
/// </summary>
public sealed class VirtualDrivesViewModel : ObservableObject, IFileDropTarget
{
    private CancellationTokenSource? _cts;

    public VirtualDrivesViewModel()
    {
        MountImageCommand = new RelayCommand(MountWithDialog, () => !IsBusy);
        RefreshDrivesCommand = new RelayCommand(RefreshDrivesAsync, () => !IsBusy);
        UnmountCommand = new RelayCommand(() => UnmountAsync(HighlightedDrives.ToList()), () => !IsBusy && HighlightedDrives.Count > 0);
        UnmountAllCommand = new RelayCommand(() => UnmountAsync(Mounted.ToList()), () => !IsBusy && Mounted.Count > 0);
        OpenDriveCommand = new RelayCommand(() => OpenDrive(HighlightedDrives.FirstOrDefault()), () => HighlightedDrives.Count == 1 && HighlightedDrives[0].Letter.Length > 0);
        ShowImageCommand = new RelayCommand(() => { if (HighlightedDrives.FirstOrDefault() is { } d && File.Exists(d.ImagePath)) Elevation.ShowInExplorer(d.ImagePath); },
            () => HighlightedDrives.Count == 1);
        BrowseImageCommand = new RelayCommand(() => { if (HighlightedDrives.FirstOrDefault() is { } d) BrowseImage?.Invoke(d.ImagePath); },
            () => !IsBusy && HighlightedDrives.Count == 1 && BrowseImage is not null);
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
    }

    /// <summary>Browse Image: opens the image in Archives and Discs (set by the main window).</summary>
    public Action<string>? BrowseImage { get; set; }

    public ObservableCollection<MountedRow> Mounted { get; } = new();

    private List<MountedRow> _highlightedDrives = new();
    public List<MountedRow> HighlightedDrives
    {
        get => _highlightedDrives;
        set { _highlightedDrives = value; CommandManager.InvalidateRequerySuggested(); }
    }

    public ICommand MountImageCommand { get; }
    public ICommand RefreshDrivesCommand { get; }
    public ICommand UnmountCommand { get; }
    public ICommand UnmountAllCommand { get; }
    public ICommand OpenDriveCommand { get; }
    public ICommand ShowImageCommand { get; }
    public ICommand BrowseImageCommand { get; }
    public ICommand CancelCommand { get; }

    private string _drivesSummary = "Mount an ISO, VHD or VHDX file to use it like a disc or drive. Windows does the mounting; nothing is installed. Click Refresh to list the images mounted now.";
    public string DrivesSummary { get => _drivesSummary; private set => Set(ref _drivesSummary, value); }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { if (Set(ref _isBusy, value)) CommandManager.InvalidateRequerySuggested(); } }

    private string _busyText = "";
    public string BusyText { get => _busyText; private set => Set(ref _busyText, value); }

    /// <summary>Runs one step off the main thread with the page's busy card, the corner card and Cancel; errors are shown in words.</summary>
    private async Task<bool> RunAsync(string title, Func<CancellationToken, Task> work)
    {
        _cts = new CancellationTokenSource();
        IsBusy = true; BusyText = title;
        using var task = BackgroundTasks.Start(this, title);
        task.Stopper = _cts;
        try
        {
            await work(_cts.Token);
            return true;
        }
        catch (OperationCanceledException) { task.Stopped(); return false; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Dialogs.Error(ex is IOException or UnauthorizedAccessException or InvalidDataException ? ex.Message : $"Something unexpected went wrong: {ex.Message}");
            return false;
        }
        finally
        {
            IsBusy = false; BusyText = "";
            _cts.Dispose(); _cts = null;
        }
    }

    private async Task RefreshDrivesAsync()
    {
        List<MountedImage>? list = null;
        await RunAsync("Reading Virtual Drives", async ct => list = await VirtualDrives.ListAsync(ct));
        if (list is null) return;
        Mounted.Clear();
        foreach (var m in list) Mounted.Add(new MountedRow(m));
        DrivesSummary = Mounted.Count == 0
            ? "No disc or disk images are mounted. Mount Image adds one; Windows removes them all when the PC restarts."
            : $"{TargetRun.Plural(Mounted.Count, "image")} mounted. Unmount takes a drive away; the image file itself isn't changed.";
        CommandManager.InvalidateRequerySuggested();
    }

    private void MountWithDialog()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Mount a Disc or Disk Image",
            Filter = "Disc and Disk Images (*.iso;*.vhd;*.vhdx)|*.iso;*.vhd;*.vhdx|All Files (*.*)|*.*",
        };
        if (dialog.ShowDialog() == true) _ = MountAsync(dialog.FileName);
    }

    /// <summary>Mounts an image (also Archives and Discs' Mount button, and a file dropped on the page).</summary>
    public async Task MountAsync(string path)
    {
        if (VirtualDrives.NeedsAdministrator(path) && !Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Windows only lets administrators mount VHD and VHDX files. ISO files mount without it.");
            return;
        }
        if (ArchivesViewModel.SafeDetect(path) is var f && !ArchiveFormats.CanMount(f))
        {
            Dialogs.Error("Windows can only mount ISO, VHD and VHDX files. Open this one in Archives and Discs and use Save As ISO to make a copy Windows can mount.");
            return;
        }
        string? letters = null;
        bool ok = await RunAsync("Mounting " + Path.GetFileName(path), async ct => letters = await VirtualDrives.MountAsync(path, readOnly: true, ct));
        if (!ok) return;
        ActivityLog.Write("Virtual Drives", $"mounted {Path.GetFileName(path)} as {(string.IsNullOrEmpty(letters) ? "a drive" : letters)}");
        await RefreshDrivesAsync();
        if (!string.IsNullOrEmpty(letters)) DrivesSummary = $"Mounted {Path.GetFileName(path)} as {letters}. Open Drive shows its files in File Explorer.";
    }

    private async Task UnmountAsync(IReadOnlyList<MountedRow> rows)
    {
        if (rows.Count == 0) return;
        var names = string.Join(", ", rows.Select(r => r.Letter.Length > 0 ? r.Letter : r.Name));
        bool ok = await RunAsync("Unmounting " + names, async ct =>
        {
            foreach (var r in rows) await VirtualDrives.UnmountAsync(r.ImagePath, ct);
        });
        if (ok) ActivityLog.Write("Virtual Drives", $"unmounted {names}");
        await RefreshDrivesAsync();
    }

    private static void OpenDrive(MountedRow? row)
    {
        if (row is null || row.Letter.Length == 0) return;
        Elevation.OpenFolder(row.Letter + "\\");
    }

    /// <summary>A disc or disk image dropped on the page is mounted.</summary>
    public async Task DropAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 1 && File.Exists(paths[0])) await MountAsync(paths[0]);
    }
}
