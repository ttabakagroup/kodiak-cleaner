using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using KodiakCleaner.App.ViewModels;

namespace KodiakCleaner.App.Views;

public partial class SettingsView : UserControl
{
    private bool _indexed;

    public SettingsView()
    {
        InitializeComponent();
        var sections = (CollectionViewSource)Resources["GroupedSections"];
        sections.Filter += (_, e) => e.Accepted = e.Item is not SettingsSection s || Vm is not { } vm || s.Matches(vm.SearchQuery);
        // Most Changed (Ted, 2026-12-09): a switch, choice, drop-down or slider changed by the person counts for its setting.
        AddHandler(System.Windows.Controls.Primitives.ToggleButton.CheckedEvent, new RoutedEventHandler(SettingChanged));
        AddHandler(System.Windows.Controls.Primitives.ToggleButton.UncheckedEvent, new RoutedEventHandler(SettingChanged));
        AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent, new SelectionChangedEventHandler((o, e) => SettingChanged(o, e)));
        AddHandler(System.Windows.Controls.Primitives.RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((o, e) => SettingChanged(o, e)));
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is SettingsViewModel old) { old.PropertyChanged -= VmChanged; old.RevealRequested -= Reveal; }
            if (e.NewValue is SettingsViewModel vm)
            {
                vm.PropertyChanged += VmChanged;
                vm.RevealRequested += Reveal;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => { if (Vm == vm && !_indexed) Index(vm); });
                // A search started before this page was first shown (Find a Tool's Search Settings link).
                if (vm.SearchQuery.Length > 0)
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => { if (Vm == vm) { Searched(vm); FilterPageSoon(); } });
            }
        };
    }

    private SettingsViewModel? Vm => DataContext as SettingsViewModel;

    private void VmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.PropertyName == nameof(SettingsViewModel.CurrentSection)) FilterPageSoon();
        else if (e.PropertyName == nameof(SettingsViewModel.SearchQuery))
        {
            Searched(vm);
            PageScroller.ScrollToTop();
            FilterPageSoon();
        }
    }

    private void Searched(SettingsViewModel vm)
    {
        if (!_indexed) Index(vm);
        if (((CollectionViewSource)Resources["GroupedSections"]).View is not { } view) return; // not bound yet
        view.Refresh();
        // From Find a Tool: go straight to the first page that has it (Ted, 2026-12-07: "animations" opens Appearance).
        if (vm.OpenFirstMatch && vm.Sections.FirstOrDefault(s => s.Matches(vm.SearchQuery)) is { } first)
        {
            vm.OpenFirstMatch = false;
            first.IsSelected = true;
        }
        // The page on screen has none of the words: open the first page that has them, so the settings shown always match (Ted, 2026-12-09).
        else if (vm.CurrentSection is { } shown && !shown.Matches(vm.SearchQuery) && vm.Sections.FirstOrDefault(s => s.Matches(vm.SearchQuery)) is { } match)
            match.IsSelected = true;
    }

    /// <summary>
    /// The first search reads the labels on every settings page (built off-screen from the page templates, so the index
    /// always matches what the pages show). Document pages (Terms, Privacy, Why It Was Made) match by title only.
    /// </summary>
    private void Index(SettingsViewModel vm)
    {
        _indexed = true;
        foreach (var section in vm.Sections)
        {
            if (section.Context is DocumentViewModel || Resources[section.Key + "Page"] is not DataTemplate template) continue;
            try
            {
                var labels = new List<string>();
                Collect(template.LoadContent(), labels);
                // Dropdown choices come from bindings, which an off-screen page doesn't have: add the update intervals by hand.
                if (section.Key == "updates") labels.AddRange(vm.UpdateIntervals.Select(i => i.Label));
                // The same for the lists from bindings: each tool's name on Tools, each switch on Command Line.
                if (section.Key == "tools") labels.AddRange(vm.ToolChoices.Select(t => t.Title));
                if (section.Key == "commandline") labels.AddRange(vm.CliSwitches.Concat(vm.CliSetUpSwitches).Select(c => "/" + c.Name).Append("--page="));
                section.Labels = labels;
            }
            catch (Exception e) when (e is System.Windows.Markup.XamlParseException or InvalidOperationException) { }
        }
        vm.SearchEntries = Entries(vm);
        foreach (var s in vm.Sections) s.SearchHint = string.Join(" · ", KodiakCleaner.Core.Util.SettingsSearch.Hints(vm.SearchQuery, s.Labels));
        vm.RefreshResults();
    }

    private static void Collect(object node, List<string> labels)
    {
        switch (node)
        {
            case TextBlock t:
                var text = t.Inlines.Count > 0 ? string.Concat(t.Inlines.OfType<Run>().Select(r => r.Text)) : t.Text;
                if (text.Any(char.IsLetter)) labels.Add(text.Trim());
                return;
            case ContentControl { Content: string s } when s.Any(char.IsLetter):
                labels.Add(s.Trim());
                break;
        }
        if (node is DependencyObject d)
            foreach (var child in LogicalTreeHelper.GetChildren(d)) Collect(child, labels);
    }

    /// <summary>Enter opens the first page that matches; Esc clears the search.</summary>
    private void Search_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.Key == Key.Escape) { vm.SearchQuery = ""; e.Handled = true; }
        else if (e.Key == Key.Enter && vm.ResultGroups.SelectMany(g => g.Items).FirstOrDefault() is { } result)
        {
            result.Open.Execute(result);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && vm.Sections.FirstOrDefault(s => s.Matches(vm.SearchQuery)) is { } first)
        {
            first.IsSelected = true;
            e.Handled = true;
        }
    }

    /// <summary>Arrow keys pick the accent swatch they move to, like any radio group.</summary>
    private void SwatchFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.OriginalSource is RadioButton swatch &&
            (Keyboard.IsKeyDown(Key.Left) || Keyboard.IsKeyDown(Key.Right) || Keyboard.IsKeyDown(Key.Up) || Keyboard.IsKeyDown(Key.Down)))
            swatch.IsChecked = true;
    }

    /// <summary>Text Size: let go of the slider, and the new size is used.</summary>
    private void TextSizeDragCompleted(object sender, DragCompletedEventArgs e) =>
        (sender as Slider)?.GetBindingExpression(RangeBase.ValueProperty)?.UpdateSource();

    /// <summary>Text Size moved by the arrow keys or a click on the track: used straight away. While the thumb is dragged it waits
    /// for <see cref="TextSizeDragCompleted"/>, so the window doesn't rescale under the pointer.</summary>
    private void TextSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sender is not Slider slider || !slider.IsLoaded) return;
        if (slider.Template?.FindName("Thumb", slider) is Thumb { IsDragging: true }) return;
        slider.GetBindingExpression(RangeBase.ValueProperty)?.UpdateSource();
    }
}
