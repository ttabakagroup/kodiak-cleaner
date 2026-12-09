using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using KodiakCleaner.App.ViewModels;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.Views;

/// <summary>
/// Hide what doesn't match (Ted, 2026-12-09): while the search box has words in it, the page on screen shows only the settings that
/// hold every word (with their card's title), and a note above the page says so with Show All. The rules are in
/// <see cref="SettingsPageFilter"/>; this part reads the page as it is on screen and hides and brings back its parts.
/// </summary>
public partial class SettingsView
{
    /// <summary>Everything this filter hid, with how its Visibility was set before (a value, a binding or nothing).</summary>
    private readonly List<(UIElement Element, object Before)> _hidden = [];
    /// <summary>The page someone pressed Show All on, for the words searched then.</summary>
    private (SettingsSection? Page, string Query) _showAll;

    private void FilterPageSoon() =>
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, FilterPage);

    private void FilterPage()
    {
        Unhide();
        FilterNote.Visibility = Visibility.Collapsed;
        if (Vm is not { CurrentSection: { } page } vm || !SettingsPageFilter.HasWords(vm.SearchQuery)) return;
        var query = vm.SearchQuery;
        if (_showAll.Page == page && _showAll.Query == query) return;

        PageHost.UpdateLayout(); // lists hidden a moment ago make their rows again before they're read
        var card = TryFindResource("Card") as Style;
        var divider = Resources["RowDivider"] as Style;
        var context = string.Join("\n", page.Title, page.Description, page.Group);
        var cards = new List<Border>();
        FindCards(PageHost, card, cards);
        var plans = new List<(Border Card, List<(SettingsCardPart Part, UIElement Element, List<UIElement>? Entries)> Parts, SettingsCardView View)>();
        var read = cards.Select(c => (Card: c, Parts: Parts(c, divider, out var title), Title: title)).ToList();
        // The exact words first; only a page without them shows its Similar Settings (a related word in a card's title would
        // otherwise keep every row of that card).
        foreach (var related in Settings.Current.SearchShowSimilar ? new[] { false, true } : [false])
        {
            plans.Clear();
            foreach (var (c, parts, title) in read)
                plans.Add((c, parts, SettingsPageFilter.Card(query, context, title, parts.Select(p => p.Part).ToList(), related)));
            if (plans.Any(p => p.View.Shown)) break;
        }
        // Nothing on screen holds the words (the page matched on its description or a choice in a closed dropdown): show it all.
        if (plans.Count == 0 || !plans.Any(p => p.View.Shown) || !plans.Any(p => p.View.HidesAnything)) return;

        foreach (var (c, parts, view) in plans)
        {
            if (!view.Shown) { Hide(c); continue; }
            for (var i = 0; i < parts.Count; i++)
            {
                if (!view.Parts[i]) { Hide(parts[i].Element); continue; }
                if (parts[i].Entries is { } entries && view.Entries[i] is { } keep)
                    for (var j = 0; j < entries.Count && j < keep.Length; j++)
                        if (!keep[j]) Hide(entries[j]);
            }
        }
        FilterNoteText.Text = $"Showing only the settings that match “{query.Trim()}”.";
        FilterNote.Visibility = Visibility.Visible;
    }

    private void ShowAll_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        _showAll = (vm.CurrentSection, vm.SearchQuery);
        Unhide();
        FilterNote.Visibility = Visibility.Collapsed;
    }

    private void Hide(UIElement element)
    {
        if (element.Visibility == Visibility.Collapsed) return; // already hidden by the page itself
        var before = element.ReadLocalValue(VisibilityProperty);
        if (before is BindingExpressionBase binding) before = binding.ParentBindingBase;
        _hidden.Add((element, before));
        element.Visibility = Visibility.Collapsed;
    }

    private void Unhide()
    {
        foreach (var (element, before) in _hidden)
        {
            if (before is BindingBase binding) BindingOperations.SetBinding(element, VisibilityProperty, binding);
            else if (before == DependencyProperty.UnsetValue) element.ClearValue(VisibilityProperty);
            else element.SetValue(VisibilityProperty, before);
        }
        _hidden.Clear();
    }

    private static void FindCards(DependencyObject node, Style? card, List<Border> found)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is Border b && Is(b.Style, card)) { found.Add(b); continue; }
            FindCards(child, card, found);
        }
    }

    private static bool Is(Style? style, Style? wanted)
    {
        for (var s = style; s is not null && wanted is not null; s = s.BasedOn)
            if (ReferenceEquals(s, wanted)) return true;
        return false;
    }

    /// <summary>A card's parts in order: its title, lines, small headings, loose help text, settings and lists of settings.</summary>
    private static List<(SettingsCardPart Part, UIElement Element, List<UIElement>? Entries)> Parts(Border card, Style? divider, out string title)
    {
        title = "";
        var parts = new List<(SettingsCardPart, UIElement, List<UIElement>?)>();
        var titleBlock = FindTitle(card);
        if (titleBlock is not null) title = titleBlock.Text;
        if (card.Child is not Panel panel)
        {
            if (card.Child is { } only) parts.Add((new SettingsCardPart(SettingsPart.Row, TextOf(only)), only, null));
            return parts;
        }
        foreach (UIElement child in panel.Children)
        {
            if (child is Border line && Is(line.Style, divider))
                parts.Add((new SettingsCardPart(SettingsPart.Divider, ""), child, null));
            else if (titleBlock is not null && (ReferenceEquals(child, titleBlock) || titleBlock.IsDescendantOf(child)))
                parts.Add((new SettingsCardPart(SettingsPart.Header, TextOf(child)), child, null));
            else if (child is TextBlock t)
                parts.Add((new SettingsCardPart(IsHeading(t) ? SettingsPart.Heading : SettingsPart.Text, t.Text), child, null));
            else if (child.GetType() == typeof(ItemsControl))
            {
                var list = (ItemsControl)child;
                var entries = new List<UIElement>();
                for (var i = 0; i < list.Items.Count; i++)
                    if (list.ItemContainerGenerator.ContainerFromIndex(i) is UIElement e) entries.Add(e);
                parts.Add((new SettingsCardPart(SettingsPart.List, "", entries.Select(TextOf).ToList()), child, entries));
            }
            else parts.Add((new SettingsCardPart(SettingsPart.Row, TextOf(child)), child, null));
        }
        return parts;
    }

    private static bool IsHeading(TextBlock t) =>
        t.Style is { } s && Application.Current?.TryFindResource("SettingTitle") is Style heading && Is(s, heading);

    private static TextBlock? FindTitle(DependencyObject node)
    {
        var sectionTitle = Application.Current?.TryFindResource("SectionTitle") as Style;
        if (sectionTitle is null) return null;
        TextBlock? found = null;
        Walk(node, d =>
        {
            if (found is null && d is TextBlock t && Is(t.Style, sectionTitle)) found = t;
            return found is null;
        });
        return found;
    }

    /// <summary>Every word a setting shows: its labels and help, its buttons, and each choice in its dropdowns.</summary>
    private static string TextOf(UIElement element)
    {
        var words = new List<string>();
        Walk(element, d =>
        {
            switch (d)
            {
                case TextBlock t when t.Text.Length > 0: words.Add(t.Text); break;
                case ComboBox box:
                    foreach (var item in box.Items) words.Add(Display(item, box.DisplayMemberPath));
                    break;
                case FrameworkElement f when System.Windows.Automation.AutomationProperties.GetName(f) is { Length: > 0 } name:
                    words.Add(name); break;
            }
            return true;
        });
        return string.Join("\n", words);
    }

    private static string Display(object? item, string path)
    {
        if (item is null) return "";
        if (string.IsNullOrEmpty(path)) return item.ToString() ?? "";
        return item.GetType().GetProperty(path)?.GetValue(item)?.ToString() ?? "";
    }

    /// <summary>Visits <paramref name="node"/> and everything inside it (on screen and in its logical tree) until told to stop.</summary>
    private static void Walk(DependencyObject node, Func<DependencyObject, bool> visit)
    {
        var seen = new HashSet<DependencyObject>();
        var stack = new Stack<DependencyObject>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            if (!seen.Add(d)) continue;
            if (!visit(d)) return;
            var children = new List<DependencyObject>();
            if (d is Visual or System.Windows.Media.Media3D.Visual3D)
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) children.Add(VisualTreeHelper.GetChild(d, i));
            foreach (var c in LogicalTreeHelper.GetChildren(d)) if (c is DependencyObject o) children.Add(o);
            for (var i = children.Count - 1; i >= 0; i--) stack.Push(children[i]);
        }
    }
}

public partial class SettingsView
{
    /// <summary>
    /// Every setting for the search's sections: one entry per setting row (its SettingTitle and everything it shows), one per card
    /// without rows, and one per page. Read from the page templates off screen, like the labels, so new settings are found by themselves.
    /// </summary>
    private List<SettingEntry> Entries(SettingsViewModel vm)
    {
        var entries = new List<SettingEntry>();
        var card = TryFindResource("Card") as Style;
        var divider = Resources["RowDivider"] as Style;
        foreach (var section in vm.Sections)
        {
            entries.Add(new SettingEntry(section.Key, section.Title, "", section.Title, section.Description, HelpOnly: true));
            if (section.Context is DocumentViewModel || Resources[section.Key + "Page"] is not DataTemplate template) continue;
            try
            {
                var root = template.LoadContent();
                var cards = new List<Border>();
                FindCardsAnywhere(root, card, cards);
                foreach (var c in cards)
                {
                    var parts = Parts(c, divider, out var title);
                    var rows = 0;
                    foreach (var (part, element, _) in parts)
                    {
                        if (part.Part != SettingsPart.Row || FindStyled(element, "SettingTitle") is not { } name) continue;
                        var text = part.Text;
                        if (name.Text == "How Often to Check") text += "\n" + string.Join("\n", vm.UpdateIntervals.Select(i => i.Label));
                        entries.Add(new SettingEntry(section.Key, section.Title, title, name.Text, text));
                        rows++;
                    }
                    if (section.Key == "tools")
                        foreach (var tool in vm.ToolChoices) { entries.Add(new SettingEntry(section.Key, section.Title, title, tool.Title, "")); rows++; }
                    if (rows == 0 && title.Length > 0)
                        entries.Add(new SettingEntry(section.Key, section.Title, title, title, string.Join("\n", parts.Select(p => p.Part.Text)), HelpOnly: true));
                }
            }
            catch (Exception e) when (e is System.Windows.Markup.XamlParseException or InvalidOperationException) { }
        }
        return entries;
    }

    /// <summary>Cards in a page made off screen (logical tree: templates aren't applied there).</summary>
    private static void FindCardsAnywhere(object node, Style? card, List<Border> found)
    {
        if (node is Border b && Is(b.Style, card)) { found.Add(b); return; }
        if (node is DependencyObject d)
            foreach (var child in LogicalTreeHelper.GetChildren(d)) FindCardsAnywhere(child, card, found);
    }

    private static TextBlock? FindStyled(DependencyObject node, string key)
    {
        if (Application.Current?.TryFindResource(key) is not Style style) return null;
        TextBlock? found = null;
        Walk(node, d =>
        {
            if (found is null && d is TextBlock t && Is(t.Style, style)) found = t;
            return found is null;
        });
        return found;
    }

    /// <summary>Scrolls to the setting a search result opened and marks it for a moment.</summary>
    private void Reveal(SettingEntry entry) =>
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            FrameworkElement? target = null;
            Walk(PageHost, d =>
            {
                if (target is null && d is TextBlock t && t.Text == entry.Title && t.IsVisible) target = RowOf(t);
                return target is null;
            });
            if (target is null) return;
            target.BringIntoView(new Rect(0, -40, target.ActualWidth, target.ActualHeight + 80));
            if (target is Panel panel && panel.ReadLocalValue(Panel.BackgroundProperty) == DependencyProperty.UnsetValue)
            {
                panel.SetResourceReference(Panel.BackgroundProperty, "AccentTint");
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
                timer.Tick += (_, _) => { timer.Stop(); panel.ClearValue(Panel.BackgroundProperty); };
                timer.Start();
            }
        });

    /// <summary>The setting row a text sits in: the nearest panel that's a direct child of a card's panel, or the card.</summary>
    private FrameworkElement? RowOf(DependencyObject node)
    {
        var card = TryFindResource("Card") as Style;
        FrameworkElement? last = node as FrameworkElement;
        for (var d = VisualTreeHelper.GetParent(node); d is not null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is Border b && Is(b.Style, card)) return last is Panel ? last : b;
            if (d is Panel p && VisualTreeHelper.GetParent(p) is Border pb && Is(pb.Style, card)) return last;
            last = d as FrameworkElement ?? last;
        }
        return null;
    }

    /// <summary>A change the person made (pointer or keyboard on it) counts for its setting's Most Changed total.</summary>
    private void SettingChanged(object sender, RoutedEventArgs e)
    {
        if (Vm is not { CurrentSection: { } page } vm || e.OriginalSource is not FrameworkElement source) return;
        if (!source.IsMouseOver && !source.IsKeyboardFocusWithin) return; // a binding filling the page in isn't a change
        if (!source.IsDescendantOf(PageHost)) return;
        if (RowOf(source) is not { } row) return;
        var name = FindStyled(row, "SettingTitle") ?? FindStyled(row, "SectionTitle");
        if (name is not null) vm.NoteChanged(page.Key, name.Text);
    }
}
