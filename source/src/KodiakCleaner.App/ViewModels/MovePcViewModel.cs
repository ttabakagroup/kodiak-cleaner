using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App.ViewModels;

/// <summary>A Wi-Fi network in an opened kit, with its add result.</summary>
public sealed class KitWifiRow(WifiNetwork network) : ObservableObject
{
    public WifiNetwork Network { get; } = network;
    public string Name => Network.Name;
    public string Security => Network.Security;
    public string Password => Network.PasswordText;

    private string _status = "";
    public string Status { get => _status; set => Set(ref _status, value); }
}

/// <summary>
/// Move to a New PC (Ted, 2026-12-15). Make a Kit (this PC): one button saves a ZIP with the full record of this PC (Everything on This
/// PC: folders, programs, startup programs, tasks, services, drivers, printers, network drives, Wi-Fi, extensions, fonts, hardware),
/// the saved Wi-Fi networks, the Windows product key, the list of programs and Kodiak Cleaner's own settings and backups (Ted,
/// 2026-12-17: "a record of everything ... transfer backup information so we can perform a proper restore"). Advanced: what goes in,
/// Save Kits To (kits go straight into a folder, newest few kept: "set a direct backup") and Make a New Kit Automatically. Open a Kit
/// (the new PC): Restore Everything adds the Wi-Fi networks, puts the backups in place and restores the settings; the full record opens
/// in the browser. The key and passwords are never written to the activity log or a report.
/// </summary>
public sealed class MovePcViewModel : ObservableObject
{
    private Settings S => Settings.Current;

    public MovePcViewModel()
    {
        MakeCommand = new RelayCommand(() => _ = MakeAsync(), () => !IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open("Move to a New PC"));
        OpenCommand = new RelayCommand(Open, () => !IsBusy);
        RestoreAllCommand = new RelayCommand(() => _ = RestoreAllAsync(), () => !IsBusy && _kit is not null && _kit.CanRestore);
        AddWifiCommand = new RelayCommand(() => _ = AddWifiAsync(), () => !IsBusy && _kitPath is not null && Wifi.Count > 0);
        OpenRecordCommand = new RelayCommand(OpenRecord, () => _kit?.HasRecord == true);
        CopyKeyCommand = new RelayCommand(() => ClipboardHelper.TryCopy(ProductKey), () => ProductKey.Length > 0);
        OpenActivationCommand = new RelayCommand(() => Shell.OpenUrl("ms-settings:activation"));
        ShowKitCommand = new RelayCommand(() => { if (_madePath is not null) Elevation.ShowInExplorer(_madePath); }, () => _madePath is not null);
        ChooseFolderCommand = new RelayCommand(ChooseFolder, () => !IsBusy);
        AskEachTimeCommand = new RelayCommand(AskEachTime, () => HasFolder && !IsBusy);
        OpenFolderCommand = new RelayCommand(() => { if (HasFolder) Elevation.OpenFolder(S.MoveKitFolder!); }, () => HasFolder);
    }

    /// <summary>Restore Everything's settings step (the Settings page restores and restarts); set by the main view model.</summary>
    public Func<string, bool>? RestoreSettings { get; set; }

    public ICommand MakeCommand { get; }
    public ICommand OpenReportsCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand RestoreAllCommand { get; }
    public ICommand AddWifiCommand { get; }
    public ICommand OpenRecordCommand { get; }
    public ICommand CopyKeyCommand { get; }
    public ICommand OpenActivationCommand { get; }
    public ICommand ShowKitCommand { get; }
    public ICommand ChooseFolderCommand { get; }
    public ICommand AskEachTimeCommand { get; }
    public ICommand OpenFolderCommand { get; }

    public ObservableCollection<KitWifiRow> Wifi { get; } = new();
    public ObservableCollection<KitProgram> Programs { get; } = new();

    private bool _makeTab = true;
    public bool MakeTab { get => _makeTab; set { Set(ref _makeTab, value); OnPropertyChanged(nameof(OpenTab)); } }
    public bool OpenTab { get => !_makeTab; set => MakeTab = !value; }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    /// <summary>Save Wi-Fi passwords in the kit (plain text; needs administrator rights).</summary>
    public bool IncludePasswords { get => S.MoveKitPasswords; set { S.MoveKitPasswords = value; S.Save(); OnPropertyChanged(); } }
    public bool IncludeKey { get => S.MoveKitKey; set { S.MoveKitKey = value; S.Save(); OnPropertyChanged(); } }
    /// <summary>Kodiak Cleaner's own settings and backups (registry, scheduled tasks, startup and programs histories, hosts file).</summary>
    public bool IncludeKodiak { get => S.MoveKitKodiak; set { S.MoveKitKodiak = value; S.Save(); OnPropertyChanged(); } }

    // ---------- Save Kits To + automatic kit (Ted, 2026-12-17: "set a direct backup")

    public bool HasFolder => !string.IsNullOrEmpty(S.MoveKitFolder);
    public string FolderText => HasFolder ? S.MoveKitFolder! : "Ask each time";
    /// <summary>The line under the main card's text: where the next kit goes.</summary>
    public string SaveToText => HasFolder ? $"Saves straight to {S.MoveKitFolder}, keeping the newest {S.MoveKitKeep}." : "Asks where to save it.";

    public IReadOnlyList<int> KeepChoices { get; } = [1, 2, 3, 5, 10];
    public int Keep { get => S.MoveKitKeep; set { S.MoveKitKeep = value; S.Save(); OnPropertyChanged(); OnPropertyChanged(nameof(SaveToText)); } }

    public IReadOnlyList<(MoveKitEvery Every, string Label)> EveryOptions => MoveKit.EveryOptions;
    public bool EveryOff { get => S.MoveKitEvery == MoveKitEvery.Off; set { if (value) SetEvery(MoveKitEvery.Off); } }
    public bool EveryWeek { get => S.MoveKitEvery == MoveKitEvery.Week; set { if (value) SetEvery(MoveKitEvery.Week); } }
    public bool EveryTwoWeeks { get => S.MoveKitEvery == MoveKitEvery.TwoWeeks; set { if (value) SetEvery(MoveKitEvery.TwoWeeks); } }
    public bool EveryMonth { get => S.MoveKitEvery == MoveKitEvery.Month; set { if (value) SetEvery(MoveKitEvery.Month); } }
    public string LastAutomatic => S.MoveKitLast is { Length: > 0 } last ? "Last kit: " + last : "No kit made by itself yet.";

    private void SetEvery(MoveKitEvery every)
    {
        if (S.MoveKitEvery == every) return;
        try { MoveKitSchedule.Set(every); }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Dialogs.Error("The automatic kit couldn't be set up: " + e.Message);
        }
        RaiseEvery();
    }

    private void RaiseEvery()
    {
        foreach (var n in new[] { nameof(EveryOff), nameof(EveryWeek), nameof(EveryTwoWeeks), nameof(EveryMonth), nameof(LastAutomatic) }) OnPropertyChanged(n);
    }

    private void RaiseFolder()
    {
        foreach (var n in new[] { nameof(HasFolder), nameof(FolderText), nameof(SaveToText) }) OnPropertyChanged(n);
        RaiseEvery();
        CommandManager.InvalidateRequerySuggested();
    }

    private void ChooseFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Save Kits To",
            InitialDirectory = HasFolder && Directory.Exists(S.MoveKitFolder) ? S.MoveKitFolder : UsbDriveRoot() ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog() != true) return;
        var folder = dialog.FolderName;
        if ((IncludePasswords || IncludeKey) && MoveKit.CloudFolder(folder, MoveKit.OneDriveRoots()) is { } cloud &&
            !Dialogs.Warn($"Kits saved here are uploaded to {cloud}, with your Windows product key and any Wi-Fi passwords in them. A USB drive or another drive in this PC keeps them off the internet.",
                $"This Folder Is Backed Up to {cloud}")) return;
        S.MoveKitFolder = folder;
        S.Save();
        if (S.MoveKitEvery != MoveKitEvery.Off)
            try { MoveKitSchedule.Set(S.MoveKitEvery); } catch (Exception e) when (e is InvalidOperationException or IOException) { Dialogs.Error("The automatic kit couldn't be moved to the new folder: " + e.Message); }
        ActivityLog.Write("Move to a New PC", "Kits now saved straight to " + folder);
        RaiseFolder();
    }

    private void AskEachTime()
    {
        if (S.MoveKitEvery != MoveKitEvery.Off)
            try { MoveKitSchedule.Set(MoveKitEvery.Off); } catch (Exception e) when (e is InvalidOperationException or IOException) { }
        S.MoveKitFolder = null;
        S.Save();
        ActivityLog.Write("Move to a New PC", "Kits are saved where you choose each time");
        RaiseFolder();
    }

    // ---------- Make a Kit

    private string _makeResult = "";
    public string MakeResult { get => _makeResult; private set => Set(ref _makeResult, value); }

    private string _step = "";
    /// <summary>What's being read right now ("Drivers"), under the progress bar.</summary>
    public string Step { get => _step; private set => Set(ref _step, value); }

    private string _kitSummary = "Open a kit you made on your old PC.";
    public string KitSummary { get => _kitSummary; private set => Set(ref _kitSummary, value); }

    private string _restoreResult = "";
    public string RestoreResult { get => _restoreResult; private set => Set(ref _restoreResult, value); }

    private string _productKey = "";
    public string ProductKey { get => _productKey; private set { Set(ref _productKey, value); OnPropertyChanged(nameof(HasKey)); } }
    public bool HasKey => ProductKey.Length > 0;

    private string? _kitPath, _madePath;
    private MoveKitContents? _kit;

    private async Task MakeAsync()
    {
        bool passwords = IncludePasswords;
        if (passwords && !Elevation.IsAdministrator)
        {
            var choice = Dialogs.Choose(MessageKind.Question, "Administrator Rights Needed",
                "Windows only hands out saved Wi-Fi passwords to Kodiak Cleaner running as administrator.", null,
                ["Cancel", "Leave Passwords Out", "Restart as Administrator"], 2, 0);
            if (choice == 0) return;
            if (choice == 2) { Elevation.OfferRestart("Saving Wi-Fi passwords in the kit needs administrator rights."); return; }
            passwords = false;
        }
        var computer = Environment.MachineName;
        string? target = null;
        if (!HasFolder)
        {
            var dialog = new SaveFileDialog
            {
                Title = "Save the Move to a New PC Kit", Filter = "ZIP File (*.zip)|*.zip",
                FileName = MoveKit.DefaultFileName(computer, DateTime.Now),
                // A USB drive when one is plugged in: the kit is meant to be carried to the new PC (audit 2026-12-15).
                InitialDirectory = UsbDriveRoot() ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            };
            while (true)
            {
                if (dialog.ShowDialog() != true) return;
                target = dialog.FileName;
                // A kit with passwords or the product key in a OneDrive (or other cloud) folder would be uploaded (audit 2026-12-15).
                if ((!passwords && !IncludeKey) || MoveKit.CloudFolder(target, MoveKit.OneDriveRoots()) is not { } cloud) break;
                var answer = Dialogs.Choose(MessageKind.Warning, $"This Folder Is Backed Up to {cloud}",
                    $"Your Wi-Fi passwords and Windows product key would be uploaded to {cloud} with the kit. A USB drive keeps them off the internet.", null,
                    ["Cancel", "Save Here Anyway", "Choose Another Place"], 2, 0);
                if (answer == 0) return;
                if (answer == 1) break;
                dialog.InitialDirectory = UsbDriveRoot() ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
        }

        IsBusy = true;
        MakeResult = "";
        using var task = BackgroundTasks.Start(this, "Making the Move Kit");
        var options = new MoveKitOptions(passwords, IncludeKey, IncludeKodiak);
        var style = SystemInfoViewModel.CurrentStyle();
        var folder = S.MoveKitFolder;
        int keep = S.MoveKitKeep;
        int read = 0;
        void OnStep(string what)
        {
            task.Step(read++, MoveKitBuilder.Reads);
            Ui(() => Step = "Reading " + what + "…");
        }
        try
        {
            var made = await Task.Run(() => target is not null
                ? MoveKitBuilder.Make(target, options, style, OnStep)
                : MoveKitBuilder.MakeInFolder(folder!, keep, options, style, OnStep));
            _madePath = made.Path;
            MakeResult = made.Summary + " Copy it to the new PC and open it here with Open a Kit." +
                         (made.Passwords || made.Key ? " It holds passwords or your key as plain text: keep it private and delete it after the move." : "") +
                         (made.Missing.Count > 0 ? $" Couldn't be read: {string.Join(", ", made.Missing)}." : "");
            if (target is null) { S.MoveKitLast = $"{DateTime.Now:g}: {made.Summary}"; S.Save(); RaiseEvery(); }
            ActivityLog.Write("Move to a New PC", $"Made a kit: {made.Wifi} Wi-Fi networks ({(made.Passwords ? "with" : "without")} passwords), {made.Programs} programs, " +
                                                  $"product key {(made.Key ? "included" : "not included")}, {made.BackupFiles} backup files, saved to {made.Path}");
            // Counts and where it went only: never a password or the key itself (Ted, 2026-12-15).
            ToolReports.Save("Move to a New PC", "Make a Move Kit", made.ReportLines("on this page"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MakeResult = "The kit couldn't be saved: " + e.Message;
        }
        finally
        {
            Step = "";
            IsBusy = false;
        }
    }

    /// <summary>The first ready USB drive's root, or null.</summary>
    private static string? UsbDriveRoot()
    {
        foreach (var d in DriveInfo.GetDrives())
        {
            try { if (d.IsReady && d.DriveType == DriveType.Removable) return d.RootDirectory.FullName; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    // ---------- Open a Kit

    private void Open()
    {
        var dialog = new OpenFileDialog { Title = "Open a Move to a New PC Kit", Filter = "ZIP File (*.zip)|*.zip" };
        if (dialog.ShowDialog() != true) return;
        MoveKitContents? kit;
        try { kit = MoveKit.Read(dialog.FileName); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            Dialogs.Error("That file couldn't be read: " + e.Message);
            return;
        }
        if (kit is null) { Dialogs.Error("That ZIP isn't a Move to a New PC kit."); return; }
        _kitPath = dialog.FileName;
        _kit = kit;
        Wifi.Clear();
        foreach (var w in kit.Wifi) Wifi.Add(new KitWifiRow(w));
        Programs.Clear();
        foreach (var p in kit.Programs) Programs.Add(p);
        ProductKey = kit.ProductKey ?? "";
        RestoreResult = "";
        var parts = new List<string> { Plural(kit.Wifi.Count, "Wi-Fi network"), Plural(kit.Programs.Count, "program") };
        if (kit.HasSettings) parts.Add("Kodiak Cleaner's settings");
        if (kit.BackupFiles > 0) parts.Add(Plural(kit.BackupFiles, "backup file"));
        KitSummary = $"From {kit.ComputerName} ({kit.WindowsEdition}), made {kit.Made:D}: {string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}." +
                     (kit.HasRecord ? " Open the Full Record lists everything the old PC had." : "");
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Opens Everything on This PC from the kit in the browser (copied to Temp; nothing in it runs or goes online).</summary>
    private void OpenRecord()
    {
        if (_kitPath is null) return;
        try
        {
            using var zip = ZipFile.OpenRead(_kitPath);
            if (zip.GetEntry(PcRecord.PageFile) is not { } entry) return;
            var folder = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Move Kit Record");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, $"Everything on {MoveKitSafe(_kit?.ComputerName)}.html");
            entry.ExtractToFile(file, overwrite: true);
            Shell.OpenFile(file);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Dialogs.Error("The record couldn't be opened: " + e.Message);
        }
    }

    private static string MoveKitSafe(string? name) =>
        new string((name ?? "PC").Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()) is { Length: > 0 } n ? n : "PC";

    /// <summary>
    /// Restore Everything (Ted, 2026-12-17): adds the Wi-Fi networks, puts the kit's backups into this PC's Backups folders (anything
    /// already there is kept), then restores the settings, which restarts Kodiak Cleaner. One question first, listing each step.
    /// </summary>
    private async Task RestoreAllAsync()
    {
        if (_kitPath is null || _kit is null) return;
        var kit = _kit;
        var steps = new List<string>();
        if (kit.Wifi.Count > 0) steps.Add($"Add {kit.Wifi.Count:N0} Wi-Fi network{(kit.Wifi.Count == 1 ? "" : "s")}");
        if (kit.BackupFiles > 0) steps.Add($"Put {Plural(kit.BackupFiles, "backup file")} in Backups (any already there are kept)");
        if (kit.HasSettings) steps.Add("Restore Kodiak Cleaner's settings (yours are backed up first) and restart");
        if (!Dialogs.Confirm("Restore from the kit made on " + kit.ComputerName + "?\n\n" + string.Join("\n", steps.Select(s => "• " + s)), "Restore Everything")) return;

        if (kit.Wifi.Count > 0) await AddWifiAsync();
        var lines = new List<string>();
        if (Wifi.Count > 0) lines.Add($"Wi-Fi: added {Wifi.Count(w => w.Status == "Added"):N0} of {Wifi.Count:N0}.");
        string? settingsFile = null;
        IsBusy = true;
        // Ended before the settings restart, or the close guard would ask about this finished task (seen under review 0.9.76.3).
        var task = BackgroundTasks.Start(this, "Restoring from the Kit");
        try
        {
            var path = _kitPath;
            var (copied, kept, settings) = await Task.Run(() =>
            {
                var (c, k) = kit.BackupFiles > 0 ? MoveKit.RestoreBackups(path, Settings.Data) : (0, 0);
                var file = kit.HasSettings ? MoveKit.ExtractSettings(path, Settings.Data.Settings, DateTime.Now) : null;
                return (c, k, file);
            });
            settingsFile = settings;
            if (kit.BackupFiles > 0) lines.Add($"Backups: {Plural(copied, "file")} put back{(kept > 0 ? $", {kept:N0} already here and kept" : "")}.");
            ActivityLog.Write("Move to a New PC", $"Restored from a kit of {kit.ComputerName}: {copied} backup files copied, {kept} kept, settings {(settings is null ? "not in the kit" : "restored")}");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            lines.Add("The backups couldn't be put back: " + e.Message);
        }
        finally { IsBusy = false; task.Dispose(); }
        if (kit.HasSettings && settingsFile is null) lines.Add("The kit's settings couldn't be read, so your settings stay as they are.");
        if (settingsFile is not null) lines.Add("Settings: restored, Kodiak Cleaner restarts with them.");
        RestoreResult = string.Join(" ", lines);
        ToolReports.Save("Move to a New PC", "Restore Everything", new[] { $"Restored from the kit made on {kit.ComputerName} ({Path.GetFileName(_kitPath)}).", "" }.Concat(lines));
        if (settingsFile is not null && RestoreSettings is { } restore && !restore(settingsFile))
            RestoreResult += " The settings weren't restored; they're saved in Backups\\Settings for Settings > Backups > Restore Settings.";
    }

    private async Task AddWifiAsync()
    {
        if (_kitPath is null) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Adding Wi-Fi Networks");
        var temp = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Move Kit " + Guid.NewGuid().ToString("N")[..8]);
        int added = 0;
        try
        {
            await Task.Run(() =>
            {
                using var zip = ZipFile.OpenRead(_kitPath);
                Directory.CreateDirectory(temp);
                foreach (var row in Wifi)
                {
                    var entry = zip.GetEntry(MoveKit.WifiFolder + "/" + row.Network.FileName);
                    if (entry is null) { Ui(() => row.Status = "Missing from the Kit"); continue; }
                    var file = Path.Combine(temp, "profile.xml");
                    entry.ExtractToFile(file, overwrite: true);
                    bool ok = MoveKitWindows.AddWifi(file, out var output);
                    if (ok) added++;
                    Ui(() => row.Status = ok ? "Added" : "Didn't Work: " + output.Trim().Split('\n').LastOrDefault()?.Trim());
                }
            });
            ActivityLog.Write("Move to a New PC", $"Added {added} of {Wifi.Count} Wi-Fi networks from a kit");
            ToolReports.Save("Move to a New PC", "Add the Wi-Fi Networks", new[] { $"Added {added:N0} of {Wifi.Count:N0} Wi-Fi networks from {Path.GetFileName(_kitPath)}.", "" }
                .Concat(Wifi.Select(w => $"  {w.Name}: {w.Status}")));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Dialogs.Error("The networks couldn't be added: " + e.Message);
        }
        finally
        {
            IsBusy = false;
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static void Ui(Action a) => System.Windows.Application.Current.Dispatcher.Invoke(a);
    private static string Plural(int n, string word) => $"{n:N0} {word}{(n == 1 ? "" : "s")}";
}
