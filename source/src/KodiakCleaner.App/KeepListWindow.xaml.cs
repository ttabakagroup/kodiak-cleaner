using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.App.Views;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>One row of Choose What Starts: something that starts (or started) with Windows, with its Allowed and Startup Guard ticks.</summary>
public sealed class KeepRow : ObservableObject
{
    public KeepRow(KeepCandidate c, StartupProgram? group)
    {
        Candidate = c;
        Group = group;
    }

    public KeepCandidate Candidate { get; }
    /// <summary>The program this entry or task belongs to, with every place it starts from; null for a service.</summary>
    public StartupProgram? Group { get; }
    /// <summary>A program that isn't in startup now, only in Startup History (Show Programs No Longer in Startup).</summary>
    public bool Gone => Candidate.Handle is null && Candidate.Kind != KeepKind.Service;

    public string Name => Candidate.Name;
    public string KindText => Gone ? "Not in Startup Now" : Candidate.KindText;
    public BlockedProgram? Block => Group is null ? null : StartupGuard.Current.Find(Group.GroupKey);

    public bool Allowed => !Gone && Block is null && KeepListTools.Current.IsKept(Candidate);
    /// <summary>Allowed because of who made it (a Kodiak app or an allowed publisher), so its own tick can't be taken off here.</summary>
    public bool AllowedByPublisher => Candidate.IsKodiak || KeepListTools.Current.IsAllowedPublisher(Candidate.Publisher);
    public bool CanAllow => !Candidate.IsWindows && !Gone && !AllowedByPublisher;
    public string Publisher => Candidate.IsWindows ? "Microsoft Windows" : Candidate.Publisher.Length > 0 ? Candidate.Publisher
        : Candidate.IsKodiak ? "Kodiak" : Gone ? "" : "Unknown";
    public string AllowedTip => Candidate.IsKodiak ? "A Kodiak app: always allowed."
        : AllowedByPublisher ? $"Allowed because {Candidate.Publisher} is an allowed publisher. Remove it under Advanced to choose one by one."
        : "Allowed: it may start with Windows.";
    public string AllowedName => "Allowed: " + Name;

    public bool Never => Block is not null;
    /// <summary>Startup Guard works on programs (startup entries and tasks) that came back; services can only be turned off.</summary>
    public bool CanNever => Group is not null && !Candidate.IsWindows && (Never || Group.CameBackBefore || KeepListTools.Current.Latest(Candidate.Id) is { CameBack: true });
    public string NeverName => "Startup Guard: " + Name;
    public string NeverTip => CanNever ? "Startup Guard: turned off everywhere it starts from, and again each time you sign in if it comes back."
        : Group is not null && !Candidate.IsWindows ? "Startup Guard is offered once a program turns itself back on after being turned off or removed."
        : Candidate.IsWindows ? "Part of Windows: always starts." : "Services can be turned off, but Startup Guard only watches programs.";

    public string Status => Candidate.IsWindows ? "Part of Windows"
        : Candidate.IsKodiak ? "Kodiak App, Always Allowed"
        : Block is { } b ? "Startup Guard On" + (b.TimesStopped > 0 ? $" (Stopped {b.TimesStopped}x)" : "")
        : Gone ? "Not in Startup Now"
        : Candidate.On ? "Starts with Windows" : "Turned Off";

    public string CameBack => Group?.CameBackText ?? "";
    public string LastChange => Gone ? "" : KeepListTools.Current.Latest(Candidate.Id) is { } r ? KeepList.Describe(r) : "";

    /// <summary>Hover: every place the program starts from, now and before.</summary>
    public string Details => Group is not { } g ? Candidate.Program : string.Join("\n", g.Places.Select(p =>
        $"{p.Location}: {p.Name} ({(p.Present ? p.On ? "starts now" : "turned off" : p.RemovedOn is { } r ? $"gone since {r:MMM d, yyyy}" : "gone")}" +
        (p.TimesReturned > 0 ? $", came back {p.TimesReturned}x" : "") + ")") +
        (g.Program.Length > 0 ? $"\nProgram: {g.Program}" : "") +
        (Candidate.Publisher.Length > 0 ? $"\nPublisher: {Candidate.Publisher}" : "") +
        (Block is { } b ? $"\nStartup Guard on since {b.Blocked:MMM d, yyyy}. {b.StoppedText}." : ""));

    public void Refresh()
    {
        OnPropertyChanged(nameof(Allowed));
        OnPropertyChanged(nameof(CanAllow));
        OnPropertyChanged(nameof(AllowedTip));
        OnPropertyChanged(nameof(Never));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(LastChange));
        OnPropertyChanged(nameof(Details));
    }
}

/// <summary>
/// Choose What Starts (Ted, 2026-12-19: one window for the Keep List and Keep Programs Off, with a check mark that keeps something
/// from starting). Opened from Startup, Scheduled Tasks and Services. Allowed = the Keep List (<see cref="KeepListTools"/>);
/// Startup Guard = <see cref="StartupGuard"/> (both ways), only for programs that came back; Turn Off the Rest turns off what has neither tick.
/// </summary>
public partial class KeepListWindow : Window
{
    private List<KeepRow> _rows = new();
    private List<KeepCandidate> _all = new();
    private List<StartupProgram> _groups = new();
    private List<KeepRow> _highlighted = new();
    private bool _filling;

    private KeepListWindow()
    {
        InitializeComponent();
        _filling = true;
        foreach (var d in KeepList.ReviewChoices)
            ReviewDays.Items.Add(new ComboBoxItem { Content = d == 0 ? "Never Ask" : $"{d} Days", Tag = d });
        ReviewDays.SelectedItem = ReviewDays.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == KeepListTools.Current.ReviewDays);
        TellSwitch.IsChecked = StartupGuard.Current.Tell;
        NewSwitch.IsChecked = Settings.Current.NotifyNewStartup;
        _filling = false;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += async (_, _) => await FillAsync();
    }

    /// <summary>Opens Choose What Starts; returns after it closes, so the page that opened it can refresh.</summary>
    public static void Show(Window? owner)
    {
        var w = new KeepListWindow { Owner = owner ?? Application.Current.MainWindow };
        w.ShowDialog();
    }

    private async Task FillAsync()
    {
        Summary.Text = "Reading what starts with Windows…";
        Cursor = Cursors.Wait;
        try
        {
            _all = await KeepListTools.ReadAsync();
            _groups = StartupGuard.GroupOf(_all);
            ShowRows();
        }
        finally { Cursor = null; }
    }

    private void ShowRows()
    {
        var byPlace = new Dictionary<string, StartupProgram>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in _groups)
            foreach (var p in g.Now) byPlace.TryAdd(p.Key, g);
        var rows = _all.Select(c => new KeepRow(c, StartupGuard.PlaceKeyOf(c) is { } k && byPlace.TryGetValue(k, out var g) ? g : null)).ToList();
        // Programs no longer in startup show only while Startup Guard watches them, so it can be turned off.
        foreach (var g in _groups.Where(g => !g.Now.Any() && StartupGuard.Current.Find(g.GroupKey) is not null))
            rows.Add(new KeepRow(new KeepCandidate(KeepKind.Startup, "gone:" + g.GroupKey, g.Name, g.Program, false, false), g));
        _rows = rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Grid.ItemsSource = _rows;
        Count();
        GuardText();
        PublisherList();
    }

    /// <summary>Advanced: the allowed publishers, each with a Remove button (Ted, 2026-12-20).</summary>
    private void PublisherList()
    {
        Publishers.ItemsSource = KeepListTools.Current.Publishers.ToList();
    }

    private void RemovePublisher_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: string publisher }) return;
        KeepListTools.AllowPublisher(publisher, false);
        RefreshRows();
    }

    private void AllowPublisherRows_Click(object sender, RoutedEventArgs e)
    {
        var publishers = _highlighted.Select(r => r.Candidate.Publisher).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (publishers.Count == 0)
        {
            Dialogs.Info("These programs aren't signed, so there's no publisher to allow. Tick Allowed for each one instead.");
            return;
        }
        foreach (var p in publishers) KeepListTools.AllowPublisher(p, true);
        foreach (var r in _rows.Where(r => r.Never && KeepListTools.Current.IsAllowedPublisher(r.Candidate.Publisher)))
            ActivityLog.Write("Choose What Starts", $"'{r.Name}' has Startup Guard and stays stopped, even though its publisher is allowed.");
        RefreshRows();
    }

    private void StopPublisherRows_Click(object sender, RoutedEventArgs e)
    {
        foreach (var p in _highlighted.Select(r => r.Candidate.Publisher).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            KeepListTools.AllowPublisher(p, false);
        RefreshRows();
    }

    private void Count()
    {
        var list = KeepListTools.Current;
        var real = _rows.Where(r => !r.Gone).Select(r => r.Candidate).ToList();
        var rest = list.ToTurnOff(real).Count;
        var allowed = real.Count(c => !c.IsWindows && list.IsKept(c));
        var guarded = StartupGuard.Current.Programs.Count;
        TurnOffText.Text = rest > 0 ? $"Turn Off the Rest ({rest})" : "Turn Off the Rest";
        TurnOffButton.IsEnabled = rest > 0;
        Summary.Text = !list.IsSetUp && guarded == 0
            ? "Nothing is chosen yet. Click Allow Everything That's On if you're happy with what starts now, then untick what you don't need."
            : $"{allowed} allowed · {rest} not allowed and still on" + (guarded > 0 ? $" · {guarded} with Startup Guard" : "") +
              (Elevation.IsAdministrator ? "" : ". Services and startup entries for everyone on the PC need administrator rights to change.");
    }

    private void GuardText()
    {
        var b = StartupGuard.Current;
        GuardStatus.Text = !b.NeedsGuard ? "Startup Guard is off: it turns on when you tick it for a program that came back."
            : "Startup Guard is on: it checks at every sign-in and again three minutes later. " +
              (b.GuardLastRan is { } ran ? $"Last ran {ran:MMM d, h:mm tt}: {b.GuardLastResult}" : "It hasn't run yet; it will at your next sign-in.");
    }

    private void RefreshRows()
    {
        foreach (var r in _rows) r.Refresh();
        Count();
        GuardText();
        PublisherList();
    }

    // ---- The two ticks ----

    private async void Allowed_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: KeepRow row } box) return;
        await SetAllowedAsync(new List<KeepRow> { row }, box.IsChecked == true);
    }

    private async void Never_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: KeepRow row } box) return;
        await SetNeverAsync(new List<KeepRow> { row }, box.IsChecked == true);
    }

    /// <summary>
    /// Allowed on: it may start with Windows, so Startup Guard comes off and, if it was turned off, it is turned back on. Allowed off: it
    /// just leaves the list (Turn Off the Rest will turn it off).
    /// </summary>
    private async Task SetAllowedAsync(List<KeepRow> rows, bool allowed)
    {
        rows = rows.Where(r => r.CanAllow).ToList();
        if (rows.Count == 0) { RefreshRows(); return; }
        if (allowed)
        {
            var programs = rows.Where(r => r.Never).Select(r => r.Group!).DistinctBy(g => g.GroupKey).ToList();
            var problems = programs.Count > 0 ? StartupGuard.Unblock(programs) : new List<string>();
            foreach (var r in rows) KeepListTools.Keep(r.Candidate, true);
            var off = rows.Where(r => !r.Candidate.On).Select(r => r.Candidate).ToList();
            if (off.Count > 0) problems.AddRange(await KeepListTools.SetAsync(off, true, KeepList.WhyYou, keep: true));
            Problems(problems);
            if (programs.Count > 0 || off.Count > 0) { await FillAsync(); return; }
        }
        else foreach (var r in rows) KeepListTools.Keep(r.Candidate, false);
        RefreshRows();
    }

    /// <summary>Startup Guard on: asks, then stops each program everywhere it starts from. Off: lets it start again.</summary>
    private async Task SetNeverAsync(List<KeepRow> rows, bool never)
    {
        var programs = rows.Where(r => r.CanNever && r.Never != never).Select(r => r.Group!).DistinctBy(g => g.GroupKey).ToList();
        if (programs.Count == 0) { RefreshRows(); return; }
        if (never)
        {
            if (!ConfirmGuard(programs)) { RefreshRows(); return; }
            // Startup Guard and Allowed can't both be on.
            foreach (var r in _rows.Where(r => r.Group is { } g && programs.Any(p => p.GroupKey == g.GroupKey) && r.Allowed)) KeepListTools.Keep(r.Candidate, false);
            Problems(StartupGuard.Block(programs, BlockWay.Both, remove: false, closeIfRunning: false).Where(o => !o.Done).Select(o => o.Text).ToList());
        }
        else
        {
            if (!Dialogs.Confirm($"Let {(programs.Count == 1 ? programs[0].Name : $"{programs.Count} programs")} start with Windows again?\n\n" +
                                 $"Startup Guard stops watching {(programs.Count == 1 ? "it" : "them")} and the entries turned off are turned back on. " +
                                 "Removed entries can be put back from History.", "Turn Off Startup Guard")) { RefreshRows(); return; }
            Problems(StartupGuard.Unblock(programs));
        }
        await FillAsync();
    }

    /// <summary>Startup Guard's question (Ted, 2026-12-19): names each program and the places that will change.</summary>
    public static bool ConfirmGuard(IReadOnlyList<StartupProgram> programs)
    {
        var names = string.Join("\n", programs.Take(15).Select(p => $"• {p.Name}: {p.Now.Count()} place{(p.Now.Count() == 1 ? "" : "s")} now")) +
                    (programs.Count > 15 ? $"\n… and {programs.Count - 15} more" : "");
        var one = programs.Count == 1;
        string they = one ? "it" : "they", them = one ? "it" : "them";
        // Run Once and policy entries have no switch, so they're removed (backed up) even though nothing else is.
        var noSwitch = programs.SelectMany(p => p.Now).Count(p => p.Handle is StartupItem { CanTurnOff: false });
        var what = noSwitch > 0 ? $" {noSwitch} Run Once or policy entr{(noSwitch == 1 ? "y has" : "ies have")} no off switch, so {(noSwitch == 1 ? "it's" : "they're")} removed (backed up first)."
            : " Nothing is deleted.";
        var text = $"{StartupProgram.GuardQuestion(programs, "Windows")}\n\n{names}\n\nEvery place {they} start{(one ? "s" : "")} from is turned off now, " +
                   $"and Startup Guard turns {them} off again each time you sign in if {they} come{(one ? "s" : "")} back.{what}\n\n" +
                   "Tip: if the program has its own \"Start with Windows\" setting, turning that off too is the gentlest fix. Untick Startup Guard to undo this.";
        return Dialogs.Confirm(text, "Turn On Startup Guard");
    }

    public static void Problems(List<string> problems)
    {
        if (problems.Count == 0) return;
        if (!Elevation.IsAdministrator && problems.Any(p => p.Contains("administrator", StringComparison.OrdinalIgnoreCase)))
            Elevation.OfferRestart("Services and startup entries for everyone on the PC need administrator rights to change. Startup Guard will try again at each sign-in.");
        else Dialogs.Error(string.Join("\n", problems.Take(15)));
    }

    // ---- Buttons ----

    private async void TurnOff_Click(object sender, RoutedEventArgs e)
    {
        if (await KeepListTools.TurnOffNotKeptAsync(_rows.Where(r => !r.Gone).Select(r => r.Candidate).ToList(), this)) await FillAsync();
    }

    private void AllowAll_Click(object sender, RoutedEventArgs e)
    {
        var added = KeepListTools.Current.KeepAllOn(_rows.Where(r => !r.Gone && !r.Never).Select(r => r.Candidate), DateTime.Now);
        KeepListTools.Save();
        ActivityLog.Write("Choose What Starts", $"Allow Everything That's On: {added} added.");
        RefreshRows();
    }

    // ---- Right-click (acts on every highlighted row) ----

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) => _highlighted = Grid.SelectedItems.OfType<KeepRow>().ToList();

    private async void AllowRows_Click(object sender, RoutedEventArgs e) => await SetAllowedAsync(_highlighted.ToList(), true);
    private async void NeverRows_Click(object sender, RoutedEventArgs e) => await SetNeverAsync(_highlighted.ToList(), true);

    private async void LetRows_Click(object sender, RoutedEventArgs e) => await SetNeverAsync(_highlighted.ToList(), false);

    private async void TurnOn_Click(object sender, RoutedEventArgs e) =>
        await SetRowsAsync(_highlighted.Where(r => !r.Gone && !r.Candidate.On).ToList(), true);

    private async void TurnOffRows_Click(object sender, RoutedEventArgs e) =>
        await SetRowsAsync(_highlighted.Where(r => !r.Gone && r.Candidate.On && !r.Candidate.IsWindows).ToList(), false);

    private async Task SetRowsAsync(List<KeepRow> rows, bool on)
    {
        if (rows.Count == 0) return;
        Problems(await KeepListTools.SetAsync(rows.Select(r => r.Candidate).ToList(), on, KeepList.WhyYou, keep: on));
        await FillAsync();
    }

    // ---- Advanced ----

    private void ReviewDays_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || ReviewDays.SelectedItem is not ComboBoxItem { Tag: int days }) return;
        KeepListTools.Current.ReviewDays = days;
        KeepListTools.Save();
    }

    private void New_Changed(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        Settings.Current.NotifyNewStartup = NewSwitch.IsChecked == true;
        Settings.Current.Save();
    }

    private void Tell_Changed(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        StartupGuard.Current.Tell = TellSwitch.IsChecked == true;
        StartupGuard.Save();
    }

    private void Advanced_Changed(object sender, RoutedEventArgs e) =>
        AdvancedCard.Visibility = AdvancedToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    private void Reports_Click(object sender, RoutedEventArgs e) => ToolReports.Open("Startup");

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
