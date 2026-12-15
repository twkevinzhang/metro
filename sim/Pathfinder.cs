namespace OpenCity.Sim;

/// <summary>
/// Reverse-Dijkstra trees per destination cell: NextLink(from, dest) is O(1) after the tree is built.
/// Costs are travel seconds from current congestion; trees refresh when the congestion epoch moves.
/// </summary>
public sealed class Pathfinder
{
    /// <summary>Trees kept at once. With more destinations in use than this, every car would rebuild one at each step.</summary>
    public const int CacheCapacity = 4096;
    public const float SignalPenaltySeconds = 4f;

    private readonly RoadNetwork _roads;
    private readonly Func<int, float> _linkSpeed;
    private readonly Dictionary<int, Tree> _cache = new();
    private readonly int[] _cellToNode = new int[Grid.CellCount];
    private int[] _nodeToCell = [];
    private int _graphVersion = -1;
    private long _useCounter;

    private sealed class Tree
    {
        public int[] Next = [];
        public float[] Dist = [];
        public int Epoch;
        public long LastUse;
    }

    public Pathfinder(RoadNetwork roads, Func<int, float> linkSpeed)
    {
        _roads = roads;
        _linkSpeed = linkSpeed;
    }

    public int Epoch { get; set; }
    public int TreesBuilt { get; private set; }

    /// <summary>Link to take from <paramref name="fromCell"/> toward <paramref name="destCell"/>, or -1 if unreachable.</summary>
    public int NextLink(int fromCell, int destCell)
    {
        var t = GetTree(destCell);
        if (t is null) return -1;
        var n = _cellToNode[fromCell];
        return n < 0 ? -1 : t.Next[n];
    }

    /// <summary>Estimated travel seconds, or +inf.</summary>
    public float TravelSeconds(int fromCell, int destCell)
    {
        if (fromCell == destCell) return 0;
        var t = GetTree(destCell);
        if (t is null) return float.PositiveInfinity;
        var n = _cellToNode[fromCell];
        return n < 0 ? float.PositiveInfinity : t.Dist[n];
    }

    public float LinkCost(int link)
    {
        var s = Math.Max(2f, _linkSpeed(link));
        var cost = RoadNetwork.LinkLength / s;
        return _roads.IsIntersection(RoadNetwork.LinkTo(link)) ? cost + SignalPenaltySeconds : cost;
    }

    private void EnsureGraph()
    {
        if (_graphVersion == _roads.Version) return;
        _graphVersion = _roads.Version;
        _cache.Clear();
        Array.Fill(_cellToNode, -1);
        var list = new List<int>(_roads.RoadCellCount);
        for (var c = 0; c < Grid.CellCount; c++)
        {
            if (_roads.Lanes[c] == 0) continue;
            _cellToNode[c] = list.Count;
            list.Add(c);
        }
        _nodeToCell = list.ToArray();
    }

    private Tree? GetTree(int destCell)
    {
        EnsureGraph();
        if (destCell < 0 || _cellToNode[destCell] < 0) return null;
        if (!_cache.TryGetValue(destCell, out var t))
        {
            if (_cache.Count >= CacheCapacity) Evict();
            t = new Tree { Epoch = int.MinValue };
            _cache[destCell] = t;
        }
        if (t.Epoch != Epoch) Build(t, destCell);
        t.LastUse = ++_useCounter;
        return t;
    }

    private void Evict()
    {
        var victim = -1;
        var oldest = long.MaxValue;
        foreach (var (k, v) in _cache)
            if (v.LastUse < oldest) { oldest = v.LastUse; victim = k; }
        _cache.Remove(victim);
    }

    private void Build(Tree t, int destCell)
    {
        TreesBuilt++;
        var n = _nodeToCell.Length;
        if (t.Next.Length != n) { t.Next = new int[n]; t.Dist = new float[n]; }
        Array.Fill(t.Next, -1);
        Array.Fill(t.Dist, float.PositiveInfinity);
        var pq = new PriorityQueue<int, float>();
        var d0 = _cellToNode[destCell];
        t.Dist[d0] = 0;
        pq.Enqueue(d0, 0);
        while (pq.TryDequeue(out var node, out var dist))
        {
            if (dist > t.Dist[node]) continue;
            var cell = _nodeToCell[node];
            // incoming links u -> cell, where u = cell - offset(d)
            for (var d = 0; d < 4; d++)
            {
                var u = Grid.Neighbor(cell, (d + 2) & 3);
                if (u < 0 || _roads.Lanes[u] == 0) continue;
                var link = RoadNetwork.LinkId(u, d);
                if (!_roads.LinkExists(link)) continue;
                var nd = dist + LinkCost(link);
                var un = _cellToNode[u];
                if (nd < t.Dist[un])
                {
                    t.Dist[un] = nd;
                    t.Next[un] = link;
                    pq.Enqueue(un, nd);
                }
            }
        }
        t.Epoch = Epoch;
    }
}
