using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Input;
using KodiakCleaner.Core.Programs;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One program that has an update, with its Update button.</summary>
public sealed class UpgradeRow : ObservableObject
{
    public UpgradeRow(ProgramUpgrade u) => Upgrade = u;
    public ProgramUpgrade Upgrade { get; }
    public string Name => Upgrade.Name;
    public string Id => Upgrade.Id;
    public string Version => Upgrade.Version;
    public string Available => Upgrade.Available;

    private string _status = "";
    /// <summary>"Updating…", "Updated", "Didn't update (code 1)".</summary>
    public string Status { get => _status; set => Set(ref _status, value); }
}

/// <summary>
/// Program Updates (clarity review feature, 0.9.43): lists the installed programs that have a newer version, through Windows
/// Package Manager (winget), and updates one or all of them. winget looks the versions up online in Microsoft's package list,
/// so the page asks once before the first check (Settings: [Programs] UpdatesAllowed) and the privacy policy says so.
/// Kodiak Cleaner itself sends nothing.
/// </summary>
public sealed class ProgramUpdatesViewModel : ObservableObject
{
    public ProgramUpdatesViewModel()
    {
        UpdateHighlightedCommand = new RelayCommand(() => { var rows = Highlighted.OfType<UpgradeRow>().ToList(); if (rows.Count > 0 && !IsBusy) _ = UpdateAsync(rows); });
        CheckCommand = new RelayCommand(() => _ = CheckAsync(), () => !IsBusy);
        OpenReportsCommand = new RelayCommand(() => ToolReports.Open("Program Updates"));
        TurnOnCommand = new RelayCommand(() =>
        {
            Settings.Current.ProgramUpdatesAllowed = true;
            Settings.Current.Save();
            OnPropertyChanged(nameof(Allowed));
            _ = CheckAsync();
        });
        UpdateCommand = new RelayCommand<UpgradeRow>(r => { if (r is not null && !IsBusy) _ = UpdateAsync(new[] { r }); });
        UpdateAllCommand = new RelayCommand(() => _ = UpdateAsync(Rows.ToList()), () => !IsBusy && Rows.Count > 0);
        GetWingetCommand = new RelayCommand(() => Process.Start(new ProcessStartInfo("ms-windows-store://pdp/?productid=9NBLGGH4NNS1") { UseShellExecute = true }));
    }

    public ObservableCollection<UpgradeRow> Rows { get; } = new();
    public ICommand CheckCommand { get; }
    public ICommand OpenReportsCommand { get; }
    public ICommand TurnOnCommand { get; }
    public ICommand UpdateCommand { get; }

    private System.Collections.IList _highlighted = Array.Empty<object>();
    /// <summary>The rows highlighted in the table (Ctrl/Shift-click); the right-click menu acts on all of them.</summary>
    public System.Collections.IList Highlighted { get => _highlighted; set => Set(ref _highlighted, value); }
    public ICommand UpdateHighlightedCommand { get; }
    public ICommand UpdateAllCommand { get; }
    public ICommand GetWingetCommand { get; }

    public bool Allowed => Settings.Current.ProgramUpdatesAllowed;

    private bool _showAdvanced = ToolMemory.Get("programupdates.advanced", false);
    /// <summary>Advanced (design audit, Ted 2026-12-24): Open Reports. Simple is Check for Updates, the list and Update All.</summary>
    public bool ShowAdvanced { get => _showAdvanced; set { if (Set(ref _showAdvanced, value)) ToolMemory.Put("programupdates.advanced", value); } }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    private bool _noWinget;
    public bool NoWinget { get => _noWinget; private set => Set(ref _noWinget, value); }

    /// <summary>winget is an app alias in WindowsApps; an elevated copy doesn't always have it on its PATH.</summary>
    internal static string WingetPath()
    {
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");
        return File.Exists(alias) ? alias : "winget.exe";
    }

    internal static async Task<(int Code, string Output)> RunWinget(string args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(WingetPath(), args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("winget didn't start.");
        var output = p.StandardOutput.ReadToEndAsync(ct);
        var error = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        return (p.ExitCode, await output + await error);
    }

    private async Task CheckAsync()
    {
        if (IsBusy || !Allowed) return;
        IsBusy = true;
        NoWinget = false;
        Summary = "Asking Windows Package Manager which programs have updates…";
        using var task = BackgroundTasks.Start(this, "Checking for Program Updates");
        try
        {
            var (_, output) = await RunWinget(WingetUpgrades.ListArgs, CancellationToken.None);
            var list = WingetUpgrades.Parse(output).OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            Rows.Clear();
            foreach (var u in list) Rows.Add(new UpgradeRow(u));
            Summary = list.Count switch
            {
                0 => "Every program Windows Package Manager knows about is up to date.",
                1 => "1 program has an update.",
                _ => $"{list.Count} programs have updates.",
            };
            ActivityLog.Write("Program Updates", Summary);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            NoWinget = true;
            Summary = "Windows Package Manager isn't installed. It comes with App Installer from the Microsoft Store.";
        }
        catch (Exception e)
        {
            Summary = "The check couldn't finish: " + e.Message;
            ActivityLog.Error("Program Updates", e);
        }
        finally { IsBusy = false; }
    }

    private async Task UpdateAsync(IReadOnlyList<UpgradeRow> rows)
    {
        if (IsBusy || rows.Count == 0) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, rows.Count == 1 ? $"Updating {rows[0].Name}" : "Updating Programs");
        int done = 0, ok = 0;
        foreach (var r in rows)
        {
            task.Step(done, rows.Count);
            r.Status = "Updating…";
            Summary = $"Updating {r.Name} ({done + 1} of {rows.Count}). Some programs ask Windows for permission first.";
            try
            {
                var (code, _) = await RunWinget(WingetUpgrades.UpgradeArgs(r.Id), CancellationToken.None);
                r.Status = code == 0 ? "Updated" : $"Didn't update (code {code})";
                if (code == 0) ok++;
                ActivityLog.Write("Program Updates", $"{r.Name} ({r.Id}) {r.Version} -> {r.Available}: {(code == 0 ? "updated" : $"winget exit code {code}")}");
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                r.Status = "Couldn't start winget";
            }
            done++;
        }
        Summary = ok == rows.Count ? (ok == 1 ? "Updated." : $"All {ok} programs updated.") : $"{ok} of {rows.Count} updated. Check Again to see what's left.";
        ToolReports.Save("Program Updates", "Update Programs", new[] { Summary, "" }
            .Concat(rows.Select(r => $"  {r.Name} ({r.Id}) {r.Version} to {r.Available}: {r.Status}")));
        IsBusy = false;
    }
}
