using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Even spacing (Ted, 2026-12-20: "ensure design elements do not overlap and that sufficient space exists between items"):
/// <c>Gaps.HideWhenEmpty="True"</c> on a status line collapses it while it has no text, so an empty line never leaves a
/// blank gap between the items around it, and shows it again when it has something to say. The same rule as the Linux
/// edition's labels and the Mac edition's status texts.
/// </summary>
public static class Gaps
{
    public static readonly DependencyProperty HideWhenEmptyProperty = DependencyProperty.RegisterAttached(
        "HideWhenEmpty", typeof(bool), typeof(Gaps), new PropertyMetadata(false, OnChanged));

    public static bool GetHideWhenEmpty(DependencyObject d) => (bool)d.GetValue(HideWhenEmptyProperty);
    public static void SetHideWhenEmpty(DependencyObject d, bool value) => d.SetValue(HideWhenEmptyProperty, value);

    private static readonly DependencyPropertyDescriptor TextChanged =
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock text) return;
        if (e.NewValue is true)
        {
            TextChanged.AddValueChanged(text, Follow);
            Follow(text, System.EventArgs.Empty);
        }
        else TextChanged.RemoveValueChanged(text, Follow);
    }

    private static void Follow(object? sender, System.EventArgs e)
    {
        if (sender is TextBlock text)
            text.Visibility = string.IsNullOrEmpty(text.Text) ? Visibility.Collapsed : Visibility.Visible;
    }
}
