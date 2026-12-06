using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.App.Views;
using KodiakCleaner.Core.Startup;

namespace KodiakCleaner.App;

/// <summary>One row of the Keep List: something that can start with Windows.</summary>
public sealed class KeepRow : ObservableObject
{
    public KeepRow(KeepCandidate c) => Candidate = c;
    public KeepCandidate Candidate { get; }
    public string Name => Candidate.Name;
    public string KindText => Candidate.KindText;
    public string KeepName => "Keep " + Name;
    public bool CanKeep => !Candidate.IsWindows;
    public string Status => Candidate.IsWindows ? "Part of Windows" : Candidate.On ? "Starts With Windows" : "Turned Off";
    public string LastChange => KeepListTools.Current.Latest(Candidate.Id) is { } r ? KeepList.Describe(r) : "";

    public void RefreshKeep() => OnPropertyChanged(nameof(Keep));

    public bool Keep
    {
        get => KeepListTools.Current.IsKept(Candidate);
        set
        {
            if (!CanKeep || value == Keep) return;
            KeepListTools.Keep(Candidate, value);
            OnPropertyChanged();
        }
    }
}

/// <summary>
/// The Keep List window (Ted, 2026-12-06), opened from Startup, Scheduled Tasks and Services: Keep switches, Keep Everything That's On,
/// Turn Off What's Not Kept, and the review of everything turned off. See <see cref="KeepListTools"/>.
/// </summary>
public partial class KeepListWindow : Window
{
    private List<KeepRow> _rows = new();
    private bool _filling;

    private KeepListWindow()
    {
        InitializeComponent();
        _filling = true;
        foreach (var d in KeepList.ReviewChoices)
            ReviewDays.Items.Add(new ComboBoxItem { Content = d == 0 ? "Never Ask" : $"{d} Days", Tag = d });
        ReviewDays.SelectedItem = ReviewDays.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == KeepListTools.Current.ReviewDays);
        _filling = false;
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
        Loaded += async (_, _) => await FillAsync();
    }

    /// <summary>Opens the Keep List; returns after it closes, so the page that opened it can refresh.</summary>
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
            var all = await KeepListTools.ReadAsync();
            _rows = all.Select(c => new KeepRow(c)).ToList();
            foreach (var r in _rows) r.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(KeepRow.Keep)) Count(); };
            Grid.ItemsSource = _rows;
            Count();
        }
        finally { Cursor = null; }
    }

    private void Count()
    {
        var list = KeepListTools.Current;
        var all = _rows.Select(r => r.Candidate).ToList();
        var off = list.ToTurnOff(all).Count;
        var kept = all.Count(c => !c.IsWindows && list.IsKept(c));
        TurnOffText.Text = off > 0 ? $"Turn Off What's Not Kept ({off})" : "Turn Off What's Not Kept";
        TurnOffButton.IsEnabled = off > 0;
        Summary.Text = !list.IsSetUp
            ? "Your Keep List is empty. Click Keep Everything That's On first if you're happy with what starts now, then untick what you don't need."
            : $"{kept} kept · {off} not kept and still on · {all.Count(c => !c.On)} turned off" +
              (Elevation.IsAdministrator ? "" : ". Services and startup entries for all users need administrator rights to change.");
    }

    private async void TurnOff_Click(object sender, RoutedEventArgs e)
    {
        if (await KeepListTools.TurnOffNotKeptAsync(_rows.Select(r => r.Candidate).ToList(), this)) await FillAsync();
    }

    private void KeepAll_Click(object sender, RoutedEventArgs e)
    {
        var added = KeepListTools.Current.KeepAllOn(_rows.Select(r => r.Candidate), DateTime.Now);
        KeepListTools.Save();
        KodiakCleaner.Core.Util.ActivityLog.Write("Keep List", $"Keep Everything That's On: {added} added.");
        foreach (var r in _rows) r.RefreshKeep();
        Count();
    }

    private List<KeepRow> _highlighted = new();
    private List<KeepRow> Highlighted() => _highlighted;

    /// <summary>Ctrl-click, Shift-click and drag highlight several rows; the right-click menu acts on all of them.</summary>
    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) => _highlighted = Grid.SelectedItems.OfType<KeepRow>().ToList();

    private async void TurnOn_Click(object sender, RoutedEventArgs e) => await SetRowsAsync(Highlighted().Where(r => !r.Candidate.On).ToList(), true);

    private async void TurnOffRows_Click(object sender, RoutedEventArgs e) =>
        await SetRowsAsync(Highlighted().Where(r => r.Candidate.On && !r.Candidate.IsWindows).ToList(), false);

    private async Task SetRowsAsync(List<KeepRow> rows, bool on)
    {
        if (rows.Count == 0) return;
        var problems = await KeepListTools.SetAsync(rows.Select(r => r.Candidate).ToList(), on, KeepList.WhyYou, keep: on);
        if (problems.Count > 0)
        {
            if (!Elevation.IsAdministrator && problems.Any(p => p.Contains("administrator", StringComparison.OrdinalIgnoreCase)))
                Elevation.OfferRestart("Services and startup entries for all users need administrator rights to change.");
            else Dialogs.Error(string.Join("\n", problems.Take(15)));
        }
        await FillAsync();
    }

    private void KeepRows_Click(object sender, RoutedEventArgs e) { foreach (var r in Highlighted()) r.Keep = true; }

    private void DontKeepRows_Click(object sender, RoutedEventArgs e) { foreach (var r in Highlighted()) r.Keep = false; }

    private async void Review_Click(object sender, RoutedEventArgs e)
    {
        KeepReviewWindow.Show(this, KeepListTools.Current.StillOff().Concat(KeepListTools.Current.ToReview(DateTime.Now)).Distinct().ToList(), everything: true);
        await FillAsync();
    }

    private void ReviewDays_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || ReviewDays.SelectedItem is not ComboBoxItem { Tag: int days }) return;
        KeepListTools.Current.ReviewDays = days;
        KeepListTools.Save();
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) => GridRightClick.SelectRowUnderMouse(e);

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
