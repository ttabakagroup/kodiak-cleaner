using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Tools.Discs;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Windows Image (Ted, 2026-11-26): a simple face on Windows' own DISM for install.wim and install.esd files,
/// and split install.swm sets (Ted, 2026-11-30: any piece opens the set; Make One WIM File joins it, or turns an ESD into a WIM).
/// Lists the editions (read straight from the file, also inside a Windows ISO), and for a WIM or ESD file: export an edition to
/// its own WIM (an ESD becomes a WIM you can change), remove an edition, add drivers to an edition, and split a WIM into pieces
/// FAT32 can hold. Every change but reading needs administrator rights (DISM's rule).
/// </summary>
public sealed class WindowsImageViewModel : DiscTabViewModel
{
    public WindowsImageViewModel(object? page) : base(page)
    {
        OpenCommand = new RelayCommand(OpenWithDialog, () => IsIdle);
        ExportCommand = new RelayCommand(ExportAsync, () => IsIdle && CanChange && Edition is not null);
        RemoveCommand = new RelayCommand(RemoveAsync, () => IsIdle && CanChange && IsWim && Edition is not null && Editions.Count > 1);
        AddDriversCommand = new RelayCommand(AddDriversAsync, () => IsIdle && CanChange && IsWim && Edition is not null);
        SplitCommand = new RelayCommand(SplitAsync, () => IsIdle && CanChange && IsWim);
        JoinCommand = new RelayCommand(JoinAsync, () => IsIdle && CanChange && !IsWim && Editions.Count > 0);
    }

    public ObservableCollection<WimImage> Editions { get; } = new();

    private WimImage? _edition;
    public WimImage? Edition { get => _edition; set => Set(ref _edition, value); }

    private string _path = "";
    public string FilePath { get => _path; private set { if (Set(ref _path, value)) foreach (var n in new[] { nameof(IsWim), nameof(CanChange), nameof(FileText) }) OnPropertyChanged(n); } }

    private bool _inIso;
    /// <summary>A .wim or .esd file (not one inside an ISO) can be changed.</summary>
    public bool CanChange => _path.Length > 0 && !_inIso;
    public bool IsWim => CanChange && _path.EndsWith(".wim", StringComparison.OrdinalIgnoreCase);
    /// <summary>A piece of a split set: DISM reads it from piece 1 with the /SWMFile pattern for the rest.</summary>
    private bool IsSplit => CanChange && _path.EndsWith(".swm", StringComparison.OrdinalIgnoreCase);

    private string _fileText = "Open an install.wim, install.esd, install.swm or Windows ISO to see its editions.";
    public string FileText { get => _fileText; private set => Set(ref _fileText, value); }

    public ICommand OpenCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand RemoveCommand { get; }
    public ICommand AddDriversCommand { get; }
    public ICommand SplitCommand { get; }
    public ICommand JoinCommand { get; }

    private void OpenWithDialog()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open a Windows Image",
            Filter = "Windows Images (*.wim, *.esd, *.swm, *.iso)|*.wim;*.esd;*.swm;*.iso|All Files (*.*)|*.*",
        };
        if (dialog.ShowDialog() == true) _ = OpenAsync(dialog.FileName);
    }

    public async Task OpenAsync(string path)
    {
        await RunAsync("Read " + Path.GetFileName(path), async (log, p, ct) =>
        {
            var (editions, inIso) = await Task.Run(() => Read(path), ct);
            _inIso = inIso;
            // A split set always opens from piece 1 (the rest must be beside it), whichever piece was picked.
            if (!inIso && path.EndsWith(".swm", StringComparison.OrdinalIgnoreCase)) path = WimParts.Find(path).First;
            FilePath = path;
            Editions.Clear();
            foreach (var e in editions) Editions.Add(e);
            Edition = Editions.FirstOrDefault();
            FileText = editions.Count == 0 ? $"{Path.GetFileName(path)} has no Windows editions Kodiak Cleaner can read."
                : $"{Path.GetFileName(path)}: {editions.Count} {(editions.Count == 1 ? "edition" : "editions")}."
                  + (WimParts.ReadHeader(path) is { TotalParts: > 1 } h ? $" Split into {h.TotalParts} pieces." : "")
                  + (inIso ? " Inside an ISO they can be listed only: extract sources\\install.wim (or .esd) to change it." : "");
            return "";
        });
    }

    private static (List<WimImage>, bool InIso) Read(string path)
    {
        using var fs = File.OpenRead(path);
        if (ArchiveFormats.Detect(fs, path) != ArchiveFormat.Iso) return (Dism.ReadEditions(fs).ToList(), false);
        fs.Dispose();
        using var r = ArchiveReader.Open(path);
        var wim = r.Items.FirstOrDefault(i => !i.IsFolder && (i.Path.Equals("sources/install.wim", StringComparison.OrdinalIgnoreCase)
                || i.Path.Equals("sources/install.esd", StringComparison.OrdinalIgnoreCase) || i.Path.Equals("sources/install.swm", StringComparison.OrdinalIgnoreCase)))
            ?? throw new ArchiveException("This ISO has no sources\\install.wim, install.esd or install.swm, so it isn't Windows Setup.");
        using var s = (r.StreamOf(wim) ?? throw new ArchiveException("The Windows image inside this ISO couldn't be read."))();
        return (Dism.ReadEditions(s).ToList(), true);
    }

    private bool NeedAdmin()
    {
        if (Elevation.IsAdministrator) return false;
        Elevation.OfferRestart("Changing a Windows image uses Windows' own DISM, which needs administrator rights.");
        return true;
    }

    private async Task ExportAsync()
    {
        if (Edition is not { } e || NeedAdmin()) return;
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Export the Edition", Filter = "Windows Images (*.wim)|*.wim", FileName = e.Name + ".wim" };
        if (dialog.ShowDialog() != true) return;
        var source = FilePath; var target = dialog.FileName;
        await RunAsync("Export " + e.Name, async (log, p, ct) =>
        {
            ArchiveWriter.RequireSpace(Path.GetDirectoryName(target)!, Math.Max(e.SizeBytes / 3, 1L << 30), "the exported edition", log);
            var pattern = IsSplit ? WimParts.DismPattern(source) : null;
            await Task.Run(() => Dism.ExportImage(source, e.Index, target, log, ct, pct => p.Report(new UsbProgress($"Exporting {e.Name}… {pct:0}%", pct / 100)), pattern), ct);
            ActivityLog.Write("Windows Image", $"exported {e.Name} from {source} to {target}");
            return $"Exported {e.Name} to {Path.GetFileName(target)}.";
        });
    }

    private async Task RemoveAsync()
    {
        if (Edition is not { } e || NeedAdmin()) return;
        if (!Dialogs.Delete($"Remove {e.Name} from {Path.GetFileName(FilePath)}? The file keeps its other {Editions.Count - 1} editions.", "Remove This Edition?",
                "This changes the file itself. Keep a copy if you might want the edition back.")) return;
        CanCancel = false;
        var path = FilePath;
        if (await RunAsync("Remove " + e.Name, async (log, p, ct) =>
            {
                await Task.Run(() => Dism.DeleteImage(path, e.Index, log, ct), ct);
                ActivityLog.Write("Windows Image", $"removed {e.Name} from {path}");
                return $"Removed {e.Name}.";
            }))
            await OpenAsync(path);
    }

    private async Task AddDriversAsync()
    {
        if (Edition is not { } e || NeedAdmin()) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the Drivers Folder" };
        if (dialog.ShowDialog() != true) return;
        var folder = dialog.FolderName;
        if (!Directory.EnumerateFiles(folder, "*.inf", SearchOption.AllDirectories).Any()) { Problem("That folder has no .inf driver files in it."); return; }
        var path = FilePath;
        CanCancel = false;
        await RunAsync("Add Drivers to " + e.Name, async (log, p, ct) =>
        {
            await Task.Run(() => Dism.AddDrivers(path, e.Index, folder, log, ct, step => p.Report(new UsbProgress(step, null))), ct);
            ActivityLog.Write("Windows Image", $"added drivers from {folder} to {e.Name} in {path}");
            return $"Added the drivers to {e.Name}. Windows installed from it has them from the start.";
        });
    }

    private async Task SplitAsync()
    {
        if (NeedAdmin()) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose Where to Save the Pieces" };
        if (dialog.ShowDialog() != true) return;
        var path = FilePath;
        var swm = Path.Combine(dialog.FolderName, Path.GetFileNameWithoutExtension(path) + ".swm");
        await RunAsync("Split " + Path.GetFileName(path), async (log, p, ct) =>
        {
            await Task.Run(() => Dism.SplitImage(path, swm, 3800, log, ct), ct);
            ActivityLog.Write("Windows Image", $"split {path} into pieces in {dialog.FolderName}");
            return $"Split into pieces of 3.8 GB at most ({Path.GetFileName(swm)}, then 2, 3…). Windows Setup reads them from a FAT32 drive.";
        });
    }

    /// <summary>
    /// Make One WIM File: every edition of an install.esd or a split install.swm set exported with DISM (maximum compression, checked)
    /// into one install.wim, which Windows Setup, DISM and Add Drivers can all use. The original is left as it is.
    /// </summary>
    private async Task JoinAsync()
    {
        if (NeedAdmin()) return;
        var source = FilePath;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save One WIM File", Filter = "Windows Images (*.wim)|*.wim", FileName = "install.wim",
            InitialDirectory = Path.GetDirectoryName(source),
        };
        if (dialog.ShowDialog() != true) return;
        var target = dialog.FileName;
        if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)) { Problem("Pick a different file name: the original stays as it is."); return; }
        var editions = Editions.ToList();
        var pattern = IsSplit ? WimParts.DismPattern(source) : null;
        long bytes = IsSplit ? Directory.GetFiles(Path.GetDirectoryName(source)!, Path.GetFileName(pattern!)).Sum(f => new FileInfo(f).Length) : new FileInfo(source).Length;
        // The same choice USB Writer asks when it converts an install.esd (one job, one owner: Ted, 2026-12-26): fast compression is
        // recommended, Smallest File packs like Microsoft's own install.wim and takes about twice as long.
        var how = Dialogs.Choose(MessageKind.Question, "Make One WIM File",
            "Fast Compression (Recommended) takes about half as long, and the install.wim comes out bigger. Setup reads it just the same.\n\n"
            + "Smallest File uses maximum compression, like Microsoft's own install.wim. USB Writer offers the same two choices.",
            null, ["Cancel", "Smallest File", "Fast Compression (Recommended)"], 2, 0);
        if (how == 0) return;
        var fast = how == 2;
        await RunAsync("Make One WIM File", async (log, p, ct) =>
        {
            // An ESD's LZMS packs smaller than a WIM's LZX: the WIM is about 1.45 times as big (as UsbPlans.EstimatedWimBytes).
            ArchiveWriter.RequireSpace(Path.GetDirectoryName(target)!, (long)(bytes * 1.5) + (64L << 20), "the new WIM file", log);
            var part = target + ".kodiak-part";
            try
            {
                if (File.Exists(part)) File.Delete(part);
                for (int n = 0; n < editions.Count; n++)
                {
                    var e = editions[n];
                    int done = n;
                    await Task.Run(() => Dism.ExportImage(source, e.Index, part, log, ct,
                        pct => p.Report(new UsbProgress($"Adding {e.Name} ({done + 1} of {editions.Count})… {pct:0}%", (done + pct / 100) / editions.Count)), pattern, fast), ct);
                }
                File.Move(part, target, overwrite: true);
            }
            finally { if (File.Exists(part)) try { File.Delete(part); } catch (IOException) { } }
            ActivityLog.Write("Windows Image", $"made {target} from {source} ({editions.Count} editions)");
            return $"Made {Path.GetFileName(target)} with all {editions.Count} {(editions.Count == 1 ? "edition" : "editions")}.";
        });
    }
}
