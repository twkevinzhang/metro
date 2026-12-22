namespace OpenCity.Sim;

/// <summary>
/// Reverse-Dijkstra trees per destination cell: NextLink(from, dest) is O(1) after the tree is built.
/// Costs are travel seconds from current congestion; trees refresh when the congestion epoch moves.
/// </summary>
public sealed class Pathfinder : ITravelTimes
{
    /// <summary>Trees kept at once. With more destinations in use than this, every car would rebuild one at each step.</summary>
    public const int CacheCapacity = 4096;
    public const float SignalPenaltySeconds = 4f;
    /// <summary>However bad a jam is, a route through it is reckoned at no less than this, in metres per second.</summary>
    private const float SlowestSpeed = 2f;

    private readonly RoadNetwork _roads;
    private readonly Func<int, float> _linkSpeed;
    private readonly Dictionary<int, Tree> _cache = new();
    private readonly int[] _cellToNode = new int[Grid.CellCount];
    private int[] _nodeToCell = [];
    /// <summary>Roads into each node, one node after the other: where node n's begin, the node each comes from, the link, and what it costs.</summary>
    private int[] _into = [], _fromNode = [], _links = [];
    private float[] _costs = [];
    private int _costsEpoch = int.MinValue;
    private int _graphVersion = -1;
    private long _useCounter;
    private readonly PriorityQueue<int, float> _open = new();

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
    /// <summary>Whether all trees of an epoch go by the speeds at its start, which is faster; otherwise each goes by those of the moment it is built.</summary>
    public bool OneCostPerEpoch { get; set; }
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
        var s = Math.Max(SlowestSpeed, _linkSpeed(link));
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
        _into = new int[list.Count + 1];
        var from = new List<int>();
        var links = new List<int>();
        for (var n = 0; n < list.Count; n++)
        {
            // links u -> cell, where u = cell - offset(d)
            for (var d = 0; d < 4; d++)
            {
                var u = Grid.Neighbor(list[n], (d + 2) & 3);
                if (u < 0 || _roads.Lanes[u] == 0 || !_roads.LinkExists(RoadNetwork.LinkId(u, d))) continue;
                from.Add(_cellToNode[u]);
                links.Add(RoadNetwork.LinkId(u, d));
            }
            _into[n + 1] = links.Count;
        }
        (_fromNode, _links, _costs) = (from.ToArray(), links.ToArray(), new float[links.Count]);
        _costsEpoch = int.MinValue;
    }

    private void Price()
    {
        if (OneCostPerEpoch && _costsEpoch == Epoch) return;
        for (var i = 0; i < _links.Length; i++) _costs[i] = LinkCost(_links[i]);
        _costsEpoch = Epoch;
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
        Price();
        var n = _nodeToCell.Length;
        if (t.Next.Length != n) { t.Next = new int[n]; t.Dist = new float[n]; }
        Array.Fill(t.Next, -1);
        Array.Fill(t.Dist, float.PositiveInfinity);
        var pq = _open;
        pq.Clear();
        var d0 = _cellToNode[destCell];
        t.Dist[d0] = 0;
        pq.Enqueue(d0, 0);
        while (pq.TryDequeue(out var node, out var dist))
        {
            if (dist > t.Dist[node]) continue;
            for (var i = _into[node]; i < _into[node + 1]; i++)
            {
                var nd = dist + _costs[i];
                var un = _fromNode[i];
                if (nd >= t.Dist[un]) continue;
                t.Dist[un] = nd;
                t.Next[un] = _links[i];
                pq.Enqueue(un, nd);
            }
        }
        t.Epoch = Epoch;
    }
}
