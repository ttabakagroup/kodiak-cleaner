using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Tools › Archives and Discs (Ted, 2026-11-26): open, browse, extract, create, edit and convert archives and disc images, and mount
/// disc and disk images as virtual drives with Windows' own mounting. Everything is local; files are only changed on Save.
/// Later phases add disc burning and USB drives as more tabs.
/// </summary>
public sealed class ArchivesViewModel : ObservableObject, IFileDropTarget, ILoadOnFirstVisit, IDisposable
{
    private ArchiveSession? _session;
    private CancellationTokenSource? _cts;
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase) { "" };

    public ArchivesViewModel()
    {
        // Temporary copies made to open files from archives last time.
        Task.Run(ArchiveReader.TidyTemp);
        // Every save writes a step-by-step log here (Ted, 2026-11-26), so a failure can be traced.
        ArchiveLog.Folder = Path.Combine(Settings.Data.Reports, "Archives and Discs");
        foreach (var f in ArchiveFormats.Writable)
            NewFormats.Add(new FormatChoice(ArchiveFormats.Name(f), f));
        foreach (var size in DiscSizes.All) FitTargets.Add(size);
        _fitTarget = DiscSizes.All[1];

        BackgroundTasks.AddPendingSource(PendingWork);
        NewCommand = new RelayCommand<FormatChoice>(f => NewArchive(f.Format));
        OpenCommand = new RelayCommand(OpenWithDialog, () => !IsBusy);
        SaveCommand = new RelayCommand(SaveAsync, () => !IsBusy && _session is { CanEdit: true } s && (s.IsDirty || s.FilePath is null));
        SaveAsCommand = new RelayCommand<FormatChoice>(f => _ = SaveAsAsync(f.Format));
        CloseCommand = new RelayCommand(() => { if (ConfirmLoseChanges()) CloseSession(); }, () => !IsBusy && _session is not null);
        AddFilesCommand = new RelayCommand(AddFiles, () => !IsBusy && CanEdit);
        AddFolderCommand = new RelayCommand(AddFolder, () => !IsBusy && CanEdit);
        NewFolderCommand = new RelayCommand(NewFolder, () => !IsBusy && CanEdit);
        DeleteCommand = new RelayCommand(Delete, () => !IsBusy && CanEdit && Highlighted.Count > 0);
        RenameCommand = new RelayCommand(Rename, () => !IsBusy && CanEdit && Highlighted.Count == 1);
        EditCommand = new RelayCommand(() => EditRowAsync(Highlighted.FirstOrDefault()), () => !IsBusy && CanEdit && Highlighted.Count == 1 && !Highlighted[0].Item.IsFolder);
        CompressCommand = new RelayCommand(CompressAsync, () => !IsBusy);
        OpenLogsCommand = new RelayCommand(() => Elevation.OpenFolder(ArchiveLog.Folder!));
        ExtractCommand = new RelayCommand(() => ExtractAsync(all: false), () => !IsBusy && _session is not null && HasExtractable(all: false));
        ExtractAllCommand = new RelayCommand(() => ExtractAsync(all: true), () => !IsBusy && _session is not null && HasExtractable(all: true));
        OpenItemCommand = new RelayCommand(() => OpenRowAsync(Highlighted.FirstOrDefault()), () => !IsBusy && Highlighted.Count == 1);
        UpCommand = new RelayCommand(() => ShowFolder(Parent(CurrentFolder)), () => CurrentFolder.Length > 0);
        MountOpenCommand = new RelayCommand(MountOpenAsync, () => !IsBusy && _session is { FilePath: not null, IsDirty: false } s && ArchiveFormats.CanMount(s.Format));
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => IsBusy);
        ToggleFolderCommand = new RelayCommand<FolderRow>(ToggleFolder);
        ShowOpenTabCommand = new RelayCommand(() => ShowDrives = false);
        Burn = new BurnViewModel(this, OpenImageFile);
        Usb = new UsbDrivesViewModel(this, OpenImageFile);
        Audio = new AudioCdViewModel(this);
        WindowsImage = new WindowsImageViewModel(this);
        Sectors = new SectorViewerViewModel(this);
        // The toolbar's Burn and Write to USB: the open image goes straight to that tab (a changed one is saved first).
        BurnOpenCommand = new RelayCommand(() => { if (OpenImageFile() is { } f) Burn.ImagePath = f; Tab = "burn"; }, () => !IsBusy);
        UsbOpenCommand = new RelayCommand(() => { if (OpenImageFile() is { } f) { Usb.IsBootable = Usb.IsBootable || _session?.IsBootable == true; Usb.ImagePath = f; } Tab = "usb"; }, () => !IsBusy);

        MountImageCommand = new RelayCommand(MountWithDialog, () => !IsBusy);
        RefreshDrivesCommand = new RelayCommand(RefreshDrivesAsync, () => !IsBusy);
        UnmountCommand = new RelayCommand(() => UnmountAsync(HighlightedDrives.ToList()), () => !IsBusy && HighlightedDrives.Count > 0);
        UnmountAllCommand = new RelayCommand(() => UnmountAsync(Mounted.ToList()), () => !IsBusy && Mounted.Count > 0);
        OpenDriveCommand = new RelayCommand(() => OpenDrive(HighlightedDrives.FirstOrDefault()), () => HighlightedDrives.Count == 1 && HighlightedDrives[0].Letter.Length > 0);
        ShowImageCommand = new RelayCommand(() => { if (HighlightedDrives.FirstOrDefault() is { } d && File.Exists(d.ImagePath)) Elevation.ShowInExplorer(d.ImagePath); },
            () => HighlightedDrives.Count == 1);
        BrowseImageCommand = new RelayCommand(() => { if (HighlightedDrives.FirstOrDefault() is { } d) OpenPath(d.ImagePath); },
            () => !IsBusy && HighlightedDrives.Count == 1);
    }

    // ------------------------------------------------------------------ tabs

    private string _tab = "open";
    /// <summary>The tabs, A to Z after Archives and Images: Audio CD, Burn, Sector Viewer, USB Drives, Virtual Drives, Windows Image.</summary>
    public string Tab
    {
        get => _tab;
        set
        {
            if (!Set(ref _tab, value)) return;
            foreach (var n in new[] { nameof(ShowArchiveBusy), nameof(ShowOpen), nameof(ShowAudio), nameof(ShowBurn), nameof(ShowSectors), nameof(ShowUsb), nameof(ShowDrives), nameof(ShowImage), nameof(TabBlurb), nameof(ShowMore), nameof(MoreText), nameof(MoreTip) })
                OnPropertyChanged(n);
            switch (value)
            {
                // Virtual Drives lists only when Refresh is clicked (Ted, 2026-11-27): opening the tab starts nothing.
                case "audio": Audio.EnsureLoaded(); break;
                case "burn": Burn.EnsureLoaded(); break;
                case "sectors": Sectors.EnsureLoaded(); break;
                case "usb": Usb.EnsureLoaded(); break;
            }
        }
    }
    /// <summary>What the open tab does, in a sentence or two under the tabs (Ted, 2026-11-27: "a brief blurb that explains what the
    /// tool or sub-tool will perform").</summary>
    public string TabBlurb => TabBlurbs.TryGetValue(_tab, out var text) ? text : "";

    internal static readonly IReadOnlyDictionary<string, string> TabBlurbs = new Dictionary<string, string>
    {
        ["open"] = "Look inside archives (ZIP, 7Z, RAR and more) and disc images (ISO, BIN/CUE, VHD and more), and Windows images (WIM, ESD, SWM): take files out, add, change or delete them, or save as another format.",
        ["audio"] = "Make a music CD that plays in any CD player from your audio files, or copy the songs from a music CD to your PC as MP3, AAC, WMA or WAV files.",
        ["burn"] = "Write a disc image (an ISO file) onto a blank CD, DVD or Blu-ray with your PC's disc drive. The disc becomes an exact copy, so a bootable image makes a bootable disc. It also erases rewritable discs and saves a disc as an ISO.",
        ["sectors"] = "Look at the raw contents of a drive or image file, one sector at a time, with boot records and partition tables explained. It only reads; nothing is ever written.",
        ["usb"] = "Turn a USB drive or memory card into a Windows or Linux installer or rescue drive from an ISO or IMG file, put several ISOs on one drive, copy a whole drive, or save one as an image file. The drive is erased first.",
        ["drives"] = "Use an ISO, VHD or VHDX file as if it were a real disc or drive, without writing it to anything. Windows does the mounting, and Unmount takes it away again.",
        ["image"] = "Change a Windows installer's own files: see the editions inside install.wim or install.esd, add drivers, export or remove editions, or split it to fit a FAT32 USB drive.",
    };

    public bool ShowOpen { get => _tab == "open"; set { if (value) Tab = "open"; } }
    public bool ShowAudio { get => _tab == "audio"; set { if (value) Tab = "audio"; } }
    public bool ShowBurn { get => _tab == "burn"; set { if (value) Tab = "burn"; } }
    public bool ShowSectors { get => _tab == "sectors"; set { if (value) Tab = "sectors"; } }
    public bool ShowUsb { get => _tab == "usb"; set { if (value) Tab = "usb"; } }
    public bool ShowDrives { get => _tab == "drives"; set => Tab = value ? "drives" : "open"; }
    public bool ShowImage { get => _tab == "image"; set { if (value) Tab = "image"; } }

    /// <summary>Every tab's name, by key.</summary>
    internal static readonly IReadOnlyDictionary<string, string> TabNames = new Dictionary<string, string>
    {
        ["open"] = "Archives and Images", ["audio"] = "Audio CD", ["burn"] = "Disc Burner", ["sectors"] = "Sector Viewer", ["usb"] = "USB Writer",
        ["drives"] = "Virtual Drives", ["image"] = "Windows Image",
    };

    // Pinned tabs (Ted, 2026-11-29: right-click a tab and Pin it, so it stays in the bar instead of behind More…). Archives and Images
    // is always pinned; the rest show in the bar when pinned and under More… when not, A to Z either way.
    private List<string> _pinned = KodiakCleaner.Core.Util.TabPins.Parse(string.Join(",", Settings.Current.ArchivesPinnedTabs));
    public bool IsPinned(string key) => _pinned.Contains(key);
    public bool PinAudio => IsPinned("audio");
    public bool PinBurn => IsPinned("burn");
    public bool PinSectors => IsPinned("sectors");
    public bool PinUsb => IsPinned("usb");
    public bool PinDrives => IsPinned("drives");
    public bool PinImage => IsPinned("image");
    /// <summary>The tabs not pinned, in order (what More… lists).</summary>
    public IReadOnlyList<string> MoreKeys => KodiakCleaner.Core.Util.TabPins.Order.Where(k => !IsPinned(k)).ToList();
    /// <summary>More… shows only while some tab isn't pinned.</summary>
    public bool HasMore => MoreKeys.Count > 0;

    public void Pin(string key) => SetPins(KodiakCleaner.Core.Util.TabPins.Pin(_pinned, key));
    public void Unpin(string key) => SetPins(KodiakCleaner.Core.Util.TabPins.Unpin(_pinned, key));

    private void SetPins(List<string> pins)
    {
        if (pins.SequenceEqual(_pinned)) return;
        _pinned = pins;
        Settings.Current.ArchivesPinnedTabs = [.. pins];
        Settings.Current.Save();
        foreach (var n in new[] { nameof(PinAudio), nameof(PinBurn), nameof(PinSectors), nameof(PinUsb), nameof(PinDrives), nameof(PinImage),
                     nameof(MoreKeys), nameof(HasMore), nameof(ShowMore), nameof(MoreText), nameof(MoreTip) })
            OnPropertyChanged(n);
    }

    /// <summary>One of the tabs behind More… is open.</summary>
    public bool ShowMore => !IsPinned(_tab);
    /// <summary>"More…", or the open tab's name when it's one of those.</summary>
    public string MoreText => ShowMore && TabNames.TryGetValue(_tab, out var name) ? name : "More…";
    /// <summary>The tabs More… holds, for its tooltip, and how to pin one.</summary>
    public string MoreTip => string.Join(", ", MoreKeys.Select(k => TabNames[k])) + ". Right-click any tab to choose which tabs show in the tab bar.";
    private ICommand? _showTab;
    public ICommand ShowTabCommand => _showTab ??= new RelayCommand<string>(t => { if (t is { Length: > 0 }) Tab = t; });

    public BurnViewModel Burn { get; }
    public UsbDrivesViewModel Usb { get; }
    public AudioCdViewModel Audio { get; }
    public WindowsImageViewModel WindowsImage { get; }
    public SectorViewerViewModel Sectors { get; }

    /// <summary>The open file, when it's saved and is a disc image the Burn and USB tabs can use as it is.</summary>
    private string? OpenImageFile() => _session is { FilePath: { } f, IsDirty: false } s && (ArchiveFormats.IsDiscImage(s.Format) || s.IsBootable) && File.Exists(f) ? f : null;

    public ICommand BurnOpenCommand { get; }
    public ICommand UsbOpenCommand { get; }

    public void EnsureLoaded() { } // nothing is read until something is opened

    // ------------------------------------------------------------------ the open archive

    public ObservableCollection<FormatChoice> NewFormats { get; } = new();
    public ObservableCollection<FolderRow> Folders { get; } = new();
    public ObservableCollection<ArchiveRow> Rows { get; } = new();
    public ObservableCollection<DiscSize> FitTargets { get; } = new();

    public ICommand NewCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand SaveAsCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand AddFilesCommand { get; }
    public ICommand AddFolderCommand { get; }
    public ICommand NewFolderCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand RenameCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand CompressCommand { get; }
    public ICommand OpenLogsCommand { get; }
    public ICommand ExtractCommand { get; }
    public ICommand ExtractAllCommand { get; }
    public ICommand OpenItemCommand { get; }
    public ICommand UpCommand { get; }
    public ICommand MountOpenCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ToggleFolderCommand { get; }
    public ICommand ShowOpenTabCommand { get; }

    // ------------------------------------------------------------------ toolbar groups

    /// <summary>The toolbar group that's open (Ted, 2026-11-27; <see cref="Views.GroupToolbar"/>): one at a time, File at the start
    /// when the groups open in the row; "" = all closed.</summary>
    public string OpenGroup { get => _openGroup; set => Set(ref _openGroup, value ?? ""); }
    private string _openGroup = "file";

    public bool HasSession => _session is not null;
    public bool NoSession => _session is null;
    public bool CanEdit => _session?.CanEdit == true;
    public bool IsReadOnly => _session is { CanEdit: false };

    // The file list's empty message: nothing open yet, or an open folder with nothing in it.
    public string EmptyTitle => HasSession ? "Empty Folder" : "Nothing Open";
    public string EmptyText => !HasSession
        ? "Open an archive or disc image, or drop one here, to see what's inside. New makes an empty one to add files to."
        : CanEdit ? "Add files or folders, or drop them here, then click Save." : "This folder has nothing in it.";
    public string EmptyAction => !HasSession ? "Open" : CanEdit ? "Add Files" : "";
    public ICommand? EmptyCommand => !HasSession ? OpenCommand : CanEdit ? AddFilesCommand : null;
    public bool IsBootable => _session?.IsBootable == true;
    public bool IsDiscImage => _session is not null && (ArchiveFormats.IsDiscImage(_session.Format) || IsBootable);

    public string FileTitle => _session is null ? "Nothing Open" : _session.DisplayName + (_session.IsDirty ? " (Not Saved)" : "");
    public string FormatText => _session is null ? "" : ArchiveFormats.Name(_session.Format)
        + (_session.Reader?.Summary is { } summary ? $" ({summary})" : "")
        + (_session.Reader?.IsEncrypted == true ? ", password protected" : "")
        + (IsReadOnly ? ". Open and extract only: Save As makes a copy you can change." : "");

    private string _currentFolder = "";
    public string CurrentFolder { get => _currentFolder; private set { if (Set(ref _currentFolder, value)) OnPropertyChanged(nameof(PathText)); } }
    /// <summary>The address bar: \ for the top, \sources\boot below it.</summary>
    public string PathText => "\\" + CurrentFolder.Replace('/', '\\');

    private List<ArchiveRow> _highlighted = new();
    /// <summary>The rows picked in the file list (Ctrl-click, Shift-click, drag); buttons and the right-click menu act on them.</summary>
    public List<ArchiveRow> Highlighted
    {
        get => _highlighted;
        set { _highlighted = value; OnPropertyChanged(nameof(SelectionText)); }
    }

    private FolderRow? _selectedFolder;
    public FolderRow? SelectedFolder
    {
        get => _selectedFolder;
        set { if (Set(ref _selectedFolder, value) && value is not null && value.Path != CurrentFolder) ShowFolder(value.Path); }
    }

    public string TotalText => _session is null ? "" :
        (_session.HasUnread ? $"Total {ByteSize.Format(_session.TotalSize)} ({_session.TotalSize:N0} bytes); files are counted once each edition is opened"
            : $"Total {_session.FileCount:N0} file(s), {ByteSize.Format(_session.TotalSize)} ({_session.TotalSize:N0} bytes)");

    public string SelectionText
    {
        get
        {
            if (_session is null) return "";
            if (Highlighted.Count == 0) return $"{Rows.Count:N0} item(s) in this folder";
            long bytes = Highlighted.Sum(r => r.Item.Size);
            return $"Selected {Highlighted.Count:N0} item(s), {ByteSize.Format(bytes)}";
        }
    }

    private DiscSize _fitTarget;
    /// <summary>The disc the Total bar measures against (Ted's screenshot: "DVD 4.7G").</summary>
    public DiscSize FitTarget
    {
        get => _fitTarget;
        set { if (Set(ref _fitTarget, value)) OnFitChanged(); }
    }
    public double FitPercent => _session is null ? 0 : Math.Min(100, 100.0 * _session.TotalSize / FitTarget.Bytes);
    public bool FitsOnDisc => _session is null || _session.TotalSize <= FitTarget.Bytes;
    public bool TooBigForDisc => !FitsOnDisc;
    public string FitText => _session is null ? "" : FitsOnDisc
        ? $"{ByteSize.Format(_session.TotalSize)} of {FitTarget.Label}, {(_session.TotalSize * 100.0 / FitTarget.Bytes):0}%. {ByteSize.Format(FitTarget.Bytes - _session.TotalSize)} free."
        : $"{ByteSize.Format(_session.TotalSize)}: {ByteSize.Format(_session.TotalSize - FitTarget.Bytes)} over {FitTarget.Label} ({(_session.TotalSize * 100.0 / FitTarget.Bytes):0}%)";

    // The bar is drawn as three parts: what fits, what's left, and (in red) how far over the disc it goes. When it's over,
    // the whole bar stands for the total, so the red part shows the share that won't fit.
    public System.Windows.GridLength FitUsedWidth => Star(_session is null ? 0 : Math.Min(_session.TotalSize, FitTarget.Bytes));
    public System.Windows.GridLength FitFreeWidth => Star(_session is null ? 1 : Math.Max(0, FitTarget.Bytes - _session.TotalSize));
    public System.Windows.GridLength FitOverWidth => Star(_session is null ? 0 : Math.Max(0, _session.TotalSize - FitTarget.Bytes));
    private static System.Windows.GridLength Star(long v) => new(v, System.Windows.GridUnitType.Star);

    private void OnFitChanged()
    {
        OnPropertyChanged(nameof(FitPercent));
        OnPropertyChanged(nameof(FitsOnDisc));
        OnPropertyChanged(nameof(TooBigForDisc));
        OnPropertyChanged(nameof(FitText));
        OnPropertyChanged(nameof(FitUsedWidth));
        OnPropertyChanged(nameof(FitFreeWidth));
        OnPropertyChanged(nameof(FitOverWidth));
    }

    private void SessionChanged()
    {
        foreach (var n in new[] { nameof(HasSession), nameof(NoSession), nameof(CanEdit), nameof(IsReadOnly), nameof(IsBootable), nameof(IsDiscImage),
                     nameof(FileTitle), nameof(FormatText), nameof(TotalText), nameof(SelectionText),
                     nameof(EmptyTitle), nameof(EmptyText), nameof(EmptyAction), nameof(EmptyCommand) })
            OnPropertyChanged(n);
        OnFitChanged();
        CommandManager.InvalidateRequerySuggested();
    }

    // ------------------------------------------------------------------ busy and progress

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { if (Set(ref _isBusy, value)) { OnPropertyChanged(nameof(ShowArchiveBusy)); CommandManager.InvalidateRequerySuggested(); } } }

    /// <summary>The archive's own progress card shows on its two tabs; the other tabs show their own.</summary>
    public bool ShowArchiveBusy => _isBusy && (ShowOpen || ShowDrives);

    private double _progress;
    public double Progress { get => _progress; private set => Set(ref _progress, value); }

    private string _busyText = "";
    public string BusyText { get => _busyText; private set => Set(ref _busyText, value); }

    /// <summary>Runs a long step off the main thread with the page's progress bar, the corner card and Cancel.</summary>
    private async Task<bool> RunAsync(string title, Func<RunningTask, CancellationToken, Task> work, ArchiveLog? log = null)
    {
        _cts = new CancellationTokenSource();
        IsBusy = true; BusyText = title; Progress = 0;
        using var task = BackgroundTasks.Start(this, title);
        try
        {
            await work(task, _cts.Token);
            return true;
        }
        catch (OperationCanceledException) { log?.Line("Cancelled"); Notice = "Stopped. Nothing was left half-written."; return false; }
        catch (PasswordNeededException) { throw; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Windows' image builder gives only a code (0xC0AAB132); say it in words. The log keeps the code and every step.
            log?.Error(ex);
            var message = ex is System.Runtime.InteropServices.COMException com ? ImapiImage.Explain(com.HResult, com.Message)
                : ex is ArchiveException or IOException or UnauthorizedAccessException or InvalidDataException ? ex.Message
                : $"Something unexpected went wrong: {ex.Message}";
            if (log?.FilePath is { } logFile && File.Exists(logFile))
            {
                var choice = Dialogs.Choose(MessageKind.Problem, "Something Needs Attention",
                    message + "\n\nThe log has every step and the exact error. The original file wasn't changed.", null, ["Open Log", "OK"], 1, 1);
                if (choice == 0) Shell.OpenFile(logFile);
            }
            else Dialogs.Error(message);
            return false;
        }
        finally
        {
            IsBusy = false; BusyText = ""; Progress = 0;
            _cts.Dispose(); _cts = null;
        }
    }

    private void Report(RunningTask task, double fraction)
    {
        var pct = Math.Clamp(fraction * 100, 0, 100);
        task.Percent = pct;
        App.Current.Dispatcher.BeginInvoke(() => Progress = pct);
    }

    private string _notice = "";
    /// <summary>One line under the list about what just happened ("Extracted 12 files to ...").</summary>
    public string Notice { get => _notice; private set { if (Set(ref _notice, value)) OnPropertyChanged(nameof(HasNotice)); } }
    public bool HasNotice => _notice.Length > 0;

    // ------------------------------------------------------------------ open, new, close

    private void NewArchive(ArchiveFormat format)
    {
        if (!ConfirmLoseChanges()) return;
        CloseSession();
        _session = ArchiveSession.New(format);
        ShowDrives = false;
        Notice = format == ArchiveFormat.Iso
            ? "Add files and folders, then Save. A disc image can hold up to the size picked at the bottom right."
            : "Add files and folders, then Save.";
        Reload("");
    }

    private void OpenWithDialog()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Open an Archive or Disc Image", Filter = ArchiveFormats.OpenFilter };
        if (dialog.ShowDialog() == true) _ = OpenPathAsync(dialog.FileName);
    }

    private void OpenPath(string path) => _ = OpenPathAsync(path);

    /// <summary>Opens a file, asking for a password when it has one. Reading the list happens off the main thread.</summary>
    public async Task OpenPathAsync(string path, string? password = null)
    {
        if (!ConfirmLoseChanges()) return;
        ArchiveSession? opened = null;
        try
        {
            await RunAsync("Opening " + Path.GetFileName(path), async (_, _) =>
                opened = await Task.Run(() => ArchiveSession.Open(path, password)));
        }
        catch (PasswordNeededException ex)
        {
            var given = TextPrompt.Ask("Password Needed", $"{ex.Message} Type the password for '{Path.GetFileName(path)}'.");
            if (!string.IsNullOrEmpty(given)) await OpenPathAsync(path, given);
            return;
        }
        if (opened is null) return;
        CloseSession();
        _session = opened;
        ShowDrives = false;
        _expanded.Clear(); _expanded.Add("");
        Notice = _session.IsBootable ? "This disc image can start a PC. Saving it as an ISO keeps it bootable." : "";
        Reload("");
    }

    private void CloseSession()
    {
        StopEditing();
        _session?.Dispose();
        _session = null;
        Folders.Clear(); Rows.Clear();
        Highlighted = new();
        CurrentFolder = "";
        Notice = "";
        SessionChanged();
    }

    /// <summary>Asks before throwing away changes that weren't saved: Save, Don't Save (No) or Cancel.</summary>
    private bool ConfirmLoseChanges()
    {
        if (_session is not { IsDirty: true } s) return true;
        var answer = Dialogs.YesNoCancel($"Save the changes to {s.DisplayName} first?", "Save Changes");
        if (answer is null) return false;
        if (answer == false) return true;
        _ = SaveAsync();
        return false;
    }

    // ------------------------------------------------------------------ browsing

    private void Reload(string folder)
    {
        if (_session is null) return;
        if (!_session.FolderExists(folder)) folder = "";
        BuildFolders();
        ShowFolder(folder);
        SessionChanged();
    }

    private void BuildFolders()
    {
        Folders.Clear();
        if (_session is null) return;
        var top = new FolderRow("", _session.DisplayName, 0, _session.HasSubfolders(""), true);
        Folders.Add(top);
        void AddChildren(string parent, int depth)
        {
            foreach (var f in _session.Children(parent).Where(i => i.IsFolder))
            {
                bool open = _expanded.Contains(f.Path);
                Folders.Add(new FolderRow(f.Path, f.Name, depth, _session.HasSubfolders(f.Path), open));
                if (open) AddChildren(f.Path, depth + 1);
            }
        }
        AddChildren("", 1);
    }

    private void ToggleFolder(FolderRow row)
    {
        if (row.Path.Length == 0 || !row.HasChildren) return;
        // An edition of a Windows image not read yet: read it, then show it unfolded.
        if (_session?.NeedsRead(row.Path) == true) { _ = ReadThenShowAsync(row.Path); return; }
        if (!_expanded.Add(row.Path)) _expanded.Remove(row.Path);
        BuildFolders();
        _selectedFolder = Folders.FirstOrDefault(f => f.Path == CurrentFolder);
        OnPropertyChanged(nameof(SelectedFolder));
    }

    /// <summary>
    /// Reads a folder whose contents are read on first opening (an edition of a Windows image, 100,000 files or more) off the
    /// main thread, then shows it.
    /// </summary>
    private async Task ReadThenShowAsync(string folder)
    {
        if (_session is not { } session || IsBusy) return;
        var name = folder.Contains('/') ? folder[..folder.IndexOf('/')] : folder;
        if (!await RunAsync("Reading " + (name.Length == 0 ? session.DisplayName : name), (_, ct) => Task.Run(() => session.Read(folder, false, ct), ct))) return;
        if (_session != session) return;
        _expanded.Add(folder);
        BuildFolders();
        ShowFolder(folder);
        SessionChanged();
    }

    private void ShowFolder(string folder)
    {
        if (_session is null) return;
        if (_session.NeedsRead(folder)) { _ = ReadThenShowAsync(folder); return; }
        // Opening a folder unfolds its parents in the tree.
        for (var p = folder; p.Length > 0; p = Parent(p)) _expanded.Add(p);
        if (!Folders.Any(f => f.Path == folder)) BuildFolders();
        CurrentFolder = folder;
        Rows.Clear();
        foreach (var item in _session.Children(folder)) Rows.Add(new ArchiveRow(item));
        Highlighted = new();
        _selectedFolder = Folders.FirstOrDefault(f => string.Equals(f.Path, folder, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(SelectedFolder));
        OnPropertyChanged(nameof(SelectionText));
        CommandManager.InvalidateRequerySuggested();
    }

    private static string Parent(string path) => path.Contains('/') ? path[..path.LastIndexOf('/')] : "";

    /// <summary>Double-click: a folder opens; a file is copied to a temporary folder and opened with its usual program (read only).</summary>
    public async Task OpenRowAsync(ArchiveRow? row)
    {
        if (row is null || _session is null) return;
        if (row.Item.IsFolder) { ShowFolder(row.Item.Path); return; }
        if (row.Item.DiskPath is { } disk) { Shell.OpenFile(disk); return; }
        var reader = _session.Reader;
        if (reader is null) return;
        string? temp = null;
        await RunAsync("Opening " + row.Name, async (_, ct) => temp = await Task.Run(() => reader.ExtractToTemp(row.Item, ct), ct));
        if (temp is not null) Shell.OpenFile(temp);
    }

    // ------------------------------------------------------------------ edit a file in place

    /// <summary>The copies being edited in other programs, each watched until the archive closes.</summary>
    private readonly List<EditWatch> _edits = new();

    private sealed class EditWatch(ArchiveSession session, string temp, string into, FileSystemWatcher watcher) : IDisposable
    {
        public ArchiveSession Session { get; } = session;
        public string Temp { get; } = temp;
        /// <summary>The archive folder the file sits in, so the changed copy replaces it there.</summary>
        public string Into { get; set; } = into;
        public DateTime Stamp { get; set; } = File.GetLastWriteTimeUtc(temp);
        public long Length { get; set; } = new FileInfo(temp).Length;
        public System.Windows.Threading.DispatcherTimer? Settle { get; set; }
        public void Dispose() { watcher.Dispose(); Settle?.Stop(); }
    }

    /// <summary>
    /// Right-click › Edit: copies the file out to a private temporary folder and opens it to change (text in Notepad). Each time
    /// it's saved there, the new copy replaces the one in the archive, written on the archive's own Save. An added file is copied
    /// first too, so the original on disk is never changed.
    /// </summary>
    public async Task EditRowAsync(ArchiveRow? row)
    {
        if (row is null || row.Item.IsFolder || _session is not { CanEdit: true } session) return;
        var item = row.Item;
        var existing = _edits.FirstOrDefault(e => e.Session == session && string.Equals(EntryOf(e), item.Path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null && File.Exists(existing.Temp)) { Shell.EditFile(existing.Temp); return; }

        string? temp = null;
        if (item.DiskPath is { } disk)
        {
            try
            {
                var folder = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", "edit-" + Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(folder);
                temp = Path.Combine(folder, item.Name);
                File.Copy(disk, temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Dialogs.Error($"'{item.Name}' couldn't be copied to edit: {ex.Message}");
                return;
            }
        }
        else if (session.Reader is { } reader)
            await RunAsync("Opening " + item.Name, async (_, ct) => temp = await Task.Run(() => reader.ExtractToTemp(item, ct), ct));
        if (temp is null || _session != session) return;
        // A copy out of the archive keeps its read-only mark; take it off so the editor can save.
        try { File.SetAttributes(temp, File.GetAttributes(temp) & ~FileAttributes.ReadOnly); } catch (IOException) { }

        var watcher = new FileSystemWatcher(Path.GetDirectoryName(temp)!, Path.GetFileName(temp))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
        };
        var watch = new EditWatch(session, temp, item.Parent, watcher);
        // Editors save in bursts (or write a new file and swap it in), so wait for half a second of quiet before reading it.
        void Changed(object? _, FileSystemEventArgs __) => App.Current.Dispatcher.BeginInvoke(() =>
        {
            watch.Settle ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(500), System.Windows.Threading.DispatcherPriority.Background, (t, _) =>
            {
                ((System.Windows.Threading.DispatcherTimer)t!).Stop();
                TakeEdit(watch);
            }, App.Current.Dispatcher);
            watch.Settle.Stop();
            watch.Settle.Start();
        });
        watcher.Changed += Changed;
        watcher.Created += Changed;
        watcher.Renamed += (s, e) => Changed(s, e);
        watcher.EnableRaisingEvents = true;
        _edits.Add(watch);
        Notice = $"'{item.Name}' is open to edit. Save it there, then click Save here to put the change into {session.DisplayName}.";
        Shell.EditFile(temp);
    }

    /// <summary>
    /// Asked when Kodiak Cleaner is closing (Ted, 2026-11-27): an archive with changes not saved, and files from it still open in an
    /// editor (a window whose title names the file), or saved there but not taken in yet.
    /// </summary>
    private IEnumerable<string> PendingWork()
    {
        if (_session is null) yield break;
        // A save in the editor that hasn't been noticed yet (the half second of quiet) goes in now, so it's counted.
        foreach (var e in _edits.ToList()) TakeEdit(e);
        if (_session.IsDirty) yield return $"Changes to {_session.DisplayName} aren't saved";
        var names = _edits.Where(e => e.Session == _session && File.Exists(e.Temp)).Select(e => Path.GetFileName(e.Temp)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0) yield break;
        foreach (var (name, program) in EditorsOpen(names))
            yield return $"'{name}' is still open to edit in {program}";
    }

    /// <summary>The files (by name) that still have a window open in another program, with that program's name.</summary>
    private static List<(string Name, string Program)> EditorsOpen(List<string> names)
    {
        var open = new List<(string, string)>();
        int me = Environment.ProcessId;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id == me || p.MainWindowHandle == IntPtr.Zero) continue;
                    var title = p.MainWindowTitle;
                    if (string.IsNullOrEmpty(title)) continue;
                    foreach (var n in names)
                        if (title.Contains(n, StringComparison.OrdinalIgnoreCase) && !open.Any(o => string.Equals(o.Item1, n, StringComparison.OrdinalIgnoreCase)))
                            open.Add((n, ProgramName(p)));
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return open;
    }

    private static string ProgramName(Process p)
    {
        try
        {
            var desc = p.MainModule?.FileVersionInfo.FileDescription;
            if (!string.IsNullOrWhiteSpace(desc)) return desc.Trim();
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return p.ProcessName.Length > 0 ? char.ToUpperInvariant(p.ProcessName[0]) + p.ProcessName[1..] : p.ProcessName;
    }

    /// <summary>The path the edited copy goes to inside the archive.</summary>
    private static string EntryOf(EditWatch e) => (e.Into.Length == 0 ? "" : e.Into + "/") + Path.GetFileName(e.Temp);

    /// <summary>The edited copy was saved: when it really changed, it replaces the file in the archive.</summary>
    private void TakeEdit(EditWatch watch)
    {
        if (_session != watch.Session || !_edits.Contains(watch) || !_session.CanEdit) return;
        FileInfo info;
        try { info = new FileInfo(watch.Temp); if (!info.Exists) return; }
        catch (IOException) { return; }
        if (info.LastWriteTimeUtc == watch.Stamp && info.Length == watch.Length) return;
        watch.Stamp = info.LastWriteTimeUtc;
        watch.Length = info.Length;
        // The folder may have been renamed or deleted since; put it back where it was, or at the top when it's gone.
        if (!_session.FolderExists(watch.Into)) watch.Into = "";
        try { _session.Add(new[] { watch.Temp }, watch.Into); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = $"'{info.Name}' changed, but couldn't be read yet ({ex.Message}). Save it again to retry.";
            return;
        }
        Notice = $"'{info.Name}' changed. Click Save to put the change into {_session.DisplayName}.";
        Reload(CurrentFolder);
    }

    private void StopEditing()
    {
        foreach (var e in _edits) e.Dispose();
        _edits.Clear();
    }

    // ------------------------------------------------------------------ editing

    private void AddFiles()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Add Files", Multiselect = true, Filter = "All Files (*.*)|*.*" };
        if (dialog.ShowDialog() == true) AddPaths(dialog.FileNames);
    }

    private void AddFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Add a Folder", Multiselect = true };
        if (dialog.ShowDialog() == true) AddPaths(dialog.FolderNames);
    }

    private void AddPaths(IReadOnlyList<string> paths)
    {
        if (_session is null) return;
        if (_session.FilePath is { } own && paths.Any(p => string.Equals(Path.GetFullPath(p), Path.GetFullPath(own), StringComparison.OrdinalIgnoreCase)))
        {
            Dialogs.Error("An archive can't contain itself.");
            return;
        }
        int n = _session.Add(paths, CurrentFolder);
        Notice = $"Added {n:N0} file(s). They're copied in when you click Save.";
        Reload(CurrentFolder);
    }

    private void NewFolder()
    {
        if (_session is null) return;
        var name = TextPrompt.Ask("New Folder", "Name the new folder.", "New Folder");
        if (string.IsNullOrWhiteSpace(name)) return;
        if (_session.NewFolder(CurrentFolder, name.Trim()) is null)
        {
            Dialogs.Error("A folder can't have that name here (it's taken, or has characters Windows doesn't allow).");
            return;
        }
        Reload(CurrentFolder);
    }

    private void Delete()
    {
        if (_session is null || Highlighted.Count == 0) return;
        var what = Highlighted.Count == 1 ? $"'{Highlighted[0].Name}'" : $"{Highlighted.Count} items";
        if (!Dialogs.Confirm($"Take {what} out of {_session.DisplayName}? Nothing changes in the file until you click Save.", "Delete from Archive")) return;
        _session.Delete(Highlighted.Select(r => r.Item).ToList());
        Notice = $"Deleted {what}. Click Save to write the change, or close without saving to keep the file as it was.";
        Reload(CurrentFolder);
    }

    /// <summary>Right-click › Rename or F2: a new name for the highlighted file or folder, written on Save.</summary>
    private void Rename()
    {
        if (_session is null || Highlighted.Count != 1) return;
        var item = Highlighted[0].Item;
        var name = TextPrompt.Ask("Rename", $"Type a new name for '{item.Name}'.", item.Name);
        if (name is null || name.Trim() == item.Name) return;
        if (_session.Rename(item, name) is null)
        {
            Dialogs.Error("That name can't be used here: it's empty, already taken in this folder, or has characters Windows doesn't allow (\\ / : * ? \" < > |).");
            return;
        }
        Notice = $"Renamed '{item.Name}' to '{name.Trim()}'. Click Save to write the change.";
        Reload(CurrentFolder);
    }

    /// <summary>
    /// Compress: makes a ZIP. With something open it saves a compressed ZIP copy of it; with nothing open it asks for files and
    /// puts them in a new ZIP.
    /// </summary>
    private async Task CompressAsync()
    {
        if (_session is not null) { await SaveAsAsync(ArchiveFormat.Zip); return; }
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Pick Files to Compress", Multiselect = true, Filter = "All Files (*.*)|*.*" };
        if (dialog.ShowDialog() != true) return;
        _session = ArchiveSession.New(ArchiveFormat.Zip);
        ShowDrives = false;
        AddPaths(dialog.FileNames);
        await SaveAsAsync(ArchiveFormat.Zip);
    }

    private async Task SaveAsync()
    {
        if (_session is null) return;
        if (_session.FilePath is null) { await SaveAsAsync(_session.Format); return; }
        await SaveToAsync(_session.FilePath, _session.Format);
    }

    /// <summary>Save As and Convert: a copy in another format (or the same one under a new name).</summary>
    private async Task SaveAsAsync(ArchiveFormat format)
    {
        if (_session is null) return;
        var baseName = _session.FilePath is null ? "New Archive" : StripExtensions(Path.GetFileName(_session.FilePath));
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = $"Save As {ArchiveFormats.Name(format)}",
            Filter = ArchiveFormats.SaveFilter(format),
            FileName = baseName + ArchiveFormats.Extension(format),
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (_session.FilePath is { } own) dialog.InitialDirectory = Path.GetDirectoryName(own);
        if (dialog.ShowDialog() != true) return;
        await SaveToAsync(dialog.FileName, format);
    }

    private static string StripExtensions(string name)
    {
        foreach (var two in new[] { ".tar.gz", ".tar.bz2", ".tar.xz" })
            if (name.EndsWith(two, StringComparison.OrdinalIgnoreCase)) return name[..^two.Length];
        return Path.GetFileNameWithoutExtension(name);
    }

    private async Task SaveToAsync(string target, ArchiveFormat format)
    {
        var session = _session;
        if (session is null) return;
        if (format == ArchiveFormat.Iso && session.TotalSize > FitTarget.Bytes && FitTarget != DiscSizes.All[^1])
            Notice = $"Note: this is bigger than {FitTarget.Label}, so it won't fit on that disc. It's fine as an image file.";
        var folder = CurrentFolder;
        using var log = ArchiveLog.Start("Save " + Path.GetFileName(target));
        bool ok = await RunAsync($"Saving {Path.GetFileName(target)}", (task, ct) =>
            Task.Run(() => session.SaveAs(target, format, keepBoot: true, new Progress<double>(p => Report(task, p)), ct, log), ct), log);
        if (!ok) { Reload(folder); return; }
        ActivityLog.Write("Archives and Discs", $"saved {Path.GetFileName(target)} ({ArchiveFormats.Name(format)}, {session.FileCount} files, {ByteSize.Format(new FileInfo(target).Length)})");
        Notice = format == session.Format && string.Equals(session.FilePath, target, StringComparison.OrdinalIgnoreCase)
            ? $"Saved {Path.GetFileName(target)}."
            : $"Saved a copy as {Path.GetFileName(target)}.";
        Reload(folder);
    }

    // ------------------------------------------------------------------ extracting

    private bool HasExtractable(bool all) => all ? _session?.FileCount > 0 || _session?.HasUnread == true : Highlighted.Count > 0 || Rows.Count > 0;

    /// <summary>Extract: the highlighted items (or this folder's contents when nothing is highlighted); Extract All: everything.</summary>
    private async Task ExtractAsync(bool all)
    {
        if (_session is null) return;
        var reader = _session.Reader;
        var picked = all ? _session.Items.Where(i => i.Parent.Length == 0).ToList()
            : (Highlighted.Count > 0 ? Highlighted.Select(r => r.Item) : Rows.Select(r => r.Item)).ToList();
        // Editions of a Windows image not opened yet are read first, so their files can be listed.
        var unread = picked.Where(p => p.IsFolder && _session.NeedsRead(p.Path, inside: true)).Select(p => p.Path).ToList();
        if (unread.Count > 0)
        {
            var session = _session;
            if (!await RunAsync("Reading the Editions", (_, ct) => Task.Run(() => { foreach (var f in unread) session.Read(f, inside: true, ct); }, ct))) return;
            if (_session != session) return;
            var paths = picked.Select(p => p.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            picked = _session.Items.Where(i => paths.Contains(i.Path)).ToList();
            Reload(CurrentFolder);
        }
        var files = ArchiveTree.FilesUnder(_session.Items, picked).Where(f => !f.IsAdded).ToList();
        if (reader is null || files.Count == 0)
        {
            Dialogs.Info("Those files were added since the archive was opened, so they're already on this PC. Save first to extract from the archive.");
            return;
        }
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose Where to Extract To" };
        if (_session.FilePath is { } own) dialog.InitialDirectory = Path.GetDirectoryName(own);
        if (dialog.ShowDialog() != true) return;
        var target = dialog.FolderName;
        var from = all ? "" : CurrentFolder;

        // Ask once about files that are already there.
        int clashes = files.Count(f => ArchiveTree.SafeTarget(target, from.Length > 0 && f.Path.StartsWith(from + "/", StringComparison.OrdinalIgnoreCase) ? f.Path[(from.Length + 1)..] : f.Path) is { } t && File.Exists(t));
        bool overwrite = false;
        if (clashes > 0)
        {
            var answer = Dialogs.YesNoCancel($"{clashes:N0} of these file(s) are already in that folder. Replace them? (No keeps the files that are there and extracts the rest.)", "Files Already There");
            if (answer is null) return;
            overwrite = answer == true;
        }
        long total = Math.Max(1, files.Sum(f => f.Size));
        List<string>? written = null;
        using var log = ArchiveLog.Start("Extract from " + _session.DisplayName);
        log.Line($"Extracting {files.Count:N0} files ({total:N0} bytes) from {_session.FilePath} to {target}, replace existing: {overwrite}");
        bool ok = await RunAsync($"Extracting {files.Count:N0} File(s)", (task, ct) => Task.Run(() =>
            written = reader.Extract(files, target, from, overwrite, new Progress<long>(n => Report(task, (double)n / total)), ct), ct), log);
        if (ok) log.Line($"Extracted {written?.Count ?? 0:N0} files");
        if (!ok || written is null) return;
        ActivityLog.Write("Archives and Discs", $"extracted {written.Count} file(s) from {_session.DisplayName} to {target}");
        Notice = $"Extracted {written.Count:N0} file(s) to {target}." + (written.Count < files.Count ? $" {files.Count - written.Count:N0} already there were kept." : "");
        if (written.Count > 0) Elevation.OpenFolder(target);
    }

    // ------------------------------------------------------------------ dropping files on the page

    public async Task DropAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        // One archive dropped with nothing editable open: open it. Otherwise the drop adds to the open archive.
        bool oneArchive = paths.Count == 1 && File.Exists(paths[0]) && SafeDetect(paths[0]) != ArchiveFormat.Unknown;
        if (ShowDrives && oneArchive && ArchiveFormats.CanMount(SafeDetect(paths[0]))) { await MountAsync(paths[0]); return; }
        if (oneArchive && (_session is null || !_session.CanEdit || !_session.IsDirty && _session.FileCount == 0 && _session.FilePath is not null))
        {
            await OpenPathAsync(paths[0]);
            return;
        }
        if (_session is null) _session = ArchiveSession.New(ArchiveFormat.Zip);
        if (!_session.CanEdit)
        {
            Dialogs.Error($"{ArchiveFormats.Name(_session.Format)} files can't be changed. Use Save As to make a ZIP or ISO copy first.");
            return;
        }
        ShowDrives = false;
        AddPaths(paths);
    }

    private static ArchiveFormat SafeDetect(string path)
    {
        try { return ArchiveFormats.Detect(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ArchiveFormat.Unknown; }
    }

    // ------------------------------------------------------------------ virtual drives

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

    private string _drivesSummary = "Mount an ISO, VHD or VHDX file to use it like a disc or drive. Windows does the mounting; nothing is installed. Click Refresh to list the images mounted now.";
    public string DrivesSummary { get => _drivesSummary; private set => Set(ref _drivesSummary, value); }

    private async Task RefreshDrivesAsync()
    {
        List<MountedImage>? list = null;
        await RunAsync("Reading Virtual Drives", async (_, ct) => list = await VirtualDrives.ListAsync(ct));
        if (list is null) return;
        Mounted.Clear();
        foreach (var m in list) Mounted.Add(new MountedRow(m));
        DrivesSummary = Mounted.Count == 0
            ? "No disc or disk images are mounted. Mount Image adds one; Windows removes them all when the PC restarts."
            : $"{Mounted.Count} image(s) mounted. Unmount takes a drive away; the image file itself isn't changed.";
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

    private Task MountOpenAsync() => _session?.FilePath is { } p ? MountAsync(p) : Task.CompletedTask;

    private async Task MountAsync(string path)
    {
        if (VirtualDrives.NeedsAdministrator(path) && !Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Windows only lets administrators mount VHD and VHDX files. ISO files mount without it.");
            return;
        }
        if (SafeDetect(path) is var f && !ArchiveFormats.CanMount(f))
        {
            Dialogs.Error("Windows can only mount ISO, VHD and VHDX files. Open this one and use Save As ISO to make a copy Windows can mount.");
            return;
        }
        string? letters = null;
        bool ok = await RunAsync("Mounting " + Path.GetFileName(path), async (_, ct) => letters = await VirtualDrives.MountAsync(path, readOnly: true, ct));
        if (!ok) return;
        ActivityLog.Write("Archives and Discs", $"mounted {Path.GetFileName(path)} as {(string.IsNullOrEmpty(letters) ? "a drive" : letters)}");
        Notice = string.IsNullOrEmpty(letters) ? $"Mounted {Path.GetFileName(path)}." : $"Mounted {Path.GetFileName(path)} as {letters}";
        ShowDrives = true;
        await RefreshDrivesAsync();
        if (!string.IsNullOrEmpty(letters)) DrivesSummary = $"Mounted {Path.GetFileName(path)} as {letters}. Open Drive shows its files in File Explorer.";
    }

    private async Task UnmountAsync(IReadOnlyList<MountedRow> rows)
    {
        if (rows.Count == 0) return;
        var names = string.Join(", ", rows.Select(r => r.Letter.Length > 0 ? r.Letter : r.Name));
        bool ok = await RunAsync("Unmounting " + names, async (_, ct) =>
        {
            foreach (var r in rows) await VirtualDrives.UnmountAsync(r.ImagePath, ct);
        });
        if (ok) ActivityLog.Write("Archives and Discs", $"unmounted {names}");
        await RefreshDrivesAsync();
    }

    private static void OpenDrive(MountedRow? row)
    {
        if (row is null || row.Letter.Length == 0) return;
        Elevation.OpenFolder(row.Letter + "\\");
    }

    public void Dispose()
    {
        StopEditing();
        _session?.Dispose();
        Sectors.Dispose();
        ArchiveReader.TidyTemp();
    }
}

/// <summary>A writable format, for the New and Save As menus.</summary>
public sealed record FormatChoice(string Label, ArchiveFormat Format);

/// <summary>A disc size for the Total bar (decimal sizes, as discs are sold).</summary>
public sealed record DiscSize(string Label, long Bytes)
{
    public override string ToString() => Label;
}

public static class DiscSizes
{
    public static readonly IReadOnlyList<DiscSize> All = new DiscSize[]
    {
        new("CD 700 MB", 737_280_000),
        new("DVD 4.7 GB", 4_700_372_992),
        new("DVD Dual Layer 8.5 GB", 8_543_666_176),
        new("Blu-ray 25 GB", 25_025_314_816),
        new("Blu-ray Dual Layer 50 GB", 50_050_629_632),
        new("Blu-ray XL 100 GB", 100_103_356_416),
    };
}

/// <summary>One line of the folder tree (a flat, indented list so it takes the theme like every table).</summary>
public sealed class FolderRow(string path, string name, int depth, bool hasChildren, bool isExpanded)
{
    public string Path { get; } = path;
    public string Name { get; } = name;
    public int Depth { get; } = depth;
    public bool HasChildren { get; } = hasChildren;
    public bool IsExpanded { get; } = isExpanded;
    public System.Windows.Thickness Indent => new(Depth * 16, 0, 0, 0);
    /// <summary>The fold arrow: chevron down when open, right when closed, nothing without subfolders.</summary>
    public string Arrow => !HasChildren || Path.Length == 0 ? "" : IsExpanded ? "" : "";
    public string Glyph => Path.Length == 0 ? "" : "";
}

/// <summary>One file or folder in the file list.</summary>
public sealed class ArchiveRow(ArchiveItem item)
{
    public ArchiveItem Item { get; } = item;
    public string Name => Item.Name;
    public long Bytes => Item.Size;
    public string Size => ByteSize.Format(Item.Size);
    public string Packed => Item.IsFolder || Item.IsAdded || Item.PackedSize == Item.Size ? "" : ByteSize.Format(Item.PackedSize);
    public string Type => Item.IsFolder ? "Folder" : TypeName(Item.Name);
    public string Modified => Item.Modified is { } t ? t.ToString("g") : "";
    public DateTime SortTime => Item.Modified ?? DateTime.MinValue;
    public string Glyph => Item.IsFolder ? "" : "";
    /// <summary>Added since opening: shown with a note until Save.</summary>
    public string Status => Item.IsReplacement ? "Changed, Not Saved" : Item.IsAdded ? "Added, Not Saved" : Item.IsRenamed ? "Renamed, Not Saved" : "";
    /// <summary>Folders sort before files whatever the column.</summary>
    public int Order => Item.IsFolder ? 0 : 1;

    private static string TypeName(string name)
    {
        var ext = System.IO.Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
        return ext.Length == 0 ? "File" : ext + " File";
    }
}

/// <summary>One mounted image on the Virtual Drives tab.</summary>
public sealed class MountedRow(MountedImage image)
{
    public string ImagePath { get; } = image.ImagePath;
    public string Name { get; } = image.Name;
    public string Letter { get; } = image.FirstLetter;
    public string Letters { get; } = image.Letters.Length == 0 ? "No Letter" : image.Letters;
    public string Kind { get; } = image.Kind;
    public string Size { get; } = ByteSize.Format(image.Size);
    public long Bytes { get; } = image.Size;
    public string Folder { get; } = System.IO.Path.GetDirectoryName(image.ImagePath) ?? "";
}
