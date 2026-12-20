using System.Collections.ObjectModel;
using System.Windows.Input;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.App.ViewModels;

/// <summary>Settings > General > Game Mode (Ted, 2026-12-20, from Kodiak Snap): one switch, the details as sub-settings.</summary>
public sealed partial class SettingsViewModel
{
    public bool GameModeOn
    {
        get => S.GameMode;
        set
        {
            Apply(value, v => S.GameMode = v);
            ActivityLog.Write("Game Mode", value ? "Turned on." : "Turned off.");
        }
    }

    public bool GameModeFullScreen
    {
        get => S.GameModeFullScreen;
        set => Apply(value, v => S.GameModeFullScreen = v);
    }

    public bool GameModeStores
    {
        get => S.GameModeStores;
        set => Apply(value, v => S.GameModeStores = v);
    }

    public ObservableCollection<string> GameModeAlways { get; } = new();
    public ObservableCollection<string> GameModeNever { get; } = new();
    public ICommand AddAlwaysGameCommand => _addAlwaysGame ??= new RelayCommand(() => AddGame(S.GameModeAlways, S.GameModeNever, "Always"));
    public ICommand AddNeverGameCommand => _addNeverGame ??= new RelayCommand(() => AddGame(S.GameModeNever, S.GameModeAlways, "Never"));
    public ICommand RemoveAlwaysGameCommand => _removeAlwaysGame ??= new RelayCommand<string>(n => RemoveGame(S.GameModeAlways, n, "Always"));
    public ICommand RemoveNeverGameCommand => _removeNeverGame ??= new RelayCommand<string>(n => RemoveGame(S.GameModeNever, n, "Never"));
    private ICommand? _addAlwaysGame, _addNeverGame, _removeAlwaysGame, _removeNeverGame;

    private void LoadGameLists()
    {
        GameModeAlways.Clear();
        foreach (var n in S.GameModeAlways.Order(StringComparer.CurrentCultureIgnoreCase)) GameModeAlways.Add(n);
        GameModeNever.Clear();
        foreach (var n in S.GameModeNever.Order(StringComparer.CurrentCultureIgnoreCase)) GameModeNever.Add(n);
    }

    /// <summary>Add Program: pick the game's (or player's) .exe; only its file name is kept, so it matches wherever it's installed.</summary>
    private void AddGame(List<string> list, List<string> other, string which)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = which == "Always" ? "Choose a Game" : "Choose a Program That Is Never a Game", Filter = "Programs (*.exe)|*.exe" };
        if (dialog.ShowDialog() != true || GameMode.Entry(dialog.FileName) is not { Length: > 0 } name) return;
        if (list.Contains(name, StringComparer.OrdinalIgnoreCase)) return;
        other.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)); // one list or the other
        list.Add(name);
        S.Save();
        ActivityLog.Write("Game Mode", $"Added {name} to {which} Count as Games.");
        LoadGameLists();
    }

    private void RemoveGame(List<string> list, string? name, string which)
    {
        if (name is null) return;
        list.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        S.Save();
        ActivityLog.Write("Game Mode", $"Removed {name} from {which} Count as Games.");
        LoadGameLists();
    }
}
