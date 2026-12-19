using System.Windows;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Startup;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>One turned-off item in the review; ticked means it should start with Windows.</summary>
public sealed class ReviewRow : ObservableObject
{
    public ReviewRow(TurnedOffRecord r) => Record = r;
    public TurnedOffRecord Record { get; }
    public string Name => Record.Name;
    public string What => KeepList.KindText(Record.Kind) + " · " + KeepList.Describe(Record);
    public string Why => Record.CameBack
        ? "It turned itself back on, most likely when the program started or updated. Tick it to keep it on, or leave it unticked to turn it off again."
        : Record.Program.Length > 0 ? "Runs " + Record.Program : "";
    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }
}

/// <summary>
/// The review (Ted, 2026-12-06): items the Keep List turned off a while ago, or that turned themselves back on, with a tick to turn
/// each back on. Pops up from <see cref="KeepListWatch"/> after the Keep List's review days, or opens from the Keep List with everything turned off.
/// </summary>
public partial class KeepReviewWindow : Window
{
    private static KeepReviewWindow? _open;
    private readonly List<ReviewRow> _rows;
    private readonly bool _everything;

    private KeepReviewWindow(IReadOnlyList<TurnedOffRecord> records, bool everything)
    {
        InitializeComponent();
        _everything = everything;
        _rows = records.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).Select(r => new ReviewRow(r)).ToList();
        List.ItemsSource = _rows;
        var days = KeepListTools.Current.ReviewDays;
        Heading.Text = everything ? "Turned Off in Choose What Starts" : _rows.Count == 1 ? "An Item to Review" : $"{_rows.Count} Items to Review";
        Intro.Text = everything
            ? "Everything turned off in Choose What Starts, with when and why. Programs change over time and some may need to start with Windows again."
            : KeepList.ReviewIntro(days, _rows.Count);
        if (everything) { LaterButton.Content = "Close"; KeepListButton.Visibility = Visibility.Collapsed; }
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>Opens the review. From the Keep List (<paramref name="owner"/> set) it waits until closed.</summary>
    public static void Show(Window? owner, IReadOnlyList<TurnedOffRecord> records, bool everything = false)
    {
        _open?.Close();
        var w = new KeepReviewWindow(records, everything);
        if (owner is not null)
        {
            w.Owner = owner;
            w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.ShowDialog();
            return;
        }
        _open = w;
        w.Closed += (_, _) => _open = null;
        w.Topmost = true;
        w.Show();
        w.Activate();
    }

    private void Later_Click(object sender, RoutedEventArgs e)
    {
        if (!_everything)
        {
            KeepListTools.Current.AskAfter = DateTime.Now + TimeSpan.FromDays(1);
            KeepListTools.Save();
        }
        Close();
    }

    private async void Done_Click(object sender, RoutedEventArgs e)
    {
        IsEnabled = false;
        try
        {
            var all = await KeepListTools.ReadAsync();
            var byId = all.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
            var problems = new List<string>();
            var on = new List<KeepCandidate>();
            var offAgain = new List<KeepCandidate>();
            foreach (var row in _rows)
            {
                byId.TryGetValue(row.Record.Id, out var c);
                if (row.IsChecked)
                {
                    if (c is null) { problems.Add($"{row.Name}: it isn't there any more (the program may have been removed)."); continue; }
                    if (c.On) KeepListTools.Keep(c, true);
                    else on.Add(c);
                }
                else if (row.Record.CameBack && c is { On: true })
                    offAgain.Add(c);
            }
            if (on.Count > 0) problems.AddRange(await KeepListTools.SetAsync(on, true, "", keep: true));
            if (offAgain.Count > 0) problems.AddRange(await KeepListTools.SetAsync(offAgain, false, "Turned itself back on; turned off again at the review"));
            KeepListTools.Current.MarkReviewed(_rows.Select(r => r.Record), DateTime.Now);
            KeepListTools.Save();
            ActivityLog.Write("Choose What Starts", $"Review: {on.Count} turned back on, {offAgain.Count} turned off again, {_rows.Count} reviewed.");
            if (problems.Count > 0)
            {
                if (!Elevation.IsAdministrator && problems.Any(p => p.Contains("administrator", StringComparison.OrdinalIgnoreCase)))
                    Elevation.OfferRestart("Services and startup entries for all users need administrator rights to change.");
                else Dialogs.Error(string.Join("\n", problems.Take(15)));
            }
            Close();
        }
        finally { IsEnabled = true; }
    }

    private void KeepList_Click(object sender, RoutedEventArgs e)
    {
        Close();
        KeepListWindow.Show(null);
    }
}
