using System.Collections.ObjectModel;
using System.Windows.Input;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>One setting in a section of the Settings search's list: its name and where it is.</summary>
public sealed class SettingResult(SettingEntry entry, ICommand open)
{
    public SettingEntry Entry { get; } = entry;
    public string Title => Entry.Title;
    /// <summary>"Appearance › Light or Dark" (just the page for a page or a card's own entry).</summary>
    public string Where => Entry.Card.Length == 0 || Entry.Card == Entry.Title ? Entry.PageTitle : Entry.PageTitle + " › " + Entry.Card;
    public ICommand Open { get; } = open;
}

/// <summary>A titled section of the Settings search's list (Recent, Most Changed, Exact Matches, Similar Settings).</summary>
public sealed class SettingResultGroup(string title, bool first, IEnumerable<SettingResult> items)
{
    public string Title { get; } = title;
    /// <summary>The first section has no line above it.</summary>
    public bool IsFirst { get; } = first;
    public IReadOnlyList<SettingResult> Items { get; } = items.ToList();
}

/// <summary>
/// The Settings search's sections (Ted, 2026-12-09): Recent, Most Changed, Exact Matches, then Similar Settings found through
/// related words, each with its own title. With nothing typed only Recent and Most Changed show, above the pages. The rules are
/// in Core <see cref="SettingsFinder"/>; Settings › General › Settings Search turns sections off.
/// </summary>
public sealed partial class SettingsViewModel
{
    public ObservableCollection<SettingResultGroup> ResultGroups { get; } = new();

    /// <summary>Every setting and page, read from the page templates by SettingsView the first time it's needed.</summary>
    public IReadOnlyList<SettingEntry> SearchEntries { get; set; } = [];

    /// <summary>SettingsView scrolls to and marks this setting once its page is open.</summary>
    public event Action<SettingEntry>? RevealRequested;

    private bool _isSearching;
    /// <summary>True while the search box has words: the sections replace the list of pages.</summary>
    public bool IsSearching { get => _isSearching; private set => Set(ref _isSearching, value); }

    /// <summary>A line between Recent / Most Changed and the pages when nothing is typed.</summary>
    public bool ShowPagesDivider => !IsSearching && ResultGroups.Count > 0;

    private SettingsSearchOptions SearchOptions => new(S.SearchShowRecent, S.SearchShowMostChanged, S.SearchShowSimilar);

    public void RefreshResults()
    {
        IsSearching = SettingsPageFilter.HasWords(SearchQuery);
        var results = SettingsFinder.Find(SearchQuery, SearchEntries, SettingsUsage.ParseRecent(S.SearchRecent),
            SettingsUsage.ParseCounts(S.SearchChanged), SearchOptions);
        ResultGroups.Clear();
        var open = new RelayCommand<SettingResult>(OpenResult);
        foreach (var (title, list) in new[]
                 {
                     ("Recent", results.Recent), ("Most Changed", results.MostChanged),
                     ("Exact Matches", results.Matches), ("Similar Settings", results.Similar),
                 })
            if (list.Count > 0)
                ResultGroups.Add(new SettingResultGroup(title, ResultGroups.Count == 0, list.Select(e => new SettingResult(e, open))));
        NoMatches = IsSearching && ResultGroups.Count == 0;
        OnPropertyChanged(nameof(ShowPagesDivider));
    }

    /// <summary>Opens the setting's page and shows it; it goes first in Recent.</summary>
    private void OpenResult(SettingResult? result)
    {
        if (result is null) return;
        S.SearchRecent = SettingsUsage.FormatRecent(SettingsUsage.AddRecent(SettingsUsage.ParseRecent(S.SearchRecent), result.Entry.Key));
        S.Save();
        if (Sections.FirstOrDefault(s => s.Key == result.Entry.Page) is { } page)
        {
            page.IsSelected = true;
            RevealRequested?.Invoke(result.Entry);
        }
        if (!IsSearching) RefreshResults();
    }

    /// <summary>Counted each time someone changes a setting on a Settings page (for Most Changed).</summary>
    public void NoteChanged(string page, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return;
        var counts = SettingsUsage.ParseCounts(S.SearchChanged);
        var key = page + "|" + title;
        counts[key] = counts.GetValueOrDefault(key) + 1;
        S.SearchChanged = SettingsUsage.FormatCounts(counts);
        S.Save();
    }

    public bool SearchShowRecent
    {
        get => S.SearchShowRecent;
        set => Apply(value, v => { S.SearchShowRecent = v; RefreshResults(); });
    }

    public bool SearchShowMostChanged
    {
        get => S.SearchShowMostChanged;
        set => Apply(value, v => { S.SearchShowMostChanged = v; RefreshResults(); });
    }

    /// <summary>Off = the search finds only exact words (no Similar Settings, and the page keeps only exact matches).</summary>
    public bool SearchShowSimilar
    {
        get => S.SearchShowSimilar;
        set => Apply(value, v => { S.SearchShowSimilar = v; RefreshResults(); });
    }

    private ICommand? _clearSearchHistory;
    /// <summary>Forgets Recent and Most Changed.</summary>
    public ICommand ClearSearchHistoryCommand => _clearSearchHistory ??= new RelayCommand(() =>
    {
        S.SearchRecent = "";
        S.SearchChanged = "";
        S.Save();
        RefreshResults();
    });
}
