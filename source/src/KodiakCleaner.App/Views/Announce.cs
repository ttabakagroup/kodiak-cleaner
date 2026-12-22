using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Status messages for screen readers (WCAG 2.1 4.1.3, audit Ted 2026-12-22). A result line such as "Found 1.2 GB" or a notice
/// shows up without taking focus, so Narrator and NVDA never heard it: WPF's AutomationProperties.LiveSetting alone raises nothing.
/// This raises a UI Automation notification from the line's window, which both read.
/// <c>Announce.Changes="True"</c> on a TextBlock speaks its new text politely once it has stayed the same for a moment (so a line
/// that counts up while a scan runs is read once, at the end of a burst), only while its window is open and the line is on screen.
/// <see cref="Say"/> speaks any text (the tray pop-up uses it). Each line replaces its own earlier message that hasn't been read yet.
/// </summary>
public static class Announce
{
    public static readonly DependencyProperty ChangesProperty = DependencyProperty.RegisterAttached(
        "Changes", typeof(bool), typeof(Announce), new PropertyMetadata(false, OnChanged));

    public static bool GetChanges(DependencyObject d) => (bool)d.GetValue(ChangesProperty);
    public static void SetChanges(DependencyObject d, bool value) => d.SetValue(ChangesProperty, value);

    /// <summary>How long a line must stay the same before it is read.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(1500);

    private static readonly DependencyProperty TimerProperty = DependencyProperty.RegisterAttached(
        "Timer", typeof(DispatcherTimer), typeof(Announce));

    private static readonly DependencyPropertyDescriptor TextChanged =
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock text) return;
        if (e.NewValue is true) TextChanged.AddValueChanged(text, Follow);
        else TextChanged.RemoveValueChanged(text, Follow);
    }

    private static void Follow(object? sender, EventArgs e)
    {
        if (sender is not TextBlock text) return;
        if (text.GetValue(TimerProperty) is not DispatcherTimer timer)
        {
            timer = new DispatcherTimer(DispatcherPriority.Background, text.Dispatcher) { Interval = Settle };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (text.IsVisible && !string.IsNullOrWhiteSpace(text.Text)) Say(text.Text, text);
            };
            text.SetValue(TimerProperty, timer);
        }
        timer.Stop();
        if (!string.IsNullOrWhiteSpace(text.Text)) timer.Start();
    }

    /// <summary>Speaks <paramref name="message"/> through the screen reader, if one is listening. <paramref name="from"/> picks the
    /// window it comes from (the main window when null); a later message from the same element replaces one not read yet.</summary>
    public static void Say(string message, FrameworkElement? from = null)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        try
        {
            var window = (from is null ? null : Window.GetWindow(from)) ?? Application.Current?.MainWindow;
            if (window is null || !window.IsVisible) return;
            var peer = UIElementAutomationPeer.FromElement(window) ?? UIElementAutomationPeer.CreatePeerForElement(window);
            peer?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, message,
                "KodiakCleaner." + (from?.Name is { Length: > 0 } name ? name : from?.GetHashCode().ToString() ?? "Notice"));
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
    }
}
