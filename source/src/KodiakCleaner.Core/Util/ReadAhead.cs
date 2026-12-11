namespace KodiakCleaner.Core.Util;

/// <summary>
/// Works through a list in order while the next few items that may run alongside it are already being read (speed review,
/// Ted 2026-12-11): the Cleaner's Analyze used to read one item's folders, wait, then read the next. Each item's result still comes
/// back in the list's order, so the page, its report and the Time Guide see the same steps as before, only sooner.
/// </summary>
/// <remarks>Only items <c>alongside</c> allows are read early (plain file items); anything else runs only when its turn comes.</remarks>
public sealed class ReadAhead<T> : IDisposable
{
    /// <summary>How many items are read at once: enough to keep a drive busy, few enough not to crowd a hard drive.</summary>
    public const int DefaultWidth = 4;

    private readonly IReadOnlyList<T> _items;
    private readonly Func<T, bool> _alongside;
    private readonly Action<T> _work;
    private readonly int _width;
    private readonly CancellationToken _ct;
    private readonly Task?[] _started;
    private readonly bool[] _taken;

    public ReadAhead(IReadOnlyList<T> items, Func<T, bool> alongside, Action<T> work, CancellationToken ct = default, int width = DefaultWidth)
    {
        _items = items;
        _alongside = alongside;
        _work = work;
        _width = Math.Max(1, width);
        _ct = ct;
        _started = new Task?[items.Count];
        _taken = new bool[items.Count];
    }

    /// <summary>
    /// Item <paramref name="index"/>'s turn: starts reading the items after it that may run alongside, and returns item
    /// <paramref name="index"/>'s own work when it was already started (wait for it), or null when the caller runs it now.
    /// </summary>
    public Task? Take(int index)
    {
        _taken[index] = true;
        for (int j = index + 1; j < _items.Count && j < index + _width; j++)
        {
            if (_started[j] is null && _alongside(_items[j]))
            {
                var item = _items[j];
                _started[j] = Task.Run(() => _work(item), _ct);
            }
        }
        return _started[index];
    }

    /// <summary>How many items are being read or were read early but not taken yet (for tests).</summary>
    public int Waiting => _started.Where((t, i) => t is not null && !_taken[i]).Count();

    /// <summary>Items read early but never taken (the run was stopped): their errors are looked at here, so none is left unseen.</summary>
    public void Dispose()
    {
        for (int i = 0; i < _started.Length; i++)
        {
            if (_started[i] is { } t && !_taken[i])
                t.ContinueWith(static x => _ = x.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        }
    }
}
