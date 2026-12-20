using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Drive Info (Ted, 2026-11-27: "a drive-information button near Refresh that lists all the other details in a small popup, so you
/// know which drive you're selecting"). Sits beside a drive list; a click opens a small card under it with the drive letter(s) and
/// names, what it is, the disk number, make, model, serial number, connection and partition style (`DriveDetails.QuickLines`, read
/// in the background; queries only). More Details opens the full Drive Details window (health and logged errors); Copy copies it.
/// </summary>
public sealed class DriveInfoButton : Button
{
    public static readonly DependencyProperty DiskProperty = DependencyProperty.Register(nameof(Disk), typeof(WipeDisk), typeof(DriveInfoButton),
        new PropertyMetadata(null, (d, _) => ((DriveInfoButton)d).Sync()));

    /// <summary>The drive picked in the list beside it; the button is greyed out while none is.</summary>
    public WipeDisk? Disk { get => (WipeDisk?)GetValue(DiskProperty); set => SetValue(DiskProperty, value); }

    private readonly Popup _popup;
    private readonly StackPanel _lines = new();
    private readonly TextBlock _heading = new() { FontWeight = FontWeights.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap };
    private readonly Button _copy;
    private string _text = "";
    private int _reads;

    public DriveInfoButton()
    {
        SetResourceReference(StyleProperty, typeof(Button)); // the plain button look (a Style set on it in XAML wins)
        Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                Glyph("", 14, new Thickness(0, 0, 8, 0)),
                new TextBlock { Text = "Drive Info", VerticalAlignment = VerticalAlignment.Center },
            },
        };
        ToolTip = "Shows the picked drive's letter, name, disk number, make, model and serial number, so you know exactly which drive it is.";
        AutomationProperties.SetName(this, "Drive Info");

        _copy = new Button { Content = "Copy", IsEnabled = false, Margin = new Thickness(12, 0, 0, 0) };
        _copy.Click += (_, _) => { if (_text.Length > 0) ClipboardHelper.TryCopy(_text); };
        var more = new Button { Content = "More Details…", ToolTip = "Health, every partition and the disk errors Windows logged." };
        more.Click += (_, _) => { _popup!.IsOpen = false; if (Disk is { } disk) DriveDetailsWindow.Show(disk); };
        var close = new Button { Content = Glyph("", 12, new Thickness(0)), ToolTip = "Close", Padding = new Thickness(6), MinWidth = 0, MinHeight = 0 };
        AutomationProperties.SetName(close, "Close");
        close.Click += (_, _) => _popup!.IsOpen = false;

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(_heading);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), Children = { more, _copy } };
        var card = new Border { Padding = new Thickness(16, 14, 16, 14), Width = 440, Child = new StackPanel { Children = { head, _lines, buttons } } };
        card.SetResourceReference(StyleProperty, "Card");
        card.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { _popup!.IsOpen = false; Focus(); e.Handled = true; } };
        _popup = new Popup
        {
            Child = card, PlacementTarget = this, Placement = PlacementMode.Custom, StaysOpen = false,
            // Right edges lined up, under the button: the card opens toward the page, never off its right side.
            CustomPopupPlacementCallback = (popup, target, _) =>
                [new CustomPopupPlacement(new Point(target.Width - popup.Width, target.Height + 6), PopupPrimaryAxis.Horizontal),
                 new CustomPopupPlacement(new Point(target.Width - popup.Width, -popup.Height - 6), PopupPrimaryAxis.Horizontal)],
            AllowsTransparency = !GroupToolbar.WineCheck, PopupAnimation = Motion.Instance.Enabled ? PopupAnimation.Fade : PopupAnimation.None,
        };
        Click += async (_, _) => await OpenAsync();
        Loaded += (_, _) => Sync();
    }

    private static TextBlock Glyph(string glyph, double size, Thickness margin)
    {
        var t = new TextBlock { Text = glyph, FontSize = size, Margin = margin, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(StyleProperty, "Icon");
        return t;
    }

    private void Sync()
    {
        IsEnabled = Disk is not null;
        if (Disk is null) _popup.IsOpen = false;
    }

    private async Task OpenAsync()
    {
        if (Disk is not { } disk) return;
        var read = ++_reads;
        _heading.Text = disk.PickerTitle;
        _copy.IsEnabled = false;
        Show([new DriveDetailLine("", "Reading the drive's details…")]);
        _popup.IsOpen = true;
        DriveDetailsInfo info;
        try { info = await Task.Run(() => DriveDetails.ReadQuick(disk, Elevation.IsAdministrator)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException or System.Runtime.InteropServices.COMException)
        {
            info = new DriveDetailsInfo(disk); // what the list already knows
        }
        if (read != _reads) return; // opened again for another drive meanwhile
        var lines = DriveDetails.QuickLines(info);
        Show(lines);
        _text = disk.PickerTitle + "\r\n" + string.Join("\r\n", lines.Select(l => (l.Name.Length > 0 ? l.Name + ": " : "    ") + l.Value));
        _copy.IsEnabled = true;
    }

    /// <summary>Each name and value in two columns.</summary>
    private void Show(IReadOnlyList<DriveDetailLine> lines)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        foreach (var line in lines)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var row = grid.RowDefinitions.Count - 1;
            var name = new TextBlock { Text = line.Name, Margin = new Thickness(0, 0, 12, 6), TextWrapping = TextWrapping.Wrap };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            var value = new TextBlock { Text = line.Value, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(name, row);
            Grid.SetRow(value, row);
            Grid.SetColumn(value, 1);
            grid.Children.Add(name);
            grid.Children.Add(value);
        }
        _lines.Children.Clear();
        _lines.Children.Add(grid);
    }
}
