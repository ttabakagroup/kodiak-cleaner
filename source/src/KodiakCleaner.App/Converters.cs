using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace KodiakCleaner.App;

/// <summary>true → false.</summary>
public sealed class NotConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}

/// <summary>true → Collapsed, false → Visible.</summary>
public sealed class NotVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>True → Visible, false → Hidden (keeps its space, so a row doesn't jump), e.g. the "Used before:" label beside the drive
/// names, which hides when none of them fit (FitRow).</summary>
public sealed class BoolToVisHiddenConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Hidden;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Panel width → how many same-size tiles fit side by side (ConverterParameter: the narrowest a tile may be), 1 or 2,
/// so the four color schemes sit two to a line (Ted, 0.9.5).</summary>
public sealed class TileColumnsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double width && double.TryParse(parameter as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var min) && min > 0
            ? Math.Clamp((int)(width / min), 1, 2)
            : 2;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
