using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace KodiakCleaner.App.Views;

/// <summary>
/// A page's own progress bar that fills with the percentage of the task the page is running (Ted, 2026-12-24: "animating the
/// progress bar, adding percentages, and filling it in", the Troubleshooter look on every tool). It follows the newest task its
/// page (DataContext, or <see cref="Owner"/>) started with <see cref="BackgroundTasks.Start"/>, the same one <see cref="TaskClock"/>
/// shows under it: the bar glides to each new percentage, and only slides back and forth while the task can't tell how far along
/// it is. With no task it stays empty and still (its Visibility binding, usually IsBusy with BoolToVisHidden, keeps its place).
/// Nothing animates with Animations off: the bar jumps to each value.
/// </summary>
public sealed class TaskProgressBar : ProgressBar
{
    public static readonly DependencyProperty OwnerProperty = DependencyProperty.Register(nameof(Owner), typeof(object), typeof(TaskProgressBar),
        new PropertyMetadata(null, (d, _) => ((TaskProgressBar)d).Follow()));

    /// <summary>The page view model whose task to show; the DataContext when not set.</summary>
    public object? Owner { get => GetValue(OwnerProperty); set => SetValue(OwnerProperty, value); }

    private RunningTask? _task;

    public TaskProgressBar()
    {
        Maximum = 100;
        IsIndeterminate = true;
        DataContextChanged += (_, _) => Follow();
        Loaded += (_, _) => { BackgroundTasks.Changed += Follow; Follow(); };
        Unloaded += (_, _) => { BackgroundTasks.Changed -= Follow; Watch(null); };
    }

    private void Follow()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(Follow); return; }
        var task = BackgroundTasks.For(Owner ?? DataContext);
        if (task == _task) return;
        Watch(task);
        Show(jump: true);
    }

    private void Watch(RunningTask? task)
    {
        if (_task is not null) _task.PropertyChanged -= TaskChanged;
        _task = task;
        if (task is not null) task.PropertyChanged += TaskChanged;
    }

    private void TaskChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RunningTask.Percent)) Dispatcher.BeginInvoke(() => Show(jump: false));
    }

    private void Show(bool jump)
    {
        var task = _task;
        // No task: indeterminate, as before, so a page that is busy without a task (a quick read) still moves.
        if (task is null || task.NoPercent)
        {
            BeginAnimation(ValueProperty, null);
            Value = 0;
            IsIndeterminate = true;
            return;
        }
        IsIndeterminate = false;
        var to = task.PercentValue;
        if (jump || !Motion.Instance.Enabled || to < Value)
        {
            BeginAnimation(ValueProperty, null);
            Value = to;
            return;
        }
        var glide = new DoubleAnimation(Value, to, MotionFx.Ms(320)) { EasingFunction = MotionFx.Glide };
        glide.Completed += (_, _) => { if (_task == task) { BeginAnimation(ValueProperty, null); Value = to; } };
        BeginAnimation(ValueProperty, glide, HandoffBehavior.SnapshotAndReplace);
    }
}
