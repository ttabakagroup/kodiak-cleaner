using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using System.Windows.Data;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One right-click entry with its On switch (changed at once, backed up first).</summary>
public sealed class MenuRow : ObservableObject
{
    private readonly Func<MenuRow, bool, bool> _apply;
    private bool _isOn;

    public MenuRow(MenuEntry entry, Func<MenuRow, bool, bool> apply) { Entry = entry; _isOn = !entry.IsOff; _apply = apply; }

    public MenuEntry Entry { get; }
    public string Title => Entry.Title;
    public string EntryName => Entry.EntryName;
    public string Place => Entry.Place;
    public string KindText => Entry.KindText;
    public string File => Entry.File;
    public string Source => Entry.IsWindows ? "Windows" : "Program";
    public string ToggleTip => Entry.NeedsAdmin ? "Added for every account: changing it needs administrator rights." : "Turn this entry off or on.";

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (value == _isOn) return;
            if (_apply(this, value)) _isOn = value;
            OnPropertyChanged();
        }
    }
}

/// <summary>
/// Right-Click Menu Cleanup (clarity review feature, 0.9.43): the entries programs add to Explorer's right-click menu (and the
/// classic Show More Options menu) for files, folders, the desktop and drives, each with an On switch. Nothing is deleted: a
/// command gets Windows' LegacyDisable value and an add-on is blocked for this account, both backed up to .reg first.
/// </summary>
public sealed class RightClickMenuViewModel : ObservableObject, ILoadOnFirstVisit
{
    public RightClickMenuViewModel()
    {
        TurnOnCommand = new RelayCommand(() => SetRows(true));
        TurnOffCommand = new RelayCommand(() => SetRows(false));
        RefreshCommand = new RelayCommand(() => _ = RefreshAsync());
        RestartExplorerCommand = new RelayCommand(RestartExplorer);
        OpenBackupsCommand = new RelayCommand(() => Elevation.OpenFolder(Settings.Data.Registry));
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = o => o is MenuRow r && (string.IsNullOrWhiteSpace(Filter)
            || r.Title.Contains(Filter, StringComparison.CurrentCultureIgnoreCase)
            || r.EntryName.Contains(Filter, StringComparison.CurrentCultureIgnoreCase)
            || r.Place.Contains(Filter, StringComparison.CurrentCultureIgnoreCase)
            || r.File.Contains(Filter, StringComparison.CurrentCultureIgnoreCase));
    }

    public ObservableCollection<MenuRow> Rows { get; } = new();
    public ICollectionView View { get; }
    public ICommand RefreshCommand { get; }
    public ICommand RestartExplorerCommand { get; }
    public ICommand OpenBackupsCommand { get; }

    private System.Collections.IList _highlighted = Array.Empty<object>();
    /// <summary>The rows highlighted in the table (Ctrl/Shift-click); the right-click menu acts on all of them.</summary>
    public System.Collections.IList Highlighted { get => _highlighted; set => Set(ref _highlighted, value); }
    public ICommand TurnOnCommand { get; }
    public ICommand TurnOffCommand { get; }

    /// <summary>The right-click menu's Turn On/Turn Off for every highlighted entry; one administrator offer for those that need it.</summary>
    private void SetRows(bool on)
    {
        var rows = Highlighted.OfType<MenuRow>().Where(r => r.IsOn != on).ToList();
        var needAdmin = Elevation.IsAdministrator ? new List<MenuRow>() : rows.Where(r => r.Entry.NeedsAdmin).ToList();
        foreach (var r in rows.Except(needAdmin)) r.IsOn = on;
        if (needAdmin.Count > 0)
            Elevation.OfferRestart($"{needAdmin.Count} of these {(needAdmin.Count == 1 ? "entry was" : "entries were")} added for every account, so changing {(needAdmin.Count == 1 ? "it" : "them")} needs administrator rights.");
    }

    private string _filter = "";
    public string Filter { get => _filter; set { if (Set(ref _filter, value)) View.Refresh(); } }

    private bool _showWindows;
    /// <summary>Also list Windows' own entries (Open, Run as Administrator, BitLocker...).</summary>
    public bool ShowWindows { get => _showWindows; set { if (Set(ref _showWindows, value)) _ = RefreshAsync(); } }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private bool _changed;
    /// <summary>Shows the Restart Explorer hint after a change.</summary>
    public bool Changed { get => _changed; private set => Set(ref _changed, value); }

    public void EnsureLoaded() => _ = RefreshAsync();

    private async Task RefreshAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading the Right-Click Menu");
        try
        {
            var show = ShowWindows;
            var list = await Task.Run(() => RightClickMenu.Read(show));
            Rows.Clear();
            foreach (var e in list) Rows.Add(new MenuRow(e, Apply));
            Count();
        }
        finally { IsBusy = false; }
    }

    private void Count()
    {
        int off = Rows.Count(r => !r.IsOn);
        Summary = $"{Rows.Count} entries, {off} turned off. Turn off the ones you never use; nothing is deleted.";
    }

    private bool Apply(MenuRow row, bool on)
    {
        if (row.Entry.NeedsAdmin && !Elevation.IsAdministrator)
        {
            Elevation.OfferRestart($"\"{row.Title}\" was added for every account, so changing it needs administrator rights.");
            return false;
        }
        if (on && row.Entry.Kind == MenuEntryKind.AddOn && RightClickMenu.BlockedForEveryone(row.Entry.Clsid))
        {
            Dialogs.Info("This add-on is blocked for every account by an administrator or another program, so it stays off.", "Blocked for Everyone");
            return false;
        }
        try
        {
            RightClickMenu.Set(row.Entry, on);
            ActivityLog.Write("Right-Click Menu", $"{row.Title} ({row.Place}): {(on ? "on" : "off")}");
            Changed = true;
            Count();
            return true;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            Dialogs.Error($"Windows didn't allow this change: {e.Message}", "Couldn't Change the Entry");
            return false;
        }
    }

    /// <summary>Add-ons are loaded once per Explorer; restarting it shows the change at once (open folders close).</summary>
    private void RestartExplorer()
    {
        if (!Dialogs.Confirm("Restart Explorer now? The taskbar disappears for a moment and open folder windows close.", "Restart Explorer")) return;
        try
        {
            var sid = Process.GetCurrentProcess().SessionId;
            foreach (var p in Process.GetProcessesByName("explorer").Where(p => p.SessionId == sid)) { try { p.Kill(); } catch (Exception) { } }
            Task.Delay(1500).ContinueWith(_ =>
            {
                if (!Process.GetProcessesByName("explorer").Any(p => p.SessionId == sid))
                    Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
            });
            Changed = false;
        }
        catch (Exception e) { Dialogs.Error($"Explorer couldn't be restarted: {e.Message}"); }
    }
}
