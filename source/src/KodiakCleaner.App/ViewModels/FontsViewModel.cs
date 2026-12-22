using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Fonts (clarity review feature, 0.9.43): every installed font with a preview, who it's for and whether it came with Windows.
/// Added fonts can be removed (registry value backed up, file to the Recycle Bin); Windows' own fonts never are.
/// </summary>
public sealed class FontsViewModel : ObservableObject, IUnloadWhenIdle
{
    public FontsViewModel()
    {
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        RemoveCommand = new RelayCommand<IList>(Remove, items => items.Count > 0 && !IsBusy);
        OpenFolderCommand = new RelayCommand(() => Elevation.OpenFolder(Environment.GetFolderPath(Environment.SpecialFolder.Fonts)));
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = o => o is FontEntry f && (ShowWindows || !f.IsWindows)
            && (string.IsNullOrWhiteSpace(Filter) || f.Name.Contains(Filter, StringComparison.CurrentCultureIgnoreCase)
                || Path.GetFileName(f.File).Contains(Filter, StringComparison.CurrentCultureIgnoreCase));
    }

    public ObservableCollection<FontEntry> Rows { get; } = new();
    public ICollectionView View { get; }
    public ICommand RefreshCommand { get; }
    public ICommand RemoveCommand { get; }

    private System.Collections.IList _highlighted = Array.Empty<object>();
    /// <summary>The rows highlighted in the table (Ctrl/Shift-click); the right-click menu acts on all of them.</summary>
    public System.Collections.IList Highlighted { get => _highlighted; set => Set(ref _highlighted, value); }
    public ICommand OpenFolderCommand { get; }

    private string _sample = "The quick brown fox jumps over the lazy dog 0123456789";
    /// <summary>The preview text shown in every font.</summary>
    public string Sample { get => _sample; set => Set(ref _sample, value); }

    private string _filter = "";
    public string Filter { get => _filter; set { if (Set(ref _filter, value)) { View.Refresh(); Count(); } } }

    private bool _showWindows;
    public bool ShowWindows { get => _showWindows; set { if (Set(ref _showWindows, value)) { View.Refresh(); Count(); } } }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private bool _loaded;
    /// <summary>Drawn first, then filled (audit 2026-12-22).</summary>
    public bool LoadAfterDrawn => true;

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _ = LoadAsync();
    }

    /// <summary>Ready Tools: the list can be let go when nothing is reading or changing it.</summary>
    public bool CanUnload => _loaded && !IsBusy;

    /// <summary>Ready Tools: forgets the list; the next visit reads it again.</summary>
    public void Unload()
    {
        Rows.Clear();
        Summary = "";
        _loaded = false;
    }

    private async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading Fonts");
        try
        {
            var list = await Task.Run(InstalledFonts.Read);
            Rows.Clear();
            foreach (var f in list) Rows.Add(f);
            Count();
        }
        finally { IsBusy = false; }
    }

    private void Count()
    {
        int added = Rows.Count(f => !f.IsWindows);
        Summary = $"{Rows.Count:N0} fonts, {added:N0} added after Windows ({ByteSize.Format(Rows.Where(f => !f.IsWindows).Sum(f => f.Bytes))})." +
                  (ShowWindows ? "" : " Windows' own fonts are hidden.");
    }

    private void Remove(IList? items)
    {
        var picked = items?.OfType<FontEntry>().ToList() ?? [];
        var windows = picked.Where(f => f.IsWindows).ToList();
        picked = picked.Except(windows).ToList();
        if (picked.Count == 0)
        {
            Summary = windows.Count > 0 ? "Fonts that came with Windows stay: Windows and programs need them." : "Highlight a font first, then click Remove.";
            return;
        }
        if (picked.Any(f => f.NeedsAdmin) && !Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Removing a font installed for everyone needs administrator rights.");
            return;
        }
        if (!Dialogs.Delete($"Remove {string.Join(", ", picked.Select(f => f.Name))}? Documents that use {(picked.Count == 1 ? "it" : "them")} show another font instead. The file goes to the Recycle Bin, so you can install it again from there.", "Remove Fonts")) return;
        var problems = new List<string>();
        int ok = 0;
        foreach (var f in picked)
        {
            try
            {
                InstalledFonts.Unregister(f);
                try
                {
                    if (File.Exists(f.File))
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f.File, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
                {
                    problems.Add($"{f.Name} is removed, but its file is in use until you restart: {f.File}");
                }
                ActivityLog.Write("Fonts", $"Removed {f.Name} ({Path.GetFileName(f.File)})");
                Rows.Remove(f);
                ok++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
            {
                problems.Add($"{f.Name}: {e.Message}");
            }
        }
        Count();
        Summary = $"Removed {ok} font{(ok == 1 ? "" : "s")}. " + string.Join(" ", problems);
    }
}
