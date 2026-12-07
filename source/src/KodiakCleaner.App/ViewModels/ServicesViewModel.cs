using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;
using KodiakCleaner.Core.RegistryTools;
using KodiakCleaner.Core.Tools;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Services (clarity review feature, 0.9.43): Windows services with what each does, its start type and whether it runs. Start,
/// Stop and Change Start Type go through Windows' own sc.exe, need administrator rights, and save the old start type to a .reg
/// file first. Windows' own services are hidden unless asked; the ones Windows can't do without are never changed.
/// </summary>
public sealed class ServicesViewModel : ObservableObject, ILoadOnFirstVisit
{
    public ServicesViewModel()
    {
        SetStartCommand = new RelayCommand<StartChoice>(c => { if (c is null) return; NewStart = c; _ = ChangeStartAsync(Highlighted); });
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        StartCommand = new RelayCommand<IList>(i => Run(i, "start"));
        StopCommand = new RelayCommand<IList>(i => Run(i, "stop"));
        ApplyStartCommand = new RelayCommand<IList>(i => _ = ChangeStartAsync(i));
        OpenBackupsCommand = new RelayCommand(() => Elevation.OpenFolder(Settings.Data.Registry));
        KeepListCommand = new RelayCommand(() => { KeepListWindow.Show(null); _ = LoadAsync(); });
        View = CollectionViewSource.GetDefaultView(Rows);
        View.Filter = o => o is ServiceInfo s && (ShowWindows || !s.IsWindows) && (string.IsNullOrWhiteSpace(Filter)
            || s.DisplayName.Contains(Filter, StringComparison.CurrentCultureIgnoreCase)
            || s.Name.Contains(Filter, StringComparison.CurrentCultureIgnoreCase)
            || s.Description.Contains(Filter, StringComparison.CurrentCultureIgnoreCase));
    }

    public ObservableCollection<ServiceInfo> Rows { get; } = new();
    public ICollectionView View { get; }
    public ICommand RefreshCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand ApplyStartCommand { get; }

    private System.Collections.IList _highlighted = Array.Empty<object>();
    /// <summary>The rows highlighted in the table (Ctrl/Shift-click); the right-click menu acts on all of them.</summary>
    public System.Collections.IList Highlighted { get => _highlighted; set => Set(ref _highlighted, value); }
    public ICommand SetStartCommand { get; }
    public ICommand OpenBackupsCommand { get; }
    /// <summary>Opens the Keep List (Ted, 2026-12-06), which also covers services that aren't Windows' own.</summary>
    public ICommand KeepListCommand { get; }

    /// <summary>The start types offered, in the order Windows' own Services window lists them.</summary>
    public IReadOnlyList<StartChoice> StartChoices { get; } =
        new[] { ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, ServiceStart.Disabled }.Select(v => new StartChoice(v)).ToList();

    private StartChoice? _newStart;
    public StartChoice NewStart { get => _newStart ??= StartChoices[2]; set => Set(ref _newStart, value); }

    private string _filter = "";
    public string Filter { get => _filter; set { if (Set(ref _filter, value)) View.Refresh(); } }

    private bool _showWindows;
    public bool ShowWindows { get => _showWindows; set { if (Set(ref _showWindows, value)) { View.Refresh(); Count(); } } }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private bool _loaded;
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _ = LoadAsync();
    }

    internal static List<ServiceInfo> Read()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var list = new List<ServiceInfo>();
        using var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_Service");
        foreach (ManagementObject o in searcher.Get())
            using (o)
            {
                bool delayed = false;
                try { delayed = o["DelayedAutoStart"] is true; } catch (ManagementException) { }
                var path = o["PathName"] as string ?? "";
                var name = o["Name"] as string ?? "";
                list.Add(new ServiceInfo(name, o["DisplayName"] as string ?? name, (o["Description"] as string ?? "").Trim(),
                    WindowsServices.ParseStart(o["StartMode"] as string, delayed), o["State"] as string ?? "",
                    WindowsServices.ProgramOf(path), WindowsServices.IsWindowsPath(path, windows)));
            }
        return list.OrderBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private async Task LoadAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Reading Services");
        try
        {
            var list = await Task.Run(Read);
            Rows.Clear();
            foreach (var s in list) Rows.Add(s);
            Count();
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            Summary = "Windows didn't list its services: " + e.Message;
            ActivityLog.Error("Services", e);
        }
        finally { IsBusy = false; }
    }

    private void Count()
    {
        var shown = View.Cast<ServiceInfo>().ToList();
        Summary = $"{shown.Count:N0} services shown, {shown.Count(s => s.IsRunning):N0} running." +
                  (ShowWindows ? "" : " Windows' own services are hidden.");
    }

    private bool CanChange(List<ServiceInfo> picked)
    {
        if (picked.Count == 0) { Summary = "Highlight a service first."; return false; }
        if (!Elevation.IsAdministrator) { Elevation.OfferRestart("Starting, stopping and changing services needs administrator rights."); return false; }
        return true;
    }

    internal static async Task<(int Code, string Output)> Sc(params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"))
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, output);
    }

    private async void Run(IList? items, string verb)
    {
        var picked = items?.OfType<ServiceInfo>().ToList() ?? [];
        if (!CanChange(picked) || IsBusy) return;
        var refused = picked.Where(s => s.IsProtected).ToList();
        picked = picked.Except(refused).ToList();
        if (verb == "stop" && picked.Count > 0 && !Dialogs.Confirm($"Stop {string.Join(", ", picked.Select(s => s.DisplayName))}? Programs that use {(picked.Count == 1 ? "it" : "them")} may stop working until it starts again.", "Stop Services")) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, verb == "start" ? "Starting Services" : "Stopping Services");
        var problems = refused.Select(s => WindowsServices.Refusal(s, ServiceStart.Manual)!).ToList();
        foreach (var s in picked)
        {
            var (code, output) = await Sc(verb, s.Name);
            ActivityLog.Write("Services", $"{(verb == "start" ? "Start" : "Stop")} {s.DisplayName} ({s.Name}): code {code}");
            if (code != 0 && code != 1056 && code != 1062) problems.Add($"{s.DisplayName}: {LastLine(output, code)}");
        }
        IsBusy = false;
        await Task.Delay(1000);
        await LoadAsync();
        if (problems.Count > 0) Summary = string.Join(" ", problems);
    }

    private async Task ChangeStartAsync(IList? items)
    {
        var picked = items?.OfType<ServiceInfo>().ToList() ?? [];
        if (!CanChange(picked) || IsBusy) return;
        var to = NewStart.Value;
        var problems = picked.Select(s => WindowsServices.Refusal(s, to)).OfType<string>().ToList();
        picked = picked.Where(s => WindowsServices.Refusal(s, to) is null && s.Start != to).ToList();
        if (picked.Count == 0) { Summary = problems.Count > 0 ? string.Join(" ", problems) : "Nothing to change."; return; }
        var windows = picked.Where(s => s.IsWindows).ToList();
        if (windows.Count > 0 && to == ServiceStart.Disabled &&
            !Dialogs.Delete($"Disable {string.Join(", ", windows.Select(s => s.DisplayName))}? These are Windows' own services; a feature that needs one stops working until you set it back.",
                "Disable Windows Services", "The old start type is backed up, and Settings > Undo Center links to the backups.")) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Changing Services");
        try
        {
            RegistryBackup.SaveText(WindowsServices.Backup(picked.Select(s => (s.Name, ReadInt(s.Name, "Start"), ReadInt(s.Name, "DelayedAutostart")))), "Services");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Summary = "The backup couldn't be saved, so nothing was changed: " + e.Message;
            IsBusy = false;
            return;
        }
        foreach (var s in picked)
        {
            var (code, output) = await Sc(WindowsServices.ScArgs(s.Name, to)!);
            ActivityLog.Write("Services", $"{s.DisplayName} ({s.Name}): {s.StartText} -> {WindowsServices.StartText(to)}, code {code}");
            if (code != 0) problems.Add($"{s.DisplayName}: {LastLine(output, code)}");
        }
        IsBusy = false;
        await LoadAsync();
        if (problems.Count > 0) Summary = string.Join(" ", problems);
    }

    internal static int? ReadInt(string service, string value)
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(WindowsServices.KeyFor(service)); return k?.GetValue(value) as int?; }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    internal static string LastLine(string output, int code)
    {
        var line = output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0);
        return string.IsNullOrEmpty(line) ? $"Windows answered with code {code}." : line;
    }
}

/// <summary>A start type in the drop-down, shown by its words.</summary>
public sealed record StartChoice(ServiceStart Value)
{
    public override string ToString() => WindowsServices.StartText(Value);
}
