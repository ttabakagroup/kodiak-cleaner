namespace KodiakCleaner.App.ViewModels;

/// <summary>One entry in the sidebar.</summary>
public sealed class NavPage : ObservableObject
{
    private readonly Action<NavPage> _onSelected;

    public NavPage(string title, string glyph, object content, Action<NavPage> onSelected, string badge = "", string key = "", string id = "")
        : this(title, glyph, () => content, onSelected, badge, key, id) { }

    /// <summary>
    /// A page whose view model is made the first time it's opened (audit 2026-12-22, Ted: "go ahead with all the suggestions"),
    /// so start-up doesn't build forty tools nobody opens.
    /// </summary>
    public NavPage(string title, string glyph, Func<object> content, Action<NavPage> onSelected, string badge = "", string key = "", string id = "")
    {
        Key = key;
        Id = id.Length > 0 ? id : key;
        Title = title;
        Glyph = glyph;
        Badge = badge;
        _make = content;
        _onSelected = onSelected;
    }

    private readonly Func<object> _make;
    private object? _content;

    /// <summary>The page's --page= name, saved in the Favorites list ("" for Settings, System Information and About).</summary>
    public string Key { get; }
    public bool CanPin => Key.Length > 0;

    private bool _isFavorite;
    /// <summary>Pinned to Favorites at the top of the sidebar.</summary>
    public bool IsFavorite { get => _isFavorite; set => Set(ref _isFavorite, value); }

    private bool _isDragging;
    /// <summary>Being dragged in the sidebar: the row is outlined so it's clear what is moving.</summary>
    public bool IsDragging { get => _isDragging; set => Set(ref _isDragging, value); }

    private string _groupHeader = "";
    /// <summary>
    /// The tool group's name ("Files and Space"...) on the first tool of each group when Settings › General › Group the Tools is
    /// on (0.9.42), shown as a small heading above it; "" on every other entry.
    /// </summary>
    public string GroupHeader
    {
        get => _groupHeader;
        set { if (Set(ref _groupHeader, value)) OnPropertyChanged(nameof(HasGroupHeader)); }
    }
    public bool HasGroupHeader => GroupHeader.Length > 0;

    public string Title { get; }
    public string Glyph { get; }
    /// <summary>A small second icon drawn over the bottom right of <see cref="Glyph"/> (Drive Wiper: a drive with a bin).</summary>
    public string Badge { get; }
    public bool HasBadge => Badge.Length > 0;
    /// <summary>The page's view model, made on first use.</summary>
    public object Content => _content ??= _make();
    /// <summary>The --page= name (Key for tools; "settings", "sysinfo" or "about" for the footer pages).</summary>
    public string Id { get; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!Set(ref _isSelected, value)) return;
            if (value) _onSelected(this);
        }
    }
}

/// <summary>One option in a group of radio-style choices (light or dark, wipe passes, ...).</summary>
public sealed class Choice<T> : ObservableObject
{
    private readonly Action<T> _onSelected;

    public Choice(string label, T value, bool isSelected, Action<T> onSelected)
    {
        Label = label;
        Value = value;
        _isSelected = isSelected;
        _onSelected = onSelected;
    }

    public string Label { get; }
    public T Value { get; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!Set(ref _isSelected, value)) return;
            if (value) _onSelected(Value);
        }
    }

    private bool _isShown = true;
    /// <summary>False hides the choice (Drive Wiper keeps 7 and 30 passes under More Options, 0.9.42).</summary>
    public bool IsShown { get => _isShown; set => Set(ref _isShown, value); }

    private bool _isRecommended;
    /// <summary>Shows a Recommended tag on the choice (Drive Wiper's format for the ticked drive).</summary>
    public bool IsRecommended { get => _isRecommended; set => Set(ref _isRecommended, value); }
}

/// <summary>A color scheme tile on the Appearance page. Classic, Glacier and Lagoon show a lock for non-supporters (visible, not hidden).</summary>
public sealed class PaletteChoice : ObservableObject
{
    private readonly Action<PaletteChoice> _onPicked;

    public PaletteChoice(Palette palette, string name, string description, bool locked, Action<PaletteChoice> onPicked)
    {
        Palette = palette;
        Name = name;
        Description = description;
        IsLocked = locked;
        _onPicked = onPicked;
        PickCommand = new RelayCommand(() => _onPicked(this));
    }

    public Palette Palette { get; }
    public string Name { get; }
    public string Description { get; }
    public bool IsLocked { get; }
    public System.Windows.Input.ICommand PickCommand { get; }

    public bool IsSelected => !IsLocked && ThemeManager.ActivePalette == Palette;

    /// <summary>The scheme's primary, secondary and tertiary colors for the strip on its tile, in the current light or dark mode.</summary>
    public System.Windows.Media.Brush[] Preview => ThemeManager.SchemePreview(Palette);

    /// <summary>The tile's fill: a soft left-to-right blend of the three preview colors (Ted, 0.9.7).</summary>
    public System.Windows.Media.Brush Fill
    {
        get
        {
            var colors = Preview.OfType<System.Windows.Media.SolidColorBrush>().Select(b => b.Color).ToArray();
            var fill = new System.Windows.Media.LinearGradientBrush { StartPoint = new(0, 0.5), EndPoint = new(1, 0.5) };
            for (int i = 0; i < colors.Length; i++)
                fill.GradientStops.Add(new System.Windows.Media.GradientStop(colors[i], colors.Length == 1 ? 0 : (double)i / (colors.Length - 1)));
            fill.Freeze();
            return fill;
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(Preview));
        OnPropertyChanged(nameof(Fill));
    }
}

/// <summary>
/// A Window Style tile on the Appearance page (Ted, 2026-12-19, from Kodiak Snap): a small picture of the style in the colors now
/// showing. The glass styles are locked (shown, not hidden) without a Supporter code or on a Windows that can't draw glass.
/// </summary>
public sealed class WindowLookChoice : ObservableObject
{
    private readonly Action<WindowLookChoice> _onPicked;

    public WindowLookChoice(KodiakCleaner.Core.Appearance.WindowLook look, string name, string description, Action<WindowLookChoice> onPicked)
    {
        Look = look;
        Name = name;
        Description = description;
        _onPicked = onPicked;
        PickCommand = new RelayCommand(() => _onPicked(this));
    }

    public KodiakCleaner.Core.Appearance.WindowLook Look { get; }
    public string Name { get; }
    public string Description { get; }
    public System.Windows.Input.ICommand PickCommand { get; }

    public bool IsGlass => KodiakCleaner.Core.Appearance.WindowLooks.IsGlass(Look);
    public bool IsLocked => IsGlass && ThemeManager.GlassUnavailableReason is not null;
    /// <summary>The chip on a locked tile: Supporter without a code, otherwise Windows 11.</summary>
    public string LockText => !Supporter.IsSupporter ? "Supporter" : "Windows 11";
    public bool IsSelected => !IsLocked && Settings.Current.WindowLook == Look;

    /// <summary>The tile's picture: what's behind the window (an accent blend for the glass styles, like a desktop), the window
    /// itself and a card on it, in the style's own fills.</summary>
    public System.Windows.Media.Brush Backdrop => Brush(IsGlass ? "Accent" : "Bg", IsGlass ? "Primary" : "Bg");
    public System.Windows.Media.Brush Window => Paint().Window;
    public System.Windows.Media.Brush Card => Paint().Card;
    public System.Windows.Media.Brush CardBorder => Paint().Border;
    public System.Windows.CornerRadius CardRadius => new(Look == KodiakCleaner.Core.Appearance.WindowLook.LiquidGlass ? 12 : 6);

    private (System.Windows.Media.Brush Window, System.Windows.Media.Brush Card, System.Windows.Media.Brush Border) Paint()
    {
        var colors = new Dictionary<string, string>();
        foreach (var key in new[] { "Bg", "Surface", "Accent", "Primary", "Line", "Text", "Muted" })
            if (System.Windows.Application.Current?.TryFindResource(key) is System.Windows.Media.SolidColorBrush b) colors[key] = b.Color.ToString();
        if (colors.Count < 7) return (System.Windows.Media.Brushes.Transparent, System.Windows.Media.Brushes.Transparent, System.Windows.Media.Brushes.Transparent);
        var paint = KodiakCleaner.Core.Appearance.WindowLooks.Paint(Look, colors);
        return (ThemeManager.Fill(paint.Window), ThemeManager.Fill(paint.Card), ThemeManager.Fill(KodiakCleaner.Core.Appearance.LookFill.Solid(paint.CardBorder)));
    }

    private static System.Windows.Media.Brush Brush(string a, string b)
    {
        var x = System.Windows.Application.Current?.TryFindResource(a) as System.Windows.Media.SolidColorBrush;
        var y = System.Windows.Application.Current?.TryFindResource(b) as System.Windows.Media.SolidColorBrush;
        if (x is null || y is null) return System.Windows.Media.Brushes.Transparent;
        var g = new System.Windows.Media.LinearGradientBrush(x.Color, y.Color, 30);
        g.Freeze();
        return g;
    }

    public void Refresh()
    {
        foreach (var name in new[] { nameof(IsLocked), nameof(LockText), nameof(IsSelected), nameof(Backdrop), nameof(Window), nameof(Card), nameof(CardBorder) })
            OnPropertyChanged(name);
    }
}

/// <summary>An accent color swatch on the Appearance page. The empty name is the color scheme's own accent.</summary>
public sealed class AccentChoice : ObservableObject
{
    /// <summary>The name of the + entry at the end of the row, which opens the color picker instead of being a color.</summary>
    public const string AddName = "+";

    private readonly Action<AccentChoice> _onPicked;

    public AccentChoice(string name, string label, Action<AccentChoice> onPicked, Action<AccentChoice>? onRemove = null)
    {
        Name = name;
        Label = label;
        _onPicked = onPicked;
        AddCommand = new RelayCommand(() => _onPicked(this));
        RemoveCommand = new RelayCommand(() => onRemove?.Invoke(this));
    }

    public string Name { get; }
    public string Label { get; }
    /// <summary>The + at the end: a button that opens the color picker, not a swatch.</summary>
    public bool IsAdd => Name == AddName;
    /// <summary>A color of your own (#RRGGBB): its right-click menu has Remove This Color.</summary>
    public bool IsCustom => KodiakCleaner.Core.Appearance.CustomAccents.IsCustom(Name);
    public System.Windows.Input.ICommand AddCommand { get; }
    public System.Windows.Input.ICommand RemoveCommand { get; }

    public System.Windows.Media.Brush? Brush => IsAdd ? null : Name == "" ? ThemeManager.SchemeAccent
        : ThemeManager.SchemeColors is { } scheme ? AccentColors.BrushOf(Name, scheme, ThemeManager.IsDark) : null;

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!Set(ref _isSelected, value)) return;
            if (value) _onPicked(this);
        }
    }

    /// <summary>Updates the swatch after the scheme, light or dark mode or the Windows accent changed.</summary>
    public void Refresh(string current)
    {
        _isSelected = current == Name;
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(Brush));
    }
}

/// <summary>A page that reads its list the first time it is shown (MainViewModel calls this on navigation), not at startup.</summary>
public interface ILoadOnFirstVisit
{
    void EnsureLoaded();

    /// <summary>
    /// The page is drawn first and its list read right after (audit 2026-12-22, Ted: "go ahead with all the suggestions"): for pages
    /// whose list takes long to show (Resource Watch's charts, Fonts' previews, Drive Health's checks), so a click shows the page at once.
    /// </summary>
    bool LoadAfterDrawn => false;
}

/// <summary>
/// A page whose lists Ready Tools may let go after it hasn't been used for a while (Ted, 2026-12-10), and read again ahead of
/// time in Optimized Mode. Only pages whose lists are a plain read of the PC (nothing the person made or picked would be lost).
/// </summary>
public interface IUnloadWhenIdle : ILoadOnFirstVisit
{
    /// <summary>Nothing is running and nothing is ticked, so forgetting the list loses nothing.</summary>
    bool CanUnload { get; }

    /// <summary>Forgets the list; the next <see cref="ILoadOnFirstVisit.EnsureLoaded"/> reads it again.</summary>
    void Unload();
}
