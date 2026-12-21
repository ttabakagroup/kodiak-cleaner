using System.Collections;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One hosts entry with its On switch.</summary>
public sealed class HostsRow : ObservableObject
{
    private readonly Func<HostsRow, bool, bool> _apply;
    private bool _isOn;
    public HostsRow(HostsEntry e, Func<HostsRow, bool, bool> apply) { Entry = e; _isOn = e.IsOn; _apply = apply; }
    public HostsEntry Entry { get; }
    public string Hosts => Entry.Hosts;
    public string Address => Entry.Address;
    public string What => Entry.What;
    public string Comment => Entry.Comment;
    public bool IsOn
    {
        get => _isOn;
        set { if (value == _isOn) return; if (_apply(this, value)) _isOn = value; OnPropertyChanged(); }
    }
}

/// <summary>
/// Hosts File Editor (clarity review feature, 0.9.43): the entries in Windows' hosts file, which sends names (such as an ad server)
/// to an address of your choosing or blocks them. Add, Remove and the On switch change only their own lines; every save copies the
/// old file to Backups\Hosts File first and flushes Windows' name cache. Saving needs administrator rights.
/// </summary>
public sealed class HostsFileViewModel : ObservableObject, ILoadOnFirstVisit
{
    public HostsFileViewModel()
    {
        TurnOnCommand = new RelayCommand(() => { SetRows(true); });
        TurnOffCommand = new RelayCommand(() => { SetRows(false); });
        RefreshCommand = new RelayCommand(Load);
        AddCommand = new RelayCommand(Add);
        RemoveCommand = new RelayCommand<IList>(Remove, items => items.Count > 0);
        OpenBackupsCommand = new RelayCommand(() => Elevation.OpenFolder(Settings.Data.HostsFile));
    }

    public ObservableCollection<HostsRow> Rows { get; } = new();
    public ICommand RefreshCommand { get; }
    public ICommand AddCommand { get; }
    public ICommand RemoveCommand { get; }

    private System.Collections.IList _highlighted = Array.Empty<object>();
    /// <summary>The rows highlighted in the table (Ctrl/Shift-click); the right-click menu acts on all of them.</summary>
    public System.Collections.IList Highlighted { get => _highlighted; set => Set(ref _highlighted, value); }
    public ICommand TurnOnCommand { get; }
    public ICommand TurnOffCommand { get; }

    /// <summary>The right-click menu's Turn On/Turn Off for every highlighted entry (one administrator offer, not one per row).</summary>
    private void SetRows(bool on)
    {
        var rows = Highlighted.OfType<HostsRow>().Where(r => r.IsOn != on).ToList();
        if (rows.Count == 0) return;
        if (!Elevation.IsAdministrator) { Elevation.OfferRestart("Windows lets only administrators change the hosts file."); return; }
        foreach (var r in rows) r.IsOn = on;
    }
    public ICommand OpenBackupsCommand { get; }

    private string _newAddress = "0.0.0.0";
    public string NewAddress { get => _newAddress; set => Set(ref _newAddress, value); }
    private string _newHosts = "";
    public string NewHosts { get => _newHosts; set => Set(ref _newHosts, value); }
    private string _newComment = "";
    public string NewComment { get => _newComment; set => Set(ref _newComment, value); }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    public void EnsureLoaded() => Load();

    internal static string ReadText() => File.Exists(HostsFile.DefaultPath) ? File.ReadAllText(HostsFile.DefaultPath) : "";

    private void Load()
    {
        Rows.Clear();
        try
        {
            foreach (var e in HostsFile.Parse(ReadText())) Rows.Add(new HostsRow(e, Toggle));
            Summary = Rows.Count == 0
                ? "The hosts file has no entries, so Windows looks every name up as usual."
                : $"{Rows.Count} {(Rows.Count == 1 ? "entry" : "entries")}, {Rows.Count(r => r.IsOn)} on.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Summary = "The hosts file couldn't be read: " + e.Message;
        }
    }

    /// <summary>Backs up <paramref name="before"/>, writes <paramref name="after"/>, logs it and empties the DNS cache. Hosts File Guard
    /// then takes the new file as yours. Throws IOException or UnauthorizedAccessException when Windows refuses.</summary>
    internal static void WriteFile(string before, string after, string what)
    {
        Directory.CreateDirectory(Settings.Data.HostsFile);
        File.WriteAllText(Path.Combine(Settings.Data.HostsFile, $"{DateTime.Now:yyyy-MM-dd_HHmmss}_hosts.txt"), before, HostsFile.FileEncoding);
        File.WriteAllText(HostsFile.DefaultPath, after, HostsFile.FileEncoding);
        ActivityLog.Write("Hosts File", what);
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), "/flushdns")
            { CreateNoWindow = true, UseShellExecute = false });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { }
        ChoiceGuard.HostsSaved(after);
    }

    /// <summary>Backs up, writes the changed text and flushes the name cache. False when it couldn't (the message says why).</summary>
    private bool Save(Func<string, string> change, string what)
    {
        if (!Elevation.IsAdministrator) { Elevation.OfferRestart("Windows lets only administrators change the hosts file."); return false; }
        try
        {
            var before = ReadText();
            var after = change(before);
            if (after == before) return true;
            WriteFile(before, after, what);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Security software often locks the hosts file against changes.
            Dialogs.Error($"The hosts file couldn't be saved: {e.Message} If your security program protects the hosts file, allow the change there.", "Couldn't Save the Hosts File");
            return false;
        }
    }

    private bool Toggle(HostsRow row, bool on)
    {
        var ok = Save(t => HostsFile.SetOn(t, [row.Entry], on), $"{row.Hosts}: {(on ? "on" : "off")}");
        if (ok) Load();
        return ok;
    }

    private void Add()
    {
        var problem = HostsFile.Problem(NewAddress, NewHosts);
        if (problem is not null) { Summary = problem; return; }
        if (Save(t => HostsFile.Add(t, NewAddress, NewHosts, NewComment), $"Added {NewAddress} {NewHosts}"))
        {
            NewHosts = ""; NewComment = "";
            Load();
        }
    }

    private void Remove(IList? items)
    {
        var picked = items?.OfType<HostsRow>().Select(r => r.Entry).ToList() ?? [];
        if (picked.Count == 0) { Summary = "Highlight an entry first, then click Remove."; return; }
        if (!Dialogs.Delete($"Remove {string.Join(", ", picked.Select(e => e.Hosts))} from the hosts file? A copy of the file is saved first.", "Remove Entries")) return;
        if (Save(t => HostsFile.Remove(t, picked), $"Removed {string.Join(", ", picked.Select(e => e.Hosts))}")) Load();
    }
}
