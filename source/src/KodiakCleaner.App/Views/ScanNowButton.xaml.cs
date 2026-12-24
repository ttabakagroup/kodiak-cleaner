using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace KodiakCleaner.App.Views;

/// <summary>
/// The big glass Scan Now button with its filling progress ring (Ted, 2026-12-24), shared by every scan tool so they all look and
/// work like the Troubleshooter: press it to scan (opening a tool never scans), the ring fills and the label shows the percentage
/// while it runs, and the Time Guide line under it says how long is left.
/// The percentage is <see cref="Percent"/> when the page binds it (0 to 100); otherwise it follows the task the page started with
/// <see cref="BackgroundTasks.Start"/> (its DataContext is the owner), the same one <see cref="TaskClock"/> shows.
/// </summary>
public partial class ScanNowButton : UserControl
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(ScanNowButton));
    public static readonly DependencyProperty CommandParameterProperty = DependencyProperty.Register(nameof(CommandParameter), typeof(object), typeof(ScanNowButton));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(ScanNowButton),
        new PropertyMetadata("Scan Now", (d, _) => ((ScanNowButton)d).ShowLabel()));
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(nameof(Hint), typeof(string), typeof(ScanNowButton));
    public static readonly DependencyProperty BusyProperty = DependencyProperty.Register(nameof(Busy), typeof(bool), typeof(ScanNowButton),
        new PropertyMetadata(false, (d, _) => ((ScanNowButton)d).BusyChanged()));
    /// <summary>-1 (the default): follow the page's task.</summary>
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(nameof(Percent), typeof(int), typeof(ScanNowButton),
        new PropertyMetadata(-1, (d, _) => ((ScanNowButton)d).ShowPercent()));
    public static readonly DependencyProperty ShowClockProperty = DependencyProperty.Register(nameof(ShowClock), typeof(bool), typeof(ScanNowButton),
        new PropertyMetadata(true, (d, e) => ((ScanNowButton)d).Clock.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));

    public ICommand? Command { get => (ICommand?)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    public object? CommandParameter { get => GetValue(CommandParameterProperty); set => SetValue(CommandParameterProperty, value); }
    /// <summary>What the button says when it isn't running: Scan Now, Check Now, Search, Find Duplicates.</summary>
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    /// <summary>The tooltip: what pressing it does.</summary>
    public string? Hint { get => (string?)GetValue(HintProperty); set => SetValue(HintProperty, value); }
    public bool Busy { get => (bool)GetValue(BusyProperty); set => SetValue(BusyProperty, value); }
    public int Percent { get => (int)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    /// <summary>The Time Guide line under the button (off when the page shows its own).</summary>
    public bool ShowClock { get => (bool)GetValue(ShowClockProperty); set => SetValue(ShowClockProperty, value); }

    private RunningTask? _task;

    public ScanNowButton()
    {
        InitializeComponent();
        ShowLabel();
        DataContextChanged += (_, _) => Follow();
        Loaded += (_, _) => { BackgroundTasks.Changed += Follow; Follow(); };
        Unloaded += (_, _) => { BackgroundTasks.Changed -= Follow; Watch(null); };
    }

    private void Follow()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(Follow); return; }
        var task = BackgroundTasks.For(DataContext);
        if (task == _task) return;
        Watch(task);
        ShowPercent();
    }

    private void Watch(RunningTask? task)
    {
        if (_task is not null) _task.PropertyChanged -= TaskChanged;
        _task = task;
        if (task is not null) task.PropertyChanged += TaskChanged;
    }

    private void TaskChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RunningTask.Percent)) Dispatcher.BeginInvoke(ShowPercent);
    }

    private void BusyChanged()
    {
        // A new run starts the ring empty; the end fills it (the ring then fades out on its own).
        if (Busy) Ring.Percent = 0;
        else if (Percent < 0) Ring.Percent = 100;
        ShowPercent();
    }

    /// <summary>The percentage shown now, or null while the scan can't tell (or isn't running).</summary>
    internal int? Shown => !Busy ? null
        : Percent >= 0 ? Math.Clamp(Percent, 0, 100)
        : _task is { HasPercent: true } t ? (int)Math.Floor(t.PercentValue) : null;

    private void ShowPercent()
    {
        if (Shown is { } p) Ring.Percent = p;
        else if (Percent >= 0) Ring.Percent = Math.Clamp(Percent, 0, 100);
        ShowLabel();
    }

    private void ShowLabel()
    {
        if (Caption is null) return;
        Caption.Text = Shown is { } p ? $"{p}%" : Busy ? "Working…" : Label;
    }
}
