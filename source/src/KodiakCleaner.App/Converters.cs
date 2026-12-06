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

/// <summary>Fonts page: a font file's path to a FontFamily for its preview (cached; the window's font when it can't be read).</summary>
public sealed class FontFileToFamilyConverter : IValueConverter
{
    private static readonly Dictionary<string, System.Windows.Media.FontFamily?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public object? Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (value is not string file || file.Length == 0) return DependencyProperty.UnsetValue;
        if (!Cache.TryGetValue(file, out var family))
        {
            try
            {
                var ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
                if (ext is ".ttf" or ".otf" or ".ttc" && System.IO.File.Exists(file))
                {
                    var face = new System.Windows.Media.GlyphTypeface(new Uri(file));
                    var name = face.Win32FamilyNames.TryGetValue(System.Globalization.CultureInfo.GetCultureInfo("en-US"), out var en) ? en : face.FamilyNames.Values.FirstOrDefault();
                    if (name is not null)
                        family = new System.Windows.Media.FontFamily(new Uri(System.IO.Path.GetDirectoryName(file)!.TrimEnd('\\') + "\\"), "./" + System.IO.Path.GetFileName(file) + "#" + name);
                }
            }
            // Any font file can be broken in its own way (WPF throws NullReferenceException on some), and a preview never matters enough to stop.
            catch (Exception) { }
            Cache[file] = family;
        }
        return family is null ? DependencyProperty.UnsetValue : family;
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}
