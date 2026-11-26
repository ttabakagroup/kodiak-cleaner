using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Tools.Discs;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One choice in a drop-down: what it says and what it means.</summary>
public sealed record Pick<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

/// <summary>
/// Archives and Discs › USB Drives (Ted, 2026-11-26). Three jobs, picked with segments:
/// Flash an Image writes any image byte for byte in three steps (pick the image, pick the drive, flash and check);
/// Bootable USB makes a Windows or Linux setup drive from an ISO with the partition scheme, file system, Windows Setup choices
/// and Linux persistence picked here, or installs Windows itself to the drive (Windows To Go);
/// Save Drive as Image copies a whole drive into an .img file. Only USB and removable drives are listed unless Show Every
/// Drive is on, and the Drive Wiper's guard refuses the Windows drive and anything Kodiak Cleaner needs, even then.
/// </summary>
public sealed class UsbDrivesViewModel : DiscTabViewModel
{
    private readonly Func<string?> _openImage;
    private bool _read;
    private CancellationTokenSource? _inspect;

    public const string DownloadWindowsUrl = "https://www.microsoft.com/software-download/windows11";

    public UsbDrivesViewModel(object page, Func<string?> openImage) : base(page)
    {
        _openImage = openImage;
        RefreshCommand = new RelayCommand(RefreshAsync, () => IsIdle);
        BrowseCommand = new RelayCommand(Browse, () => IsIdle);
        UseOpenCommand = new RelayCommand(() => { if (_openImage() is { } f) ImagePath = f; }, () => IsIdle && _openImage() is not null);
        HashCommand = new RelayCommand(HashAsync, () => IsIdle && File.Exists(ImagePath));
        StartCommand = new RelayCommand(StartAsync, () => IsIdle && Drive is not null && (IsSave || ImagePath.Length > 0));
        DownloadWindowsCommand = new RelayCommand(() => Shell.OpenUrl(DownloadWindowsUrl));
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

    private void Mode(string m)
    {
        if (_mode == m) return;
        _mode = m;
        foreach (var n in new[] { nameof(IsFlash), nameof(IsBootable), nameof(IsSave), nameof(StartLabel), nameof(ShowImage), nameof(ShowWindows), nameof(ShowLinux), nameof(ShowToGo), nameof(ShowSetup), nameof(CanPickFileSystem), nameof(ShowFormatChoices) })
            OnPropertyChanged(n);
        CommandManager.InvalidateRequerySuggested();
    }

    public string StartLabel => IsFlash ? "Flash" : IsBootable ? (IsToGo && IsWindows ? "Install Windows" : "Make Bootable USB") : "Save Drive as Image…";
    public bool ShowImage => !IsSave;

    // ------------------------------------------------------------------ drives

    public ObservableCollection<WipeDisk> Drives { get; } = new();

    private WipeDisk? _drive;
    public WipeDisk? Drive { get => _drive; set { if (Set(ref _drive, value)) { OnPropertyChanged(nameof(DriveText)); PickFileSystems(); } } }
    public string DriveText => _drive is null ? (Drives.Count == 0 && _read ? "No USB drive found. Plug one in and click Refresh." : "Pick a drive.")
        : $"{_drive.KindName}, {ByteText(_drive.Size)}, {_drive.Drives}. Everything on it will be replaced.";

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
        bool every = ShowEveryDrive;
        var list = await Task.Run(() => { try { return UsbWriter.ListTargets(every); } catch (Exception) { return new List<WipeDisk>(); } });
        Drives.Clear();
        foreach (var d in list) Drives.Add(d);
        Drive = Drives.FirstOrDefault(d => d.Number == keep) ?? Drives.FirstOrDefault();
        OnPropertyChanged(nameof(DriveText));
    }

    // ------------------------------------------------------------------ the image

    private string _imagePath = "";
    public string ImagePath { get => _imagePath; set { if (Set(ref _imagePath, value ?? "")) { Hash = ""; _ = InspectAsync(); } } }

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
        foreach (var n in new[] { nameof(ShowWindows), nameof(ShowLinux), nameof(ShowSetup), nameof(ShowToGo), nameof(StartLabel), nameof(CanPickFileSystem), nameof(ShowFormatChoices) }) OnPropertyChanged(n);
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
        Editions.Clear(); Edition = null; IsWindows = false; IsLinux = false; _linux = null;
        if (!File.Exists(path)) { ImageText = path.Length == 0 ? "No image picked yet." : "That file isn't there any more."; return; }
        var size = ByteText(new FileInfo(path).Length);
        ImageText = $"{Path.GetFileName(path)}, {size}. Looking inside…";
        var info = await Task.Run<(string Kind, LinuxLive? Linux, string Arch, List<WimImage> Editions)>(() =>
        {
            try
            {
                using var stream = File.OpenRead(path);
                if (ArchiveFormats.Detect(stream, path) != ArchiveFormat.Iso) return (Kind: "", Linux: (LinuxLive?)null, Arch: "", Editions: new List<WimImage>());
                stream.Dispose();
                using var r = ArchiveReader.Open(path);
                var paths = r.Items.Where(i => !i.IsFolder).Select(i => i.Path).ToList();
                if (UsbPlans.IsWindowsSetup(paths))
                {
                    var editions = new List<WimImage>();
                    var wim = r.Items.FirstOrDefault(i => !i.IsFolder && (i.Path.Equals("sources/install.wim", StringComparison.OrdinalIgnoreCase) || i.Path.Equals("sources/install.esd", StringComparison.OrdinalIgnoreCase)));
                    if (wim is not null && r.StreamOf(wim) is { } open)
                    {
                        using var s = open();
                        editions.AddRange(Dism.ReadEditions(s));
                    }
                    return ("windows", null, UsbPlans.WindowsArchitecture(paths), editions);
                }
                return (UsbPlans.DetectLinux(paths) is { } l ? "linux" : "other", UsbPlans.DetectLinux(paths), "", new List<WimImage>());
            }
            catch (Exception ex) when (ex is IOException or ArchiveException or InvalidDataException or UnauthorizedAccessException)
            {
                return ("", null, "", new List<WimImage>());
            }
        });
        if (cts.IsCancellationRequested) return;
        _arch = info.Arch.Length > 0 ? info.Arch : "amd64";
        _linux = info.Linux;
        foreach (var e in info.Editions) Editions.Add(e);
        Edition = Editions.FirstOrDefault(e => e.Name.EndsWith(" Pro", StringComparison.OrdinalIgnoreCase)) ?? Editions.FirstOrDefault();
        IsWindows = info.Kind == "windows";
        IsLinux = info.Kind == "linux";
        ImageText = info.Kind switch
        {
            "windows" => $"{Path.GetFileName(path)}, {size}. Windows Setup ({(_arch == "arm64" ? "Arm" : "64-bit")}){(Editions.Count > 0 ? $", {Editions.Count} editions" : "")}.",
            "linux" => $"{Path.GetFileName(path)}, {size}. A Linux live system{(_linux == LinuxLive.Casper ? " (Ubuntu style)" : " (Debian style)")}.",
            "other" => $"{Path.GetFileName(path)}, {size}. A disc image. Bootable USB copies its files; Flash an Image writes it as it is.",
            _ => $"{Path.GetFileName(path)}, {size}. A drive image: flash it as it is.",
        };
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
    public Pick<TargetSystem> Target { get => _target; set { if (value is not null && Set(ref _target, value)) { FixScheme(); PickFileSystems(); } } }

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
    public string FileSystem { get => _fileSystem; set { if (value is not null && Set(ref _fileSystem, value)) Clusters(); } }
    public bool CanPickFileSystem => !ShowToGo;
    /// <summary>Windows To Go always makes its own start-up and NTFS partitions, so the format choices are hidden.</summary>
    public bool ShowFormatChoices => !ShowToGo;

    public ObservableCollection<Pick<int>> ClusterSizes { get; } = new();
    private Pick<int>? _cluster;
    public Pick<int>? ClusterSize { get => _cluster; set => Set(ref _cluster, value); }

    /// <summary>File systems the picked start-up type can use (UEFI reads only FAT32), then the cluster sizes for the one picked.</summary>
    private void PickFileSystems()
    {
        var keep = _fileSystem;
        var list = UsbPlans.FileSystemsFor(_target?.Value ?? TargetSystem.Uefi).ToList();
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
        if (Label.Length == 0 || Label == _autoLabel) Label = _autoLabel = UsbPlans.Label(IsWindows ? "WINSETUP" : IsLinux ? "LIVE USB" : "USB DRIVE", _fileSystem);
    }

    private void Clusters()
    {
        ClusterSizes.Clear();
        ClusterSizes.Add(new Pick<int>("Default", 0));
        foreach (var c in UsbPlans.ClusterSizes(_fileSystem)) ClusterSizes.Add(new Pick<int>(c >= 1024 ? $"{c / 1024} KB" : $"{c} Bytes", c));
        ClusterSize = ClusterSizes[0];
    }

    private string _autoLabel = "";
    private string _label = "";
    public string Label { get => _label; set => Set(ref _label, value ?? ""); }

    private bool _quick = true;
    public bool QuickFormat { get => _quick; set => Set(ref _quick, value); }

    private bool _badBlocks;
    /// <summary>Write and read back every part of the drive first (slow), to catch a failing or fake drive.</summary>
    public bool CheckBadBlocks { get => _badBlocks; set => Set(ref _badBlocks, value); }

    private bool _twoPasses;
    public bool TwoPasses { get => _twoPasses; set => Set(ref _twoPasses, value); }

    private double _persistence;
    /// <summary>Linux: room (MB) for files and settings that last between starts. 0 = none.</summary>
    public double PersistenceMb { get => _persistence; set { if (Set(ref _persistence, Math.Round(value / 64) * 64)) OnPropertyChanged(nameof(PersistenceText)); } }
    public double PersistenceMax => Ext2Image.MaxBytes >> 20;
    public string PersistenceText => _persistence < 16 ? "None: nothing is kept between starts." : $"{ByteText((long)_persistence << 20)} kept between starts.";

    // ------------------------------------------------------------------ Windows Setup choices

    private bool _skipChecks = true, _skipAccount, _skipPrivacy, _makeAccount, _useLocale;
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
        if (!IsSave && !File.Exists(ImagePath)) { Problem("Pick the image first."); return; }
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Writing a whole USB drive needs administrator rights.");
            return;
        }
        if (IsSave) { await SaveAsync(disk); return; }
        var what = IsFlash ? $"{Path.GetFileName(ImagePath)} will be written over the whole drive."
            : IsToGo && IsWindows ? $"Windows ({Edition?.Name ?? "the first edition"}) will be installed on it."
            : $"It will be set up as a bootable drive from {Path.GetFileName(ImagePath)}.";
        if (!Dialogs.Warn($"{disk.Name} ({ByteText(disk.Size)}, {disk.Drives}) will be erased. {what}", "Erase This Drive?",
                "Everything on the drive is lost. Check it's the right drive: unplug any you want to keep."))
            return;
        if (IsFlash) await FlashAsync(disk);
        else await BootableAsync(disk);
        await RefreshAsync();
    }

    private async Task FlashAsync(WipeDisk disk)
    {
        var image = ImagePath;
        bool verify = Verify;
        await RunAsync("Flash " + Path.GetFileName(image), async (log, p, ct) =>
        {
            var hash = await Task.Run(() => UsbWriter.Flash(disk, image, verify, p, ct, log), ct);
            Hash = hash;
            return $"Flashed {Path.GetFileName(image)} to {disk.Name}{(verify ? " and checked it: the drive reads back the same" : "")}. SHA-256 {hash}. You can unplug it now.";
        });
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
            Setup = IsWindows ? new WindowsSetupChoices
            {
                SkipHardwareChecks = SkipHardwareChecks, SkipOnlineAccount = SkipOnlineAccount, SkipPrivacyQuestions = SkipPrivacyQuestions,
                LocalAccount = MakeLocalAccount ? UsbPlans.SafeAccountName(AccountName) : "",
                Locale = UseThisPcsRegion ? _locale : "",
            } : null,
        };
        var iso = ImagePath;
        await RunAsync(o.WindowsOption == WindowsImageOption.WindowsToGo ? "Install Windows to USB" : "Make Bootable USB", async (log, p, ct) =>
        {
            var letter = await Task.Run(() => UsbWriter.MakeBootable(disk, iso, o, p, ct, log), ct);
            return o.WindowsOption == WindowsImageOption.WindowsToGo
                ? $"Windows is installed on {disk.Name}. Start a PC from it (its start-up menu key) to finish setting it up."
                : $"{letter} is ready. Start a PC from it (its start-up menu key, often F12, F11, Esc or F8) to {(IsWindows ? "install Windows" : "run it")}.";
        });
    }

    private async Task SaveAsync(WipeDisk disk)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Save the Drive as an Image", Filter = "Drive Images (*.img)|*.img", FileName = $"Disk {disk.Number} {disk.Model}.img".Replace('/', ' ') };
        if (dialog.ShowDialog() != true) return;
        var target = dialog.FileName;
        await RunAsync("Save Drive as Image", async (log, p, ct) =>
        {
            await Task.Run(() => UsbWriter.SaveDriveAsImage(disk, target, p, ct, log), ct);
            return $"Saved {disk.Name} as {Path.GetFileName(target)}. Flash an Image can write it back.";
        });
    }
}
