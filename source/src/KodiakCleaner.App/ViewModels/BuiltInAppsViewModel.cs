using System.Collections;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using KodiakCleaner.Core.Programs;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>
/// Built-In Apps (clarity review feature, 0.9.43): this user's Store apps with plain names and advice, removed through Windows'
/// own Remove-AppxPackage. Apps Windows needs (or that you'd need to get apps back) ask a second time. Removed apps are listed under
/// Removed Apps with Get It Again, which opens the app's Microsoft Store page.
/// </summary>
public sealed class BuiltInAppsViewModel : ObservableObject, ILoadOnFirstVisit
{
    public BuiltInAppsViewModel()
    {
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        RemoveCommand = new RelayCommand<IList>(items => { if (!IsBusy && items is not null) _ = RemoveAsync(items.OfType<StoreApp>().ToList()); },
            items => items.Count > 0 && !IsBusy);
        ReinstallCommand = new RelayCommand<RemovedApp>(GetAgain);
        foreach (var r in Settings.Current.RemovedApps) Removed.Add(r);
    }

    public ObservableCollection<StoreApp> Apps { get; } = new();
    public ObservableCollection<RemovedApp> Removed { get; } = new();

    /// <summary>Get It Again opens the app's Store page; the app leaves Removed Apps, so Built-In Apps Guard lets it come back.</summary>
    private void GetAgain(RemovedApp? r)
    {
        if (r is null) return;
        Process.Start(new ProcessStartInfo(BuiltInApps.StoreLink(r.FamilyName)) { UseShellExecute = true });
        Settings.Current.RemovedApps.RemoveAll(x => x.FamilyName == r.FamilyName);
        Settings.Current.Save();
        Removed.Remove(r);
        OnPropertyChanged(nameof(HasRemoved));
        ActivityLog.Write("Built-In Apps", $"Getting {r.Title} again from the Microsoft Store; Built-In Apps Guard leaves it alone now.");
    }
    public ICommand RefreshCommand { get; }
    /// <summary>Takes the grid's highlighted rows.</summary>
    public ICommand RemoveCommand { get; }

    private System.Collections.IList _highlighted = Array.Empty<object>();
    /// <summary>The rows highlighted in the table (Ctrl/Shift-click); the right-click menu acts on all of them.</summary>
    public System.Collections.IList Highlighted { get => _highlighted; set => Set(ref _highlighted, value); }
    public ICommand ReinstallCommand { get; }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; private set { Set(ref _isBusy, value); CommandManager.InvalidateRequerySuggested(); } }

    private string _summary = "";
    public string Summary { get => _summary; private set => Set(ref _summary, value); }

    public bool HasRemoved => Removed.Count > 0;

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
        Summary = "Reading your apps…";
        using var task = BackgroundTasks.Start(this, "Reading Built-In Apps");
        try
        {
            var apps = BuiltInApps.Parse(await PowerShellRunner.RunAsync(BuiltInApps.ListScript));
            Apps.Clear();
            foreach (var a in apps) Apps.Add(a);
            Summary = $"{apps.Count:N0} apps. Highlight the ones you don't use (Ctrl-click for several), then click Remove.";
        }
        catch (Exception e) when (e is PowerShellRunner.Failed or System.Text.Json.JsonException)
        {
            Summary = "Your apps couldn't be read: " + e.Message;
            ActivityLog.Error("Built-In Apps", e);
        }
        finally { IsBusy = false; }
    }

    private async Task RemoveAsync(List<StoreApp> apps)
    {
        if (apps.Count == 0) { Summary = "Highlight an app first, then click Remove."; return; }
        var names = string.Join(", ", apps.Select(a => a.Title));
        if (!Dialogs.Delete($"Remove {names}? You can get {(apps.Count == 1 ? "it" : "them")} again from the Microsoft Store (Removed Apps on this page links there).")) return;
        var keep = apps.Where(a => a.Keep).ToList();
        if (keep.Count > 0 && !Dialogs.Delete($"{string.Join(", ", keep.Select(a => a.Title))}: {keep[0].Advice} Remove anyway?")) return;
        IsBusy = true;
        using var task = BackgroundTasks.Start(this, "Removing Apps");
        int done = 0, ok = 0;
        var failures = new List<string>();
        foreach (var a in apps)
        {
            task.Step(done++, apps.Count);
            Summary = $"Removing {a.Title}…";
            try
            {
                await PowerShellRunner.RunAsync(BuiltInApps.RemoveScript(a.FullName));
                ok++;
                Apps.Remove(a);
                var record = new RemovedApp(a.Title, a.FamilyName, DateTime.Now);
                Settings.Current.RemovedApps.RemoveAll(r => r.FamilyName == a.FamilyName);
                Settings.Current.RemovedApps.Insert(0, record);
                Removed.Insert(0, record);
                ActivityLog.Write("Built-In Apps", $"Removed {a.Title} ({a.FullName}).");
            }
            catch (PowerShellRunner.Failed e)
            {
                failures.Add($"{a.Title}: {e.Message}");
                ActivityLog.Write("Built-In Apps", $"{a.Title} wasn't removed: {e.Message}");
            }
        }
        Settings.Current.Save();
        OnPropertyChanged(nameof(HasRemoved));
        Summary = failures.Count == 0 ? $"Removed {ok} app{(ok == 1 ? "" : "s")}." : $"Removed {ok} of {apps.Count}. " + string.Join(" ", failures);
        IsBusy = false;
    }
}
