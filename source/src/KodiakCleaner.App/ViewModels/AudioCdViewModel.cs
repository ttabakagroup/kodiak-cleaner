using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools.Archives;
using KodiakCleaner.Core.Tools.Discs;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A track on the CD, with its tick box.</summary>
public sealed class CdTrackRow : ObservableObject
{
    public CdTrackRow(CdTrack track) => Track = track;
    public CdTrack Track { get; }
    public string Name => $"Track {Track.Number:00}";
    public string Length => Track.DurationText;
    public string Size => DiscTabViewModel.ByteText(Track.WavBytes);
    public string Kind => Track.IsAudio ? "Audio" : "Data";
    public bool CanTick => Track.IsAudio;

    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set { if (Set(ref _isChecked, value && CanTick)) Changed?.Invoke(); } }
    public Action? Changed { get; set; }
}

/// <summary>A file waiting to go on an audio CD.</summary>
public sealed record AudioFileRow(string Path, TimeSpan? Length)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";
    public string LengthText => Length is { } l ? (l.TotalHours >= 1 ? l.ToString(@"h\:mm\:ss") : l.ToString(@"m\:ss")) : "Can't Read";
}

/// <summary>
/// Archives and Discs › Audio CD (Ted, 2026-11-26): rip an audio CD's tracks (WAV, MP3, AAC or WMA), convert audio files from one
/// format to another, and burn an audio CD that plays in any CD player. Ripping reads the drive directly (no administrator rights);
/// conversion uses Windows' own codecs; burning uses Windows' own disc burning.
/// </summary>
public sealed class AudioCdViewModel : DiscTabViewModel
{
    private bool _read;

    public AudioCdViewModel(object page) : base(page)
    {
        foreach (var f in new[] { AudioFormat.Aac, AudioFormat.Mp3, AudioFormat.Wav, AudioFormat.Wma })
            Formats.Add(new Pick<AudioFormat>(AudioConvert.Name(f), f));
        _format = Formats.First(f => f.Value == AudioFormat.Mp3);
        foreach (var k in new[] { 128, 192, 256, 320 }) Bitrates.Add(new Pick<int>($"{k} kbps", k));
        _bitrate = Bitrates.First(b => b.Value == 256);

        RefreshCommand = new RelayCommand(RefreshAsync, () => IsIdle);
        ReadTracksCommand = new RelayCommand(ReadTracksAsync, () => IsIdle && CdDrive is not null);
        RipCommand = new RelayCommand(RipAsync, () => IsIdle && Tracks.Any(t => t.IsChecked));
        ConvertCommand = new RelayCommand(ConvertAsync, () => IsIdle);
        AddFilesCommand = new RelayCommand(AddFiles, () => IsIdle);
        RemoveFilesCommand = new RelayCommand(() => { foreach (var f in HighlightedFiles.ToList()) Files.Remove(f); Totals(); }, () => IsIdle && HighlightedFiles.Count > 0);
        MoveUpCommand = new RelayCommand(() => Move(-1), () => IsIdle && HighlightedFiles.Count == 1 && Files.IndexOf(HighlightedFiles[0]) > 0);
        MoveDownCommand = new RelayCommand(() => Move(1), () => IsIdle && HighlightedFiles.Count == 1 && Files.IndexOf(HighlightedFiles[0]) < Files.Count - 1);
        BurnCommand = new RelayCommand(BurnAsync, () => IsIdle && Files.Count > 0 && Burner is not null);
        Tracks.CollectionChanged += (_, _) => Steps();
        Files.CollectionChanged += (_, _) => Steps();
    }

    // ------------------------------------------------------------------ the Simple 1-2-3 views (Ted, 2026-11-27)

    private bool _burnMode;
    /// <summary>Rip a CD (1 drive, 2 read it, 3 rip) or Burn an Audio CD (1 add tracks, 2 burner, 3 burn).</summary>
    public bool IsRip { get => !_burnMode; set { if (value && Set(ref _burnMode, false)) { OnPropertyChanged(nameof(IsBurn)); Steps(); } } }
    public bool IsBurn { get => _burnMode; set { if (value && Set(ref _burnMode, true)) { OnPropertyChanged(nameof(IsRip)); Steps(); } } }
    public bool RipStep1Done => CdDrive is not null;
    public bool RipStep2Done => Tracks.Count > 0;
    public string RipStep1State => StepState(RipStep1Done, true);
    public string RipStep2State => StepState(RipStep2Done, RipStep1Done);
    public string RipStep3State => StepState(false, RipStep2Done);
    public bool BurnStep1Done => Files.Count > 0;
    public bool BurnStep2Done => Files.Count > 0 && Burner is not null;
    public string BurnStep1State => StepState(BurnStep1Done, true);
    public string BurnStep2State => StepState(BurnStep2Done, BurnStep1Done);
    public string BurnStep3State => StepState(false, BurnStep2Done);
    private void Steps()
    {
        foreach (var n in new[] { nameof(RipStep1Done), nameof(RipStep2Done), nameof(RipStep1State), nameof(RipStep2State), nameof(RipStep3State),
                     nameof(BurnStep1Done), nameof(BurnStep2Done), nameof(BurnStep1State), nameof(BurnStep2State), nameof(BurnStep3State) })
            OnPropertyChanged(n);
    }

    // ------------------------------------------------------------------ drives

    /// <summary>CD and DVD drives by letter (for ripping).</summary>
    public ObservableCollection<string> CdDrives { get; } = new();
    private string? _cdDrive;
    public string? CdDrive { get => _cdDrive; set { if (Set(ref _cdDrive, value)) { Tracks.Clear(); TrackText = ""; Steps(); } } }

    public ObservableCollection<DiscRecorder> Burners { get; } = new();
    private DiscRecorder? _burner;
    public DiscRecorder? Burner { get => _burner; set { if (Set(ref _burner, value)) Steps(); } }

    public void EnsureLoaded()
    {
        if (!_read) _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        _read = true;
        var (letters, burners) = await Task.Run(() =>
        {
            var l = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.CDRom).Select(d => d.Name.TrimEnd('\\')).OrderBy(x => x).ToList();
            List<DiscRecorder> b;
            try { b = OperatingSystem.IsWindows() && DiscBurner.IsAvailable ? DiscBurner.ListRecorders() : new(); } catch (Exception) { b = new(); }
            return (l, b);
        });
        var keep = CdDrive;
        CdDrives.Clear();
        foreach (var l in letters) CdDrives.Add(l);
        CdDrive = CdDrives.Contains(keep ?? "") ? keep : CdDrives.FirstOrDefault();
        var keepBurner = Burner?.Id;
        Burners.Clear();
        foreach (var b in burners) Burners.Add(b);
        Burner = Burners.FirstOrDefault(b => b.Id == keepBurner) ?? Burners.FirstOrDefault();
        TrackText = CdDrives.Count == 0 ? "No CD or DVD drive was found. Plug one in and click Refresh." : "";
    }

    // ------------------------------------------------------------------ rip

    public ObservableCollection<CdTrackRow> Tracks { get; } = new();

    private string _trackText = "";
    public string TrackText { get => _trackText; private set => Set(ref _trackText, value); }

    /// <summary>Select All for the tracks (99 at most, so counting them directly is fine).</summary>
    public bool? AllChecked
    {
        get
        {
            var audio = Tracks.Where(t => t.CanTick).ToList();
            int n = audio.Count(t => t.IsChecked);
            return n == 0 ? false : n == audio.Count ? true : null;
        }
        set
        {
            bool on = value == true;
            foreach (var t in Tracks) t.IsChecked = on;
            OnPropertyChanged(nameof(AllChecked));
        }
    }

    public ObservableCollection<Pick<AudioFormat>> Formats { get; } = new();
    private Pick<AudioFormat> _format;
    public Pick<AudioFormat> Format { get => _format; set { if (value is not null && Set(ref _format, value)) OnPropertyChanged(nameof(ShowBitrate)); } }
    public bool ShowBitrate => _format.Value != AudioFormat.Wav;

    public ObservableCollection<Pick<int>> Bitrates { get; } = new();
    private Pick<int> _bitrate;
    public Pick<int> Bitrate { get => _bitrate; set { if (value is not null) Set(ref _bitrate, value); } }

    private async Task ReadTracksAsync()
    {
        if (CdDrive is not { } letter) return;
        await RunAsync("Read the CD", async (log, p, ct) =>
        {
            var tracks = await Task.Run(() => AudioCd.ReadToc(letter), ct);
            Tracks.Clear();
            foreach (var t in tracks)
            {
                var row = new CdTrackRow(t) { IsChecked = t.IsAudio };
                row.Changed = () => OnPropertyChanged(nameof(AllChecked));
                Tracks.Add(row);
            }
            OnPropertyChanged(nameof(AllChecked));
            var audio = tracks.Where(t => t.IsAudio).ToList();
            var length = TimeSpan.FromSeconds(audio.Sum(t => t.Sectors) / 75.0);
            TrackText = audio.Count == 0 ? "This disc has no audio tracks." : $"{audio.Count} audio tracks, {length:h\\:mm\\:ss}.";
            return TrackText;
        });
    }

    private async Task RipAsync()
    {
        if (CdDrive is not { } letter) return;
        var picked = Tracks.Where(t => t.IsChecked).Select(t => t.Track).ToList();
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose Where to Save the Tracks",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
        };
        if (dialog.ShowDialog() != true) return;
        var folder = Path.Combine(dialog.FolderName, $"Audio CD {DateTime.Now:yyyy-MM-dd HHmm}");
        var format = Format.Value;
        int kbps = Bitrate.Value;
        await RunAsync("Rip Audio CD", async (log, p, ct) =>
        {
            var wavFolder = format == AudioFormat.Wav ? folder : Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", "rip-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                var (wavs, bad) = await Task.Run(() => AudioCd.RipToWav(letter, picked, wavFolder, p, ct, log), ct);
                var made = wavs.ToList();
                if (format != AudioFormat.Wav)
                {
                    Directory.CreateDirectory(folder);
                    made.Clear();
                    for (int i = 0; i < wavs.Count; i++)
                    {
                        var target = Path.Combine(folder, Path.ChangeExtension(Path.GetFileName(wavs[i]), AudioConvert.Extension(format)));
                        p.Report(new UsbProgress($"Converting track {i + 1} of {wavs.Count} to {AudioConvert.Name(format)}…", i / (double)wavs.Count));
                        await Task.Run(() => AudioConvert.Convert(wavs[i], target, format, kbps, ct), ct);
                        made.Add(target);
                    }
                }
                ActivityLog.Write("Archives and Discs", $"ripped {made.Count} CD tracks as {AudioConvert.Name(format)} to {folder}");
                Elevation.OpenFolder(folder);
                return $"Saved {made.Count} tracks to {folder}." + (bad > 0 ? $" {bad:N0} damaged sectors couldn't be read and play as silence: clean the disc and rip again." : "");
            }
            finally
            {
                if (format != AudioFormat.Wav) try { Directory.Delete(wavFolder, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        });
    }

    // ------------------------------------------------------------------ convert

    private async Task ConvertAsync()
    {
        var pick = new Microsoft.Win32.OpenFileDialog { Title = "Pick Audio Files to Convert", Multiselect = true, Filter = AudioConvert.OpenFilter };
        if (pick.ShowDialog() != true) return;
        var where = new Microsoft.Win32.OpenFolderDialog { Title = "Choose Where to Save the Converted Files", InitialDirectory = Path.GetDirectoryName(pick.FileNames[0]) };
        if (where.ShowDialog() != true) return;
        var files = pick.FileNames.ToList();
        var folder = where.FolderName;
        var format = Format.Value;
        int kbps = Bitrate.Value;
        await RunAsync($"Convert to {AudioConvert.Name(format)}", async (log, p, ct) =>
        {
            int done = 0, skipped = 0;
            foreach (var f in files)
            {
                var target = Path.Combine(folder, Path.GetFileNameWithoutExtension(f) + "." + AudioConvert.Extension(format));
                if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(f), StringComparison.OrdinalIgnoreCase) || File.Exists(target)) { skipped++; log.Line($"Skipped {f}: {target} already exists"); continue; }
                p.Report(new UsbProgress($"Converting {Path.GetFileName(f)}…", done / (double)files.Count));
                await Task.Run(() => AudioConvert.Convert(f, target, format, kbps, ct), ct);
                log.Line($"Converted {f} to {target}");
                done++;
            }
            ActivityLog.Write("Archives and Discs", $"converted {done} audio files to {AudioConvert.Name(format)}");
            return $"Converted {done} files to {AudioConvert.Name(format)} in {folder}." + (skipped > 0 ? $" {skipped} skipped because a file of that name was already there." : "");
        });
    }

    // ------------------------------------------------------------------ burn

    public ObservableCollection<AudioFileRow> Files { get; } = new();
    public List<AudioFileRow> HighlightedFiles { get; set; } = new();

    private string _filesText = "";
    public string FilesText { get => _filesText; private set => Set(ref _filesText, value); }

    private void AddFiles()
    {
        var pick = new Microsoft.Win32.OpenFileDialog { Title = "Add Tracks", Multiselect = true, Filter = AudioConvert.OpenFilter };
        if (pick.ShowDialog() != true) return;
        foreach (var f in pick.FileNames.Where(f => !Files.Any(x => x.Path.Equals(f, StringComparison.OrdinalIgnoreCase))))
            Files.Add(new AudioFileRow(f, AudioConvert.Length(f)));
        Totals();
    }

    private void Move(int by)
    {
        var row = HighlightedFiles[0];
        int i = Files.IndexOf(row);
        Files.Move(i, i + by);
        Totals();
    }

    private void Totals()
    {
        var total = TimeSpan.FromTicks(Files.Sum(f => f.Length?.Ticks ?? 0) + Math.Max(0, Files.Count - 1) * TimeSpan.FromSeconds(2).Ticks);
        FilesText = Files.Count == 0 ? "" : $"{Files.Count} tracks, {total:h\\:mm\\:ss} of 80:00 on a CD-R."
            + (total > TimeSpan.FromMinutes(80) ? " That's more than a CD holds: take some out." : "");
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task BurnAsync()
    {
        if (Burner is not { } r) return;
        if (Files.Count > 99) { Problem("An audio CD holds 99 tracks at most."); return; }
        var files = Files.Select(f => f.Path).ToList();
        await RunAsync("Burn Audio CD", async (log, p, ct) =>
        {
            var temp = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Archives", "audio-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(temp);
            try
            {
                var wavs = new List<string>();
                for (int i = 0; i < files.Count; i++)
                {
                    p.Report(new UsbProgress($"Preparing track {i + 1} of {files.Count}…", i / (double)files.Count));
                    var wav = Path.Combine(temp, $"{i + 1:00}.wav");
                    await Task.Run(() => AudioConvert.ToCdWav(files[i], wav, ct), ct);
                    log.Line($"Track {i + 1}: {files[i]}");
                    wavs.Add(wav);
                }
                await Task.Run(() => DiscBurner.BurnAudio(r.Id, wavs, Share(p, "Burning…"), ct, log), ct);
                DiscBurner.Eject(r.Id);
                ActivityLog.Write("Archives and Discs", $"burned an audio CD with {files.Count} tracks");
                return $"Burned an audio CD with {files.Count} tracks. It plays in any CD player.";
            }
            finally { try { Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        });
    }

    public ICommand RefreshCommand { get; }
    public ICommand ReadTracksCommand { get; }
    public ICommand RipCommand { get; }
    public ICommand ConvertCommand { get; }
    public ICommand AddFilesCommand { get; }
    public ICommand RemoveFilesCommand { get; }
    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }
    public ICommand BurnCommand { get; }
}
