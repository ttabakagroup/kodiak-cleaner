using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools.Discs;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Archives and Discs › Burn (Ted, 2026-11-26): burns an ISO to a CD, DVD or Blu-ray with Windows' own disc burning (IMAPI2),
/// reads it back to check it, erases rewritable discs, copies a data disc to an ISO and ejects. Nothing needs administrator rights.
/// </summary>
public sealed class BurnViewModel : DiscTabViewModel
{
    private readonly Func<string?> _openImage;
    private bool _read;

    public BurnViewModel(object page, Func<string?> openImage) : base(page)
    {
        _openImage = openImage;
        RefreshCommand = new RelayCommand(RefreshAsync, () => IsIdle);
        BrowseCommand = new RelayCommand(Browse, () => IsIdle);
        UseOpenCommand = new RelayCommand(() => ImagePath = _openImage() ?? ImagePath, () => IsIdle && _openImage() is not null);
        BurnCommand = new RelayCommand(BurnAsync, () => IsIdle && Recorder is not null && ImagePath.Length > 0);
        EraseCommand = new RelayCommand(EraseAsync, () => IsIdle && Recorder is not null);
        CopyCommand = new RelayCommand(CopyAsync, () => IsIdle && Recorder is { Letter.Length: > 0 });
        EjectCommand = new RelayCommand(() => { if (Recorder is { } r) { DiscBurner.Eject(r.Id); Media = "Tray opened. Put a disc in and click Refresh."; } }, () => IsIdle && Recorder is not null);
    }

    public ObservableCollection<DiscRecorder> Recorders { get; } = new();

    private DiscRecorder? _recorder;
    public DiscRecorder? Recorder { get => _recorder; set { if (Set(ref _recorder, value)) { _ = ReadMediaAsync(); Steps(); } } }

    private string _media = "";
    /// <summary>The disc in the picked drive, in words.</summary>
    public string Media { get => _media; private set => Set(ref _media, value); }

    private string _imagePath = "";
    public string ImagePath { get => _imagePath; set { if (Set(ref _imagePath, value ?? "")) { OnPropertyChanged(nameof(ImageText)); Steps(); } } }

    // The Simple view: 1 Select Image, 2 Select Burner, 3 Burn.
    public bool HasImage => File.Exists(_imagePath);
    public string ImageName => HasImage ? Path.GetFileName(_imagePath) : "No image yet";
    public bool Step1Done => HasImage;
    public bool Step2Done => HasImage && Recorder is not null;
    public string Step1State => StepState(Step1Done, true);
    public string Step2State => StepState(Step2Done, HasImage);
    public string Step3State => StepState(false, Step2Done);
    private void Steps()
    {
        foreach (var n in new[] { nameof(HasImage), nameof(ImageName), nameof(Step1Done), nameof(Step2Done), nameof(Step1State), nameof(Step2State), nameof(Step3State) }) OnPropertyChanged(n);
    }
    public string ImageText => _imagePath.Length == 0 ? "No image picked yet." : File.Exists(_imagePath) ? $"{Path.GetFileName(_imagePath)}, {ByteText(new FileInfo(_imagePath).Length)}" : "That file isn't there any more.";

    private bool _eraseFirst = true;
    /// <summary>Erase a rewritable disc that has data on it before burning.</summary>
    public bool EraseFirst { get => _eraseFirst; set => Set(ref _eraseFirst, value); }

    private bool _verify = true;
    /// <summary>Read the disc back afterwards and compare it with the image.</summary>
    public bool Verify { get => _verify; set => Set(ref _verify, value); }

    private bool _ejectAfter = true;
    public bool EjectAfter { get => _ejectAfter; set => Set(ref _ejectAfter, value); }

    public bool IsAvailable => DiscBurner.IsAvailable;
    public string Summary => !IsAvailable ? "Windows' disc burning isn't available on this PC."
        : Recorders.Count == 0 ? (_read ? "No CD, DVD or Blu-ray burner was found. Plug one in and click Refresh." : "")
        : Recorders.Count == 1 ? "1 disc burner." : $"{Recorders.Count} disc burners.";

    public ICommand RefreshCommand { get; }
    public ICommand BrowseCommand { get; }
    public ICommand UseOpenCommand { get; }
    public ICommand BurnCommand { get; }
    public ICommand EraseCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand EjectCommand { get; }

    /// <summary>Lists the burners the first time the tab opens.</summary>
    public void EnsureLoaded()
    {
        if (!_read) _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        _read = true;
        if (!IsAvailable) { OnPropertyChanged(nameof(Summary)); return; }
        var keep = Recorder?.Id;
        var list = await Task.Run(() => { try { return DiscBurner.ListRecorders(); } catch (Exception) { return new List<DiscRecorder>(); } });
        Recorders.Clear();
        foreach (var r in list) Recorders.Add(r);
        Recorder = Recorders.FirstOrDefault(r => r.Id == keep) ?? Recorders.FirstOrDefault();
        OnPropertyChanged(nameof(Summary));
        if (Recorder is not null) await ReadMediaAsync();
    }

    private async Task ReadMediaAsync()
    {
        if (Recorder is not { } r) { Media = ""; return; }
        Media = "Reading the disc…";
        try
        {
            var m = await Task.Run(() => DiscBurner.ReadMedia(r.Id));
            Media = !m.Present ? "No disc in the drive."
                : !m.Writable ? $"{m.TypeName}: can be read and copied, not written."
                : m.Blank ? $"Blank {m.TypeName}, {ByteText(m.FreeBytes)} free."
                : m.Rewritable ? $"{m.TypeName} with data on it. It can be erased first."
                : $"{m.TypeName} with data on it, {ByteText(m.FreeBytes)} free.";
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or Core.Tools.Archives.ArchiveException) { Media = "The disc couldn't be read."; }
    }

    private void Browse()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Pick a Disc Image to Burn", Filter = "Disc Images (*.iso)|*.iso|All Files (*.*)|*.*" };
        if (dialog.ShowDialog() == true) ImagePath = dialog.FileName;
    }

    private async Task BurnAsync()
    {
        if (Recorder is not { } r) return;
        if (!File.Exists(ImagePath)) { Problem("Pick the ISO file to burn first."); return; }
        var image = ImagePath;
        bool verify = Verify, erase = EraseFirst, eject = EjectAfter;
        await RunAsync("Burn " + Path.GetFileName(image), async (log, p, ct) =>
        {
            await Task.Run(() => DiscBurner.BurnImage(r.Id, image, erase, Share(p, "Burning…"), ct, log), ct);
            string result = $"Burned {Path.GetFileName(image)}.";
            if (verify && r.Letter.Length > 0)
            {
                p.Report(new UsbProgress("Waiting for the disc to be ready…", null));
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                long diff = await Task.Run(() => DiscBurner.Verify(r.Letter, image, Share(p, "Checking the disc…"), ct, log), ct);
                if (diff >= 0) throw new Core.Tools.Archives.ArchiveException($"The disc doesn't read back the same as the image (first difference near {ByteText(diff)}). Try another disc or a slower drive.");
                result += " The disc reads back the same as the image.";
            }
            if (eject) DiscBurner.Eject(r.Id);
            Core.Util.ActivityLog.Write("Archives and Discs", $"burned {Path.GetFileName(image)} to a disc");
            return result;
        });
        await ReadMediaAsync();
    }

    private async Task EraseAsync()
    {
        if (Recorder is not { } r) return;
        var choice = Dialogs.Choose(MessageKind.Warning, "Erase This Disc?",
            "Everything on the rewritable disc goes. Quick erase takes a minute; full erase overwrites every part of it and can take as long as burning a full disc.",
            "This can't be undone, and it can't be stopped once it starts.", ["Cancel", "Full Erase", "Quick Erase"], 2, 0);
        if (choice == 0) return;
        bool full = choice == 1;
        CanCancel = false;
        await RunAsync(full ? "Full Erase" : "Quick Erase", async (log, p, ct) =>
        {
            await Task.Run(() => DiscBurner.Erase(r.Id, full, null, ct, log), ct);
            Core.Util.ActivityLog.Write("Archives and Discs", "erased a rewritable disc");
            return "The disc is erased and ready to burn.";
        });
        await ReadMediaAsync();
    }

    private async Task CopyAsync()
    {
        if (Recorder is not { Letter.Length: > 0 } r) return;
        string label = "";
        try { label = new DriveInfo(r.Letter).VolumeLabel; } catch (IOException) { }
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save the Disc as an ISO File", Filter = "Disc Images (*.iso)|*.iso",
            FileName = (label.Length > 0 ? label : "Disc") + ".iso",
        };
        if (dialog.ShowDialog() != true) return;
        var target = dialog.FileName;
        await RunAsync("Copy Disc to ISO", async (log, p, ct) =>
        {
            await Task.Run(() => DiscBurner.CopyDiscToImage(r.Letter, target, Share(p, "Copying the disc…"), ct, log), ct);
            Core.Util.ActivityLog.Write("Archives and Discs", $"copied the disc in {r.Letter} to {target}");
            return $"Saved the disc as {Path.GetFileName(target)}.";
        });
    }
}
