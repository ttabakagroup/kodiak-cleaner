using System.Windows;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Cleaning;

namespace KodiakCleaner.App;

/// <summary>One Cleaner item in the Clean Everything window.</summary>
public sealed class DeepCleaningChoice : ObservableObject
{
    public DeepCleaningChoice(CleanTarget target, bool isChecked, Action changed)
    {
        Target = target;
        _isChecked = isChecked;
        _changed = changed;
        var leftOut = DeepCleaning.LeftOutReason(target.Id);
        Note = leftOut is not null ? "Not recommended: " + DeepCleaning.ShortReason(leftOut)
            : target.Warning.Length > 0 ? "Caution: " + target.Warning
            : "";
    }

    private readonly Action _changed;
    public CleanTarget Target { get; }
    public string Name => Target.Name;
    public string Group => Target.Group;
    public string Description => Target.Description;
    public string Note { get; }
    public bool HasNote => Note.Length > 0;
    public bool HasCaution => Target.Warning.Length > 0;
    private bool _isChecked;
    public bool IsChecked { get => _isChecked; set { if (Set(ref _isChecked, value)) _changed(); } }

    /// <summary>Sets the tick without telling the window, for bulk changes (the window counts once afterwards).</summary>
    internal void SetQuietly(bool value) { if (_isChecked == value) return; _isChecked = value; OnPropertyChanged(nameof(IsChecked)); }
}

/// <summary>
/// Clean Everything's own ticks (Ted, 0.9.23): every Cleaner item on this PC, ticked as last saved (the recommended list,
/// <see cref="DeepCleaning.Ids"/>, until then). Start and Save keep the ticks in [Deep Cleaning] Items, which /deepcleaning
/// uses too; /deepcleaning /all always uses the recommended list. This window only chooses; the Cleaner page asks before cleaning.
/// </summary>
public partial class DeepCleaningWindow : Window
{
    private readonly List<DeepCleaningChoice> _choices;
    private int _ticked;

    private DeepCleaningWindow(IEnumerable<CleanTarget> catalog)
    {
        InitializeComponent();
        Subheading.Text = "Tick what Clean Everything cleans. Everything that's safe to clean is ticked to start with; items marked Not Recommended " +
                          "cost you something you'd want to keep, such as sign-ins or saved passwords. Your ticks are saved, and " +
                          "KodiakCleaner.exe /deepcleaning cleans the same ones (/deepcleaning /all cleans everything).";
        var chosen = DeepCleaning.Chosen(Settings.Current.DeepCleaningItems);
        _choices = catalog.Where(t => !DeepCleaning.IsDownloads(t.Id)).Concat(RegistryItems)
            .Select(t => new DeepCleaningChoice(t, chosen.Contains(t.Id), Recount)).ToList();
        List.ItemsSource = _choices;
        Recount();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    /// <summary>What the person chose, or null for Cancel. <paramref name="start"/> is false when they only saved the ticks.</summary>
    public static (HashSet<string> Ids, bool Start)? Ask(IEnumerable<CleanTarget> catalog)
    {
        var w = new DeepCleaningWindow(catalog) { Owner = Application.Current.MainWindow };
        if (w.ShowDialog() != true) return null;
        return (w._choices.Where(c => c.IsChecked).Select(c => c.Target.Id).ToHashSet(), w._start);
    }

    private bool _start;

    /// <summary>Each registry check as a row (Ted, 0.9.23), so they're ticked or not like the items.</summary>
    private static IEnumerable<CleanTarget> RegistryItems => KodiakCleaner.Core.RegistryTools.RegistryScanner.Categories.Select(c => new CleanTarget
    {
        Id = DeepCleaning.RegistryIdFor(c), Group = "Registry", Name = c,
        Description = "After cleaning, this registry check runs and fixes what it finds. Each fix is backed up to a .reg file first.",
    });

    private void Recount()
    {
        _ticked = _choices.Count(c => c.IsChecked);
        Count.Text = $"{_ticked:N0} of {_choices.Count:N0} ticked";
        StartButton.IsEnabled = _ticked > 0;
    }

    private void Bulk(Func<DeepCleaningChoice, bool> tick)
    {
        foreach (var c in _choices) c.SetQuietly(tick(c));
        Recount();
    }

    private void Recommended_Click(object sender, RoutedEventArgs e)
    {
        var recommended = DeepCleaning.Ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        Bulk(c => recommended.Contains(c.Target.Id));
    }

    // Select All skips caution items (the Cleaner's rule) but keeps any already ticked.
    private void SelectAll_Click(object sender, RoutedEventArgs e) => Bulk(c => c.IsChecked || !c.HasCaution);
    private void Clear_Click(object sender, RoutedEventArgs e) => Bulk(_ => false);
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Save_Click(object sender, RoutedEventArgs e) => Close(start: false);
    private void Start_Click(object sender, RoutedEventArgs e) => Close(start: true);

    private void Close(bool start)
    {
        // Items this PC doesn't have (a browser that isn't installed) keep their saved tick, so the list follows the person.
        var shown = _choices.Select(c => c.Target.Id).ToHashSet();
        var keep = DeepCleaning.Chosen(Settings.Current.DeepCleaningItems).Where(id => !shown.Contains(id));
        Settings.Current.DeepCleaningItems = keep.Concat(_choices.Where(c => c.IsChecked).Select(c => c.Target.Id)).Distinct().ToList();
        Settings.Current.Save();
        KodiakCleaner.Core.Util.ActivityLog.Write("Cleaner", $"Clean Everything items saved: {_ticked} ticked.");
        _start = start;
        DialogResult = true;
    }
}
