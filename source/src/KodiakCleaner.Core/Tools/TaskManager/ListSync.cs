using System.Collections.ObjectModel;

namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>Brings a shown list in line with a new order using removes, moves and inserts, never a reset: a table keeps its
/// highlighted rows and scroll position while the Task Manager re-sorts every 5 seconds.</summary>
public static class ListSync
{
    public static void Apply<T>(ObservableCollection<T> shown, IReadOnlyList<T> target) where T : class
    {
        var wanted = new HashSet<T>(target, ReferenceEqualityComparer.Instance);
        for (int i = shown.Count - 1; i >= 0; i--)
            if (!wanted.Contains(shown[i])) shown.RemoveAt(i);
        for (int i = 0; i < target.Count; i++)
        {
            if (i < shown.Count && ReferenceEquals(shown[i], target[i])) continue;
            int at = -1;
            for (int j = i + 1; j < shown.Count; j++)
                if (ReferenceEquals(shown[j], target[i])) { at = j; break; }
            if (at >= 0) shown.Move(at, i);
            else shown.Insert(i, target[i]);
        }
    }
}
