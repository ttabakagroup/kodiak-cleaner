using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

public sealed class StartupItemViewModel : ObservableObject
{
    public StartupItemViewModel(StartupItem item)
    {
        Item = item;
        Returned = StartupHistoryStore.Find(item) is { TimesReturned: > 0 } r ? r : null;
    }
    public StartupItem Item { get; }
    public string Name => Item.Name;
    public string Command => Item.Command;
    public string Location => Item.Location;
    public string Note => Item.FileMissing ? "Program not found" : Blocked ? "Startup Guard on"
        : Returned is not null ? "Came back after removal" : !Item.CanTurnOff ? "Remove only" : "";

    /// <summary>Its program is on the Stop It Coming Back list (Ted, 2026-12-18).</summary>
    public bool Blocked => StartupGuard.Current.Match(StartupRecord.KeyOf(Item), FileIcons.ProgramOf(Command)) is not null;

    /// <summary>RunOnce and policy entries have no on/off switch (they can only be removed).</summary>
    public bool CanTurnOff => Item.CanTurnOff;

    /// <summary>The history record when this entry came back after Kodiak Cleaner removed it (0.8.71), else null.</summary>
    public StartupRecord? Returned { get; }

    private string? _details;
    /// <summary>Everything about the entry, shown when the row is hovered (Ted, 0.8.63). The publisher is read from the program file once.</summary>
    public string Details => _details ??= DetailText.Lines(
        ("Name", Name), ("Command", Command), ("Starts", FileIcons.ProgramOf(Command)), ("Publisher", Publisher()),
        ("Location", Item.FullLocation), ("Note", Note),
        ("Stopped", StartupGuard.Current.Match(StartupRecord.KeyOf(Item), FileIcons.ProgramOf(Command)) is { } b ? $"{b.WayText}. {b.StoppedText}." : ""), ("Came Back", StartupHistoryRow.ReturnedText(Returned)));

    private string Publisher()
    {
        try
        {
            var file = FileIcons.ProgramOf(Command);
            return File.Exists(file) ? FileVersionInfo.GetVersionInfo(file).CompanyName?.Trim() ?? "" : "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return ""; }
    }

    private System.Windows.Media.ImageSource? _icon;
    /// <summary>The icon of the program the entry starts, loaded in the background; null shows a plain placeholder.</summary>
    public System.Windows.Media.ImageSource? Icon { get => _icon; set { if (Set(ref _icon, value)) OnPropertyChanged(nameof(NoIcon)); } }
    public bool NoIcon => _icon is null;

    public bool Matches(string search) =>
        string.IsNullOrWhiteSpace(search) ||
        Name.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
        Command.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
        Location.Contains(search, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Picked for a batch action (Enable Selected, Disable Selected, Remove).</summary>
    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }

    public bool Enabled
    {
        get => Item.Enabled;
        set
        {
            if (!TrySetEnabled(value))
                Elevation.OfferRestart("Changing this entry needs administrator rights.");
        }
    }

    /// <returns>false when the entry needs administrator rights to change.</returns>
    public bool TrySetEnabled(bool value)
    {
        if (value == Item.Enabled) return true;
        try
        {
            StartupManager.SetEnabled(Item, value);
            ActivityLog.Write("Startup", $"Turned {(value ? "on" : "off")} '{Item.Name}'");
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
        // No switch (RunOnce, policy) or a Store app that's gone: nothing to change; the page says why in Note.
        catch (Exception e) when (e is InvalidOperationException or IOException)
        {
            ActivityLog.Write("Startup", $"Couldn't turn {(value ? "on" : "off")} '{Item.Name}': {e.Message}");
            return true;
        }
        finally { OnPropertyChanged(nameof(Enabled)); }
    }
}

public sealed class StartupViewModel : ObservableObject, IUnloadWhenIdle
{
    public StartupViewModel()
    {
        View = CollectionViewSource.GetDefaultView(Items);
        View.Filter = o => o is StartupItemViewModel i && i.Matches(Filter);
        RefreshCommand = new RelayCommand(Refresh);
        DeleteCommand = new RelayCommand(Delete, () => Picked().Count > 0);
        EnableSelectedCommand = new RelayCommand(() => SetPicked(true), () => Picked().Any(i => !i.Enabled));
        EnableRowCommand = new RelayCommand(() => SetRows(true), () => Highlighted.Any(i => !i.Enabled));
        DisableRowCommand = new RelayCommand(() => SetRows(false), () => Highlighted.Any(i => i.Enabled));
        RemoveRowCommand = new RelayCommand(() => Remove(Highlighted.ToList()), () => Highlighted.Count > 0);
        DisableSelectedCommand = new RelayCommand(() => SetPicked(false), () => Picked().Any(i => i.Enabled));
        AddCommand = new RelayCommand(Add);
        HistoryCommand = new RelayCommand(() => { if (StartupHistoryWindow.Show(null)) Refresh(); });
        OpenTasksCommand = new RelayCommand(() => ShowStartupTasks?.Invoke());
        KeepListCommand = new RelayCommand(() => { KeepListWindow.Show(null); Refresh(); });
        StopRowCommand = new RelayCommand(StopRows, () => Highlighted.Count > 0);
        StartupGuard.Changed += () => { if (_loaded && !_reading) System.Windows.Application.Current?.Dispatcher.BeginInvoke(Refresh); };
    }

    /// <summary>Right-click Turn On Startup Guard (Ted, 2026-12-19): stops the highlighted entries' programs everywhere they start from, both ways (or as Advanced says).</summary>
    public ICommand StopRowCommand { get; }

    private async Task StopRows()
    {
        var keys = Highlighted.Select(i => StartupRecord.KeyOf(i.Item)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keys.Count == 0) return;
        List<StartupProgram> programs;
        System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        try { programs = (await StartupGuard.ReadProgramsAsync()).Where(p => p.Places.Any(x => keys.Contains(x.Key))).ToList(); }
        finally { System.Windows.Input.Mouse.OverrideCursor = null; }
        if (programs.Count == 0) return;
        // Startup Guard only for programs that came back after being turned off or removed (Ted, 2026-12-19).
        programs = programs.Where(p => p.CameBackBefore && StartupGuard.Current.Find(p.GroupKey) is null).ToList();
        if (programs.Count == 0)
        {
            Dialogs.Info("Startup Guard is offered once a program turns itself back on after being turned off or removed. Turn it off first " +
                         "(its switch, or Disable Selected); if it comes back, Startup Guard can keep it off.", "Startup Guard");
            return;
        }
        if (!KeepListWindow.ConfirmGuard(programs)) return;
        KeepListWindow.Problems(StartupGuard.Block(programs, BlockWay.Both, remove: false, closeIfRunning: false).Where(o => !o.Done).Select(o => o.Text).ToList());
        Refresh();
    }

    /// <summary>Opens Choose What Starts (Ted, 2026-12-19; was the Keep List and Keep Programs Off): Allowed, Startup Guard, Turn Off the Rest.</summary>
    public ICommand KeepListCommand { get; }

    // Scheduled tasks that start a program with Windows (Ted, 0.8.89) are listed by Tools > Scheduled Tasks, not here (Ted, 0.9.37:
    // each tool keeps its own job). The Startup Tasks button opens it with Only Tasks That Run at Startup on.

    /// <summary>Opens Scheduled Tasks showing only the tasks that run at startup (set by MainViewModel).</summary>
    public Action? ShowStartupTasks { get; set; }
    public ICommand OpenTasksCommand { get; }

    private bool _loaded;
    /// <summary>Reads the list the first time the page is shown, so starting Kodiak Cleaner stays quick.</summary>
    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        LoadFirstTime();
    }

    /// <summary>The first visit reads the entries in the background, so the page opens straight away (Ted, 2026-10-23).</summary>
    private async void LoadFirstTime()
    {
        _reading = true;
        try { Fill(await Task.Run(StartupManager.List)); }
        finally { _reading = false; }
    }

    private bool _reading;

    /// <summary>Ready Tools: the list can be let go when it isn't being read and nothing is ticked.</summary>
    public bool CanUnload => _loaded && !_reading && !Items.Any(i => i.IsChecked);

    /// <summary>Ready Tools: forgets the entries (and their icons); the next visit reads them again.</summary>
    public void Unload()
    {
        Selected = null;
        Highlighted = Array.Empty<StartupItemViewModel>();
        Items.Clear();
        OnPropertyChanged(nameof(AllChecked));
        _loaded = false;
    }

    public ICommand EnableSelectedCommand { get; }
    public ICommand AddCommand { get; }
    public ICommand HistoryCommand { get; }

    private void Add()
    {
        if (AddStartupWindow.Ask() is not { } added) return;
        ++_refreshes;
        Fill(StartupManager.List()); // read straight away so the new entry can be picked out below
        Selected = Items.FirstOrDefault(i => string.Equals(i.Item.FilePath, added, StringComparison.OrdinalIgnoreCase));
    }
    public ICommand DisableSelectedCommand { get; }
    /// <summary>Right-click menu: act on the highlighted rows (the right-clicked row, or a Ctrl/Shift-click selection), whatever is ticked.</summary>
    public ICommand EnableRowCommand { get; }
    public ICommand DisableRowCommand { get; }
    public ICommand RemoveRowCommand { get; }

    private void SetRows(bool enabled) => SetAll(Highlighted, enabled);

    /// <summary>The highlighted rows (Ctrl-click and Shift-click pick several; Ted, 0.8.49). Set by the view.</summary>
    public IReadOnlyList<StartupItemViewModel> Highlighted { get; set; } = Array.Empty<StartupItemViewModel>();

    /// <summary>The header checkbox: true when every entry shown is ticked, false when none, null when some. It ticks only what is shown.</summary>
    public bool? AllChecked
    {
        get
        {
            var shown = View.Cast<StartupItemViewModel>().ToList();
            return shown.Count > 0 && shown.All(i => i.IsChecked) ? true : shown.Any(i => i.IsChecked) ? null : false;
        }
        set
        {
            var on = value != false;
            foreach (var i in View.Cast<StartupItemViewModel>().ToList()) i.IsChecked = on;
        }
    }

    public ICollectionView View { get; }

    private string _filter = "";
    public string Filter
    {
        get => _filter;
        set { if (Set(ref _filter, value)) { View.Refresh(); OnPropertyChanged(nameof(AllChecked)); } }
    }

    /// <summary>Ticked entries, or the highlighted rows when nothing is ticked.</summary>
    private List<StartupItemViewModel> Picked()
    {
        var ticked = Items.Where(i => i.IsChecked).ToList();
        return ticked.Count > 0 ? ticked : Highlighted.ToList();
    }

    private void SetPicked(bool enabled) => SetAll(Picked(), enabled);

    private static void SetAll(IEnumerable<StartupItemViewModel> items, bool enabled)
    {
        var failed = items.ToList().Count(i => !i.TrySetEnabled(enabled));
        if (failed > 0)
            Elevation.OfferRestart($"{failed} entr{(failed == 1 ? "y needs" : "ies need")} administrator rights to change.");
    }

    public ObservableCollection<StartupItemViewModel> Items { get; } = new();
    public ICommand RefreshCommand { get; }
    public ICommand DeleteCommand { get; }

    private StartupItemViewModel? _selected;
    public StartupItemViewModel? Selected { get => _selected; set => Set(ref _selected, value); }

    private int _refreshes;

    /// <summary>
    /// Reads the entries again in the background (each one's file is checked, which can wait on a sleeping drive) and shows them,
    /// so the window never stalls; only the newest read is shown if several overlap (audit 2026-12-24).
    /// </summary>
    private async void Refresh()
    {
        var mine = ++_refreshes;
        List<StartupItem> list;
        try { list = await Task.Run(StartupManager.List); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return; }
        if (mine == _refreshes) Fill(list);
    }

    private void Fill(List<StartupItem> list)
    {
        Items.Clear();
        StartupHistoryStore.Record(list);
        foreach (var i in list)
        {
            var vm = new StartupItemViewModel(i);
            vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StartupItemViewModel.IsChecked)) OnPropertyChanged(nameof(AllChecked)); };
            Items.Add(vm);
        }
        OnPropertyChanged(nameof(AllChecked));
        FileIcons.LoadInto(Items.ToList(), i => FileIcons.ProgramOf(i.Command), (i, icon) => i.Icon = icon);
        // Startup History still notes scheduled tasks that run at startup (so one that comes back is spotted); reading them takes
        // a moment, so the startup list shows first.
        StartupHistoryStore.RecordTasksInBackground();
        // A program stopped with Stop It Coming Back that put itself back is turned off again here too, not only at sign-in.
        if (StartupGuard.Current.Programs.Count > 0) EnforceGuard(list);
    }

    /// <summary>Startup Guard's look from this page; the scheduled tasks are read in the background (Ted, 2026-12-18).</summary>
    private static async void EnforceGuard(List<StartupItem> list)
    {
        try { await StartupGuard.EnforceAsync(signIn: false, list); }
        catch (Exception e) when (e is not OutOfMemoryException) { ActivityLog.Error("Startup Guard", e); }
    }

    private void Delete() => Remove(Picked());

    private void Remove(List<StartupItemViewModel> picked)
    {
        var store = picked.Where(p => !p.Item.CanRemove).ToList();
        if (store.Count > 0)
        {
            Dialogs.Info($"{string.Join(", ", store.Select(s => s.Name))} {(store.Count == 1 ? "is a Store app's own startup task" : "are Store apps' own startup tasks")}: " +
                         "they can be turned off, not removed. Turned off here, the app can't turn itself back on.", "Store App");
            picked = picked.Except(store).ToList();
        }
        if (picked.Count == 0) return;
        var what = picked.Count == 1 ? $"'{picked[0].Name}'" : $"{picked.Count} entries";
        var returning = picked.Where(p => p.Returned is not null).ToList();
        if (returning.Count > 0)
        {
            // Removing these didn't stick before; turning them off does, because programs put their entry back but leave the switch alone.
            var names = string.Join("\n", returning.Select(r => $"• {r.Name} (came back {Times(r.Returned!.TimesReturned)})"));
            var choice = Dialogs.Choose(MessageKind.Question, "This Came Back Before",
                $"These came back after they were removed:\n\n{names}\n\nThe program most likely puts its entry back when it starts or updates, " +
                "so removing it again probably won't last.\n\nTo stop it for good, open the program and turn off its own startup setting " +
                "(often called \"Start with Windows\", \"Launch at startup\" or \"Open at login\"). " +
                "Or turn the entry off here: that keeps the entry but stops it starting, and programs leave that switch alone.",
                null, new[] { "Cancel", "Remove Anyway", "Turn Off Instead" }, 2, 0);
            if (choice == 0) return;
            if (choice == 2)
            {
                SetAll(returning, false);
                picked = picked.Except(returning).ToList();
                if (picked.Count == 0) return;
                what = picked.Count == 1 ? $"'{picked[0].Name}'" : $"{picked.Count} entries";
            }
        }
        if (!Dialogs.Delete($"Remove {what} from startup?\n\nTip: turning an entry off is reversible; removing deletes it. " +
                             "Kodiak Cleaner backs it up first (registry entries to a .reg file, shortcuts to the Recycle Bin), " +
                             "and you can put it back from History.\n\nIf the program has its own \"Start with Windows\" setting, turn that off " +
                             "in the program too, or it may put the entry back the next time it starts or updates.")) return;
        int failed = 0, failedOther = 0;
        foreach (var s in picked)
        {
            try
            {
                var backup = StartupManager.Delete(s.Item);
                StartupHistoryStore.Removed(s.Item, backup);
                ActivityLog.Write("Startup", $"Removed '{s.Name}'. Backup: {backup}");
                Items.Remove(s);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException)
            {
                failed++;
            }
            // A shortcut the Recycle Bin wouldn't take (in use, or the deletion was cancelled) stays where it is.
            catch (Exception e) when (e is IOException or OperationCanceledException)
            {
                ActivityLog.Write("Startup", $"Couldn't remove '{s.Name}': {e.Message}");
                failedOther++;
            }
        }
        OnPropertyChanged(nameof(AllChecked));
        if (failed > 0)
            Elevation.OfferRestart($"{failed} entr{(failed == 1 ? "y needs" : "ies need")} administrator rights to remove.");
        if (failedOther > 0)
            Dialogs.Error($"{failedOther} entr{(failedOther == 1 ? "y" : "ies")} couldn't be removed. The shortcut may be in use; try again in a moment.");
    }

    private static string Times(int n) => n == 1 ? "once" : n == 2 ? "twice" : $"{n} times";
}
