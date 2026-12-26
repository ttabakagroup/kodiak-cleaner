using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One way to undo something, with its button.</summary>
public sealed class UndoPlace
{
    public UndoPlace(string title, string glyph, string what, string status, string action, Action open)
    {
        Title = title; Glyph = glyph; What = what; Status = status; ActionLabel = action;
        OpenCommand = new RelayCommand(open);
    }
    public string Title { get; }
    public string Glyph { get; }
    /// <summary>What it puts back, in a sentence.</summary>
    public string What { get; }
    /// <summary>"3 backups, newest 2 days ago."</summary>
    public string Status { get; }
    public string ActionLabel { get; }
    public ICommand OpenCommand { get; }
}

/// <summary>
/// Undo Center (clarity review feature, 0.9.43): every way to put back what Kodiak Cleaner changed, in one place, A to Z, each
/// with how much is saved and a button to the window or page that restores it. It only reads the backup folders.
/// </summary>
public sealed class UndoCenterViewModel : ObservableObject, ILoadOnFirstVisit
{
    // Settings > Undo Center (Ted, 2026-12-06: it isn't a tool, so it moved from the sidebar to Settings under Protect).
    // MainViewModel sets these once the pages exist.
    public Action<string> Navigate { get; set; } = _ => { };
    public ICommand? DuplicatesRestore { get; set; }
    private void _navigate(string key) => Navigate(key);

    public UndoCenterViewModel()
    {
        RefreshCommand = new RelayCommand(Refresh);
    }

    public ObservableCollection<UndoPlace> Places { get; } = new();
    public ICommand RefreshCommand { get; }

    public void EnsureLoaded() => Refresh(); // cheap: a few folder listings, so it's fresh on every visit

    private static (int Count, DateTime? Newest) Scan(string folder, string pattern = "*")
    {
        try
        {
            if (!Directory.Exists(folder)) return (0, null);
            var files = new DirectoryInfo(folder).EnumerateFiles(pattern, SearchOption.AllDirectories).ToList();
            return (files.Count, files.Count == 0 ? null : files.Max(f => f.LastWriteTime));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (0, null); }
    }

    private static string Status(string folder, string pattern = "*", string noun = "backup")
    {
        var (n, newest) = Scan(folder, pattern);
        return UndoPlaces.Describe(n, newest, DateTime.Now, noun);
    }

    private void Refresh()
    {
        var owner = Application.Current?.MainWindow;
        var places = new List<UndoPlace>
        {
            new("Big Cleanings", "\uE7B8", "Files a big cleaning removed, saved in a ZIP first when Big Cleaning Safeguard backs up (kept 7 days). Open the ZIP and copy files back to where their folder names say.",
                Status(Settings.Data.BigCleanings, "*.zip"), "Open Big Cleaning Backups", () => Elevation.OpenFolder(Settings.Data.BigCleanings)),
            new("Drivers", "", "Drivers Driver Cleaner removed: it makes a restore point first, and keeps a copy of each driver.",
                Status(Settings.Data.Drivers), "Open Driver Cleaner", () => _navigate("drivers")),
            new("Duplicate Files", "", "Copies Duplicate Finder moved to a folder instead of deleting, put back where they were.",
                "Restore lists them.", "Restore Moved Copies", () => DuplicatesRestore?.Execute(null)),
            new("Hosts File", "", "The hosts file as it was before each change saved on Privacy Switches' Hosts File tab. Copy one back over the hosts file to undo.",
                Status(Settings.Data.HostsFile, "*.txt"), "Open Hosts File Backups", () => Elevation.OpenFolder(Settings.Data.HostsFile)),
            new("Programs", "", "Program entries you deleted, renamed or cleaned up. Uninstalled programs are only recorded: install them again to get them back.",
                Status(Settings.Data.ProgramsHistory, "*", "file"), "Open Changes Made Here", () => ProgramHistoryWindow.Show(owner)),
            new("Recycle Bin", "", "Files Duplicate Finder, Large Files, Empty Folders and uninstall leftovers removed go to the Recycle Bin.",
                "Open it to restore files.", "Open the Recycle Bin", () => Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true })),
            new("Registry", "", "Every registry fix is saved as a .reg file first. Double-click one to put those keys back.",
                Status(Settings.Data.Registry, "*.reg"), "Open Registry Backups", () => Elevation.OpenFolder(Settings.Data.Registry)),
            new("Renamed Files", "", "Mass Rename's Undo Last Rename puts the old names back.",
                Status(Settings.Data.MassRename, "*", "rename"), "Open Mass Rename", () => _navigate("rename")),
            new("Scheduled Tasks", "", "Tasks you deleted are backed up first; Restore puts them back.",
                Status(Settings.Data.ScheduledTasks), "Open Scheduled Tasks", () => _navigate("tasks")),
            new("Settings", "", "Back Up Settings saves a copy of your settings and histories.",
                Status(Settings.Data.Settings), "Open Settings Backups", () => _navigate("application")),
            new("Startup", "", "Startup entries you removed or turned off.",
                Status(Settings.Data.StartupHistory, "*", "file"), "Open Startup History", () => StartupHistoryWindow.Show(owner)),
            new("Whole PC", "", "System Restore takes Windows back to a restore point: programs, drivers and settings, never your own files.",
                "Restore points are made by Windows and by Kodiak Cleaner before big changes.", "Open System Restore", () => _navigate("restore")),
        };
        Places.Clear();
        foreach (var p in places) Places.Add(p);
    }
}
