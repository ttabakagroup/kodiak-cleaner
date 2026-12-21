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
/// Stop, Restart and Change Start Type (also in the Service Options pop-up, 0.9.52) go through Windows' own sc.exe, need administrator rights, and save the old start type to a .reg
/// file first. Windows' own services are hidden unless asked; the ones Windows can't do without are never changed.
/// </summary>
public sealed class ServicesViewModel : ObservableObject, IUnloadWhenIdle
{
    public ServicesViewModel()
    {
        OptionsCommand = new RelayCommand<IList>(i => OpenOptions(i), i => i.Count > 0);
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        StartCommand = new RelayCommand<IList>(i => _ = RunAsync(i, "start"), i => i.Count > 0);
        StopCommand = new RelayCommand<IList>(i => _ = RunAsync(i, "stop"), i => i.Count > 0);
        RestartCommand = new RelayCommand<IList>(i => _ = RunAsync(i, "restart"), i => i.Count > 0);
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
    /// <summary>Stop, wait until it has stopped, then start again (Ted, 2026-12-07).</summary>
    public ICommand RestartCommand { get; }

    private System.Collections.IList _highlighted = Array.Empty<object>();
    /// <summary>The rows highlighted in the table (Ctrl/Shift-click); the right-click menu acts on all of them.</summary>
    public System.Collections.IList Highlighted { get => _highlighted; set => Set(ref _highlighted, value); }
    /// <summary>
    /// The Service Options pop-up for the highlighted rows (Ted, 2026-12-07: right-click > Set Start Type did nothing): pick
    /// Automatic, Automatic (Delayed), Manual or Disabled, and Start, Stop or Restart.
    /// </summary>
    public ICommand OptionsCommand { get; }
    public ICommand OpenBackupsCommand { get; }
    /// <summary>Opens the Keep List (Ted, 2026-12-06), which also covers services that aren't Windows' own.</summary>
    public ICommand KeepListCommand { get; }

    /// <summary>The start types offered, in the order Windows' own Services window lists them.</summary>
    public IReadOnlyList<StartChoice> StartChoices { get; } =
        new[] { ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, ServiceStart.Disabled }.Select(v => new StartChoice(v)).ToList();

    private string _filter = "";
    public string Filter { get => _filter; set { if (Set(ref _filter, value)) View.Refresh(); } }

    // Remembered (Ted, 2026-12-19).
    private bool _showWindows = ToolMemory.Get("services.showwindows", false);
    public bool ShowWindows { get => _showWindows; set { if (Set(ref _showWindows, value)) { ToolMemory.Put("services.showwindows", value); View.Refresh(); Count(); } } }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    /// <summary>What the last Start, Stop, Restart or start type change did, in one sentence (the Service Options pop-up shows it).</summary>
    public string LastResult { get; private set; } = "";

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private bool _loaded;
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

    private void OpenOptions(IList? items)
    {
        var picked = items?.OfType<ServiceInfo>().ToList() ?? [];
        if (picked.Count == 0) { Summary = "Highlight a service first."; return; }
        ServiceOptionsWindow.Show(this, picked);
    }

    /// <summary>The fresh row for a service after a reload (by its name), or the old one when it's gone.</summary>
    public ServiceInfo Current(ServiceInfo s) => Rows.FirstOrDefault(r => r.Name.Equals(s.Name, StringComparison.OrdinalIgnoreCase)) ?? s;

    /// <summary>Start, stop or restart; returns what went wrong (null when all went well, "" when nothing ran).</summary>
    public async Task<string?> RunAsync(IList? items, string verb)
    {
        var picked = items?.OfType<ServiceInfo>().ToList() ?? [];
        if (!CanChange(picked) || IsBusy) return "";
        var refused = picked.Where(s => s.IsProtected).ToList();
        picked = picked.Except(refused).ToList();
        var names = string.Join(", ", picked.Select(s => s.DisplayName));
        if (verb == "stop" && picked.Count > 0 && !Dialogs.Confirm($"Stop {names}? Programs that use {(picked.Count == 1 ? "it" : "them")} may stop working until it starts again.", "Stop Services")) return "";
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, verb switch { "start" => "Starting Services", "stop" => "Stopping Services", _ => "Restarting Services" });
        var problems = refused.Select(s => WindowsServices.Refusal(s, ServiceStart.Manual)!).ToList();
        foreach (var s in picked)
        {
            var problem = verb == "restart" ? await RestartOne(s) : await RunOne(s, verb);
            if (problem is not null) problems.Add($"{s.DisplayName}: {problem}");
        }
        IsBusy = false;
        await Task.Delay(1000);
        await LoadAsync();
        var result = problems.Count > 0 ? string.Join(" ", problems) : null;
        LastResult = result ?? verb switch
        {
            "start" => $"Started {names}.",
            "stop" => $"Stopped {names}.",
            _ => $"Restarted {names}.",
        };
        Summary = result ?? LastResult + " " + Summary;
        return result;
    }

    private static async Task<string?> RunOne(ServiceInfo s, string verb)
    {
        var (code, output) = await Sc(verb, s.Name);
        ActivityLog.Write("Services", $"{(verb == "start" ? "Start" : "Stop")} {s.DisplayName} ({s.Name}): code {code}");
        return WindowsServices.IsDone(code, verb) ? null : LastLine(output, code);
    }

    /// <summary>sc.exe has no restart: stop, wait up to 30 seconds for STOPPED, then start.</summary>
    internal static async Task<string?> RestartOne(ServiceInfo s)
    {
        var (code, output) = await Sc("stop", s.Name);
        ActivityLog.Write("Services", $"Restart {s.DisplayName} ({s.Name}): stop code {code}");
        if (!WindowsServices.IsDone(code, "stop")) return LastLine(output, code);
        for (var waited = 0; waited < 30_000; waited += 500)
        {
            var (_, query) = await Sc("query", s.Name);
            if (WindowsServices.StateFromQuery(query) == "STOPPED") break;
            await Task.Delay(500);
        }
        (code, output) = await Sc("start", s.Name);
        ActivityLog.Write("Services", $"Restart {s.DisplayName} ({s.Name}): start code {code}");
        return WindowsServices.IsDone(code, "start") ? null : LastLine(output, code);
    }

    /// <summary>Set the start type; returns what went wrong (null when all went well, "" when nothing ran).</summary>
    public async Task<string?> ChangeStartAsync(IList? items, ServiceStart to)
    {
        var picked = items?.OfType<ServiceInfo>().ToList() ?? [];
        if (!CanChange(picked) || IsBusy) return "";
        var problems = picked.Select(s => WindowsServices.Refusal(s, to)).OfType<string>().ToList();
        picked = picked.Where(s => WindowsServices.Refusal(s, to) is null && s.Start != to).ToList();
        if (picked.Count == 0) { Summary = LastResult = problems.Count > 0 ? string.Join(" ", problems) : "Nothing to change."; return problems.Count > 0 ? Summary : null; }
        var windows = picked.Where(s => s.IsWindows).ToList();
        if (windows.Count > 0 && to == ServiceStart.Disabled &&
            !Dialogs.Delete($"Disable {string.Join(", ", windows.Select(s => s.DisplayName))}? These are Windows' own services; a feature that needs one stops working until you set it back.",
                "Disable Windows Services", "The old start type is backed up, and Settings > Undo Center links to the backups.")) return "";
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
            return Summary;
        }
        foreach (var s in picked)
        {
            var (code, output) = await Sc(WindowsServices.ScArgs(s.Name, to)!);
            ActivityLog.Write("Services", $"{s.DisplayName} ({s.Name}): {s.StartText} -> {WindowsServices.StartText(to)}, code {code}");
            if (code != 0) problems.Add($"{s.DisplayName}: {LastLine(output, code)}");
        }
        IsBusy = false;
        await LoadAsync();
        var result = problems.Count > 0 ? string.Join(" ", problems) : null;
        LastResult = result ?? $"{string.Join(", ", picked.Select(s => s.DisplayName))} {(picked.Count == 1 ? "is" : "are")} now set to {WindowsServices.StartText(to)}.";
        Summary = result ?? LastResult + " " + Summary;
        return result;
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
