using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;
using Microsoft.Win32;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Driver Backup (Ted, 2026-12-15): lists every driver that didn't come with Windows and backs them all up with one button (Windows'
/// own pnputil), into Backups\Drivers\Driver Backup yyyy-MM-dd HHmm with a list and a Restore Drivers.cmd that works on a fresh Windows.
/// Advanced: back up only the highlighted drivers, choose another folder (a USB stick), and put drivers back from a backup.
/// </summary>
public sealed class DriverBackupViewModel : ObservableObject, ILoadOnFirstVisit
{
    public DriverBackupViewModel()
    {
        BackUpAllCommand = new RelayCommand(() => _ = BackUpAsync(Drivers.ToList(), Settings.Data.Drivers), () => !IsBusy && Drivers.Count > 0);
        BackUpSelectedCommand = new RelayCommand(() => _ = BackUpAsync(Highlighted.ToList(), Settings.Data.Drivers), () => !IsBusy && Highlighted.Count > 0);
        BackUpToCommand = new RelayCommand(BackUpTo, () => !IsBusy && Drivers.Count > 0);
        RestoreCommand = new RelayCommand(() => _ = RestoreAsync(SelectedBackup?.Path), () => !IsBusy && SelectedBackup is not null);
        RestoreFromCommand = new RelayCommand(RestoreFrom, () => !IsBusy);
        OpenBackupCommand = new RelayCommand(() => Elevation.OpenFolder(SelectedBackup?.Path ?? Settings.Data.Drivers), () => SelectedBackup is not null);
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open("Driver Backup"));
    }

    public ObservableCollection<DriverPackage> Drivers { get; } = new();
    public ObservableCollection<DriverBackupFolder> Backups { get; } = new();

    public ICommand BackUpAllCommand { get; }
    public ICommand BackUpSelectedCommand { get; }
    public ICommand BackUpToCommand { get; }
    public ICommand RestoreCommand { get; }
    public ICommand RestoreFromCommand { get; }
    public ICommand OpenBackupCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand OpenReportsCommand { get; }

    /// <summary>The highlighted drivers, set by the view (Back Up Selected Drivers).</summary>
    public IReadOnlyList<DriverPackage> Highlighted { get; set; } = Array.Empty<DriverPackage>();

    private DriverBackupFolder? _selectedBackup;
    public DriverBackupFolder? SelectedBackup { get => _selectedBackup; set { Set(ref _selectedBackup, value); CommandManager.InvalidateRequerySuggested(); } }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set => Set(ref _showAdvanced, value); }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private string _result = "";
    public string Result { get => _result; private set => Set(ref _result, value); }

    private string _lastBackup = "";
    public string LastBackup { get => _lastBackup; private set => Set(ref _lastBackup, value); }

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading Installed Drivers");
        try
        {
            var (drivers, backups) = await Task.Run(() => (
                DriverTools.ListPackages().OrderBy(p => p.Provider, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Description, StringComparer.OrdinalIgnoreCase).ToList(),
                DriverBackup.FindBackups(Settings.Data.Drivers).Where(b => b.Name.StartsWith(DriverBackup.Prefix, StringComparison.OrdinalIgnoreCase)).ToList()));
            Drivers.Clear();
            foreach (var d in drivers) Drivers.Add(d);
            Backups.Clear();
            foreach (var b in backups) Backups.Add(b);
            int makers = drivers.Select(d => d.Provider).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            Summary = drivers.Count == 0
                ? "No drivers besides Windows' own were found."
                : $"{drivers.Count:N0} driver{(drivers.Count == 1 ? "" : "s")} from {makers:N0} maker{(makers == 1 ? "" : "s")} didn't come with Windows.";
            LastBackup = backups.Count == 0 ? "No backup made yet." : $"Last backup: {backups[0].WhenText} ({backups[0].Drivers:N0} drivers).";
        }
        finally { IsBusy = false; }
    }

    private void BackUpTo()
    {
        var dialog = new OpenFolderDialog { Title = "Choose Where to Save the Driver Backup" };
        if (dialog.ShowDialog() == true) _ = BackUpAsync(Drivers.ToList(), dialog.FolderName);
    }

    private async Task BackUpAsync(List<DriverPackage> packages, string root)
    {
        if (packages.Count == 0) return;
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Copying drivers out of Windows' driver store needs administrator rights.");
            return;
        }
        IsBusy = true;
        var folder = Path.Combine(root, DriverBackup.FolderName(DateTime.Now));
        using var task = BackgroundTasks.Start(this, "Backing Up Drivers");
        var failed = new List<string>();
        try
        {
            Directory.CreateDirectory(folder);
            for (int i = 0; i < packages.Count; i++)
            {
                var p = packages[i];
                task.Step(i, packages.Count);
                task.SetStep(new TaskStep("driverbackup.export", $"Driver {i + 1} of {packages.Count}: {p.Description}", "Windows copies the driver's files out of its driver store.",
                    StepTime.Range(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(20))));
                var target = Path.Combine(folder, DriverBackup.PackageFolder(p));
                bool ok = await Task.Run(() => DriverTools.ExportPackage(p.PublishedName, target));
                if (!ok) failed.Add($"{p.Description} ({p.PublishedName})");
            }
            task.Step(packages.Count, packages.Count);
            await File.WriteAllTextAsync(Path.Combine(folder, DriverBackup.ListFile), DriverBackup.ListCsv(packages));
            await File.WriteAllTextAsync(Path.Combine(folder, DriverBackup.RestoreFile), DriverBackup.RestoreScript());
            int done = packages.Count - failed.Count;
            Result = $"Backed up {done:N0} of {packages.Count:N0} drivers to {folder}." + (failed.Count > 0 ? $" Couldn't copy: {string.Join(", ", failed.Take(5))}{(failed.Count > 5 ? "…" : "")}." : "") +
                     " To put them back on a fresh Windows, run Restore Drivers.cmd in that folder.";
            ActivityLog.Write("Driver Backup", $"Backed up {done} of {packages.Count} drivers to {folder}");
            ToolReports.Save("Driver Backup", "Back Up Drivers", new[] { Result, "" }
                .Concat(packages.Select(p => $"  {p.Description} ({p.PublishedName}): " + (failed.Contains($"{p.Description} ({p.PublishedName})") ? "Couldn't Copy" : "Backed Up"))));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Result = "The backup couldn't be saved: " + e.Message;
            ActivityLog.Write("Driver Backup", Result);
        }
        finally { IsBusy = false; }
        if (root.Equals(Settings.Data.Drivers, StringComparison.OrdinalIgnoreCase)) await LoadAsync();
    }

    private void RestoreFrom()
    {
        var dialog = new OpenFolderDialog { Title = "Choose a Folder with a Driver Backup" };
        if (dialog.ShowDialog() == true) _ = RestoreAsync(dialog.FolderName);
    }

    private async Task RestoreAsync(string? folder)
    {
        if (folder is null) return;
        if (!Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Adding drivers to Windows needs administrator rights.");
            return;
        }
        if (!Dialogs.Confirm($"Put the drivers in this backup back into Windows?\n\n{folder}\n\nWindows installs each one for the devices it fits and keeps a newer driver it already has.", "Restore Drivers")) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Restoring Drivers");
        try
        {
            task.SetStep(new TaskStep("driverbackup.restore", "Adding the drivers", "Windows adds every driver in the folder and installs the ones that fit a device.",
                StepTime.Range(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(5))));
            var (code, output) = await Task.Run(() =>
            {
                int c = DriverTools.RunPnputil($"/add-driver \"{Path.Combine(folder, "*.inf")}\" /subdirs /install", TimeSpan.FromMinutes(30), out var o);
                return (c, o);
            });
            var summary = DriverBackup.AddSummary(output);
            Result = code is 0 or 3010 ? $"Drivers restored. {summary}" + (code == 3010 ? " Restart the PC to finish." : "")
                                       : $"Some drivers weren't added (pnputil code {code}). {summary}";
            ActivityLog.Write("Driver Backup", $"Restored drivers from {folder}: code {code}, {summary}");
            ToolReports.Save("Driver Backup", "Restore Drivers", new[] { Result, "From: " + folder, "", "Windows' answer (pnputil):" }
                .Concat(output.Split('\n').Select(l => "  " + l.TrimEnd()).Where(l => l.Trim().Length > 0)));
        }
        finally { IsBusy = false; }
    }
}
