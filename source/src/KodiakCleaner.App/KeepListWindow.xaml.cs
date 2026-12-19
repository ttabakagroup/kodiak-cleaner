using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.App.Views;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>One row of Choose What Starts: something that starts (or started) with Windows, with its Allowed and Never Start ticks.</summary>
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

    public bool Allowed => !Gone && KeepListTools.Current.IsKept(Candidate);
    public bool CanAllow => !Candidate.IsWindows && !Gone;
    public string AllowedName => "Allowed: " + Name;

    public bool Never => Block is not null;
    /// <summary>Never Start works on programs (startup entries and tasks); services can only be turned off.</summary>
    public bool CanNever => Group is not null && !Candidate.IsWindows;
    public string NeverName => "Never Start: " + Name;
    public string NeverTip => CanNever ? "Never Start: turned off everywhere it starts from, and kept off if it puts itself back."
        : Candidate.IsWindows ? "Part of Windows: always starts." : "Services can be turned off, but Startup Guard only watches programs.";

    public string Status => Candidate.IsWindows ? "Part of Windows"
        : Block is { } b ? "Never Starts" + (b.Way == BlockWay.TurnOff ? "" : ", Startup Guard On") + (b.TimesStopped > 0 ? $" (Back {b.TimesStopped}x)" : "")
        : Gone ? "Not in Startup Now"
        : Candidate.On ? "Starts With Windows" : "Turned Off";

    public string CameBack => Group?.CameBackText ?? "";
    public string LastChange => Gone ? "" : KeepListTools.Current.Latest(Candidate.Id) is { } r ? KeepList.Describe(r) : "";

    /// <summary>Hover: every place the program starts from, now and before.</summary>
    public string Details => Group is not { } g ? Candidate.Program : string.Join("\n", g.Places.Select(p =>
        $"{p.Location}: {p.Name} ({(p.Present ? p.On ? "starts now" : "turned off" : p.RemovedOn is { } r ? $"gone since {r:MMM d, yyyy}" : "gone")}" +
        (p.TimesReturned > 0 ? $", came back {p.TimesReturned}x" : "") + ")") +
        (g.Program.Length > 0 ? $"\nProgram: {g.Program}" : "") +
        (Block is { } b ? $"\nSet to never start {b.Blocked:MMM d, yyyy} ({b.WayText}). {b.StoppedText}." : ""));

    public void Refresh()
    {
        OnPropertyChanged(nameof(Allowed));
        OnPropertyChanged(nameof(Never));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(LastChange));
        OnPropertyChanged(nameof(Details));
    }
}

/// <summary>
/// Choose What Starts (Ted, 2026-12-19: one window for the Keep List and Keep Programs Off, with a check mark that keeps something
/// from starting). Opened from Startup, Scheduled Tasks and Services. Allowed = the Keep List (<see cref="KeepListTools"/>);
/// Never Start = <see cref="StartupGuard"/> (both ways by default); Turn Off the Rest turns off what has neither tick.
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
        var b = StartupGuard.Current;
        foreach (var (way, text) in Ways) WayChoice.Items.Add(new ComboBoxItem { Content = text, Tag = way });
        WayChoice.SelectedItem = WayChoice.Items.Cast<ComboBoxItem>().First(i => (BlockWay)i.Tag == b.NextWay);
        RemoveSwitch.IsChecked = b.NextRemove;
        CloseSwitch.IsChecked = b.NextClose;
        TellSwitch.IsChecked = b.Tell;
        GoneSwitch.IsChecked = !b.OnlyComingBack;
        _filling = false;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += async (_, _) => await FillAsync();
    }

    public static readonly (BlockWay Way, string Text)[] Ways =
    {
        (BlockWay.Both, "Both Ways (Recommended)"),
        (BlockWay.TurnOff, "Keep It Turned Off"),
        (BlockWay.Guard, "Startup Guard Only"),
    };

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
        // Programs only in Startup History: the ones set to never start always show (so they can be let go); the rest with the switch.
        var showGone = GoneSwitch.IsChecked == true;
        foreach (var g in _groups.Where(g => !g.Now.Any() && (showGone || StartupGuard.Current.Find(g.GroupKey) is not null)))
            rows.Add(new KeepRow(new KeepCandidate(KeepKind.Startup, "gone:" + g.GroupKey, g.Name, g.Program, false, false), g));
        _rows = rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Grid.ItemsSource = _rows;
        Count();
        GuardText();
    }

    private void Count()
    {
        var list = KeepListTools.Current;
        var real = _rows.Where(r => !r.Gone).Select(r => r.Candidate).ToList();
        var rest = list.ToTurnOff(real).Count;
        var allowed = real.Count(c => !c.IsWindows && list.IsKept(c));
        var never = StartupGuard.Current.Programs.Count;
        TurnOffText.Text = rest > 0 ? $"Turn Off the Rest ({rest})" : "Turn Off the Rest";
        TurnOffButton.IsEnabled = rest > 0;
        Summary.Text = !list.IsSetUp && never == 0
            ? "Nothing is chosen yet. Click Allow Everything That's On if you're happy with what starts now, then tick Never Start for anything you don't want."
            : $"{allowed} allowed · {never} never start · {rest} not chosen and still on" +
              (Elevation.IsAdministrator ? "" : ". Services and startup entries for everyone on the PC need administrator rights to change.");
    }

    private void GuardText()
    {
        var b = StartupGuard.Current;
        GuardStatus.Text = !b.NeedsGuard ? "Startup Guard is off: it turns on when something is set to Never Start."
            : "Startup Guard is on: it checks at every sign-in and again three minutes later. " +
              (b.GuardLastRan is { } ran ? $"Last ran {ran:MMM d, h:mm tt}: {b.GuardLastResult}" : "It hasn't run yet; it will at your next sign-in.");
    }

    private void RefreshRows()
    {
        foreach (var r in _rows) r.Refresh();
        Count();
        GuardText();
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
    /// Allowed on: it may start with Windows, so Never Start comes off and, if it was turned off, it is turned back on. Allowed off: it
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

    /// <summary>Never Start on: asks, then stops each program everywhere it starts from (as Advanced says). Off: lets it start again.</summary>
    private async Task SetNeverAsync(List<KeepRow> rows, bool never)
    {
        var programs = rows.Where(r => r.CanNever && r.Never != never).Select(r => r.Group!).DistinctBy(g => g.GroupKey).ToList();
        if (programs.Count == 0) { RefreshRows(); return; }
        var b = StartupGuard.Current;
        if (never)
        {
            if (!ConfirmNever(programs, b.NextWay, b.NextRemove, b.NextClose)) { RefreshRows(); return; }
            // Never Start and Allowed can't both be on.
            foreach (var r in _rows.Where(r => r.Group is { } g && programs.Any(p => p.GroupKey == g.GroupKey) && r.Allowed)) KeepListTools.Keep(r.Candidate, false);
            Problems(StartupGuard.Block(programs, b.NextWay, b.NextRemove, b.NextClose).Where(o => !o.Done).Select(o => o.Text).ToList());
        }
        else
        {
            if (!Dialogs.Confirm($"Let {(programs.Count == 1 ? programs[0].Name : $"{programs.Count} programs")} start with Windows again?\n\n" +
                                 $"Startup Guard stops watching {(programs.Count == 1 ? "it" : "them")} and the entries turned off are turned back on. " +
                                 "Removed entries can be put back from History.", "Let It Start Again")) { RefreshRows(); return; }
            Problems(StartupGuard.Unblock(programs));
        }
        await FillAsync();
    }

    /// <summary>The question before Never Start: names each program and the places that will change.</summary>
    public static bool ConfirmNever(IReadOnlyList<StartupProgram> programs, BlockWay way, bool remove, bool close)
    {
        var names = string.Join("\n", programs.Take(15).Select(p => $"• {p.Name}: {p.Now.Count()} place{(p.Now.Count() == 1 ? "" : "s")} now")) +
                    (programs.Count > 15 ? $"\n… and {programs.Count - 15} more" : "");
        var one = programs.Count == 1;
        string they = one ? "it" : "they", them = one ? "it" : "them", themselves = one ? "itself" : "themselves";
        var how = way switch
        {
            BlockWay.TurnOff => $"Every place {they} start{(one ? "s" : "")} from is turned off with Windows' own switch. Startup Guard won't watch {them}.",
            BlockWay.Guard => $"Every place {they} start{(one ? "s" : "")} from is turned off now, and Startup Guard turns {them} off again at every sign-in if {they} put{(one ? "s" : "")} {themselves} back.",
            _ => $"Every place {they} start{(one ? "s" : "")} from is turned off now with Windows' own switch, and Startup Guard turns {them} off again at every sign-in if {they} put{(one ? "s" : "")} {themselves} back.",
        };
        // Run Once and policy entries have no switch, so they're removed even when nothing else is.
        var noSwitch = programs.SelectMany(p => p.Now).Count(p => p.Handle is StartupItem { CanTurnOff: false });
        var what = remove ? $" {(one ? "Its" : "Their")} entries are removed instead (each backed up first, so you can put {(one ? "it" : "them")} back from History)."
            : noSwitch > 0 ? $" {noSwitch} Run Once or policy entr{(noSwitch == 1 ? "y has" : "ies have")} no off switch, so {(noSwitch == 1 ? "it's" : "they're")} removed (backed up first). Nothing else is deleted."
            : " Nothing is deleted.";
        var closing = close ? $" If {they} start{(one ? "s" : "")} anyway, Startup Guard closes {them}." : "";
        var text = $"Never let {(one ? "this program" : $"these {programs.Count} programs")} start with Windows?\n\n{names}\n\n{how}{what}{closing}\n\n" +
                   "Tip: if the program has its own \"Start with Windows\" setting, turning that off too is the gentlest fix. Untick Never Start to undo this.";
        // Removing deletes the entries (backed up), so it gets the danger style like every other removal.
        return remove ? Dialogs.Delete(text) : Dialogs.Confirm(text, "Never Start");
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

    private async void ClearRows_Click(object sender, RoutedEventArgs e)
    {
        var rows = _highlighted.ToList();
        foreach (var r in rows.Where(r => r.Allowed)) KeepListTools.Keep(r.Candidate, false);
        if (rows.Any(r => r.Never)) await SetNeverAsync(rows, false);
        else RefreshRows();
    }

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

    private async void Review_Click(object sender, RoutedEventArgs e)
    {
        KeepReviewWindow.Show(this, KeepListTools.Current.StillOff().Concat(KeepListTools.Current.ToReview(DateTime.Now)).Distinct().ToList(), everything: true);
        await FillAsync();
    }

    // ---- Advanced ----

    private void ReviewDays_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || ReviewDays.SelectedItem is not ComboBoxItem { Tag: int days }) return;
        KeepListTools.Current.ReviewDays = days;
        KeepListTools.Save();
    }

    private void Choice_Changed(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        var b = StartupGuard.Current;
        if (WayChoice.SelectedItem is ComboBoxItem { Tag: BlockWay way }) b.NextWay = way;
        b.NextRemove = RemoveSwitch.IsChecked == true;
        b.NextClose = CloseSwitch.IsChecked == true;
        StartupGuard.Save();
    }

    private void Tell_Changed(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        StartupGuard.Current.Tell = TellSwitch.IsChecked == true;
        StartupGuard.Save();
    }

    private void Gone_Changed(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        StartupGuard.Current.OnlyComingBack = GoneSwitch.IsChecked != true;
        StartupGuard.Save();
        ShowRows();
    }

    private void Advanced_Changed(object sender, RoutedEventArgs e) =>
        AdvancedCard.Visibility = AdvancedToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    private void Reports_Click(object sender, RoutedEventArgs e) => ToolReports.Open("Startup");

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
