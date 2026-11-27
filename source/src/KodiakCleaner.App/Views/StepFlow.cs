using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KodiakCleaner.App.Views;

/// <summary>
/// The Simple 1-2-3 view's step tiles (Ted, 2026-11-27: every burn, flash and bootable-drive job is three big steps, each lighting up
/// and moving into the next). <c>State</c> is "done", "now" or "wait"; it sets the tile's Tag for the StepTile style and, when a tile
/// becomes the current step, springs it in. The fill of a connector between tiles grows across (<see cref="SlideOpen"/>). Skipped when
/// animations are off.
/// </summary>
public static class StepFlow
{
    public static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached("State", typeof(string), typeof(StepFlow),
        new PropertyMetadata(null, (d, e) =>
        {
            if (d is not FrameworkElement el) return;
            el.Tag = e.NewValue;
            if (e.NewValue is "now" && e.OldValue is not null && Motion.Instance.Enabled) Pop(el);
        }));

    public static string GetState(DependencyObject d) => (string)d.GetValue(StateProperty);
    public static void SetState(DependencyObject d, string value) => d.SetValue(StateProperty, value);

    private static void Pop(FrameworkElement el)
    {
        var scale = new ScaleTransform(0.94, 0.94);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = scale;
        var spring = new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut } };
        spring.Completed += (_, _) => el.RenderTransform = Transform.Identity;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, spring);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, spring);
    }
}
