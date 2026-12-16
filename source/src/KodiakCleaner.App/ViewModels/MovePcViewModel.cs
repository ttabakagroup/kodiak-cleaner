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
/// Move to a New PC (Ted, 2026-12-15). Make a Kit (this PC): one button saves a ZIP with the saved Wi-Fi networks, the Windows product
/// key and the list of programs. Open a Kit (the new PC): adds the Wi-Fi networks and shows the programs and key. Advanced: leave the
/// Wi-Fi passwords out. The key is never written to the activity log, and the ZIP goes only where the person saves it.
/// </summary>
public sealed class MovePcViewModel : ObservableObject
{
    public MovePcViewModel()
    {
        MakeCommand = new RelayCommand(() => _ = MakeAsync(), () => !IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open("Move to a New PC"));
        OpenCommand = new RelayCommand(Open, () => !IsBusy);
        AddWifiCommand = new RelayCommand(() => _ = AddWifiAsync(), () => !IsBusy && _kitPath is not null && Wifi.Count > 0);
        CopyKeyCommand = new RelayCommand(() => ClipboardHelper.TryCopy(ProductKey), () => ProductKey.Length > 0);
        OpenActivationCommand = new RelayCommand(() => Shell.OpenUrl("ms-settings:activation"));
        ShowKitCommand = new RelayCommand(() => { if (_madePath is not null) Elevation.ShowInExplorer(_madePath); }, () => _madePath is not null);
    }

    public ICommand MakeCommand { get; }
    public ICommand OpenReportsCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand AddWifiCommand { get; }
    public ICommand CopyKeyCommand { get; }
    public ICommand OpenActivationCommand { get; }
    public ICommand ShowKitCommand { get; }

    public ObservableCollection<KitWifiRow> Wifi { get; } = new();
    public ObservableCollection<KitProgram> Programs { get; } = new();

    private bool _makeTab = true;
    public bool MakeTab { get => _makeTab; set { Set(ref _makeTab, value); OnPropertyChanged(nameof(OpenTab)); } }
    public bool OpenTab { get => !_makeTab; set => MakeTab = !value; }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    private bool _includePasswords = true;
    /// <summary>Save Wi-Fi passwords in the kit (plain text; needs administrator rights).</summary>
    public bool IncludePasswords { get => _includePasswords; set => Set(ref _includePasswords, value); }

    private bool _includeKey = true;
    public bool IncludeKey { get => _includeKey; set => Set(ref _includeKey, value); }

    private string _makeResult = "";
    public string MakeResult { get => _makeResult; private set => Set(ref _makeResult, value); }

    private string _kitSummary = "";
    public string KitSummary { get => _kitSummary; private set => Set(ref _kitSummary, value); }

    private string _productKey = "";
    public string ProductKey { get => _productKey; private set { Set(ref _productKey, value); OnPropertyChanged(nameof(HasKey)); } }
    public bool HasKey => ProductKey.Length > 0;

    private string? _kitPath, _madePath;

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
        var dialog = new SaveFileDialog
        {
            Title = "Save the Move to a New PC Kit", Filter = "ZIP File (*.zip)|*.zip",
            FileName = MoveKit.DefaultFileName(computer, DateTime.Now),
            // A USB drive when one is plugged in: the kit is meant to be carried to the new PC (audit 2026-12-15).
            InitialDirectory = UsbDriveRoot() ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        };
        string target;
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

        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Making the Move Kit");
        var temp = Path.Combine(Path.GetTempPath(), "Kodiak Cleaner Move Kit " + Guid.NewGuid().ToString("N")[..8]);
        bool withKey = IncludeKey;
        try
        {
            var (wifiCount, programCount, hasKey) = await Task.Run(() =>
            {
                Directory.CreateDirectory(temp);
                int wifi = MoveKitWindows.ExportWifi(Path.Combine(temp, MoveKit.WifiFolder), passwords);
                var programs = MoveKitWindows.Programs();
                var key = withKey ? MoveKitWindows.ProductKey() : null;
                var now = DateTime.Now;
                File.WriteAllText(Path.Combine(temp, MoveKit.InfoFile), MoveKit.InfoXml(computer, now, MoveKitWindows.Edition(), key));
                File.WriteAllText(Path.Combine(temp, MoveKit.ProgramsCsv), MoveKit.ProgramsCsvText(programs));
                File.WriteAllText(Path.Combine(temp, MoveKit.ProgramsPage), MoveKit.ProgramsHtml(computer, now, programs));
                File.WriteAllText(Path.Combine(temp, MoveKit.AddWifiScript), MoveKit.AddWifiScriptText());
                File.WriteAllText(Path.Combine(temp, MoveKit.ReadMe), MoveKit.ReadMeText(passwords));
                var part = target + ".kodiak-part";
                if (File.Exists(part)) File.Delete(part);
                ZipFile.CreateFromDirectory(temp, part);
                File.Move(part, target, overwrite: true);
                return (wifi, programs.Count, key is not null);
            });
            _madePath = target;
            MakeResult = $"Saved {Path.GetFileName(target)}: {wifiCount:N0} Wi-Fi network{(wifiCount == 1 ? "" : "s")}{(passwords ? " with passwords" : "")}, " +
                         $"{programCount:N0} programs{(hasKey ? " and your Windows product key" : "")}. Copy it to the new PC and open it here with Open a Kit." +
                         (passwords || hasKey ? " It holds passwords or your key as plain text: keep it private and delete it after the move." : "");
            ActivityLog.Write("Move to a New PC", $"Made a kit: {wifiCount} Wi-Fi networks ({(passwords ? "with" : "without")} passwords), {programCount} programs, product key {(hasKey ? "included" : "not included")}");
            // Counts and where it went only: never a password or the key itself (Ted, 2026-12-15).
            ToolReports.Save("Move to a New PC", "Make a Move Kit", [MakeResult, "Saved to: " + target,
                $"Wi-Fi networks: {wifiCount:N0} ({(passwords ? "with" : "without")} passwords)", $"Programs: {programCount:N0}",
                $"Windows product key: {(hasKey ? "included" : "not included")}"]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MakeResult = "The kit couldn't be saved: " + e.Message;
        }
        finally
        {
            IsBusy = false;
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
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
        Wifi.Clear();
        foreach (var w in kit.Wifi) Wifi.Add(new KitWifiRow(w));
        Programs.Clear();
        foreach (var p in kit.Programs) Programs.Add(p);
        ProductKey = kit.ProductKey ?? "";
        KitSummary = $"From {kit.ComputerName} ({kit.WindowsEdition}), made {kit.Made:D}: {kit.Wifi.Count:N0} Wi-Fi networks and {kit.Programs.Count:N0} programs.";
        CommandManager.InvalidateRequerySuggested();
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
}
