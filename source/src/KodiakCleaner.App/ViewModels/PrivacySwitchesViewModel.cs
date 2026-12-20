using System.Collections.ObjectModel;
using System.Security;
using System.Windows.Input;
using Microsoft.Win32;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One privacy switch; turning it on or off writes the registry at once (backed up first).</summary>
public sealed class PrivacyRow : ObservableObject
{
    private readonly Func<PrivacyRow, bool, bool> _apply;
    private bool _isOn;

    public PrivacyRow(PrivacySwitch sw, bool isOn, Func<PrivacyRow, bool, bool> apply) { Switch = sw; _isOn = isOn; _apply = apply; }

    public PrivacySwitch Switch { get; }
    public string Title => Switch.Title;
    public string What => Switch.What;
    public bool NeedsAdmin => Switch.NeedsAdmin;
    public string AdminText => NeedsAdmin ? "Needs administrator rights." : "";
    /// <summary>Every account (a Windows policy, administrator) or just you.</summary>
    public string WhoText => NeedsAdmin ? "Everyone" : "Just You";

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (value == _isOn) return;
            if (_apply(this, value)) _isOn = value;
            OnPropertyChanged(); // a refused change flips the switch back
        }
    }

    internal void Show(bool on) { _isOn = on; OnPropertyChanged(nameof(IsOn)); }
}

/// <summary>
/// Privacy Switches (clarity review feature, 0.9.43): Windows' own privacy choices, A to Z, each a switch. On = the private
/// choice; off puts Windows' default back. Every change is saved to a .reg backup in Backups\Registry first.
/// </summary>
public sealed class PrivacySwitchesViewModel : ObservableObject, ILoadOnFirstVisit
{
    // Hosts File tab (Ted, 2026-12-06: consolidate the new tools; blocking sites is a privacy job).
    public HostsFileViewModel Hosts { get; }
    /// <summary>The open tab's --page= key: privacyswitches or hosts.</summary>
    public event Action<string>? TabChanged;
    private string _tab = "privacyswitches";
    public string Tab
    {
        get => _tab;
        set
        {
            if (value is not ("privacyswitches" or "hosts") || !Set(ref _tab, value)) return;
            OnPropertyChanged(nameof(ShowSwitches)); OnPropertyChanged(nameof(ShowHosts));
            if (ShowHosts) Hosts.EnsureLoaded();
            TabChanged?.Invoke(value);
        }
    }
    public bool ShowSwitches { get => Tab == "privacyswitches"; set { if (value) Tab = "privacyswitches"; } }
    public bool ShowHosts { get => Tab == "hosts"; set { if (value) Tab = "hosts"; } }

    public PrivacySwitchesViewModel(HostsFileViewModel hosts)
    {
        Hosts = hosts;
        RefreshCommand = new RelayCommand(Refresh);
        AllOnCommand = new RelayCommand(() => SetAll(true));
        AllOffCommand = new RelayCommand(() => SetAll(false));
        TurnOnCommand = new RelayCommand(() => SetRows(Highlighted, true));
        TurnOffCommand = new RelayCommand(() => SetRows(Highlighted, false));
        OpenBackupsCommand = new RelayCommand(() => Elevation.OpenFolder(Settings.Data.Registry));
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open(Tool));
    }

    /// <summary>Reports\Privacy Switches (Ted, 2026-12-16: every tool saves a report).</summary>
    public const string Tool = "Privacy Switches";
    public ICommand OpenReportsCommand { get; }

    public ObservableCollection<PrivacyRow> Rows { get; } = new();
    public ICommand RefreshCommand { get; }
    public ICommand AllOnCommand { get; }
    public ICommand AllOffCommand { get; }
    /// <summary>Right-click: the highlighted rows.</summary>
    public IReadOnlyList<PrivacyRow> Highlighted { get; set; } = [];
    public ICommand TurnOnCommand { get; }
    public ICommand TurnOffCommand { get; }
    public ICommand OpenBackupsCommand { get; }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    public void EnsureLoaded() { Refresh(); if (ShowHosts) Hosts.EnsureLoaded(); }

    internal static object? Read(PrivacyValue v)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(v.Hive, RegistryView.Registry64);
            using var key = root.OpenSubKey(v.SubKey);
            return key?.GetValue(v.Name);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or System.IO.IOException) { return null; }
    }

    private void Refresh()
    {
        Rows.Clear();
        foreach (var sw in PrivacySwitches.All) Rows.Add(new PrivacyRow(sw, sw.IsOn(Read), Apply));
        Count();
    }

    private void Count()
    {
        int on = Rows.Count(r => r.IsOn);
        Summary = $"{on} of {Rows.Count} switches on. Some take effect after you sign out or restart.";
    }

    private bool Apply(PrivacyRow row, bool on)
    {
        if (row.NeedsAdmin && !Elevation.IsAdministrator)
        {
            Elevation.OfferRestart($"{row.Title} is a Windows policy for every account, so changing it needs administrator rights.");
            return false;
        }
        var ok = Write(row.Switch, on);
        if (ok)
        {
            row.Show(on); // before Count, which read the old state here and showed one switch off
            Count();
            SaveReport($"Turned {(on ? "On" : "Off")} {row.Title}", [(row.Title, on)], []);
        }
        return ok;
    }

    /// <summary>Writes one switch after a backup. <paramref name="byGuard"/>: Privacy Guard putting your choice back (no pop-up on failure).</summary>
    internal static bool Write(PrivacySwitch sw, bool on, bool byGuard = false)
    {
        try
        {
            RegistryBackup.SaveText(PrivacySwitches.Backup(sw.Values, Read), "Privacy_Switches");
            foreach (var (v, data) in PrivacySwitches.Changes(sw, on))
            {
                using var root = RegistryKey.OpenBaseKey(v.Hive, RegistryView.Registry64);
                if (data is null)
                {
                    using var key = root.OpenSubKey(v.SubKey, writable: true);
                    key?.DeleteValue(v.Name, throwOnMissingValue: false);
                }
                else
                {
                    using var key = root.CreateSubKey(v.SubKey, writable: true);
                    key.SetValue(v.Name, data, v.Kind);
                }
            }
            ActivityLog.Write("Privacy Switches", $"{sw.Title}: {(on ? "on" : "off (Windows' default)")}{(byGuard ? " (put back by Privacy Guard)" : "")}");
            if (!byGuard) ChoiceGuard.ChosePrivacy(sw.Id, on); // your choice now: Privacy Guard keeps it
            return true;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            if (byGuard) { ActivityLog.Write("Privacy Guard", $"Couldn't put {sw.Title} back: {e.Message}"); return false; }
            Dialogs.Error($"Windows didn't allow this change: {e.Message}", "Couldn't Change the Setting");
            return false;
        }
    }

    private void SetRows(IReadOnlyList<PrivacyRow> items, bool on)
    {
        var rows = items.Where(r => r.IsOn != on).ToList();
        if (rows.Any(r => r.NeedsAdmin) && !Elevation.IsAdministrator)
        {
            Elevation.OfferRestart("Some of these switches are Windows policies for every account, so changing them needs administrator rights.");
            rows = rows.Where(r => !r.NeedsAdmin).ToList();
        }
        Change(rows, on, on ? "Turn On Switches" : "Turn Off Switches");
    }

    /// <summary>Writes each row, then saves one report for the lot.</summary>
    private void Change(List<PrivacyRow> rows, bool on, string what)
    {
        var changed = new List<(string, bool)>();
        var refused = new List<string>();
        foreach (var r in rows)
        {
            if (Write(r.Switch, on)) { r.Show(on); changed.Add((r.Title, on)); }
            else refused.Add(r.Title + ": Windows didn't allow the change");
        }
        Count();
        if (changed.Count + refused.Count > 0) SaveReport(what, changed, refused);
    }

    private void SaveReport(string what, List<(string, bool)> changed, List<string> refused) =>
        ToolReports.Save(Tool, what, PrivacySwitches.ReportLines(changed, refused, Rows.Select(r => (r.Title, r.IsOn)).ToList()));

    private void SetAll(bool on)
    {
        var rows = Rows.Where(r => r.IsOn != on && (!r.NeedsAdmin || Elevation.IsAdministrator)).ToList();
        if (rows.Count == 0) return;
        if (!Dialogs.Confirm(on
                ? $"Make everything private by turning on {rows.Count} privacy switches? Each change is backed up first."
                : $"Put Windows' default back for {rows.Count} switches? Each change is backed up first.",
                on ? "Make Everything Private" : "Put Windows' Defaults Back")) return;
        Change(rows, on, on ? "Make Everything Private" : "Put Windows' Defaults Back");
    }
}
