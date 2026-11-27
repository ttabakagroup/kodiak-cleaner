namespace KodiakCleaner.Core.Tools.TaskManager;

/// <summary>One process in the tree, with the processes it started below it.</summary>
public sealed class ProcessNode<T>
{
    public ProcessNode(T item) => Item = item;
    public T Item { get; }
    public ProcessNode<T>? Parent { get; internal set; }
    public List<ProcessNode<T>> Children { get; } = new();
    public int Depth { get; internal set; }
}

/// <summary>
/// Builds the parent and child tree of the Task Manager (Ted, 2026-11-27). Windows reuses process numbers, so a parent only counts
/// when it started before its child: a process whose parent has closed (and whose number now belongs to something newer) sits
/// at the top instead of under a stranger. Brothers and sisters are A to Z by name (Ted's rule), then by number.
/// </summary>
public static class ProcessTree
{
    public static List<ProcessNode<T>> Build<T>(IEnumerable<T> items, Func<T, int> pid, Func<T, int> parentPid,
        Func<T, long> created, Func<T, string> name)
    {
        var nodes = items.Select(i => new ProcessNode<T>(i)).ToList();
        var byPid = new Dictionary<int, ProcessNode<T>>();
        foreach (var n in nodes) byPid.TryAdd(pid(n.Item), n);
        var roots = new List<ProcessNode<T>>();
        foreach (var n in nodes)
        {
            var parentId = parentPid(n.Item);
            if (parentId != pid(n.Item) && pid(n.Item) != 0 && byPid.TryGetValue(parentId, out var p) && p != n &&
                IsOlder(created(p.Item), created(n.Item)) && !IsAncestor(n, p))
            {
                n.Parent = p;
                p.Children.Add(n);
            }
            else roots.Add(n);
        }
        var order = Comparer<ProcessNode<T>>.Create((a, b) =>
        {
            var c = string.Compare(name(a.Item), name(b.Item), StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : pid(a.Item).CompareTo(pid(b.Item));
        });
        void Sort(List<ProcessNode<T>> list, int depth)
        {
            list.Sort(order);
            foreach (var n in list)
            {
                n.Depth = depth;
                Sort(n.Children, depth + 1);
            }
        }
        Sort(roots, 0);
        return roots;
    }

    /// <summary>A start time of 0 means Windows didn't say (System, Idle): those are always older.</summary>
    private static bool IsOlder(long parent, long child) => parent == 0 || child == 0 || parent <= child;

    /// <summary>Guards against loops when two processes name each other (it happens with reused numbers).</summary>
    private static bool IsAncestor<T>(ProcessNode<T> node, ProcessNode<T> candidateParent)
    {
        for (var p = candidateParent; p is not null; p = p.Parent)
            if (p == node) return true;
        return false;
    }

    /// <summary>Every process below <paramref name="node"/>, deepest first, then the node itself: the order End Process Tree
    /// ends them, so a parent can't start a replacement for a child that was just ended.</summary>
    public static List<T> EndOrder<T>(ProcessNode<T> node)
    {
        var list = new List<T>();
        void Walk(ProcessNode<T> n)
        {
            foreach (var c in n.Children) Walk(c);
            list.Add(n.Item);
        }
        Walk(node);
        return list;
    }

    /// <summary>Depth-first list of the tree as shown: a collapsed process hides everything below it.</summary>
    public static IEnumerable<ProcessNode<T>> Flatten<T>(IEnumerable<ProcessNode<T>> roots, Func<T, bool> expanded)
    {
        foreach (var n in roots)
        {
            yield return n;
            if (n.Children.Count > 0 && expanded(n.Item))
                foreach (var c in Flatten(n.Children, expanded)) yield return c;
        }
    }
}
