using System.Windows;
using System.Windows.Controls;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Everything That Starts (audit 2026-12-24): Startup, Services and Scheduled Tasks are three ways a program starts on its
/// own, so each of the three pages carries the same switcher at the top, and one click moves between them. The pages and
/// their keys stay as they were (sidebar, Favorites, the command line).
/// </summary>
public sealed class StartsSwitcher : ContentControl
{
    public static readonly (string Key, string Title)[] Pages =
        [("startup", "Startup"), ("services", "Services"), ("tasks", "Scheduled Tasks")];

    public static readonly DependencyProperty CurrentProperty = DependencyProperty.Register(
        nameof(Current), typeof(string), typeof(StartsSwitcher), new PropertyMetadata("", (d, _) => ((StartsSwitcher)d).Build()));

    /// <summary>The page this switcher sits on ("startup", "services" or "tasks").</summary>
    public string Current
    {
        get => (string)GetValue(CurrentProperty);
        set => SetValue(CurrentProperty, value);
    }

    public StartsSwitcher()
    {
        Focusable = false;
        HorizontalAlignment = HorizontalAlignment.Left;
        Margin = new Thickness(0, 12, 0, 0);
        Build();
        // Coming back to the page puts the tick on this page again (the click that left ticked another one).
        IsVisibleChanged += (_, e) => { if ((bool)e.NewValue) Build(); };
    }

    private void Build()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (key, title) in Pages)
        {
            var button = new RadioButton
            {
                GroupName = "Starts" + GetHashCode(),
                Content = title,
                IsChecked = key == Current,
                ToolTip = key == Current ? null : $"Open {title}",
            };
            button.SetResourceReference(StyleProperty, "Segment");
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            var target = key;
            button.Checked += (_, _) =>
            {
                if (target != Current) ((App)Application.Current).ShowPage(target);
            };
            row.Children.Add(button);
        }
        var host = new Border { Child = row };
        host.SetResourceReference(StyleProperty, "SegmentHost");
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var caption = new TextBlock { Text = "Everything That Starts:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        caption.SetResourceReference(StyleProperty, "Caption");
        line.Children.Add(caption);
        line.Children.Add(host);
        Content = line;
    }
}
