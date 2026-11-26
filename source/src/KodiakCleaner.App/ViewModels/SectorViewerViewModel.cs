using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Tools.Discs;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Archives and Discs › Sector Viewer (Ted, 2026-11-26): look at the raw sectors of an image file or a whole disk, one at a time,
/// in hex and text, with the well-known ones explained (MBR, GPT, FAT, NTFS, exFAT, ISO 9660, El Torito). Read-only: it never
/// writes. A whole disk needs administrator rights; files don't.
/// </summary>
public sealed class SectorViewerViewModel : DiscTabViewModel, IDisposable
{
    private SectorSource? _source;
    private bool _read;

    public SectorViewerViewModel(object page) : base(page)
    {
        OpenFileCommand = new RelayCommand(OpenFile, () => IsIdle);
        OpenDiskCommand = new RelayCommand(OpenDisk, () => IsIdle && Disk is not null);
        RefreshDisksCommand = new RelayCommand(RefreshAsync, () => IsIdle);
        FirstCommand = new RelayCommand(() => Show(0), () => _source is not null && Sector > 0);
        PreviousCommand = new RelayCommand(() => Show(Sector - 1), () => _source is not null && Sector > 0);
        NextCommand = new RelayCommand(() => Show(Sector + 1), () => _source is not null && Sector < _source.SectorCount - 1);
        LastCommand = new RelayCommand(() => Show(_source!.SectorCount - 1), () => _source is not null && Sector < _source.SectorCount - 1);
        GoCommand = new RelayCommand(() =>
        {
            if (long.TryParse(GoTo.Replace(",", "").Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var n)) Show(n);
            else Problem("Type a sector number.");
        }, () => _source is not null);
        JumpCommand = new RelayCommand<Pick<long>>(j => Show(j.Value));
    }

    public ObservableCollection<WipeDisk> Disks { get; } = new();
    private WipeDisk? _disk;
    public WipeDisk? Disk { get => _disk; set => Set(ref _disk, value); }

    public ObservableCollection<SectorField> Fields { get; } = new();
    /// <summary>Quick jumps to the sectors worth looking at for this source.</summary>
    public ObservableCollection<Pick<long>> Jumps { get; } = new();

    private long _sector;
    public long Sector { get => _sector; private set { if (Set(ref _sector, value)) OnPropertyChanged(nameof(PositionText)); } }

    private string _goTo = "0";
    public string GoTo { get => _goTo; set => Set(ref _goTo, value ?? ""); }

    private string _hex = "";
    public string Hex { get => _hex; private set => Set(ref _hex, value); }

    private string _kind = "";
    public string Kind { get => _kind; private set => Set(ref _kind, value); }

    public bool HasSource => _source is not null;
    public string SourceText => _source is null ? "Open an image file or a disk to look at its sectors." : $"{_source.Name}: {_source.SectorCount:N0} sectors of {_source.SectorSize:N0} bytes ({ByteText(_source.Length)}). Read-only.";
    public string PositionText => _source is null ? "" : $"Sector {Sector:N0} of {_source.SectorCount - 1:N0}, byte {Sector * _source.SectorSize:N0}";

    public ICommand OpenFileCommand { get; }
    public ICommand OpenDiskCommand { get; }
    public ICommand RefreshDisksCommand { get; }
    public ICommand FirstCommand { get; }
    public ICommand PreviousCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand LastCommand { get; }
    public ICommand GoCommand { get; }
    public ICommand JumpCommand { get; }

    public void EnsureLoaded()
    {
        if (!_read) _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        _read = true;
        var list = await Task.Run(() => { try { return DriveWiper.ListDisks(); } catch (Exception) { return new List<WipeDisk>(); } });
        var keep = Disk?.Number;
        Disks.Clear();
        foreach (var d in list) Disks.Add(d);
        Disk = Disks.FirstOrDefault(d => d.Number == keep) ?? Disks.FirstOrDefault();
    }

    private void OpenFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Open an Image File", Filter = "Disc and Drive Images (*.iso, *.img, *.bin, *.vhd, *.raw)|*.iso;*.img;*.bin;*.vhd;*.raw|All Files (*.*)|*.*" };
        if (dialog.ShowDialog() != true) return;
        try { Use(SectorSource.OpenFile(dialog.FileName)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Problem(ex.Message); }
    }

    private void OpenDisk()
    {
        if (Disk is not { } d) return;
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Reading a whole disk needs administrator rights. Image files open without them.");
            return;
        }
        try { Use(SectorSource.OpenDisk(d.Number, d.Name, d.Size)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Core.Tools.Archives.ArchiveException) { Problem(ex.Message); }
    }

    private void Use(SectorSource source)
    {
        _source?.Dispose();
        _source = source;
        Jumps.Clear();
        if (source.SectorSize == 2048)
        {
            Jumps.Add(new Pick<long>("Boot Record (17)", 17));
            Jumps.Add(new Pick<long>("Primary Volume Descriptor (16)", 16));
            Jumps.Add(new Pick<long>("Start (0)", 0));
        }
        else
        {
            Jumps.Add(new Pick<long>("GPT Header (1)", 1));
            Jumps.Add(new Pick<long>("Master Boot Record (0)", 0));
            var first = source.Read(0);
            uint start = BitConverter.ToUInt32(first, 446 + 8);
            if (first[510] == 0x55 && first[511] == 0xAA && first[446 + 4] is not (0 or 0xEE) && start < source.SectorCount)
                Jumps.Add(new Pick<long>($"Partition 1 Boot Sector ({start:N0})", start));
            else if (first[446 + 4] == 0xEE && source.SectorCount > 34)
            {
                var gptEntry = source.Read(2);
                long firstLba = (long)BitConverter.ToUInt64(gptEntry, 32);
                if (firstLba > 0 && firstLba < source.SectorCount) Jumps.Add(new Pick<long>($"Partition 1 Boot Sector ({firstLba:N0})", firstLba));
            }
            Jumps.Add(new Pick<long>("Partition Entries (2)", 2));
        }
        var sorted = Jumps.OrderBy(j => j.Label, StringComparer.CurrentCultureIgnoreCase).ToList(); // A to Z
        Jumps.Clear();
        foreach (var j in sorted) Jumps.Add(j);
        OnPropertyChanged(nameof(HasSource));
        OnPropertyChanged(nameof(SourceText));
        _sector = -1;
        Show(source.SectorSize == 2048 && source.SectorCount > 16 ? 16 : 0);
    }

    private void Show(long sector)
    {
        if (_source is null) return;
        sector = Math.Clamp(sector, 0, _source.SectorCount - 1);
        byte[] data;
        try { data = _source.Read(sector); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Problem($"Sector {sector:N0} couldn't be read: {ex.Message}"); return; }
        Sector = sector;
        GoTo = sector.ToString("N0", CultureInfo.CurrentCulture);
        Hex = string.Join("\n", SectorViewer.HexLines(data, sector * _source.SectorSize));
        Kind = SectorViewer.Kind(data, sector, _source.SectorSize) ?? (data.All(b => b == 0) ? "Empty (All Zeros)" : "Data");
        Fields.Clear();
        foreach (var f in SectorViewer.Describe(data, sector, _source.SectorSize)) Fields.Add(f);
        Result = "";
        CommandManager.InvalidateRequerySuggested();
    }

    public void Dispose() => _source?.Dispose();
}
