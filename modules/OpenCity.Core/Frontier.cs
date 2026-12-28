namespace OpenCity.Sim;

/// <summary>
/// The nodes a search has yet to look at, the nearest next. It hands out equals in the very order that
/// <see cref="PriorityQueue{TElement, TPriority}"/> does, which decides between ways that take equally long, but does without its
/// generic comparisons: those are what a search spends most of its time on where code is interpreted, as in a browser.
/// </summary>
internal sealed class Frontier
{
    private int[] _nodes = new int[256];
    private float[] _dists = new float[256];
    private int _count;

    public void Clear() => _count = 0;

    public void Add(int node, float dist)
    {
        if (_count == _nodes.Length)
        {
            Array.Resize(ref _nodes, _count * 2);
            Array.Resize(ref _dists, _count * 2);
        }
        int[] nodes = _nodes;
        float[] dists = _dists;
        var at = _count++;
        while (at > 0)
        {
            var parent = (at - 1) >> 2;
            var above = dists[parent];
            if (dist >= above) break;
            nodes[at] = nodes[parent];
            dists[at] = above;
            at = parent;
        }
        nodes[at] = node;
        dists[at] = dist;
    }

    public bool TryTake(out int node, out float dist)
    {
        if (_count == 0)
        {
            (node, dist) = (0, 0);
            return false;
        }
        int[] nodes = _nodes;
        float[] dists = _dists;
        node = nodes[0];
        dist = dists[0];
        var count = --_count;
        if (count == 0) return true;
        // the last one sinks from the top
        var last = dists[count];
        int at = 0, child;
        while ((child = (at << 2) + 1) < count)
        {
            var least = dists[child];
            var next = child;
            var end = Math.Min(child + 4, count);
            while (++next < end)
            {
                var one = dists[next];
                if (one >= least) continue;
                least = one;
                child = next;
            }
            if (last <= least) break;
            nodes[at] = nodes[child];
            dists[at] = least;
            at = child;
        }
        nodes[at] = nodes[count];
        dists[at] = last;
        return true;
    }
}
