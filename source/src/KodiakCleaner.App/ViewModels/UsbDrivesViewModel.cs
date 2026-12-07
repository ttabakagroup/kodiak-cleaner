using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Tools.Discs;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One choice in a drop-down: what it says and what it means.</summary>
public sealed record Pick<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

/// <summary>
/// USB Writer (Ted, 2026-11-26). Three jobs, picked with segments:
/// Flash an Image writes any image byte for byte in three steps (pick the image, pick the drive, flash and check);
/// Bootable USB makes a Windows or Linux setup drive from an ISO with the partition scheme, file system, Windows Setup choices
/// and Linux persistence picked here, or installs Windows itself to the drive (Windows To Go);
/// Save Drive as Image copies a whole drive into an .img, VHD or VHDX file (Ted, 2026-11-27), read-only, NTFS drives from a snapshot
/// (`DiskToVhd`), so it may list every drive, the Windows drive too. Only USB and removable drives are listed unless Show Other
/// Drives is on, and for writing the Drive Wiper's guard refuses the Windows drive and anything Kodiak Cleaner needs, even then.
/// </summary>
public sealed class UsbDrivesViewModel : DiscTabViewModel, ILoadOnFirstVisit
{
    private readonly Func<string?> _openImage;
    private bool _read;
    private CancellationTokenSource? _inspect;

    public const string DownloadWindowsUrl = "https://www.microsoft.com/software-download/windows11";
    /// <summary>Microsoft's Windows 11 for Arm64 download page, opened on an Arm PC (Ted, 2026-11-28).</summary>
    public const string DownloadWindowsArmUrl = "https://www.microsoft.com/software-download/windows11arm64";

    public UsbDrivesViewModel(object? page, Func<string?> openImage) : base(page)
    {
        _openImage = openImage;
        RefreshCommand = new RelayCommand(RefreshAsync, () => IsIdle);
        BrowseCommand = new RelayCommand(Browse, () => IsIdle);
        UseOpenCommand = new RelayCommand(() => { if (_openImage() is { } f) ImagePath = f; }, () => IsIdle && _openImage() is not null);
        HashCommand = new RelayCommand(HashAsync, () => IsIdle && File.Exists(ImagePath));
        StartCommand = new RelayCommand(StartAsync, () => IsIdle && Drive is not null && (IsSave || (IsClone ? CloneSource is not null : IsMulti ? MultiIsos.Count > 0 : ImagePath.Length > 0)));
        AddIsosCommand = new RelayCommand(AddIsosAsync, () => IsIdle);
        RemoveIsoCommand = new RelayCommand(() => { if (SelectedIso is { } row) MultiIsos.Remove(row); OnPropertyChanged(nameof(MultiText)); }, () => IsIdle && SelectedIso is not null);
        AddToExistingCommand = new RelayCommand(AddToExistingAsync, () => IsIdle);
        OpenIsoFolderCommand = new RelayCommand(() => { if (MultiBoot.FindIsoFolder() is { } f && Directory.Exists(f)) Elevation.OpenFolder(f); else Problem("No multi-boot drive (named KODIAK ISOS) is plugged in."); });
        DownloadCommand = new RelayCommand(DownloadAsync, () => IsIdle && Link.Trim().Length > 0);
        ToggleLinkCommand = new RelayCommand(() => ShowLinkBox = !ShowLinkBox);
        FactoryDefaultsCommand = new RelayCommand(FactoryDefaultsAsync, () => IsIdle && Drive is not null);
        DownloadWindowsCommand = new RelayCommand(() => Shell.OpenUrl(
            System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? DownloadWindowsArmUrl : DownloadWindowsUrl));
        DownloadLinuxCommand = new RelayCommand<LinuxDistro>(d => { if (IsIdle) _ = DownloadLinuxAsync(d); });
        UseMyNameCommand = new RelayCommand(() => AccountName = UsbPlans.SafeAccountName(Environment.UserName));

        foreach (var t in new[] { TargetSystem.BiosAndUefi, TargetSystem.Bios, TargetSystem.Uefi })
            Targets.Add(new Pick<TargetSystem>(t switch
            {
                TargetSystem.Uefi => "UEFI (Newer PCs)",
                TargetSystem.Bios => "BIOS (Older PCs, or UEFI With CSM)",
                _ => "BIOS and UEFI (Both)",
            }, t));
        _target = Targets[^1];
        PickFileSystems(); // fills the file systems
        _accountName = UsbPlans.SafeAccountName(Environment.UserName);
        _locale = CultureInfo.CurrentCulture.Name;
    }

    // ------------------------------------------------------------------ mode

    private string _mode = "boot";
    public bool IsFlash { get => _mode == "flash"; set { if (value) Mode("flash"); } }
    public bool IsBootable { get => _mode == "boot"; set { if (value) Mode("boot"); } }
    public bool IsSave { get => _mode == "save"; set { if (value) Mode("save"); } }
    public bool IsClone { get => _mode == "clone"; set { if (value) Mode("clone"); } }
    public bool IsMulti { get => _mode == "multi"; set { if (value) Mode("multi"); } }

    private void Mode(string m)
    {
        if (_mode == m) return;
        bool wasSave = IsSave, wasClone = IsClone;
        _mode = m;
        foreach (var n in new[] { nameof(IsFlash), nameof(IsBootable), nameof(IsSave), nameof(IsClone), nameof(IsMulti), nameof(StartLabel), nameof(StartCaption), nameof(DriveCaption), nameof(DriveTitle), nameof(DriveText), nameof(ShowImage), nameof(ShowWipe), nameof(ShowWindows), nameof(ShowLinux), nameof(ShowToGo), nameof(ShowSetup), nameof(CanPickFileSystem), nameof(ShowFormatChoices), nameof(StartIsSafe), nameof(StartIsDanger), nameof(ShowSimpleLabel), nameof(ShowStartChoice) })
            OnPropertyChanged(n);
        CommandManager.InvalidateRequerySuggested();
        if ((wasSave != IsSave || wasClone != IsClone) && _read) _ = RefreshAsync(); // saving and cloning read drives that can't be written
    }

    // ------------------------------------------------------------------ Simple and Advanced (Ted, 2026-11-27)

    /// <summary>Beside the Simple/Advanced switch: the recommended view and the one used last time (Ted, 2026-12-06).</summary>
    public string ViewHint { get; } = ToolView.Hint("usbwriter");
    private bool _simple = ToolView.StartsSimple("usbwriter");
    /// <summary>Simple: three big steps, everything else picked from the image and drive. Advanced: every setting, starting from those picks.</summary>
    public bool IsSimple
    {
        get => _simple;
        set
        {
            if (!Set(ref _simple, value)) return;
            OnPropertyChanged(nameof(IsAdvanced));
            ToolView.Remember("usbwriter", value);
            if (value && (IsSave || IsClone)) Mode(_autoFlash ? "flash" : "boot");
            NotifySteps();
        }
    }
    public bool IsAdvanced { get => !_simple; set => IsSimple = !value; }

    private bool _autoFlash;
    private string _autoWhy = "";
    private string _autoText = "Pick an image, and Kodiak Cleaner works out how to write it.";
    /// <summary>What the Simple view will do with this image, and why.</summary>
    public string AutoText { get => _autoText; private set => Set(ref _autoText, value); }

    private bool _inspected;
    public bool HasImage => _inspected && File.Exists(_imagePath);
    public string Step1State => HasImage ? "done" : "now";
    public string Step2State => !HasImage ? "wait" : Drive is null ? "now" : "done";
    public string Step3State => HasImage && Drive is not null ? "now" : "wait";
    public bool Step1Done => HasImage;
    public bool Step2Done => HasImage && Drive is not null;
    public string ImageName => HasImage ? Path.GetFileName(_imagePath) : "No image yet";

    private void NotifySteps()
    {
        foreach (var n in new[] { nameof(HasImage), nameof(Step1State), nameof(Step2State), nameof(Step3State), nameof(Step1Done), nameof(Step2Done), nameof(ImageName), nameof(EraseText), nameof(ShowSimpleWindows), nameof(ShowSimpleLinux), nameof(ShowSimpleLabel) })
            OnPropertyChanged(n);
        NotifyLabel();
        CommandManager.InvalidateRequerySuggested();
    }

    public string EraseText => Drive is { } d
        ? $"{d.Name} ({ByteText(d.Size)}) will be formatted: every partition is removed and everything on it is deleted."
        : "The drive will be formatted: every partition is removed and everything on it is deleted.";

    // ------------------------------------------------------------------ flash from a link

    private string _link = "";
    public string Link { get => _link; set { if (Set(ref _link, value ?? "")) CommandManager.InvalidateRequerySuggested(); } }
    private bool _showLink;
    public bool ShowLinkBox { get => _showLink; set => Set(ref _showLink, value); }
    public ICommand DownloadCommand { get; }
    public ICommand ToggleLinkCommand { get; }

    private async Task DownloadAsync()
    {
        if (ImageDownload.ParseLink(Link) is not { } link) { Problem("Type or paste a web address that starts with https://."); return; }
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save the Download", FileName = ImageDownload.FileNameFor(link),
            InitialDirectory = Directory.Exists(downloads) ? downloads : null,
            Filter = "All Files (*.*)|*.*",
        };
        if (dialog.ShowDialog() != true) return;
        var target = dialog.FileName;
        if (await RunAsync("Download Image", async (log, p, ct) =>
            {
                await ImageDownload.DownloadAsync(link, target, (done, total) => p.Report(new UsbProgress(
                    $"Downloading… {ByteText(done)}{(total is { } t ? $" of {ByteText(t)}" : "")}", total is { } all and > 0 ? done / (double)all : null)), ct, log);
                ActivityLog.Write("USB Writer", $"downloaded {link.Host}/{Path.GetFileName(target)}");
                return $"Downloaded {Path.GetFileName(target)} from {link.Host}. Compare its hash with the one on the download page (Calculate Hash).";
            }))
        {
            ShowLinkBox = false;
            ImagePath = target;
        }
    }

    // ------------------------------------------------------------------ download Linux (Ted, 2026-11-27)

    /// <summary>The Linux systems Download Linux offers, A to Z.</summary>
    public IReadOnlyList<LinuxDistro> LinuxDistros => LinuxImages.All;
    public ICommand DownloadLinuxCommand { get; }

    /// <summary>
    /// Finds the newest release on the project's own server, downloads it where the person picks and checks it against the SHA-256 the
    /// project publishes, then picks it as the image. Only on click; nothing else is sent.
    /// </summary>
    private async Task DownloadLinuxAsync(LinuxDistro? distro)
    {
        if (distro is null) return;
        LinuxRelease? release = null;
        if (!await RunAsync("Find " + distro.Name, async (log, p, ct) =>
            {
                p.Report(new UsbProgress($"Looking up the newest {distro.Name} on {new Uri(distro.Root).Host}…", null));
                release = await LinuxImages.FindAsync(distro, ct, log);
                return $"Found {release.FileName}.";
            }) || release is null)
            return;
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save " + distro.Name, FileName = release.FileName,
            InitialDirectory = Directory.Exists(downloads) ? downloads : null,
            Filter = "Disc Images (*.iso)|*.iso|All Files (*.*)|*.*",
        };
        if (dialog.ShowDialog() != true) return;
        var target = dialog.FileName;
        var r = release;
        if (await RunAsync("Download " + distro.Name, async (log, p, ct) =>
            {
                await LinuxImages.DownloadAsync(r, target, (done, total) => p.Report(new UsbProgress(
                        $"Downloading {r.FileName}… {ByteText(done)}{(total is { } t ? $" of {ByteText(t)}" : "")}", total is { } all and > 0 ? done / (double)all : null)),
                    () => p.Report(new UsbProgress($"Checking it against the SHA-256 {distro.Name} publishes…", null)), ct, log);
                ActivityLog.Write("USB Writer", $"downloaded {r.FileName} from {r.Iso.Host}");
                return $"Downloaded {r.FileName} from {r.Iso.Host} and checked it: the SHA-256 matches the one {distro.Name} publishes.";
            }))
            ImagePath = target;
    }

    // ------------------------------------------------------------------ wipe first and factory defaults (Ted, 2026-11-27)

    /// <summary>
    /// Every partition (MBR and GPT, the backup at the end too) is always removed before flashing, setting up or cloning onto a drive
    /// (Ted, 2026-11-27: "every partition is removed first"); Thorough also overwrites the whole drive.
    /// </summary>
    public bool WipeFirst => true;
    private bool _wipeThorough;
    public bool WipeQuick { get => !_wipeThorough; set { if (value && Set(ref _wipeThorough, false)) OnPropertyChanged(nameof(WipeThorough)); } }
    public bool WipeThorough { get => _wipeThorough; set { if (value && Set(ref _wipeThorough, true)) OnPropertyChanged(nameof(WipeQuick)); } }
    public bool ShowWipe => IsFlash || IsBootable || IsClone || IsMulti;
    public ICommand FactoryDefaultsCommand { get; }

    /// <summary>
    /// One overall percentage for the whole job (Ted, 2026-11-28): the wipe first, then a guess at the rest, which the writer replaces with
    /// its own steps once it has the image open.
    /// </summary>
    /// <summary>Notes the job in USB Writer History (Ted, 2026-11-28): only on this PC, and removable or cleared from History.</summary>
    private void Record(string jobName, JobProgress? job, bool ok, string image, long imageBytes, WipeDisk disk, string choices, long convertBytes = 0, bool fast = false)
    {
        if (job is null) return; // stopped before it started
        var steps = job.Finish();
        JobHistory.Add(new JobRecord
        {
            When = DateTime.Now, Job = jobName, Image = Path.GetFileName(image), ImageBytes = imageBytes, Drive = disk.Name, DriveBytes = disk.Size,
            Choices = choices, Outcome = ok ? "Done" : Result == "Stopped." ? "Stopped" : "Failed", Problem = ok ? null : Result,
            Seconds = steps.Sum(x => x.Seconds), Steps = steps, ConvertBytes = ok ? convertBytes : 0, FastConvert = fast, LogPath = LastLog,
        });
    }

    private ICommand? _history;
    public ICommand HistoryCommand => _history ??= new RelayCommand(() => UsbHistoryWindow.ShowFor(System.Windows.Application.Current.MainWindow));

    private static JobProgress Job(IProgress<UsbProgress> p, WipeDisk disk, WipeLevel? wipe, double rest)
    {
        var job = new JobProgress(p) { Rates = JobHistory.Rates(JobHistory.Load()) }; // this PC's own speeds, from History
        if (wipe is { } level) job.Add("wipe", level == WipeLevel.Quick ? JobProgress.QuickSetup : disk.Size);
        job.Add(JobProgress.Placeholder, Math.Max(1, rest));
        job.Begin(wipe is null ? JobProgress.Placeholder : "wipe");
        return job;
    }

    private async Task WipeAsync(WipeDisk disk, WipeLevel level, DiskFormat? format, ArchiveLog log, IProgress<UsbProgress> p, CancellationToken ct)
    {
        log.Line($"Wiping {disk.Name} first: {WipeMethods.LevelName(level)}, then {(format is null ? "left uninitialized" : $"{format.PartitionStyle} {format.FileSystem} '{format.Label}'")}");
        var status = new DirectProgress<string>(t => p.Report(new UsbProgress(t, null)));
        var passes = new DirectProgress<OverwriteProgress>(o => p.Report(new UsbProgress($"Wiping the drive: pass {o.Pass} of {o.Passes}…", o.Total > 0 ? o.Done / (double)o.Total : null)));
        var result = await DriveWiper.EraseAsync(disk, level, WipeMethod.Zeros, false, format, status, passes, ct);
        if (result.SetupError is { } error) log.Line("Setting the drive up said: " + error);
        log.Line("Wiped");
    }

    /// <summary>The factory layout for the picked drive (null = uninitialized), and the words for it.</summary>
    private (DiskFormat? Format, string Text) Factory(WipeDisk d)
    {
        var f = UsbPlans.FactoryFormat(d.Kind, d.Removable, DriveMedia.ReadDisk(d.Number)?.IsUsb == true, d.Size);
        return (f, f is null ? "left uninitialized, the way new internal drives come" : $"one {f.FileSystem} partition ({f.PartitionStyle}) named {f.Label}, the way new {d.KindName.ToLowerInvariant()}s come");
    }

    /// <summary>
    /// Ted, 2026-11-28: non-USB drives can be picked with Show Non-USB Drives, but never erased without a second, plain warning. The Windows
    /// drive and every other protected drive are never listed (DriveWiper.ListDisks' guard), so they can't get here.
    /// </summary>
    private static async Task<bool> ConfirmNonUsbAsync(WipeDisk disk) =>
        await Task.Run(() => UsbWriter.IsUsbOrRemovable(disk))
        || Dialogs.Delete($"{disk.Name} ({ByteText(disk.Size)}, {disk.Drives}) is not a USB drive or memory card. It's a drive inside this PC or one Windows doesn't treat as removable, and it may hold files, programs or another system.",
            "This Is Not a USB Drive",
            "Everything on this drive will be deleted. Only go on if you're sure it's the drive you want to erase.");

    private async Task FactoryDefaultsAsync()
    {
        if (Drive is not { } disk) return;
        if (!Elevation.IsAdministrator) { Elevation.OfferRestart("Resetting a whole drive needs administrator rights."); return; }
        if (!await ConfirmNonUsbAsync(disk)) return;
        var (format, text) = await Task.Run(() => Factory(disk));
        if (!Dialogs.Delete($"{disk.Name} ({ByteText(disk.Size)}, {disk.Drives}) will be erased and set back to how it came from the factory: {text}. "
                + "This also clears drives left with many partitions (ChromeOS makes about thirty).", "Reset This Drive to Factory Defaults?",
                "Everything on the drive is lost. Check it's the right drive: unplug any you want to keep."))
            return;
        if (!ConfirmTypedFormat(disk)) return;
        await RunAsync("Factory Defaults", async (log, p, ct) =>
        {
            await WipeAsync(disk, WipeLevel.Quick, format, log, p, ct);
            ActivityLog.Write("USB Writer", $"reset {disk.Name} to factory defaults");
            return $"{disk.Name} is back to factory defaults: {text}.";
        });
        await RefreshAsync();
    }

    // ------------------------------------------------------------------ multi-boot USB (Ted, 2026-11-27)

    /// <summary>The ISOs for a new multi-boot drive, A to Z.</summary>
    public ObservableCollection<MultiIsoRow> MultiIsos { get; } = new();
    private MultiIsoRow? _selectedIso;
    public MultiIsoRow? SelectedIso { get => _selectedIso; set { if (Set(ref _selectedIso, value)) CommandManager.InvalidateRequerySuggested(); } }
    public ICommand AddIsosCommand { get; }
    public ICommand RemoveIsoCommand { get; }
    public ICommand AddToExistingCommand { get; }
    public ICommand OpenIsoFolderCommand { get; }

    /// <summary>The total and how the drive will be laid out, for the picked drive.</summary>
    public string MultiText
    {
        get
        {
            if (MultiIsos.Count == 0) return "Add the ISOs to put on the drive. More can be added later by copying them into its ISOs folder.";
            long total = MultiIsos.Sum(r => r.Size);
            var text = $"{MultiIsos.Count} ISO{(MultiIsos.Count == 1 ? "" : "s")}, {ByteText(total)}.";
            if (Drive is { } d)
            {
                text += total + ((MultiBoot.BootMb + 64L) << 20) > d.Size ? $" That's more than {d.Name} holds ({ByteText(d.Size)})."
                    : " The ISO partition will be " + MultiBoot.Plan(MultiIsos.Select(r => r.Size), d.Size).Why;
            }
            return text;
        }
    }

    private async Task AddIsosAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Add ISOs to the Multi-Boot Drive", Filter = "Disc Images (*.iso)|*.iso", Multiselect = true };
        if (dialog.ShowDialog() != true) return;
        foreach (var path in dialog.FileNames)
        {
            if (MultiIsos.Any(r => r.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) continue;
            var note = await Task.Run(() =>
            {
                try
                {
                    using var iso = ArchiveReader.Open(path);
                    return MultiBoot.Note(iso.Items.Where(i => !i.IsFolder).Select(i => i.Path).ToList());
                }
                catch (Exception e) when (e is IOException or ArchiveException or InvalidDataException or UnauthorizedAccessException)
                {
                    return "Couldn't look inside it, so it may not start from the menu.";
                }
            });
            var row = new MultiIsoRow(path, new FileInfo(path).Length, note ?? "Ready");
            int at = 0;
            while (at < MultiIsos.Count && string.Compare(MultiIsos[at].Name, row.Name, StringComparison.CurrentCultureIgnoreCase) < 0) at++;
            MultiIsos.Insert(at, row);
        }
        OnPropertyChanged(nameof(MultiText));
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task MultiAsync(WipeDisk disk)
    {
        var isos = MultiIsos.Select(r => r.Path).ToList();
        bool verify = Verify;
        WipeLevel? wipe = WipeThorough ? WipeLevel.Thorough : WipeLevel.Quick;
        JobProgress? job = null;
        bool ok = await RunAsync("Make Multi-Boot USB", async (log, p, ct) =>
        {
            job = Job(p, disk, wipe, isos.Sum(i => new FileInfo(i).Length) * (verify ? 1 + JobProgress.ReadBack : 1) + JobProgress.QuickSetup);
            if (wipe is { } level) await WipeAsync(disk, level, null, log, job, ct);
            job.Begin(JobProgress.Placeholder);
            var letter = await Task.Run(() => UsbWriter.MakeMultiBoot(disk, isos, verify, job, ct, log), ct);
            return $"{disk.Name} is a multi-boot drive with {isos.Count} ISO{(isos.Count == 1 ? "" : "s")}{(verify ? ", each checked" : "")}. Start a PC from it (its start-up menu key, often F12, F11, Esc or F8) and pick one. "
                   + $"To add or remove ISOs later, copy them into {letter}\\{MultiBoot.IsoFolder} or delete them there.";
        });
        Record("Make Multi-Boot USB", job, ok, $"{isos.Count} ISOs", isos.Sum(i => new FileInfo(i).Length), disk, $"check {(verify ? "on" : "off")}");
    }

    /// <summary>Adds ISOs to a multi-boot drive made earlier (found by its KODIAK ISOS name); nothing else on it changes.</summary>
    private async Task AddToExistingAsync()
    {
        if (MultiBoot.FindIsoFolder() is not { } folder) { Problem("No multi-boot drive (named KODIAK ISOS) is plugged in. Make one first, or plug it in and try again."); return; }
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Add ISOs to the Multi-Boot Drive", Filter = "Disc Images (*.iso)|*.iso", Multiselect = true };
        if (dialog.ShowDialog() != true) return;
        var isos = dialog.FileNames.ToList();
        bool verify = Verify;
        await RunAsync("Add ISOs to the Multi-Boot Drive", async (log, p, ct) =>
        {
            await Task.Run(() => UsbWriter.AddIsos(folder, isos, verify, p, ct, log), ct);
            return $"Added {isos.Count} ISO{(isos.Count == 1 ? "" : "s")} to {folder}. They show in the menu the next time a PC starts from the drive.";
        });
    }

    // ------------------------------------------------------------------ clone drive (Ted, 2026-11-27)

    /// <summary>Drives that can be copied from (any drive with Show Non-USB Drives on; it's only read).</summary>
    public ObservableCollection<WipeDisk> CloneSources { get; } = new();
    private WipeDisk? _cloneSource;
    public WipeDisk? CloneSource { get => _cloneSource; set { if (Set(ref _cloneSource, value)) CommandManager.InvalidateRequerySuggested(); } }
    private bool _cloneUsedOnly;
    /// <summary>Copy only the used parts of NTFS drives on the source (quicker; free space on the copy keeps the target's old data).</summary>
    public bool CloneUsedOnly { get => _cloneUsedOnly; set => Set(ref _cloneUsedOnly, value); }

    public string StartLabel => IsMulti ? "Make Multi-Boot USB" : IsClone ? "Clone Drive" : IsFlash ? "Flash" : IsBootable ? (IsToGo && IsWindows ? "Install Windows" : "Make Bootable USB")
        : SaveKind switch { VirtualDiskKind.Vhd => "Save Drive as VHD…", VirtualDiskKind.Vhdx => "Save Drive as VHDX…", _ => "Save Drive as Image…" };
    public bool StartIsSafe => IsSave;
    public bool StartIsDanger => !IsSave;
    public string StartCaption => IsClone
        ? "Every sector of the source is copied onto the target, which is erased. NTFS drives on the source are read from a snapshot, so the Windows drive can be cloned while in use."
        : IsSave
        ? "The drive is only read, never changed. NTFS drives are copied from a snapshot Windows takes, so even the Windows drive can be saved while in use. Needs administrator rights."
        : "Everything on the drive is replaced. Kodiak Cleaner asks once more before it starts, and needs administrator rights to write a whole drive.";
    public string DriveTitle => IsClone ? "Target" : "Device";
    public string DriveCaption => IsClone ? "The drive to copy onto. Everything on it is replaced; the Windows drive and drives Kodiak Cleaner needs are never listed."
        : IsSave
        ? "USB drives and memory cards, or any drive with Show Non-USB Drives on. It's only read."
        : "USB drives and memory cards. The Windows drive and drives Kodiak Cleaner needs are never listed.";

    // ------------------------------------------------------------------ save as

    private VirtualDiskKind _saveKind = VirtualDiskKind.Img;
    public VirtualDiskKind SaveKind { get => _saveKind; set { if (Set(ref _saveKind, value)) foreach (var n in new[] { nameof(SaveImg), nameof(SaveVhd), nameof(SaveVhdx), nameof(StartLabel), nameof(SaveKindText) }) OnPropertyChanged(n); } }
    public bool SaveImg { get => _saveKind == VirtualDiskKind.Img; set { if (value) SaveKind = VirtualDiskKind.Img; } }
    public bool SaveVhd { get => _saveKind == VirtualDiskKind.Vhd; set { if (value) SaveKind = VirtualDiskKind.Vhd; } }
    public bool SaveVhdx { get => _saveKind == VirtualDiskKind.Vhdx; set { if (value) SaveKind = VirtualDiskKind.Vhdx; } }
    public string SaveKindText => _saveKind switch
    {
        VirtualDiskKind.Vhd => "A virtual disk for older Virtual PC and Hyper-V, up to 2,040 GB. Only the space in use takes room in the file.",
        VirtualDiskKind.Vhdx => "A virtual disk for Hyper-V, Windows' Disk Management (Attach VHD) and other virtual machines. Only the space in use takes room in the file.",
        _ => "A plain .img file: every byte of the drive, as large as the drive. Flash an Image can write it back to a drive.",
    };

    private bool _usedOnly = true;
    /// <summary>Leave out free space on NTFS drives (read from the snapshot's cluster map); the rest is copied byte for byte.</summary>
    public bool UsedSpaceOnly { get => _usedOnly; set => Set(ref _usedOnly, value); }
    public bool ShowImage => IsFlash || IsBootable;

    // ------------------------------------------------------------------ drives

    public ObservableCollection<WipeDisk> Drives { get; } = new();

    private WipeDisk? _drive;
    public WipeDisk? Drive { get => _drive; set { if (Set(ref _drive, value)) { OnPropertyChanged(nameof(DriveText)); OnPropertyChanged(nameof(MultiText)); PickFileSystems(); if (ClusterSize == ClusterSizes.FirstOrDefault()) Clusters(); NotifySteps(); } } }
    public string DriveText => _drive is null ? (Drives.Count == 0 && _read ? "No USB drive found. Plug one in and click Refresh." : "Pick a drive.")
        : $"{_drive.KindName}, {ByteText(_drive.Size)}, {_drive.Drives}. " + (IsSave ? "It's only read, never changed." : "Everything on it will be replaced.");

    private bool _showEvery;
    /// <summary>List other drives too (never the Windows drive or anything Kodiak Cleaner needs).</summary>
    public bool ShowEveryDrive { get => _showEvery; set { if (Set(ref _showEvery, value)) _ = RefreshAsync(); } }

    public void EnsureLoaded()
    {
        if (!_read) _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        _read = true;
        var keep = Drive?.Number;
        bool every = ShowEveryDrive, save = IsSave, clone = IsClone;
        var keepSource = CloneSource?.Number;
        var (list, sources) = await Task.Run(() =>
        {
            try { return (save ? UsbWriter.ListSources(every) : UsbWriter.ListTargets(every), clone ? UsbWriter.ListSources(every) : new List<WipeDisk>()); }
            catch (Exception) { return (new List<WipeDisk>(), new List<WipeDisk>()); }
        });
        Drives.Clear();
        foreach (var d in list) Drives.Add(d);
        Drive = Drives.FirstOrDefault(d => d.Number == keep) ?? Drives.FirstOrDefault();
        CloneSources.Clear();
        foreach (var d in sources) CloneSources.Add(d);
        CloneSource = CloneSources.FirstOrDefault(d => d.Number == keepSource) ?? CloneSources.FirstOrDefault(d => d.Number != Drive?.Number);
        OnPropertyChanged(nameof(DriveText));
    }

    // ------------------------------------------------------------------ the image

    private string _imagePath = "";
    public string ImagePath { get => _imagePath; set { if (Set(ref _imagePath, value ?? "")) { Hash = ""; _inspected = false; NotifySteps(); _ = InspectAsync(); } } }

    private string _imageText = "No image picked yet.";
    public string ImageText { get => _imageText; private set => Set(ref _imageText, value); }

    private string _hash = "";
    /// <summary>The image's SHA-256 (Calculate Hash), to compare with the one its maker publishes.</summary>
    public string Hash { get => _hash; private set { if (Set(ref _hash, value)) OnPropertyChanged(nameof(HasHash)); } }
    public bool HasHash => _hash.Length > 0;

    private bool _isWindows, _isLinux;
    private LinuxLive? _linux;
    private string _arch = "amd64";
    public bool IsWindows { get => _isWindows; private set { if (Set(ref _isWindows, value)) Refresh(); } }
    public bool IsLinux { get => _isLinux; private set { if (Set(ref _isLinux, value)) Refresh(); } }
    public bool ShowWindows => IsBootable && IsWindows;
    public bool ShowLinux => IsBootable && IsLinux;
    public bool ShowSetup => ShowWindows && !IsToGo;
    public bool ShowToGo => ShowWindows && IsToGo;

    public ObservableCollection<WimImage> Editions { get; } = new();
    private WimImage? _edition;
    public WimImage? Edition { get => _edition; set => Set(ref _edition, value); }

    private void Refresh()
    {
        OnPropertyChanged(nameof(FileSystemNote));
        foreach (var n in new[] { nameof(ShowWindows), nameof(ShowLinux), nameof(ShowSetup), nameof(ShowToGo), nameof(StartLabel), nameof(CanPickFileSystem), nameof(ShowFormatChoices), nameof(ShowStartChoice) }) OnPropertyChanged(n);
        PickFileSystems();
    }

    private void Browse()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = IsBootable ? "Pick a Windows or Linux ISO" : "Pick an Image to Flash",
            Filter = IsBootable ? "Disc Images (*.iso)|*.iso|All Files (*.*)|*.*"
                : "Images (*.img, *.iso, *.bin, *.raw, *.dmg, *.gz, *.xz, *.bz2, *.zip)|*.img;*.iso;*.bin;*.raw;*.dmg;*.gz;*.xz;*.bz2;*.zip|All Files (*.*)|*.*",
        };
        if (dialog.ShowDialog() == true) ImagePath = dialog.FileName;
    }

    /// <summary>Looks inside the image: Windows setup (its editions and architecture), a Linux live system, or something else.</summary>
    private async Task InspectAsync()
    {
        _inspect?.Cancel();
        var cts = _inspect = new CancellationTokenSource();
        var path = ImagePath;
        Editions.Clear(); Edition = null; IsWindows = false; IsLinux = false; _linux = null; HasEsd = false;
        if (!File.Exists(path)) { ImageText = path.Length == 0 ? "No image picked yet." : "That file isn't there any more."; return; }
        var size = ByteText(new FileInfo(path).Length);
        ImageText = $"{Path.GetFileName(path)}, {size}. Looking inside…";
        bool hybrid = false;
        var info = await Task.Run<(string Kind, LinuxLive? Linux, string Arch, List<WimImage> Editions, string? Volume, long Biggest)>(() =>
        {
            try
            {
                using var stream = File.OpenRead(path);
                var first = new byte[512];
                hybrid = stream.Read(first, 0, 512) == 512 && UsbPlans.IsHybridImage(first);
                stream.Position = 0;
                if (ArchiveFormats.Detect(stream, path) != ArchiveFormat.Iso) return (Kind: "", Linux: (LinuxLive?)null, Arch: "", Editions: new List<WimImage>(), Volume: (string?)null, Biggest: 0L);
                stream.Dispose();
                using var r = ArchiveReader.Open(path);
                var paths = r.Items.Where(i => !i.IsFolder).Select(i => i.Path).ToList();
                if (UsbPlans.IsWindowsSetup(paths))
                {
                    var editions = new List<WimImage>();
                    var wim = r.Items.FirstOrDefault(i => !i.IsFolder && (i.Path.Equals("sources/install.wim", StringComparison.OrdinalIgnoreCase) || i.Path.Equals("sources/install.esd", StringComparison.OrdinalIgnoreCase)
                        || i.Path.Equals("sources/install.swm", StringComparison.OrdinalIgnoreCase))); // every piece of a split set carries the editions list
                    if (wim is not null && r.StreamOf(wim) is { } open)
                    {
                        using var s = open();
                        editions.AddRange(Dism.ReadEditions(s));
                    }
                    // With install.esd converted (the default), the WIM it becomes decides whether FAT32 can hold it (Ted, 2026-11-28).
                    var files = r.Items.Where(i => !i.IsFolder).ToList();
                    bool convert = ConvertEsd && !files.Any(i => i.Path.Replace('\\', '/').TrimStart('/').Equals("sources/install.wim", StringComparison.OrdinalIgnoreCase))
                                   && files.Any(i => UsbPlans.IsConvertedInstall(i.Path));
                    // A split set becomes one WIM about as big as all its pieces; an ESD grows (EstimatedWimBytes).
                    long wimBytes = files.Where(i => UsbPlans.IsInstallSwm(i.Path)).Sum(i => i.Size) + files.Where(i => UsbPlans.IsInstallEsd(i.Path)).Sum(i => UsbPlans.EstimatedWimBytes(i.Size));
                    long biggest = Math.Max(convert ? wimBytes : 0, files.Where(i => !convert || !UsbPlans.IsConvertedInstall(i.Path)).Select(i => i.Size).DefaultIfEmpty(0).Max());
                    HasEsd = files.Any(i => UsbPlans.IsConvertedInstall(i.Path));
                    _esdBytes = files.Where(i => UsbPlans.IsConvertedInstall(i.Path)).Sum(i => i.Size);
                    _esdName = files.Any(i => UsbPlans.IsInstallSwm(i.Path)) ? "split install.swm pieces" : "install.esd";
                    return ("windows", null, UsbPlans.WindowsArchitecture(paths), editions, r.VolumeName, biggest);
                }
                return (UsbPlans.DetectLinux(paths) is { } l ? "linux" : "other", UsbPlans.DetectLinux(paths), UsbPlans.ImageArchitecture(paths), new List<WimImage>(), r.VolumeName, 0L);
            }
            catch (Exception ex) when (ex is IOException or ArchiveException or InvalidDataException or UnauthorizedAccessException)
            {
                return ("", null, "", new List<WimImage>(), null, 0L);
            }
        });
        if (cts.IsCancellationRequested) return;
        _arch = info.Arch.Length > 0 ? info.Arch : "amd64";
        OnPropertyChanged(nameof(Can2023)); OnPropertyChanged(nameof(BootFiles2023Text));
        _linux = info.Linux;
        _imageLabel = info.Volume;
        foreach (var e in info.Editions) Editions.Add(e);
        foreach (var p in ConvertPicks) p.PropertyChanged -= PickChanged;
        ConvertPicks.Clear();
        foreach (var e in info.Editions) { var p = new EditionPick(e); p.PropertyChanged += PickChanged; ConvertPicks.Add(p); }
        // The editions most people need start ticked (Ted, 2026-11-28); an image with none of them starts with all ticked.
        if (!ConvertPicks.Any(p => p.Include)) foreach (var p in ConvertPicks) p.Include = true;
        OnPropertyChanged(nameof(ShowEditionPicks)); OnPropertyChanged(nameof(EditionPickText));
        Edition = Editions.FirstOrDefault(e => e.Name.EndsWith(" Pro", StringComparison.OrdinalIgnoreCase)) ?? Editions.FirstOrDefault();
        IsWindows = info.Kind == "windows";
        IsLinux = info.Kind == "linux";
        ImageText = info.Kind switch
        {
            "windows" => $"{Path.GetFileName(path)}, {size}. Windows Setup for {UsbPlans.ArchitectureName(_arch)} PCs{(Editions.Count > 0 ? $", {Editions.Count} editions" : "")}.",
            "linux" => $"{Path.GetFileName(path)}, {size}. A Linux live system{(_linux == LinuxLive.Casper ? " (Ubuntu style)" : " (Debian style)")}, for {UsbPlans.ArchitectureName(_arch)} PCs.",
            "other" => $"{Path.GetFileName(path)}, {size}. A disc image{(_arch == "arm64" ? " for Arm64 PCs" : "")}. Bootable USB copies its files; Flash an Image writes it as it is.",
            _ => $"{Path.GetFileName(path)}, {size}. A drive image: flash it as it is.",
        };
        // The Simple view's choices; Advanced starts from them too (Ted, 2026-11-27).
        var plan = UsbPlans.Auto(info.Kind, hybrid, info.Biggest, _arch);
        _autoFlash = plan.Flash;
        AutoText = _autoWhy = plan.Why;
        if (_simple) Mode(plan.Flash ? "flash" : "boot");
        if (!plan.Flash)
        {
            IsToGo = false;
            IsGpt = plan.Gpt;
            Target = Targets.First(t => t.Value == plan.Target);
            if (FileSystems.Contains(plan.FileSystem)) FileSystem = plan.FileSystem;
        }
        Verify = true;
        _inspected = true;
        if (!plan.Flash)
        {
            // The list of file systems depends on the image kind, known only now: pick the plan's again once it's there.
            PickFileSystems();
            if (FileSystems.Contains(plan.FileSystem)) FileSystem = plan.FileSystem;
        }
        ApplyKeepChanges();
        NotifySteps();
    }

    private async Task HashAsync()
    {
        var path = ImagePath;
        await RunAsync("Calculate Hash", async (log, p, ct) =>
        {
            Hash = await Task.Run(() =>
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[4 << 20];
                int n;
                while ((n = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    sha.AppendData(buffer, 0, n);
                    p.Report(new UsbProgress("Calculating the SHA-256 hash…", fs.Position / (double)Math.Max(1, fs.Length)));
                }
                return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
            }, ct);
            log.Line($"SHA-256 of {path}: {Hash}");
            return "SHA-256: " + Hash + ". Compare it with the one on the download page.";
        });
    }

    // ------------------------------------------------------------------ flash options

    private bool _verify = true;
    /// <summary>Read the drive back after flashing and compare it with the image.</summary>
    public bool Verify { get => _verify; set => Set(ref _verify, value); }

    // ------------------------------------------------------------------ bootable USB options

    private bool _toGo;
    /// <summary>Windows To Go: install Windows itself to the drive, instead of Windows Setup.</summary>
    public bool IsToGo { get => _toGo; set { if (Set(ref _toGo, value)) { OnPropertyChanged(nameof(IsStandard)); Refresh(); } } }
    public bool IsStandard { get => !_toGo; set => IsToGo = !value; }

    private bool _gpt = true;
    public bool IsGpt { get => _gpt; set { if (Set(ref _gpt, value)) { OnPropertyChanged(nameof(IsMbr)); FixTarget(); } } }
    public bool IsMbr { get => !_gpt; set => IsGpt = !value; }

    public ObservableCollection<Pick<TargetSystem>> Targets { get; } = new();
    private Pick<TargetSystem> _target;
    public Pick<TargetSystem> Target { get => _target; set { if (value is not null && Set(ref _target, value)) { FixScheme(); PickFileSystems(); OnPropertyChanged(nameof(FileSystemNote)); OnPropertyChanged(nameof(ShowStartChoice)); } } }

    // GPT drives start UEFI PCs only; BIOS needs MBR.
    private void FixTarget()
    {
        if (_gpt && Target.Value != TargetSystem.Uefi) Target = Targets.First(t => t.Value == TargetSystem.Uefi);
        else if (!_gpt && Target.Value == TargetSystem.Uefi) Target = Targets.First(t => t.Value == TargetSystem.BiosAndUefi);
    }
    private void FixScheme()
    {
        if (Target.Value == TargetSystem.Uefi && !_gpt) IsGpt = true;
        else if (Target.Value != TargetSystem.Uefi && _gpt) IsGpt = false;
    }

    public ObservableCollection<string> FileSystems { get; } = new();
    private string _fileSystem = "FAT32";
    public string FileSystem { get => _fileSystem; set { if (value is not null && Set(ref _fileSystem, value)) { Clusters(); OnPropertyChanged(nameof(FileSystemNote)); OnPropertyChanged(nameof(ShowStartChoice)); OnPropertyChanged(nameof(StartChoiceNote)); NotifyLabel(); } } }
    /// <summary>Why the file systems offered are what they are, and what the picked one means.</summary>
    public string FileSystemNote =>
        _target is null ? "" :
        _target.Value != TargetSystem.Bios && (IsLinux || (_inspected && !IsWindows))
            ? "UEFI PCs start Linux and most other systems only from FAT32. Pick BIOS (Older PCs) as the target system for NTFS or exFAT."
        : _fileSystem == "FAT32"
            ? "FAT32 starts every PC. A Windows install.wim over 4 GB is split into pieces automatically (Windows' own DISM). FAT32 partitions stop at 32 GB."
        : _target.Value != TargetSystem.Bios
            ? $"UEFI PCs only start from FAT32, so a hidden start-up partition (UEFI START) is added for them and everything else goes on {_fileSystem}. Nothing is split."
            : $"{_fileSystem} starts BIOS PCs and holds files of any size.";
    public bool CanPickFileSystem => !ShowToGo;

    // ------------------------------------------------------------------ start-up partition (Ted, 2026-11-28)

    /// <summary>Shown when this drive gets a start-up partition: Windows, UEFI, NTFS or exFAT.</summary>
    public bool ShowStartChoice => IsWindows && !ShowToGo && _target is { } t && t.Value != TargetSystem.Bios && _fileSystem != "FAT32";
    private bool _smallStart;
    /// <summary>Opt-in small 1 MB start-up partition; the default is Microsoft's own start-up files (best compatibility).</summary>
    public bool SmallStart { get => _smallStart; set { if (Set(ref _smallStart, value)) { OnPropertyChanged(nameof(MicrosoftStart)); OnPropertyChanged(nameof(StartChoiceNote)); } } }
    public bool MicrosoftStart { get => !_smallStart; set { if (value) SmallStart = false; } }
    public string StartChoiceNote => _smallStart
        ? (_fileSystem == "NTFS"
            ? "1 MB with a small signed boot loader and NTFS driver, so almost the whole drive is yours. Some PCs with Secure Boot don't trust it and won't start the drive unless their firmware allows Microsoft's third-party certificate."
            : "The small start-up partition needs NTFS; with exFAT, Microsoft's start-up files are used.")
        : "Microsoft's own start-up files (about 900 MB, hidden). Starts every UEFI PC, Secure Boot included. Recommended.";
    public const string StartChoiceHelp =
        "A Windows Setup drive on NTFS or exFAT needs a second, hidden partition that UEFI PCs start from, because their firmware only reads FAT. " +
        "Microsoft Files puts Windows' own signed start-up files there (about 900 MB): every UEFI PC starts it, Secure Boot included. " +
        "Small (1 MB) uses a small open-source boot loader and NTFS driver (GPL, signed with Microsoft's third-party certificate) that read the NTFS partition directly. " +
        "It saves space, but PCs that don't trust that certificate, such as many business and Secured-core PCs, won't start it unless you change a firmware setting. " +
        "Either way the partition is last on the drive, hidden, and never gets a drive letter.";
    private ICommand? _aboutStart;
    public ICommand AboutStartCommand => _aboutStart ??= new RelayCommand(() => Dialogs.Info(StartChoiceHelp, "Start-Up Partition"));
    /// <summary>Windows To Go always makes its own start-up and NTFS partitions, so the format choices are hidden.</summary>
    public bool ShowFormatChoices => !ShowToGo;

    public ObservableCollection<Pick<int>> ClusterSizes { get; } = new();
    private Pick<int>? _cluster;
    public Pick<int>? ClusterSize { get => _cluster; set => Set(ref _cluster, value); }

    /// <summary>File systems the picked start-up type can use (UEFI reads only FAT32), then the cluster sizes for the one picked.</summary>
    private void PickFileSystems()
    {
        var keep = _fileSystem;
        var list = UsbPlans.FileSystemsFor(_target?.Value ?? TargetSystem.Uefi, linux: IsLinux || (_inspected && !IsWindows)).ToList();
        if (!list.SequenceEqual(FileSystems))
        {
            // Clearing the list makes the drop-down forget its choice: hand it the choice again once the list is back.
            FileSystems.Clear();
            foreach (var f in list) FileSystems.Add(f);
            _fileSystem = "";
            OnPropertyChanged(nameof(FileSystem));
            _fileSystem = list.Contains(keep) ? keep : list[0];
            OnPropertyChanged(nameof(FileSystem));
            Clusters();
        }
        if (Label.Length == 0 || Label == _autoLabel) Label = _autoLabel = UsbPlans.DefaultLabel(_imageLabel, IsWindows, IsLinux, _fileSystem);
    }

    /// <summary>
    /// Cluster sizes, the format default first, named with its size once a drive is picked ("4096 Bytes (Default)", Ted 2026-11-28)
    /// and passed to format explicitly.
    /// </summary>
    private void Clusters()
    {
        ClusterSizes.Clear();
        int standard = UsbPlans.DefaultClusterSize(_fileSystem, _drive?.Size ?? 0);
        ClusterSizes.Add(new Pick<int>(standard > 0 ? $"{standard} Bytes (Default)" : "Default", standard));
        foreach (var c in UsbPlans.ClusterSizes(_fileSystem).Where(c => c != standard)) ClusterSizes.Add(new Pick<int>($"{c} Bytes", c));
        ClusterSize = ClusterSizes[0];
    }

    private string _autoLabel = "";
    /// <summary>The image's own volume name, the drive's default name (Ted, 2026-11-28).</summary>
    private string? _imageLabel;
    private string _label = "";
    public string Label { get => _label; set { if (Set(ref _label, value ?? "")) NotifyLabel(); } }

    // Drive name (Ted, 2026-11-28): shown in Simple too, with a count for the file system, Shorten to Fit and Use the Image's Name.
    public bool ShowSimpleLabel => _simple && HasImage && IsBootable && !IsToGo;
    public int LabelLimit => UsbPlans.LabelLimit(_fileSystem);
    public string LabelCount => $"{_label.Length} of {LabelLimit} characters on {(_fileSystem.Length > 0 ? _fileSystem : "this file system")}";
    private string LabelFitted => UsbPlans.Label(_label, _fileSystem);
    public bool LabelNeedsFit => LabelFitted != _label;
    public string LabelFitNote => !LabelNeedsFit ? "" : LabelFitted.Length == 0
        ? "This name has no letters or numbers the drive can use, so the drive will have no name."
        : $"{_fileSystem} drive names hold up to {LabelLimit} letters, numbers, spaces, - and _{(_fileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase) ? "" : " in capitals")}, so it will be written as \"{LabelFitted}\".";
    public bool CanResetLabel => _label != UsbPlans.DefaultLabel(_imageLabel, IsWindows, IsLinux, _fileSystem);
    public string LabelWarning => IsLinux && !string.IsNullOrWhiteSpace(_imageLabel) && LabelFitted != UsbPlans.Label(_imageLabel!, _fileSystem)
        ? $"Some Linux images find their files by the drive's name ({_imageLabel}). A different name can stop it from starting; keep the image's name unless you're sure."
        : "";
    public bool HasLabelWarning => LabelWarning.Length > 0;

    /// <summary>Type FORMAT Before Erasing a Drive (Ted, 2026-11-28): on by default, saved in the ini.</summary>
    public bool TypeFormat
    {
        get => Settings.Current.UsbTypeFormat;
        set { if (Settings.Current.UsbTypeFormat == value) return; Settings.Current.UsbTypeFormat = value; Settings.Current.Save(); OnPropertyChanged(); }
    }

    /// <summary>
    /// The last check before a drive is erased: the drive's details to compare with the one plugged in, and FORMAT typed to go on.
    /// Off only when Type FORMAT Before Erasing a Drive is turned off.
    /// </summary>
    private bool ConfirmTypedFormat(WipeDisk d)
    {
        if (!TypeFormat) return true;
        var serial = KodiakCleaner.Core.Tools.SerialText.Clean(d.Serial);
        var details = $"Drive letter: {d.LetterText}\nName: {(string.IsNullOrWhiteSpace(d.Model) ? "Unnamed Drive" : d.Model.Trim())}\nDisk number: {d.Number}\n" +
                      $"Type: {d.KindName}{(d.Removable ? " (removable)" : "")}\nSize: {ByteText(d.Size)}" +
                      (serial.Length > 0 && !KodiakCleaner.Core.Tools.SerialText.IsDriveId(serial) ? $"\nSerial number: {serial}" : "");
        var typed = TextPrompt.Ask("Type FORMAT to Erase This Drive",
            $"This drive will be formatted and everything on it deleted for good. Check these details match the drive you mean:\n\n{details}\n\nType FORMAT to erase it:",
            requiredWord: "FORMAT", okText: "Format the Drive");
        return string.Equals(typed?.Trim(), "FORMAT", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Names drives were made with, newest first (Ted, 2026-11-28); pick one in the Drive Name box.</summary>
    public ObservableCollection<string> RecentNames { get; } = new(Settings.Current.UsbRecentNames);
    public bool HasRecentNames => RecentNames.Count > 0;
    public ICommand ClearNamesCommand => _clearNames ??= new RelayCommand(() =>
    {
        if (!Dialogs.Delete("Clear the list of drive names used before? The names on your drives don't change.", "Clear Names")) return;
        SetRecentNames(new List<string>());
    }, () => RecentNames.Count > 0);
    private ICommand? _clearNames;
    /// <summary>Puts a name used before into the Drive Name box (the names shown to the right of it, Ted 2026-11-28).</summary>
    public ICommand UseNameCommand => _useName ??= new RelayCommand<string>(n => { if (!string.IsNullOrWhiteSpace(n)) Label = n; });
    private ICommand? _useName;

    private void SetRecentNames(List<string> names)
    {
        Settings.Current.UsbRecentNames = names;
        Settings.Current.Save();
        RecentNames.Clear();
        foreach (var n in names) RecentNames.Add(n);
        OnPropertyChanged(nameof(HasRecentNames));
        CommandManager.InvalidateRequerySuggested();
    }
    public ICommand FitLabelCommand => _fitLabel ??= new RelayCommand(() => Label = LabelFitted);
    private ICommand? _fitLabel;
    public ICommand ResetLabelCommand => _resetLabel ??= new RelayCommand(() => Label = _autoLabel = UsbPlans.DefaultLabel(_imageLabel, IsWindows, IsLinux, _fileSystem));
    private ICommand? _resetLabel;

    private void NotifyLabel()
    {
        foreach (var n in new[] { nameof(LabelLimit), nameof(LabelCount), nameof(LabelNeedsFit), nameof(LabelFitNote), nameof(CanResetLabel), nameof(LabelWarning), nameof(HasLabelWarning) })
            OnPropertyChanged(n);
    }

    private bool _quick = true;
    public bool QuickFormat { get => _quick; set => Set(ref _quick, value); }

    private bool _extendedLabel = true;
    public bool ExtendedLabel { get => _extendedLabel; set => Set(ref _extendedLabel, value); }

    private bool _badBlocks;
    /// <summary>Write and read back every part of the drive first (slow), to catch a failing or fake drive.</summary>
    public bool CheckBadBlocks { get => _badBlocks; set => Set(ref _badBlocks, value); }

    private bool _twoPasses;
    public bool TwoPasses { get => _twoPasses; set => Set(ref _twoPasses, value); }

    private double _persistence;
    /// <summary>Linux: room (MB) for files and settings that last between starts. 0 = none.</summary>
    public double PersistenceMb
    {
        get => _persistence;
        set
        {
            if (!Set(ref _persistence, Math.Round(value / 64) * 64)) return;
            OnPropertyChanged(nameof(PersistenceText));
            OnPropertyChanged(nameof(KeepChanges));
        }
    }

    /// <summary>The size Keep My Changes starts at: the most one file on FAT32 can hold (4 GB less a little).</summary>
    public const int DefaultPersistenceMb = 4032;

    /// <summary>
    /// Simple's Keep My Changes (Ted, 2026-11-27: persistent storage for Linux live USBs): on, the drive is set up from the ISO's files
    /// (a byte-for-byte copy has nowhere to keep them) with a persistence file of <see cref="DefaultPersistenceMb"/>; off, Simple goes
    /// back to its own pick. Advanced's Persistent Storage slider sets the size.
    /// </summary>
    public bool KeepChanges
    {
        get => _persistence >= 16;
        set
        {
            if (value == KeepChanges) return;
            PersistenceMb = value ? Math.Min(DefaultPersistenceMb, PersistenceMax) : 0;
            ApplyKeepChanges();
        }
    }

    private void ApplyKeepChanges()
    {
        if (!IsLinux || !_inspected) return;
        if (KeepChanges)
        {
            if (_simple) Mode("boot");
            IsToGo = false;
            IsGpt = false;
            Target = Targets.First(t => t.Value == TargetSystem.BiosAndUefi);
            if (FileSystems.Contains("FAT32")) FileSystem = "FAT32";
            AutoText = $"Set up from the ISO's files (MBR, FAT32, for BIOS and UEFI PCs), with {ByteText((long)_persistence << 20)} on the drive for changes kept between starts.";
        }
        else
        {
            AutoText = _autoWhy;
            if (_simple) Mode(_autoFlash ? "flash" : "boot");
        }
    }

    /// <summary>Simple shows the choices that matter for this image under the steps: Windows Setup's or Linux's.</summary>
    public bool ShowSimpleWindows => _simple && HasImage && IsWindows;
    public bool ShowSimpleLinux => _simple && HasImage && IsLinux;
    public double PersistenceMax => Ext2Image.MaxBytes >> 20;
    public string PersistenceText => _persistence < 16 ? "None: nothing is kept between starts." : $"{ByteText((long)_persistence << 20)} kept between starts.";

    // ------------------------------------------------------------------ Windows Setup choices

    // Ted, 2026-11-27: Windows 11's requirement checks and online account are skipped unless turned back on; 2026-11-28: the privacy
    // questions too, and five more choices (all off): local account, region, no automatic encryption, leave out extras, 2023 start-up
    // files, boot manager block list.
    private bool _skipChecks = true, _skipAccount = true, _skipPrivacy = true, _makeAccount, _useLocale, _noEncryption, _noExtras, _use2023, _blockOld;
    public bool NoAutoEncryption { get => _noEncryption; set => Set(ref _noEncryption, value); }
    public bool LeaveOutExtras { get => _noExtras; set => Set(ref _noExtras, value); }
    public bool Use2023BootFiles { get => _use2023; set => Set(ref _use2023, value); }
    public bool BlockOldBootManagers { get => _blockOld; set => Set(ref _blockOld, value); }
    private bool _convertEsd = true, _hasEsd, _convertFast = true;
    private long _esdBytes;
    private string _esdName = "install.esd";
    /// <summary>DISM's fast compression for the conversion, about twice as quick, bigger file (Ted, 2026-11-28; on by default since the 2-hour wait).</summary>
    public bool ConvertFast { get => _convertFast; set => Set(ref _convertFast, value); }

    /// <summary>
    /// Before the drive is formatted (Ted, 2026-11-28): converting to install.wim takes a while, so say how long and let it be changed
    /// right there: convert (recommended), convert faster, or keep the image's own file. False = Cancel.
    /// </summary>
    /// <summary>The editions to put in the converted install.wim (Ted, 2026-11-28); every one is ticked to start with.</summary>
    public ObservableCollection<EditionPick> ConvertPicks { get; } = new();
    public bool ShowEditionPicks => HasEsd && ConvertEsd && ConvertPicks.Count > 1;
    public string EditionPickText => ConvertPicks.Count(p => p.Include) is var n && n == ConvertPicks.Count
        ? $"All {n} editions are included, so Setup offers every one."
        : n == 0 ? "Tick at least one edition."
        : $"{n} of {ConvertPicks.Count} editions are included, and Setup offers only these. The ones most people need are ticked to start with, so Setup can match the key a PC came with; fewer editions convert quicker.";
    private void PickChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => OnPropertyChanged(nameof(EditionPickText));
    private ICommand? _allEditions;
    public ICommand AllEditionsCommand => _allEditions ??= new RelayCommand(() => { foreach (var p in ConvertPicks) p.Include = true; });
    /// <summary>Null when every edition is ticked (convert them all).</summary>
    private List<int>? PickedEditions() => ConvertPicks.All(p => p.Include) ? null : ConvertPicks.Where(p => p.Include).Select(p => p.Image.Index).ToList();

    /// <summary>"about 10 to 20 minutes", or "about 12 minutes on this PC" when it comes from History.</summary>
    private static string Minutes(int lo, int hi) => lo == hi ? $"about {lo} minute{(lo == 1 ? "" : "s")} on this PC, going by its last conversions" : $"about {lo} to {hi} minutes on most PCs";

    private bool ConfirmConvert()
    {
        if (!IsWindows || IsToGo || !HasEsd || IsFlash) return true;
        if (ConvertEsd && ConvertPicks.Count > 0 && !ConvertPicks.Any(p => p.Include)) { Problem("Tick at least one Windows edition to include, under Advanced, Windows Setup Choices."); return false; }
        var (lo, hi) = UsbPlans.ConvertMinutes(_esdBytes, false);
        var (flo, fhi) = UsbPlans.ConvertMinutes(_esdBytes, true);
        // This PC's own past conversions, when there are any, beat the rough guess (USB Writer History, Ted 2026-11-28).
        var past = JobHistory.Load();
        if (JobHistory.ConvertSecondsPerGb(past, false) is { } slow) lo = hi = Math.Max(1, (int)Math.Round(slow * _esdBytes / 1e9 / 60));
        if (JobHistory.ConvertSecondsPerGb(past, true) is { } quick) flo = fhi = Math.Max(1, (int)Math.Round(quick * _esdBytes / 1e9 / 60));
        var choice = Dialogs.Choose(MessageKind.Question, "Convert to Install.wim?",
            $"This image keeps Windows in {_esdName} ({ByteText(_esdBytes)}). Making it one install.wim is the recommended choice: "
            + "Setup reads it on every PC, and it can be opened, serviced and changed later. "
            + $"Convert (Recommended) uses fast compression and adds {Minutes(flo, fhi)}.\n\n"
            + $"Smallest File uses maximum compression, like Microsoft's own install.wim: {Minutes(lo, hi)}. "
            + "Keep As It Is copies the image's own file, with no extra time."
            + (ConvertPicks.Count > 1 ? $"\n\nEditions included: {string.Join(", ", ConvertPicks.Where(p => p.Include).Select(p => p.Name))} ({ConvertPicks.Count(p => p.Include)} of {ConvertPicks.Count})." : "")
            + " You can change these under Advanced, Windows Setup Choices.",
            null, ["Cancel", "Keep As It Is", "Smallest File", "Convert (Recommended)"], 3, 0);
        if (choice == 0) return false;
        ConvertEsd = choice != 1;
        ConvertFast = choice == 3;
        return true;
    }
    /// <summary>Convert install.esd to install.wim on the drive (Ted, 2026-11-28, default on).</summary>
    public bool ConvertEsd { get => _convertEsd; set { if (Set(ref _convertEsd, value)) OnPropertyChanged(nameof(ShowEditionPicks)); } }
    /// <summary>The picked image keeps its Windows editions in install.esd (set while looking inside the image).</summary>
    public bool HasEsd { get => _hasEsd; private set => System.Windows.Application.Current.Dispatcher.Invoke(() => { if (Set(ref _hasEsd, value)) OnPropertyChanged(nameof(ShowEditionPicks)); }); }
    /// <summary>Whether this PC has the 2023-signed start-up files for the picked image's processor.</summary>
    public bool Can2023 => UsbWriter.BootFiles2023Folder(_arch) is not null;
    public string BootFiles2023Text => Can2023
        ? "For PCs whose firmware only trusts Microsoft's 2023 certificate. Older PCs that haven't had that update won't start from the drive."
        : "This PC doesn't have the 2023-signed start-up files for this image (Windows 11 with recent updates puts them in Windows\\Boot\\EFI_EX).";
    /// <summary>Remove the TPM 2.0, Secure Boot and 4 GB memory requirements.</summary>
    public bool SkipHardwareChecks { get => _skipChecks; set => Set(ref _skipChecks, value); }
    /// <summary>Let setup finish without a Microsoft account (and without the internet).</summary>
    public bool SkipOnlineAccount { get => _skipAccount; set => Set(ref _skipAccount, value); }
    /// <summary>Answer the privacy questions with everything off.</summary>
    public bool SkipPrivacyQuestions { get => _skipPrivacy; set => Set(ref _skipPrivacy, value); }
    public bool MakeLocalAccount { get => _makeAccount; set => Set(ref _makeAccount, value); }
    private string _accountName;
    public string AccountName { get => _accountName; set => Set(ref _accountName, value ?? ""); }
    /// <summary>Use this PC's language, region and keyboard so setup doesn't ask.</summary>
    public bool UseThisPcsRegion { get => _useLocale; set => Set(ref _useLocale, value); }
    private readonly string _locale;
    public string RegionText => $"Uses {CultureInfo.CurrentCulture.DisplayName} ({_locale}) for the language, region and keyboard.";

    // ------------------------------------------------------------------ commands

    public ICommand RefreshCommand { get; }
    public ICommand BrowseCommand { get; }
    public ICommand UseOpenCommand { get; }
    public ICommand HashCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand DownloadWindowsCommand { get; }
    public ICommand UseMyNameCommand { get; }

    private async Task StartAsync()
    {
        if (Drive is not { } disk) return;
        if (ShowImage && !File.Exists(ImagePath)) { Problem("Pick the image first."); return; }
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart(IsSave ? "Reading a whole drive needs administrator rights." : "Writing a whole USB drive needs administrator rights.");
            return;
        }
        if (IsSave) { await SaveAsync(disk); return; }
        if (!await ConfirmNonUsbAsync(disk)) return;
        if (IsClone)
        {
            if (CloneSource is not { } source) return;
            if (DiskToVhd.CloneProblem(source, disk) is { } problem) { Problem(problem); return; }
            if (!Dialogs.Delete($"{disk.Name} ({ByteText(disk.Size)}, {disk.Drives}) will be erased and become an exact copy of {source.Name} ({ByteText(source.Size)}).",
                    "Erase This Drive?", "Everything on the target drive is lost. Check it's the right drive: unplug any you want to keep."))
                return;
            if (!ConfirmTypedFormat(disk)) return;
            await CloneAsync(source, disk);
            await RefreshAsync();
            return;
        }
        if (IsMulti)
        {
            var multiFirst = WipeThorough ? " Every partition is removed and the whole drive overwritten first." : " Every partition is removed first.";
            if (!Dialogs.Delete($"{disk.Name} ({ByteText(disk.Size)}, {disk.Drives}) will be formatted and everything on it deleted.{multiFirst} It becomes a multi-boot drive with {MultiIsos.Count} ISO{(MultiIsos.Count == 1 ? "" : "s")} and a menu to pick one.{(Verify ? " Afterwards each ISO is read back and checked." : "")}",
                    "Format and Erase This Drive?", "All the information on this drive is deleted and can't be brought back. Check it's the right drive: unplug any you want to keep."))
                return;
            if (!ConfirmTypedFormat(disk)) return;
            await MultiAsync(disk);
            await RefreshAsync();
            return;
        }
        if (!ConfirmConvert()) return;
        var what = IsFlash ? $"{Path.GetFileName(ImagePath)} will be written over the whole drive."
            : IsToGo && IsWindows ? $"Windows ({Edition?.Name ?? "the first edition"}) will be installed on it."
            : $"It will be set up as a bootable drive from {Path.GetFileName(ImagePath)}.";
        var first = WipeThorough ? " Every partition is removed and the whole drive overwritten first." : " Every partition is removed first.";
        var check = Verify ? " Afterwards the drive is read back and checked." : "";
        if (!Dialogs.Delete($"{disk.Name} ({ByteText(disk.Size)}, {disk.Drives}) will be formatted and everything on it deleted.{first} {what}{check}", "Format and Erase This Drive?",
                "All the information on this drive is deleted and can't be brought back. Check it's the right drive: unplug any you want to keep."))
            return;
        if (!ConfirmTypedFormat(disk)) return;
        if (IsFlash) await FlashAsync(disk);
        else await BootableAsync(disk);
        await RefreshAsync();
    }

    private async Task FlashAsync(WipeDisk disk)
    {
        var image = ImagePath;
        bool verify = Verify;
        WipeLevel? wipe = WipeFirst ? (WipeThorough ? WipeLevel.Thorough : WipeLevel.Quick) : null;
        JobProgress? job = null;
        bool ok = await RunAsync("Flash " + Path.GetFileName(image), async (log, p, ct) =>
        {
            job = Job(p, disk, wipe, new FileInfo(image).Length * (verify ? 1 + JobProgress.ReadBack : 1));
            if (wipe is { } level) await WipeAsync(disk, level, null, log, job, ct);
            job.Begin(JobProgress.Placeholder);
            var hash = await Task.Run(() => UsbWriter.Flash(disk, image, verify, job, ct, log), ct);
            Hash = hash;
            return $"Flashed {Path.GetFileName(image)} to {disk.Name}{(verify ? " and checked it: the drive reads back the same" : "")}. SHA-256 {hash}. You can unplug it now.";
        });
        Record("Flash " + Path.GetFileName(image), job, ok, image, new FileInfo(image).Length, disk, $"check {(verify ? "on" : "off")}");
    }

    private async Task BootableAsync(WipeDisk disk)
    {
        if (IsWindows && IsToGo && Edition is null) { Problem("Pick the Windows edition to install."); return; }
        var o = new BootableUsbOptions
        {
            Gpt = IsGpt, Target = Target.Value, FileSystem = ShowToGo ? "NTFS" : FileSystem, ClusterSize = ClusterSize?.Value ?? 0,
            Label = ShowToGo ? "" : Label, QuickFormat = QuickFormat, BadBlockPasses = CheckBadBlocks ? (TwoPasses ? 2 : 1) : 0,
            WindowsOption = IsWindows && IsToGo ? WindowsImageOption.WindowsToGo : WindowsImageOption.StandardInstall,
            ImageIndex = Edition?.Index ?? 1,
            PersistenceMb = IsLinux ? (int)PersistenceMb : 0,
            Verify = Verify, ExtendedLabel = ExtendedLabel, Use2023BootFiles = IsWindows && Use2023BootFiles && Can2023, ConvertEsdToWim = ConvertEsd, FastConvert = ConvertFast, ConvertEditions = PickedEditions(), SmallStartPartition = SmallStart,
            Setup = IsWindows ? new WindowsSetupChoices
            {
                SkipHardwareChecks = SkipHardwareChecks, SkipOnlineAccount = SkipOnlineAccount, SkipPrivacyQuestions = SkipPrivacyQuestions,
                LocalAccount = MakeLocalAccount ? UsbPlans.SafeAccountName(AccountName) : "",
                Locale = UseThisPcsRegion ? _locale : "",
                NoAutoEncryption = NoAutoEncryption, LeaveOutExtras = LeaveOutExtras, BlockOldBootManagers = BlockOldBootManagers,
            } : null,
        };
        var iso = ImagePath;
        WipeLevel? wipe = WipeFirst ? (WipeThorough ? WipeLevel.Thorough : WipeLevel.Quick) : null;
        JobProgress? job = null;
        string title = o.WindowsOption == WindowsImageOption.WindowsToGo ? "Install Windows to USB" : "Make Bootable USB";
        long convertBytes = IsWindows && HasEsd && o.ConvertEsdToWim && o.WindowsOption != WindowsImageOption.WindowsToGo ? _esdBytes : 0;
        bool ok = await RunAsync(title, async (log, p, ct) =>
        {
            job = Job(p, disk, wipe, new FileInfo(iso).Length * (o.Verify ? 1 + JobProgress.ReadBack : 1) + JobProgress.QuickSetup);
            if (wipe is { } level) await WipeAsync(disk, level, null, log, job, ct);
            job.Begin(JobProgress.Placeholder);
            var letter = await Task.Run(() => UsbWriter.MakeBootable(disk, iso, o, job, ct, log), ct);
            if (o.WindowsOption != WindowsImageOption.WindowsToGo && UsbPlans.Label(o.Label, o.FileSystem) is { Length: > 0 } used)
                System.Windows.Application.Current.Dispatcher.Invoke(() => SetRecentNames(UsbPlans.RememberName(RecentNames, used)));
            return o.WindowsOption == WindowsImageOption.WindowsToGo
                ? $"Windows is installed on {disk.Name}. Start a PC from it (its start-up menu key) to finish setting it up."
                : $"{letter} is ready{(o.Verify ? " and checked: every file reads back the same as in the image" : "")}. Start a PC from it (its start-up menu key, often F12, F11, Esc or F8) to {(IsWindows ? "install Windows" : "run it")}.";
        });
        Record(title, job, ok, iso, new FileInfo(iso).Length, disk, $"{o.FileSystem}, {(o.Gpt ? "GPT" : "MBR")}, {(convertBytes > 0 ? (o.FastConvert ? "convert fast" : "convert smallest") + (o.ConvertEditions is { Count: > 0 } ed ? $", {ed.Count} of {ConvertPicks.Count} editions" : ", all editions") : "no conversion")}, check {(o.Verify ? "on" : "off")}", convertBytes, o.FastConvert);
    }

    private async Task CloneAsync(WipeDisk source, WipeDisk target)
    {
        bool usedOnly = CloneUsedOnly, verify = Verify;
        WipeLevel? wipe = WipeFirst ? (WipeThorough ? WipeLevel.Thorough : WipeLevel.Quick) : null;
        JobProgress? job = null;
        bool ok = await RunAsync("Clone Drive", async (log, p, ct) =>
        {
            job = Job(p, target, wipe, source.Size * (verify ? 1 + JobProgress.ReadBack : 1));
            if (wipe is { } level) await WipeAsync(target, level, null, log, job, ct);
            job.Begin(JobProgress.Placeholder);
            await Task.Run(() => DiskToVhd.Clone(source, target, usedOnly, verify, UsbWriter.Recheck, job, ct, log), ct);
            ActivityLog.Write("USB Writer", $"cloned {source.Name} onto {target.Name}");
            return $"{target.Name} is now a copy of {source.Name}{(verify ? ", checked by reading it back" : "")}. "
                + (target.Size > source.Size ? "The extra space is left free; Disk Management can stretch the last partition into it. " : "")
                + "While both drives are plugged in, Windows may keep one offline: they share a disk ID.";
        });
        Record("Clone Drive", job, ok, source.Name, source.Size, target, $"{(usedOnly ? "used space only" : "whole drive")}, check {(verify ? "on" : "off")}");
    }

    private async Task SaveAsync(WipeDisk disk)
    {
        var kind = SaveKind;
        if (DiskToVhd.SizeProblem(disk.Size, kind) is { } tooBig) { Problem(tooBig); return; }
        var ext = DiskToVhd.Extension(kind);
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = kind == VirtualDiskKind.Img ? "Save the Drive as an Image" : $"Save the Drive as a {ext.TrimStart('.').ToUpperInvariant()}",
            Filter = kind switch { VirtualDiskKind.Vhd => "VHD Files (*.vhd)|*.vhd", VirtualDiskKind.Vhdx => "VHDX Files (*.vhdx)|*.vhdx", _ => "Drive Images (*.img)|*.img" },
            FileName = $"Disk {disk.Number} {disk.Model}{ext}".Replace('/', ' '),
        };
        if (dialog.ShowDialog() != true) return;
        var target = dialog.FileName;
        bool usedOnly = UsedSpaceOnly;
        await RunAsync(StartLabel.TrimEnd('…'), async (log, p, ct) =>
        {
            await Task.Run(() => DiskToVhd.Save(disk, target, kind, usedOnly, p, ct, log), ct);
            ActivityLog.Write("USB Writer", $"saved {disk.Name} to {target}");
            return kind == VirtualDiskKind.Img
                ? $"Saved {disk.Name} as {Path.GetFileName(target)}. Flash an Image can write it back."
                : $"Saved {disk.Name} as {Path.GetFileName(target)}. Open it in Hyper-V, or attach it in Disk Management (or Virtual Drives here) to look inside.";
        });
    }
}

/// <summary>An ISO waiting to go on a multi-boot drive, with what Kodiak Cleaner can tell about how it starts.</summary>
public sealed record MultiIsoRow(string Path, long Size, string Note)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string SizeText => DiscTabViewModel.ByteText(Size);
}

/// <summary>One Windows edition, ticked when it goes in the converted install.wim.</summary>
public sealed class EditionPick(WimImage image) : ObservableObject
{
    public WimImage Image { get; } = image;
    public string Name => Image.Name;
    public string About { get; } = UsbPlans.EditionInfo(image.Name).About;
    private bool _include = UsbPlans.EditionInfo(image.Name).Default;
    public bool Include { get => _include; set => Set(ref _include, value); }
}
