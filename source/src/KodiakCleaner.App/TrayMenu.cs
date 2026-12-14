using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace KodiakCleaner.App;

/// <summary>
/// The right-click menus of the icons by the clock (Ted, 2026-12-06: "apply the same theme to the menu in the tray icon"), drawn
/// like the app's own right-click menus (<c>Themes/Controls.xaml</c>): the scheme's Surface, Text and Line colors, the RowHover
/// highlight with the scheme's corner radius, Fredoka at 14 with the Text Size setting and a Segoe Fluent icon at the left of each
/// item. Used by the Minimize/Close to System Tray icon, the CPU and Memory readout and the moving icon. Since the size review
/// (Ted, 2026-12-09) these are WPF menus, so Windows Forms no longer ships with Kodiak Cleaner.
/// The menu carries its own copy of the look (not the app's styles), because the moving icon's menu lives on a thread of its own.
/// The colors are read again each time a menu opens, so a scheme or accent change shows straight away.
/// </summary>
public static class TrayMenu
{
    /// <summary>
    /// A themed menu. <paramref name="theme"/> is asked for the colors each time the menu opens, on the thread the menu lives on;
    /// the icons on the window's thread pass <see cref="TrayMenuTheme.Current"/>, the moving icon (its own thread) a snapshot.
    /// </summary>
    public static ContextMenu Create(Func<TrayMenuTheme> theme)
    {
        var look = (ResourceDictionary)XamlReader.Parse(Look);
        var menu = new ContextMenu { Resources = look, Style = (Style)look[typeof(ContextMenu)] };
        Apply(menu, theme());
        menu.Opened += (_, _) => Apply(menu, theme());
        return menu;
    }

    /// <summary>An item with a Segoe Fluent icon (the same glyph codes as the app's own menus and buttons).</summary>
    public static MenuItem Add(ContextMenu menu, string text, string glyph, Action? click)
    {
        var item = new MenuItem
        {
            Header = text,
            Icon = new TextBlock { Text = glyph, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center },
        };
        ((TextBlock)item.Icon).SetResourceReference(TextBlock.FontFamilyProperty, "TrayIconFont");
        ((TextBlock)item.Icon).SetResourceReference(TextBlock.ForegroundProperty, "TrayAccent");
        if (click is not null) item.Click += (_, _) => click();
        menu.Items.Add(item);
        return item;
    }

    public static void Line(ContextMenu menu) => menu.Items.Add(new Separator());

    /// <summary>
    /// Gets the menu ready unseen soon after start, so the first right-click only has to show it (Ted, 2026-12-13: the first tray menu
    /// after a start took 3.4 s, all of it "laying out"). Since 2026-12-14 the menu shows in <see cref="TrayMenuWindow"/>, so this makes
    /// that window, lays it out and draws it once far off screen; nothing opens on screen or takes the focus.
    /// </summary>
    public static void Prepare(ContextMenu menu) => TrayMenuWindow.Prepare(menu);

    private static void Apply(ContextMenu menu, TrayMenuTheme t)
    {
        var r = menu.Resources;
        r["TraySurface"] = Frozen(t.Surface);
        r["TrayText"] = Frozen(t.Text);
        r["TrayMuted"] = Frozen(t.Muted);
        r["TrayLine"] = Frozen(t.Line);
        r["TrayHover"] = Frozen(t.Hover);
        r["TrayAccent"] = Frozen(t.Accent);
        r["TrayRadius"] = new CornerRadius(t.Radius);
        r["TrayFont"] = t.Font;
        r["TrayIconFont"] = t.IconFont;
        // Text Size (Settings > Appearance) grows the menu like every window.
        menu.LayoutTransform = Math.Abs(t.Scale - 1) < 0.01 ? Transform.Identity : new ScaleTransform(t.Scale, t.Scale);
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    // Controls.xaml's ContextMenu, MenuItem and Separator styles, with the colors as this menu's own resources.
    private const string Look = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
            <Style TargetType="ContextMenu">
                <Setter Property="Background" Value="{DynamicResource TraySurface}" />
                <Setter Property="Foreground" Value="{DynamicResource TrayText}" />
                <Setter Property="BorderBrush" Value="{DynamicResource TrayLine}" />
                <Setter Property="FontFamily" Value="{DynamicResource TrayFont}" />
                <Setter Property="FontSize" Value="14" />
                <Setter Property="Typography.NumeralAlignment" Value="Tabular" />
                <Setter Property="HasDropShadow" Value="True" />
                <Setter Property="UseLayoutRounding" Value="True" />
                <Setter Property="TextOptions.TextFormattingMode" Value="Display" />
                <Setter Property="Template">
                    <Setter.Value>
                        <ControlTemplate TargetType="ContextMenu">
                            <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1"
                                    CornerRadius="{DynamicResource TrayRadius}" Padding="4" MinWidth="190">
                                <StackPanel IsItemsHost="True" KeyboardNavigation.DirectionalNavigation="Cycle" />
                            </Border>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>
            <Style TargetType="MenuItem">
                <Setter Property="Foreground" Value="{DynamicResource TrayText}" />
                <Setter Property="Template">
                    <Setter.Value>
                        <ControlTemplate TargetType="MenuItem">
                            <Border x:Name="Bd" Background="Transparent" CornerRadius="{DynamicResource TrayRadius}" Padding="10,7,16,7">
                                <DockPanel>
                                    <Grid DockPanel.Dock="Left" Width="18" Margin="0,0,10,0" VerticalAlignment="Center">
                                        <ContentPresenter ContentSource="Icon" />
                                    </Grid>
                                    <ContentPresenter ContentSource="Header" RecognizesAccessKey="True" VerticalAlignment="Center" />
                                </DockPanel>
                            </Border>
                            <ControlTemplate.Triggers>
                                <Trigger Property="IsHighlighted" Value="True">
                                    <Setter TargetName="Bd" Property="Background" Value="{DynamicResource TrayHover}" />
                                </Trigger>
                                <Trigger Property="IsEnabled" Value="False">
                                    <Setter Property="Opacity" Value="0.45" />
                                </Trigger>
                            </ControlTemplate.Triggers>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>
            <!-- A row of the menu window (TrayMenuWindow): the same look as a MenuItem above, as a button. -->
            <Style x:Key="TrayRow" TargetType="Button">
                <Setter Property="Foreground" Value="{DynamicResource TrayText}" />
                <Setter Property="FocusVisualStyle" Value="{x:Null}" />
                <Setter Property="HorizontalContentAlignment" Value="Stretch" />
                <Setter Property="Template">
                    <Setter.Value>
                        <ControlTemplate TargetType="Button">
                            <Border x:Name="Bd" Background="Transparent" CornerRadius="{DynamicResource TrayRadius}" Padding="10,7,16,7">
                                <ContentPresenter RecognizesAccessKey="False" VerticalAlignment="Center" />
                            </Border>
                            <ControlTemplate.Triggers>
                                <Trigger Property="IsMouseOver" Value="True">
                                    <Setter TargetName="Bd" Property="Background" Value="{DynamicResource TrayHover}" />
                                </Trigger>
                                <Trigger Property="IsKeyboardFocused" Value="True">
                                    <Setter TargetName="Bd" Property="Background" Value="{DynamicResource TrayHover}" />
                                </Trigger>
                                <Trigger Property="IsEnabled" Value="False">
                                    <Setter Property="Opacity" Value="0.45" />
                                </Trigger>
                            </ControlTemplate.Triggers>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>
            <Style TargetType="Separator" x:Key="{x:Static MenuItem.SeparatorStyleKey}">
                <Setter Property="Template">
                    <Setter.Value>
                        <ControlTemplate TargetType="Separator">
                            <Border Height="1" Margin="8,4" Background="{DynamicResource TrayLine}" />
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>
        </ResourceDictionary>
        """;
}

/// <summary>The colors, fonts, corner radius and text size a tray menu and the drawn tray icons use: the current scheme's.</summary>
public sealed record TrayMenuTheme(Color Surface, Color Text, Color Muted, Color Line, Color Hover, Color Accent, Color Primary, Color OnPrimary,
                                   double Radius, double Scale, FontFamily Font, FontFamily IconFont)
{
    /// <summary>The current scheme (call on the window's thread). Before a scheme is loaded, or without one, Windows' own colors.</summary>
    public static TrayMenuTheme Current()
    {
        var app = Application.Current;
        Color Brush(string key, Color fallback) => app?.TryFindResource(key) is SolidColorBrush b ? b.Color : fallback;
        var radius = app?.TryFindResource("Radius") is CornerRadius r ? r.TopLeft : 6;
        double scale;
        try { scale = TextScale.Factor; } catch (InvalidOperationException) { scale = 1; }
        return new TrayMenuTheme(
            Brush("Surface", SystemColors.MenuColor),
            Brush("Text", SystemColors.MenuTextColor),
            Brush("Muted", SystemColors.GrayTextColor),
            Brush("Line", SystemColors.ControlDarkColor),
            Brush("RowHover", SystemColors.MenuHighlightColor),
            Brush("AccentText", SystemColors.HighlightColor),
            Brush("Primary", SystemColors.HighlightColor),
            Brush("OnPrimary", SystemColors.HighlightTextColor),
            radius, scale, Body, Icons);
    }

    // FontFamily isn't tied to a thread, so the moving icon's menu can use these too.
    private static readonly FontFamily Body = new(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Fredoka, Segoe UI");
    private static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
}
