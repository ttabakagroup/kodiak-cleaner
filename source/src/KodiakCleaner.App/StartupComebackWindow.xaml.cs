using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.App.Views;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>One program in Keeps Coming Back, with every place it starts (or started) from.</summary>
public sealed class ComebackRow : ObservableObject
{
    public ComebackRow(StartupProgram p) => Program = p;
    public StartupProgram Program { get; }
    public string Name => Program.Name;
    public BlockedProgram? Block => StartupGuard.Current.Find(Program.GroupKey);
    public string Places => Program.PlacesText;
    public string CameBack => Program.CameBackText;
    public string Status => Block is { } b ? $"Kept Off, {b.WayText}" + (b.TimesStopped > 0 ? $" (Back {b.TimesStopped}x)" : "")
        : Program.StartsNow ? "Starts With Windows" : Program.Now.Any() ? "Turned Off" : "Not in Startup Now";

    /// <summary>Hover: every place, now and before.</summary>
    public string Details => string.Join("\n", Program.Places.Select(p =>
        $"{p.Location}: {p.Name} ({(p.Present ? p.On ? "starts now" : "turned off" : p.RemovedOn is { } r ? $"gone since {r:MMM d, yyyy}" : "gone")}" +
        (p.TimesReturned > 0 ? $", came back {p.TimesReturned}x" : "") + ")") +
        (Program.Program.Length > 0 ? $"\nProgram: {Program.Program}" : "") +
        (Block is { } b ? $"\nStopped {b.Blocked:MMM d, yyyy} ({b.WayText}). {b.StoppedText}." : ""));

    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }

    private System.Windows.Media.ImageSource? _icon;
    public System.Windows.Media.ImageSource? Icon { get => _icon; set { if (Set(ref _icon, value)) OnPropertyChanged(nameof(NoIcon)); } }
    public bool NoIcon => _icon is null;

    public void RefreshStatus() => OnPropertyChanged(nameof(Status));
}

/// <summary>
/// Keeps Coming Back (Ted, 2026-12-18), opened from the Startup page: programs grouped with all their startup places, now and in
/// Startup History, and Stop It Coming Back / Let It Start Again. See <see cref="StartupGuard"/>.
/// </summary>
public partial class StartupComebackWindow : Window
{
    private readonly ObservableCollection<ComebackRow> _rows = new();
    private readonly CheckTally<ComebackRow> _tally;
    private List<StartupProgram> _all = new();
    private List<ComebackRow> _highlighted = new();
    private bool _filling;

    private StartupComebackWindow()
    {
        InitializeComponent();
        _tally = new CheckTally<ComebackRow>(_rows, r => r.IsChecked, nameof(ComebackRow.IsChecked), Count);
        _filling = true;
        var b = StartupGuard.Current;
        foreach (var (way, text) in Ways) WayChoice.Items.Add(new ComboBoxItem { Content = text, Tag = way });
        WayChoice.SelectedItem = WayChoice.Items.Cast<ComboBoxItem>().First(i => (BlockWay)i.Tag == b.NextWay);
        RemoveSwitch.IsChecked = b.NextRemove;
        CloseSwitch.IsChecked = b.NextClose;
        TellSwitch.IsChecked = b.Tell;
        OnlySwitch.IsChecked = b.OnlyComingBack;
        _filling = false;
        Grid.ItemsSource = _rows;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += async (_, _) => await FillAsync();
    }

    public static readonly (BlockWay Way, string Text)[] Ways =
    {
        (BlockWay.Both, "Both Ways (Recommended)"),
        (BlockWay.TurnOff, "Keep It Turned Off"),
        (BlockWay.Guard, "Startup Guard Only"),
    };

    /// <summary>Opens Keeps Coming Back; returns after it closes, so the Startup page can refresh. <paramref name="tick"/> ticks those programs' rows.</summary>
    public static void Open(Window? owner, IEnumerable<string>? tickGroups = null)
    {
        var w = new StartupComebackWindow { Owner = owner ?? Application.Current.MainWindow, _tick = tickGroups?.ToList() };
        w.ShowDialog();
    }

    private List<string>? _tick;

    private async Task FillAsync()
    {
        Summary.Text = "Reading what starts with Windows, now and before…";
        Cursor = Cursors.Wait;
        try
        {
            _all = await StartupGuard.ReadProgramsAsync();
            ShowRows();
        }
        finally { Cursor = null; }
    }

    private void ShowRows()
    {
        var only = OnlySwitch.IsChecked == true;
        var ticked = _rows.Where(r => r.IsChecked).Select(r => r.Program.GroupKey).Concat(_tick ?? new()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _tick = null;
        _tally.Bulk(() =>
        {
            _rows.Clear();
            foreach (var p in _all.Where(p => !only || p.KeepsComingBack || StartupGuard.Current.Find(p.GroupKey) is not null || ticked.Contains(p.GroupKey)))
                _rows.Add(new ComebackRow(p) { IsChecked = ticked.Contains(p.GroupKey) });
        });
        FileIcons.LoadInto(_rows.ToList(), r => r.Program.Program, (r, icon) => r.Icon = icon);
        Count();
        GuardText();
    }

    private void Count()
    {
        var n = _tally.Checked;
        AllBox.IsChecked = _tally.State == true;
        StopText.Text = n > 0 ? $"Keep It Off at Startup ({n})" : "Keep It Off at Startup";
        StopButton.IsEnabled = n > 0;
        LetButton.IsEnabled = _rows.Any(r => r.IsChecked && r.Block is not null);
        var coming = _all.Count(p => p.KeepsComingBack);
        var stopped = StartupGuard.Current.Programs.Count;
        Summary.Text = $"{coming} came back or start{(coming == 1 ? "s" : "")} more than one way · {stopped} kept" +
                       (Elevation.IsAdministrator ? "" : ". Entries for everyone on the PC need administrator rights.");
    }

    private void GuardText()
    {
        var b = StartupGuard.Current;
        GuardStatus.Text = !b.NeedsGuard ? "Startup Guard is off: it turns on when you stop a program with it."
            : $"Startup Guard is on: it checks at every sign-in and again three minutes later. " +
              (b.GuardLastRan is { } ran ? $"Last ran {ran:MMM d, h:mm tt}: {b.GuardLastResult}" : "It hasn't run yet; it will at your next sign-in.");
    }

    private void All_Click(object sender, RoutedEventArgs e)
    {
        var on = AllBox.IsChecked == true;
        _tally.Bulk(() => { foreach (var r in _rows) r.IsChecked = on; });
    }

    private async void Stop_Click(object sender, RoutedEventArgs e) => await StopAsync(_rows.Where(r => r.IsChecked).ToList());
    private async void StopRows_Click(object sender, RoutedEventArgs e) => await StopAsync(_highlighted);
    private async void Let_Click(object sender, RoutedEventArgs e) => await LetAsync(_rows.Where(r => r.IsChecked).ToList());
    private async void LetRows_Click(object sender, RoutedEventArgs e) => await LetAsync(_highlighted);

    private async Task StopAsync(List<ComebackRow> rows)
    {
        if (rows.Count == 0) return;
        var b = StartupGuard.Current;
        if (!Confirm(rows.Select(r => r.Program).ToList(), b.NextWay, b.NextRemove, b.NextClose)) return;
        var outcomes = StartupGuard.Block(rows.Select(r => r.Program).ToList(), b.NextWay, b.NextRemove, b.NextClose);
        Problems(outcomes.Where(o => !o.Done).Select(o => o.Text).ToList());
        await FillAsync();
    }

    /// <summary>The question before Stop It Coming Back: names each program and the places that will change.</summary>
    public static bool Confirm(IReadOnlyList<StartupProgram> programs, BlockWay way, bool remove, bool close)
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
        var text = $"Keep {(programs.Count == 1 ? "this program" : $"these {programs.Count} programs")} from starting with Windows by {(programs.Count == 1 ? "itself" : "themselves")}?\n\n{names}\n\n{how}{what}{closing}\n\n" +
                               "Tip: if the program has its own \"Start with Windows\" setting, turning that off too is the gentlest fix. Let It Start Again undoes this.";
        // Removing deletes the entries (backed up), so it gets the danger style like every other removal.
        return remove ? Dialogs.Delete(text) : Dialogs.Confirm(text, "Keep It Off at Startup");
    }

    public static void Problems(List<string> problems)
    {
        if (problems.Count == 0) return;
        if (!Elevation.IsAdministrator && problems.Any(p => p.Contains("administrator", StringComparison.OrdinalIgnoreCase)))
            Elevation.OfferRestart("Some startup entries are for everyone on the PC and need administrator rights to change. Startup Guard will try again at each sign-in.");
        else Dialogs.Error(string.Join("\n", problems.Take(15)));
    }

    private async Task LetAsync(List<ComebackRow> rows)
    {
        rows = rows.Where(r => r.Block is not null).ToList();
        if (rows.Count == 0) return;
        if (!Dialogs.Confirm($"Let {(rows.Count == 1 ? rows[0].Name : $"{rows.Count} programs")} start with Windows again?\n\nStartup Guard stops watching " +
                             $"{(rows.Count == 1 ? "it" : "them")} and the entries turned off are turned back on. Removed entries can be put back from History.",
                "Let It Start Again")) return;
        Problems(StartupGuard.Unblock(rows.Select(r => r.Program).ToList()));
        await FillAsync();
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

    private void Only_Changed(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        StartupGuard.Current.OnlyComingBack = OnlySwitch.IsChecked == true;
        StartupGuard.Save();
        ShowRows();
    }

    private void Advanced_Changed(object sender, RoutedEventArgs e) =>
        AdvancedCard.Visibility = AdvancedToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) => _highlighted = Grid.SelectedItems.OfType<ComebackRow>().ToList();

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    private void Reports_Click(object sender, RoutedEventArgs e) => ToolReports.Open("Startup");

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
