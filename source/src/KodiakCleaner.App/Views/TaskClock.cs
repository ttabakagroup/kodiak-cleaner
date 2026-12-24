using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;

namespace KodiakCleaner.App.Views;

/// <summary>
/// The lines under a page's own progress bar. It follows the newest task the page (its DataContext, or <see cref="Owner"/>) is
/// running and hides itself when there is none:
///   what it's doing now ("Step 4 of 4: Checking the change journal on C:"), in the text color,
///   what that means, and how long it usually takes with this PC's own average (Ted, 2026-12-09),
///   "42% · 1:05 elapsed · about 3 min left" (Ted, 2026-10-23; the percentage, Ted 2026-12-24).
/// </summary>
public sealed class TaskClock : TextBlock
{
    public static readonly DependencyProperty OwnerProperty = DependencyProperty.Register(nameof(Owner), typeof(object), typeof(TaskClock),
        new PropertyMetadata(null, (d, _) => ((TaskClock)d).Follow()));

    /// <summary>The page view model whose task to show; the DataContext when not set.</summary>
    public object? Owner { get => GetValue(OwnerProperty); set => SetValue(OwnerProperty, value); }

    public TaskClock()
    {
        SetResourceReference(StyleProperty, "Caption");
        TextWrapping = TextWrapping.Wrap;
        Visibility = Visibility.Collapsed;
        DataContextChanged += (_, _) => Follow();
        Loaded += (_, _) => { BackgroundTasks.Changed += Follow; Follow(); };
        Unloaded += (_, _) => { BackgroundTasks.Changed -= Follow; Watch(null); };
    }

    private RunningTask? _task;

    private void Follow()
    {
        var task = BackgroundTasks.For(Owner ?? DataContext);
        if (task == _task) return;
        Watch(task);
        if (task is null)
        {
            Inlines.Clear();
            Visibility = Visibility.Collapsed;
            return;
        }
        Build();
        Visibility = Visibility.Visible;
    }

    private void Watch(RunningTask? task)
    {
        if (_task is not null)
        {
            _task.StepChanged -= Build;
            _task.PropertyChanged -= TaskChanged;
        }
        _task = task;
        if (task is not null)
        {
            task.StepChanged += Build;
            task.PropertyChanged += TaskChanged;
        }
    }

    private void TaskChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RunningTask.Title)) Build();
    }

    /// <summary>Rebuilds the lines when the step changes; the time line stays bound and ticks on its own.</summary>
    private void Build()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(Build); return; }
        Inlines.Clear();
        var task = _task;
        if (task is null) return;
        if (task.StepDiffers)
        {
            var now = new Run(task.StepNow) { FontWeight = FontWeights.SemiBold };
            now.SetResourceReference(TextElement.ForegroundProperty, "Text");
            Inlines.Add(now);
            Inlines.Add(new LineBreak());
        }
        if (task.HasStepExplain)
        {
            Inlines.Add(new Run(task.StepExplain));
            Inlines.Add(new LineBreak());
        }
        if (task.HasStepTimes)
        {
            Inlines.Add(new Run(task.StepTimesText));
            Inlines.Add(new LineBreak());
        }
        var time = new Run();
        time.SetBinding(Run.TextProperty, new Binding(nameof(RunningTask.ProgressText)) { Source = task, Mode = BindingMode.OneWay });
        Inlines.Add(time);
    }
}
