using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using KodiakCleaner.Core.Appearance;

namespace KodiakCleaner.App;

/// <summary>
/// The + after the accent swatches (Ted, 2026-12-20): pick any color with Hue, Strength and Brightness sliders or type its color code,
/// see how buttons, switches and links will look in the current scheme, then Add Color. One touch to open, one to add; the color code
/// box is there for people who already know the color they want.
/// </summary>
public static class AccentPickerWindow
{
    /// <summary>Returns the picked color as #RRGGBB, or null when the window was closed or cancelled.</summary>
    public static string? Pick(string? start)
    {
        var (h0, s0, l0) = CustomAccents.ToHsl(CustomAccents.Normalize(start) ?? CustomAccents.FromHsl(174, 84, 32));
        var hue = NewSlider(0, 360, h0, "Hue");
        var strength = NewSlider(0, 100, s0, "Strength");
        var brightness = NewSlider(5, 95, Math.Clamp(l0, 5, 95), "Brightness");
        var code = new TextBox { Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetName(code, "Color Code");

        var swatch = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), BorderThickness = new Thickness(1) };
        swatch.SetResourceReference(Border.BorderBrushProperty, "ControlBorder");
        var sampleButton = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 8, 16, 8), VerticalAlignment = VerticalAlignment.Center };
        var sampleLabel = new TextBlock { Text = "Button", FontWeight = FontWeights.SemiBold };
        sampleButton.Child = sampleLabel;
        var sampleSwitch = new Border { Width = 40, Height = 22, CornerRadius = new CornerRadius(11), VerticalAlignment = VerticalAlignment.Center };
        var knob = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 4, 0) };
        knob.SetResourceReference(Border.BackgroundProperty, "Surface");
        sampleSwitch.Child = knob;
        var sampleLink = new TextBlock { Text = "A Link", TextDecorations = TextDecorations.Underline, VerticalAlignment = VerticalAlignment.Center };
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "Muted");

        var preview = new StackPanel { Orientation = Orientation.Horizontal };
        preview.Children.Add(swatch);
        foreach (var part in new FrameworkElement[] { sampleButton, sampleSwitch, sampleLink })
        {
            part.Margin = new Thickness(16, 0, 0, 0);
            preview.Children.Add(part);
        }

        var add = new Button { Content = "Add Color", IsDefault = true, Style = (Style)Application.Current.FindResource("AccentButton"), Margin = new Thickness(0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var window = new Window
        {
            Title = "Add a Color",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current.MainWindow,
            ShowInTaskbar = false,
        };
        window.SetResourceReference(Window.BackgroundProperty, "WindowBg");
        window.SetResourceReference(Window.ForegroundProperty, "Text");
        window.SetResourceReference(Window.FontFamilyProperty, "FontBody");
        window.FontSize = 14;
        Typography.SetNumeralAlignment(window, FontNumeralAlignment.Tabular);

        string picked = "";
        bool updating = false;
        void Show(string hex, bool fromCode)
        {
            picked = hex;
            swatch.Background = AccentColors.BrushFromHex(hex);
            if (ThemeManager.SchemeColors is { } scheme)
            {
                var shades = AccentColors.ShadesOf(hex, scheme, ThemeManager.IsDark);
                sampleButton.Background = AccentColors.BrushFromHex(shades.Primary);
                sampleLabel.Foreground = AccentColors.BrushFromHex(shades.OnPrimary);
                sampleSwitch.Background = AccentColors.BrushFromHex(shades.Accent);
                sampleLink.Foreground = AccentColors.BrushFromHex(shades.AccentText);
                note.Text = CustomAccents.AdjustNote(hex, shades);
            }
            hue.Background = Gradient(Enumerable.Range(0, 7).Select(i => CustomAccents.FromHsl(i * 60, Math.Max(strength.Value, 40), 50)));
            strength.Background = Gradient(new[] { CustomAccents.FromHsl(hue.Value, 0, brightness.Value), CustomAccents.FromHsl(hue.Value, 100, brightness.Value) });
            brightness.Background = Gradient(new[] { CustomAccents.FromHsl(hue.Value, strength.Value, 5), CustomAccents.FromHsl(hue.Value, strength.Value, 50), CustomAccents.FromHsl(hue.Value, strength.Value, 95) });
            if (!fromCode)
            {
                updating = true;
                code.Text = hex;
                updating = false;
            }
        }
        void FromSliders(object? _, RoutedPropertyChangedEventArgs<double> __)
        {
            if (!updating) Show(CustomAccents.FromHsl(hue.Value, strength.Value, brightness.Value), fromCode: false);
        }
        hue.ValueChanged += FromSliders;
        strength.ValueChanged += FromSliders;
        brightness.ValueChanged += FromSliders;
        code.TextChanged += (_, _) =>
        {
            if (updating) return;
            var hex = CustomAccents.Normalize(code.Text);
            add.IsEnabled = hex is not null;
            if (hex is null) return;
            var (h, s, l) = CustomAccents.ToHsl(hex);
            updating = true;
            hue.Value = h;
            strength.Value = s;
            brightness.Value = Math.Clamp(l, 5, 95);
            updating = false;
            Show(hex, fromCode: true);
        };
        add.Click += (_, _) => window.DialogResult = true;

        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = "Pick any color for buttons, switches, links and highlights. It's added as a swatch of its own.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) });
        panel.Children.Add(preview);
        panel.Children.Add(note);
        foreach (var (label, slider) in new[] { ("Hue", hue), ("Strength", strength), ("Brightness", brightness) })
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 14, 0, 4) });
            panel.Children.Add(slider);
        }
        panel.Children.Add(new TextBlock { Text = "Color Code", Margin = new Thickness(0, 14, 0, 0) });
        panel.Children.Add(code);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(add);
        panel.Children.Add(buttons);
        window.Content = panel;
        window.SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(window);
        window.Loaded += (_, _) => hue.Focus();

        Show(CustomAccents.FromHsl(hue.Value, strength.Value, brightness.Value), fromCode: false);
        return window.ShowDialog() == true ? picked : null;
    }

    /// <summary>A slider whose track shows the colors it moves through (set in Show).</summary>
    private static Slider NewSlider(double min, double max, double value, string name)
    {
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            SmallChange = 1,
            LargeChange = 10,
            IsSnapToTickEnabled = false,
            Style = (Style)Application.Current.FindResource("ColorSlider"),
        };
        AutomationProperties.SetName(slider, name);
        return slider;
    }

    private static LinearGradientBrush Gradient(IEnumerable<string> hexes)
    {
        var list = hexes.ToList();
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        for (var i = 0; i < list.Count; i++)
            brush.GradientStops.Add(new GradientStop(AccentColors.BrushFromHex(list[i]).Color, list.Count == 1 ? 0 : (double)i / (list.Count - 1)));
        brush.Freeze();
        return brush;
    }
}
