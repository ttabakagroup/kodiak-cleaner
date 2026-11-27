using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Slides a panel open sideways when it appears (the Archives and Discs toolbar groups, Ted 2026-11-27): its width grows from
/// nothing with a slight spring and it fades in. Skipped when animations are off (Settings or Windows).
/// </summary>
public static class SlideOpen
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(SlideOpen),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is not FrameworkElement el) return;
            el.IsVisibleChanged -= Changed;
            if ((bool)e.NewValue) el.IsVisibleChanged += Changed;
        }));

    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);

    private static void Changed(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement el || e.NewValue is not true) return;
        if (!Motion.Instance.Enabled) { el.LayoutTransform = Transform.Identity; el.Opacity = 1; return; }
        var scale = new ScaleTransform(0, 1);
        el.LayoutTransform = scale;
        var grow = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut } };
        grow.Completed += (_, _) => el.LayoutTransform = Transform.Identity; // crisp text once it's open
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
    }
}
