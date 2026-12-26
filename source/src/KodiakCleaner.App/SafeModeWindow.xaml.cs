using System.Windows;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App;

/// <summary>A paused setting in the Safe Mode window, with Keep It Off.</summary>
public sealed class PausedRow : ObservableObject
{
    private readonly PausedSetting _p;
    public PausedRow(PausedSetting p) => _p = p;
    public string Name => _p.Item.Name;
    public string KeepOffName => "Keep " + _p.Item.Name + " Off";
    public bool Likely => _p.ChangedRecently;
    public string Detail => $"{_p.Item.Where}. Yours: {SafeMode.ValueText(_p.RealValue)}. For now: {SafeMode.ValueText(_p.Item.SafeValue)}." +
                            (_p.ChangedRecently ? " Changed since Kodiak Cleaner last closed normally, so it may be the cause." : "");
    public bool KeepOff
    {
        get => _p.KeepOff;
        set { if (_p.KeepOff == value) return; _p.KeepOff = value; OnPropertyChanged(); Changed?.Invoke(); }
    }
    public event Action? Changed;
}

public partial class SafeModeWindow : Window
{
    private readonly List<PausedRow> _rows;

    private SafeModeWindow()
    {
        InitializeComponent();
        Subheading.Text = SafeModeBanner.Current.Text + " This is Kodiak Cleaner's own Safe Start; Windows isn't affected. " +
                          "Restart Normally turns every setting below back on, except the ones you tick Keep It Off.";
        _rows = SafeMode.StillPaused.Select(p => new PausedRow(p)).ToList();
        foreach (var r in _rows) r.Changed += UpdateKept;
        List.ItemsSource = _rows;
        UpdateKept();
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(this);
    }

    public static void Open() => new SafeModeWindow { Owner = Application.Current.MainWindow }.ShowDialog();

    private void UpdateKept()
    {
        int n = _rows.Count(r => r.KeepOff);
        KeptLine.Text = n == 0 ? "" : n == 1 ? "1 setting will stay off." : $"{n} settings will stay off.";
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void RestartNormally_Click(object sender, RoutedEventArgs e)
    {
        Close();
        SafeModeRun.RestartNormally();
    }
}
