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
    /// <summary>The same along a street that has priority there, and across one.</summary>
    public const float ArterialPenaltySeconds = 2f, AcrossPenaltySeconds = 6f;
    /// <summary>Wait for a gap before a roundabout.</summary>
    public const float RoundaboutWaitSeconds = 2f;
    /// <summary>However bad a jam is, a route through it is reckoned at no less than this, in metres per second.</summary>
    private const float SlowestSpeed = 2f;

    private readonly RoadNetwork _roads;
    private readonly Func<int, float> _linkSpeed;
    private readonly bool _passesClosed, _passesWalkways;
    private readonly Dictionary<int, Tree> _cache = new();
    /// <summary>A cell's node; where it depends on the way one comes from which ways lead on, the first of four, one for each direction of coming.</summary>
    private readonly int[] _cellToNode = new int[RoadNetwork.NodeCount];
    private readonly bool[] _bound = new bool[RoadNetwork.NodeCount];
    private int _nodes;
    /// <summary>Roads into each node, one node after the other: where node n's begin, the node each comes from, the link, and what it costs.</summary>
    private int[] _into = [], _fromNode = [], _links = [];
    private float[] _costs = [];
    private int _costsEpoch = int.MinValue;
    private int _graphVersion = -1;
    private long _useCounter;
    private readonly Frontier _open = new();

    private sealed class Tree
    {
        public int[] Next = [];
        public float[] Dist = [];
        public int Epoch;
        public long LastUse;
    }

    /// <param name="passesClosed">Whether it leads over closed roads as if they were open.</param>
    /// <param name="passesWalkways">Whether it leads over the streets for people on foot too.</param>
    public Pathfinder(RoadNetwork roads, Func<int, float> linkSpeed, bool passesClosed = false, bool passesWalkways = false)
    {
        (_passesClosed, _passesWalkways) = (passesClosed, passesWalkways);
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
        var n = Quickest(t, fromCell);
        return n < 0 ? -1 : t.Next[n];
    }

    public int NextAfter(int link, int destCell)
    {
        var t = GetTree(destCell);
        if (t is null) return -1;
        var n = NodeAfter(link);
        return n < 0 ? -1 : t.Next[n];
    }

    /// <summary>Estimated travel seconds from the end of a link, for somebody who has just driven it, or +inf.</summary>
    public float SecondsAfter(int link, int destCell)
    {
        if (_roads.LinkTo(link) == destCell) return 0;
        var t = GetTree(destCell);
        if (t is null) return float.PositiveInfinity;
        var n = NodeAfter(link);
        return n < 0 ? float.PositiveInfinity : t.Dist[n];
    }

    /// <summary>The cells on the way from one to another, both included; as far as it goes where there is none.</summary>
    public void Way(int fromCell, int destCell, List<int> cells)
    {
        cells.Clear();
        cells.Add(fromCell);
        var (at, link) = (fromCell, -1);
        for (var guard = 0; at != destCell && guard < RoadNetwork.NodeCount; guard++)
        {
            link = link < 0 ? NextLink(at, destCell) : NextAfter(link, destCell);
            if (link < 0) return;
            cells.Add(at = _roads.LinkTo(link));
        }
    }

    private int NodeAfter(int link)
    {
        var cell = _roads.LinkTo(link);
        var n = _cellToNode[cell];
        return n >= 0 && _bound[cell] ? n + RoadNetwork.LinkDir(link) : n;
    }

    /// <summary>The node of a cell for somebody who starts there: whichever way he would best be going.</summary>
    private int Quickest(Tree t, int cell)
    {
        var n = _cellToNode[cell];
        if (n < 0 || !_bound[cell]) return n;
        var best = n;
        for (var d = 1; d < 4; d++)
            if (t.Dist[n + d] < t.Dist[best]) best = n + d;
        return best;
    }

    /// <summary>Estimated travel seconds, or +inf.</summary>
    public float TravelSeconds(int fromCell, int destCell)
    {
        if (fromCell == destCell) return 0;
        var t = GetTree(destCell);
        if (t is null) return float.PositiveInfinity;
        var n = Quickest(t, fromCell);
        return n < 0 ? float.PositiveInfinity : t.Dist[n];
    }

    public float LinkCost(int link)
    {
        if (!_passesClosed && _roads.ShutsOut(link)) return float.PositiveInfinity;
        if (!_passesWalkways && _roads.LeadsOffRoad(link)) return float.PositiveInfinity;
        var s = Math.Max(SlowestSpeed, _linkSpeed(link));
        var cost = RoadNetwork.LinkLength / s;
        return _roads.HasLights(_roads.LinkTo(link)) ? cost + LightsCost(link) : _roads.ComesToRoundabout(link) ? cost + RoundaboutWaitSeconds : cost;
    }

    /// <summary>What the lights at the end of a link cost: less where only this street has priority, more where only the one across has.</summary>
    private float LightsCost(int link)
    {
        var cell = _roads.LinkTo(link);
        if (cell >= Grid.CellCount || !_roads.ArterialsCount) return SignalPenaltySeconds;
        int priority = _roads.Arterial[cell], own = 1 << (_roads.Way(link) & 1);
        return priority is 0 or 3 ? SignalPenaltySeconds : priority == own ? ArterialPenaltySeconds : AcrossPenaltySeconds;
    }

    private void EnsureGraph()
    {
        if (_graphVersion == _roads.Version) return;
        _graphVersion = _roads.Version;
        _cache.Clear();
        Array.Fill(_cellToNode, -1);
        _roads.FindBound(_bound);
        // each node by its cell, and the direction one comes in by if that matters, else -1
        var list = new List<(int cell, int by)>(_roads.RoadCellCount);
        for (var c = 0; c < RoadNetwork.NodeCount; c++)
        {
            if (_roads.Lanes[c] == 0) continue;
            _cellToNode[c] = list.Count;
            if (!_bound[c]) list.Add((c, -1));
            else
                for (var d = 0; d < 4; d++) list.Add((c, d));
        }
        _nodes = list.Count;
        _into = new int[list.Count + 1];
        var from = new List<int>();
        var links = new List<int>();
        for (var n = 0; n < list.Count; n++)
        {
            // links u -> cell, where u = cell - offset(d)
            for (var d = 0; d < 4; d++)
            {
                if (list[n].by >= 0 && list[n].by != d) continue;
                var u = _roads.Neighbor(list[n].cell, (d + 2) & 3);
                if (u < 0 || _roads.Lanes[u] == 0 || !_roads.LinkExists(RoadNetwork.LinkId(u, d))) continue;
                var link = RoadNetwork.LinkId(u, d);
                if (!_bound[u]) Join(_cellToNode[u], link);
                else
                    for (var by = 0; by < 4; by++)
                        if (_roads.Neighbor(u, (by + 2) & 3) is >= 0 and var before && _roads.GoesOn(RoadNetwork.LinkId(before, by), link)) Join(_cellToNode[u] + by, link);
            }
            _into[n + 1] = links.Count;
        }

        void Join(int node, int link)
        {
            from.Add(node);
            links.Add(link);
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
        var n = _nodes;
        if (t.Next.Length != n) { t.Next = new int[n]; t.Dist = new float[n]; }
        Array.Fill(t.Next, -1);
        Array.Fill(t.Dist, float.PositiveInfinity);
        var pq = _open;
        pq.Clear();
        var d0 = _cellToNode[destCell];
        for (var k = 0; k < (_bound[destCell] ? 4 : 1); k++)
        {
            t.Dist[d0 + k] = 0;
            pq.Add(d0 + k, 0);
        }
        int[] into = _into, from = _fromNode, links = _links, next = t.Next;
        float[] costs = _costs, dists = t.Dist;
        while (pq.TryTake(out var node, out var dist))
        {
            if (dist > dists[node]) continue;
            for (int i = into[node], end = into[node + 1]; i < end; i++)
            {
                var nd = dist + costs[i];
                var un = from[i];
                if (nd >= dists[un]) continue;
                dists[un] = nd;
                next[un] = links[i];
                pq.Add(un, nd);
            }
        }
        t.Epoch = Epoch;
    }
}
