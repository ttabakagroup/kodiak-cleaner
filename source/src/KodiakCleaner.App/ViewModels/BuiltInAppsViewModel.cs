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
/// Rows have tick boxes like Programs and Startup (polish audit, Ted 2026-12-22; it was highlight-to-select): Remove Selected acts on the
/// ticked apps, and the right-click Remove on the highlighted ones.
/// </summary>
public sealed class BuiltInAppsViewModel : ObservableObject, ILoadOnFirstVisit, ITickRows
{
    /// <summary>Ticks many rows as one change (right-click menu, Shift-click, Space): see <see cref="ITickRows"/>.</summary>
    public bool SetTicks(IReadOnlyList<object> rows, Func<object, bool> want) =>
        TickRows.Set<BuiltInAppItem>(rows, want, (r, on) => r.IsChecked = on, Tally.Bulk);

    public BuiltInAppsViewModel()
    {
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(), () => !IsBusy);
        RemoveCommand = new RelayCommand(() => RemoveAsync(Apps.Where(a => a.IsChecked).Select(a => a.App).ToList()), () => !IsBusy && Tally.Checked > 0);
        RemoveRowCommand = new RelayCommand<IList>(items => { if (!IsBusy) _ = RemoveAsync(items.OfType<BuiltInAppItem>().Select(a => a.App).ToList()); },
            items => items.Count > 0 && !IsBusy);
        ReinstallCommand = new RelayCommand<RemovedApp>(GetAgain);
        foreach (var r in Settings.Current.RemovedApps) Removed.Add(r);
    }

    public ObservableCollection<BuiltInAppItem> Apps { get; } = new();

    private CheckTally<BuiltInAppItem>? _tally;
    /// <summary>Running count of ticked rows (Ted, 2026-10-24), so ticking doesn't re-read the whole list.</summary>
    private CheckTally<BuiltInAppItem> Tally => _tally ??= new(Apps, r => r.IsChecked, nameof(BuiltInAppItem.IsChecked), () => OnPropertyChanged(nameof(AllChecked)));

    /// <summary>The header's Select All box.</summary>
    public bool? AllChecked
    {
        get => Tally.State;
        set
        {
            var on = value != false;
            Tally.Bulk(() => { foreach (var a in Apps) a.IsChecked = on; });
        }
    }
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
    /// <summary>Remove Selected: the ticked apps.</summary>
    public ICommand RemoveCommand { get; }
    /// <summary>The right-click menu's Remove: the highlighted rows.</summary>
    public ICommand RemoveRowCommand { get; }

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
            foreach (var a in apps) Apps.Add(new BuiltInAppItem(a));
            Summary = $"{TargetRun.Plural(apps.Count, "app")}. Tick the ones you don't use, then click Remove Selected.";
        }
        catch (Exception e) when (e is PowerShellRunner.Failed or System.Text.Json.JsonException)
        {
            Summary = "Your apps couldn't be read: " + e.Message;
            ActivityLog.Error("Built-In Apps", e);
        }
        finally { IsBusy = false; }
    }

    /// <summary>Removes Store apps, asking first. Also how Programs removes the Store apps it lists (one job, one owner: Ted,
    /// 2026-12-26). Returns the apps that were removed.</summary>
    public async Task<List<StoreApp>> RemoveAsync(List<StoreApp> apps)
    {
        var removed = new List<StoreApp>();
        if (apps.Count == 0) { Summary = "Tick an app first, then click Remove Selected."; return removed; }
        var names = string.Join(", ", apps.Select(a => a.Title));
        if (!Dialogs.Delete($"Remove {names}? You can get {(apps.Count == 1 ? "it" : "them")} again from the Microsoft Store (Removed Apps on this page links there).")) return removed;
        var keep = apps.Where(a => a.Keep).ToList();
        if (keep.Count > 0 && !Dialogs.Delete($"{string.Join(", ", keep.Select(a => a.Title))}: {keep[0].Advice} Remove anyway?")) return removed;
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
                removed.Add(a);
                if (Apps.FirstOrDefault(r => ReferenceEquals(r.App, a)) is { } row) Apps.Remove(row);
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
        return removed;
    }
}

/// <summary>One app in the Built-In Apps table, with its tick.</summary>
public sealed class BuiltInAppItem : ObservableObject
{
    public BuiltInAppItem(StoreApp app) => App = app;
    public StoreApp App { get; }
    public string Title => App.Title;
    public string Advice => App.Advice;
    public string Publisher => App.Publisher;
    public string Version => App.Version;

    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }
}
