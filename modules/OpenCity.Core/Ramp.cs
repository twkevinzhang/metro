namespace OpenCity.Sim;

/// <summary>
/// A ramp between the ground and the deck, named by the road cell it begins at and the way it is driven. At the side: one lane, one
/// way, within the row of the road itself, from the street's inner lane to the deck's outermost or back. Otherwise it carries on a
/// road that ends, both ways.
/// </summary>
public readonly record struct Ramp(Int2 Start, Dir4 Way, bool Down, bool Side, byte Lanes = Interchange.RampLanes)
{
    /// <summary>How many of the cells of one at the side need the street under them, from its lower end on; the others may hang over open ground.</summary>
    public const int OnStreet = 2;

    /// <summary>Cells it takes up; at the side they are those of the road, from the one it leaves to the one it joins.</summary>
    public const int Length = 4;

    private Int2 Step => Dirs.Offsets[(int)Way];
    private Int2 First => Side ? Start : Start + Step;

    /// <summary>A cell of it, 0 the first; beyond the last the road goes on that a straight one leads to.</summary>
    public Int2 Cell(int k) => First + new Int2(Step.X * k, Step.Y * k);
    public Int2 End => Cell(Side ? Length - 1 : Length);
    public IEnumerable<Int2> Cells => Enumerable.Range(0, Length).Select(Cell);
    public bool Covers(Int2 c) => Cells.Contains(c);

    /// <summary>The cells of one at the side from its lower end up.</summary>
    public IEnumerable<Int2> Upwards => Down ? Cells.Reverse() : Cells;

    /// <summary>The roads it leads from and to; both have to lie on the map.</summary>
    public int From => Down ? RoadNetwork.Deck(Grid.Index(Start)) : Grid.Index(Start);
    public int To => Down ? Grid.Index(End) : RoadNetwork.Deck(Grid.Index(End));

    /// <summary>Height above the ground at a place on it.</summary>
    public float Height(float x, float z)
    {
        var on = (x / Grid.CellMeters - First.X - 0.5f) * Step.X + (z / Grid.CellMeters - First.Y - 0.5f) * Step.Y;
        return HeightAt(on * Grid.CellMeters);
    }

    /// <summary>The same so many metres on from the middle of its first cell.</summary>
    public float HeightAt(float on)
    {
        // one at the side runs from the middle of its first cell to that of its last, and level at first, while it parts from the road or joins it
        const float level = 6;
        var (from, to) = Side ? (level, (Length - 1) * Grid.CellMeters - level) : (-Grid.CellMeters / 2, (Length - 0.5f) * Grid.CellMeters);
        var t = Math.Clamp((on - from) / (to - from), 0, 1);
        if (!Down) t = 1 - t;
        return Interchange.DeckHeight * (1 - t * t * (3 - 2 * t));
    }
}

public sealed partial class RoadNetwork
{
    /// <summary>70 km/h.</summary>
    public const float DeckSpeed = 70 / 3.6f;

    private readonly List<Ramp> _ramps = [];
    /// <summary>For each road, one more than the index of the straight ramp it is part of; else 0.</summary>
    private readonly int[] _rampAt = new int[NodeCount];
    /// <summary>For each link that does not just lead to the next cell on its level: -1 if it leads nowhere, else one more than where to; else 0.</summary>
    private readonly int[] _wired = new int[LinkCount];
    /// <summary>For each link of a ramp at the side, one more than the index of the ramp; else 0.</summary>
    private readonly int[] _sideOn = new int[LinkCount];
    /// <summary>For each link beside such a ramp, and on it: where its lanes begin and end, metres right of the middle of the road.</summary>
    private readonly (float From, float To)[]?[] _tracks = new (float, float)[]?[LinkCount];
    /// <summary>What a road is to the ramps at the side: 1 between their ends, 2 at one of them.</summary>
    private readonly byte[] _beside = new byte[NodeCount];

    public IReadOnlyList<Ramp> Ramps => _ramps;

    /// <summary>The road on the deck over a cell; the one on the ground has the number of the cell itself.</summary>
    public static int Deck(int cell) => cell + Grid.CellCount;
    /// <summary>The place for a ramp beside the deck over a cell: one for each way.</summary>
    private static int Aside(int cell) => cell + 2 * Grid.CellCount;
    private static bool IsAside(int node) => node >= 2 * Grid.CellCount;
    public static bool IsDeck(int node) => node >= Grid.CellCount;
    public static int CellOf(int node) => node % Grid.CellCount;

    /// <summary>Whether a road is part of a ramp.</summary>
    public bool IsRamp(int node) => node >= 0 && (IsAside(node) ? Lanes[node] > 0 : _rampAt[node] != 0);
    /// <summary>The ramp a link is part of.</summary>
    public Ramp? RampOn(int link) => _sideOn[link] is > 0 and var i ? _ramps[i - 1] : null;
    /// <summary>The links along a ramp at the side, one less than it has cells.</summary>
    public int RampLink(Ramp r, int k)
    {
        var way = (int)r.Way;
        return k == 0 ? LinkId(r.From, (way + 1) & 3) : k == 1 ? LinkId(Aside(Grid.Index(r.Cell(1))), way) : LinkId(Aside(Grid.Index(r.Cell(2))), (way + 3) & 3);
    }
    /// <summary>The straight ramp that takes up a cell.</summary>
    public Ramp? RampAt(Int2 cell) => Grid.InBounds(cell) && _rampAt[Deck(Grid.Index(cell))] is > 0 and var i ? _ramps[i - 1] : null;
    /// <summary>The ramps at the side that go up or down over a cell, their ends included.</summary>
    public IEnumerable<Ramp> RampsBeside(Int2 cell) => _ramps.Where(r => r.Side && r.Covers(cell));
    /// <summary>Whether a deck or a ramp keeps buildings off a cell.</summary>
    public bool IsCovered(int cell) => Lanes[Deck(cell)] > 0;

    /// <summary>Whether a road leads past a ramp at its side, so that nothing beside it can be reached; or that ramp hangs over a cell without any road.</summary>
    public bool IsBeside(int node) => _beside[node] != 0;
    /// <summary>Whether lanes part or meet here for a ramp at the side: nobody crosses, and everybody goes straight on.</summary>
    public bool Parts(int node) => _beside[node] == 2;

    /// <summary>Which way a link is driven. For all but the first and the last of a ramp at the side that is what its number says.</summary>
    public int Way(int link) => _sideOn[link] is > 0 and var i ? (int)_ramps[i - 1].Way : link & 3;

    /// <summary>Whether the lanes of a link do not all keep to one line, or not to that of any road.</summary>
    public bool Drifts(int link) => _tracks[link] is not null;

    /// <summary>The road, or the place for one, that lies next to another in a direction; -1 off the map and where a ramp is closed.</summary>
    public int Neighbor(int node, int dir)
    {
        var wired = _wired[node * 4 + dir];
        if (wired != 0) return wired < 0 ? -1 : wired - 1;
        if (node < Grid.CellCount) return Grid.Neighbor(node, dir);
        if (IsAside(node)) return -1;
        return Grid.Neighbor(node - Grid.CellCount, dir) is >= 0 and var cell ? Deck(cell) : -1;
    }

    /// <summary>Which vehicles one on this link can touch: only those it shares a bit with. Where a ramp meets a road it is on that road's level.</summary>
    public int Planes(int link)
    {
        const int over = 1, under = 2, ground = over | under, deck = 4;
        int from = link >> 2, to = LinkTo(link);
        if (_slopes[from] is not null || SlopeAt(to) is not null)
            return SlopeAt(to) is null ? IsDeck(to) ? deck : ground : _slopes[from] is null ? IsDeck(from) ? deck : ground : ground | deck;
        if (!IsDeck(from) && !IsRamp(to)) return _levels[link] switch { > 0 => over, < 0 => under, _ => ground };
        if (IsRamp(from) && IsRamp(to)) return ground | deck;
        return IsRamp(from) && to >= 0 && !IsDeck(to) || !IsDeck(from) ? ground : deck;
    }

    /// <summary>Whether a link lies above the ground anywhere.</summary>
    public bool Rises(int link) => IsDeck(link >> 2) || _levels[link] > 0 || IsRamp(LinkTo(link)) || SlopeAt(LinkTo(link)) is not null;

    /// <summary>Height above the ground of a place on a link.</summary>
    public float Height(int link, float x, float z)
    {
        int from = link >> 2, to = LinkTo(link);
        if (RampOn(link) is { } beside) return beside.Height(x, z);
        if (_slopes[from] is not null || SlopeAt(to) is not null)
        {
            // each half of it lies in the cell of one of its ends
            var a = Grid.FromIndex(from);
            float dx = x - (a.X + 0.5f) * Grid.CellMeters, dz = z - (a.Y + 0.5f) * Grid.CellMeters;
            var at = to >= 0 && Math.Max(Math.Abs(dx), Math.Abs(dz)) > Grid.CellMeters / 2f ? to : from;
            return _slopes[at] is { } slope ? slope.Height(x, z) : IsDeck(at) ? Interchange.DeckHeight : 0;
        }
        // where a ramp at the side has come to its end, a link of the road leads back to it that nobody drives: that one is the road's
        if (_rampAt[from] != 0) return _ramps[_rampAt[from] - 1].Height(x, z);
        if (to >= 0 && _rampAt[to] != 0) return _ramps[_rampAt[to] - 1].Height(x, z);
        return IsDeck(from) ? Interchange.DeckHeight : Lifted(link, x, z);
    }

    /// <summary>Height above the ground of the middle of a road.</summary>
    public float HeightOf(int node)
    {
        var c = Grid.FromIndex(node);
        float x = (c.X + 0.5f) * Grid.CellMeters, z = (c.Y + 0.5f) * Grid.CellMeters;
        return RampThrough(node) is { } ramp ? ramp.Height(x, z) : Height(LinkId(node, 0), x, z);
    }

    /// <summary>Metres that a road lies to the right of the middle of the others in its row: none but a ramp at the side does.</summary>
    public float AsideBy(int node) => RampThrough(node) is { } ramp ? Lateral(RampLink(ramp, 1), 0, 0) : 0;

    private Ramp? RampThrough(int node) => IsAside(node) ? Enumerable.Range(0, 4).Select(d => RampOn(LinkId(node, d))).FirstOrDefault(r => r is not null) : null;

    /// <summary>
    /// Whether a ramp at the side runs up the middle of the road: there is no deck over it, which begins only where it ends.
    /// </summary>
    public bool InTheMiddle(Ramp r) => r.Side && !IsCovered(Grid.Index(r.Cell(1))) && !IsCovered(Grid.Index(r.Cell(2)));

    /// <summary>
    /// Whether cars can drive along a ramp in its own direction, and back: neither against a one-way road at either end or beside it.
    /// Nobody ever drives back along one at the side.
    /// </summary>
    /// <param name="ways">Which way each road would be driven, -1 for both; as it is when left out.</param>
    public (bool On, bool Back) Runs(Ramp r, Func<int, sbyte>? ways = null)
    {
        ways ??= node => OneWay[node];
        sbyte way = (sbyte)r.Way, against = (sbyte)r.Way.Opposite();
        if (r.Side)
        {
            var roads = r.Cells.SelectMany(c => new[] { Grid.Index(c), Deck(Grid.Index(c)) });
            // where it comes from, and where it leads on to
            var beyond = new[] { Neighbor(r.From, against), Neighbor(r.To, way) }.Where(node => node >= 0);
            return (roads.Concat(beyond).All(node => ways(node) != against), false);
        }
        var (intoFrom, outOfFrom) = Ends(r.From, way);
        var (intoTo, outOfTo) = Ends(r.To, against);
        return (intoFrom && outOfTo && ways(r.From) != against && ways(r.To) != against, intoTo && outOfFrom && ways(r.From) != way && ways(r.To) != way);

        // whether one gets to a road, and away from it, other than by the ramp; a road by itself is as good as both
        (bool In, bool Out) Ends(int node, int ramp)
        {
            bool alone = true, into = false, away = false;
            for (var d = 0; d < 4; d++)
            {
                if (d == ramp || Neighbor(node, d) is not (>= 0 and var next) || Lanes[next] == 0 && ways(next) < 0) continue;
                var back = (d + 2) & 3;
                alone = false;
                into |= ways(node) != d && ways(next) != d;
                away |= ways(node) != back && ways(next) != back;
            }
            return (alone || into, alone || away);
        }
    }

    /// <summary>To be told when roads have been turned: lanes begin or end beside a ramp then, and a straight one is driven as the roads it joins are.</summary>
    internal void RampsFollow()
    {
        if (_ramps.Count > 0) Wire();
    }

    /// <summary>Lanes each way that a deck keeps beside a ramp: one of three makes way for it, else all but the innermost.</summary>
    public int KeptBeside(Ramp r) => !InTheMiddle(r) && Narrowest(r, true) > 2 ? 2 : 1;

    /// <summary>Lanes each way where one of the two roads along a ramp has the fewest.</summary>
    private int Narrowest(Ramp r, bool deck) =>
        Math.Max(1, r.Cells.Select(c => (int)Lanes[deck ? Deck(Grid.Index(c)) : Grid.Index(c)]).Where(n => n > 0).DefaultIfEmpty(2).Min() / 2);

    internal void AddRamp(Ramp ramp)
    {
        _ramps.Add(ramp);
        if (!ramp.Side)
            foreach (var c in ramp.Cells) Lay(Deck(Grid.Index(c)), ramp.Lanes);
        Wire();
    }

    internal void RemoveRamp(Ramp ramp)
    {
        if (!_ramps.Remove(ramp)) return;
        if (!ramp.Side)
            foreach (var c in ramp.Cells) Lay(Deck(Grid.Index(c)), 0);
        Wire();
    }

    /// <summary>Closes the ramps off from what lies beside them, joins them to the roads at their ends, and finds where the lanes there run.</summary>
    private void Wire()
    {
        _rewiring = true;
        Array.Clear(_wired);
        Array.Clear(_rampAt);
        Array.Clear(_sideOn);
        Array.Clear(_tracks);
        Array.Clear(_beside);
        for (var c = 2 * Grid.CellCount; c < NodeCount; c++)
            if (Lanes[c] > 0) Lay(c, 0);
        WallRamps();
        WallRings();
        for (var i = 0; i < _ramps.Count; i++)
        {
            if (_ramps[i].Side) continue;
            foreach (var c in _ramps[i].Cells)
            {
                var node = Deck(Grid.Index(c));
                _rampAt[node] = i + 1;
                for (var d = 0; d < 4; d++) Close(node, d);
            }
        }
        foreach (var r in _ramps)
        {
            if (!r.Side) continue;
            for (var k = 0; k < Ramp.Length; k++)
                foreach (var node in new[] { Grid.Index(r.Cell(k)), Deck(Grid.Index(r.Cell(k))) })
                {
                    Close(node, ((int)r.Way + 1) & 3);
                    Close(node, ((int)r.Way + 3) & 3);
                }
        }
        for (var i = 0; i < _ramps.Count; i++)
        {
            var r = _ramps[i];
            int way = (int)r.Way, right = (way + 1) & 3, left = (way + 3) & 3;
            if (!r.Side)
            {
                for (var k = 1; k < Ramp.Length; k++) Join(Deck(Grid.Index(r.Cell(k - 1))), way, Deck(Grid.Index(r.Cell(k))));
                Join(r.From, way, Deck(Grid.Index(r.Cell(0))));
                Join(Deck(Grid.Index(r.Cell(Ramp.Length - 1))), way, r.To);
                continue;
            }
            int one = Aside(Grid.Index(r.Cell(1))), two = Aside(Grid.Index(r.Cell(2)));
            Lay(one, Interchange.RampLanes);
            Lay(two, Interchange.RampLanes);
            Join(r.From, right, one);
            Join(one, way, two);
            Join(two, left, r.To);
            for (var k = 0; k < Ramp.Length - 1; k++) _sideOn[RampLink(r, k)] = i + 1;
        }
        foreach (var r in _ramps)
        {
            if (r.Side)
            {
                Track(r);
                continue;
            }
            var way = Runs(r) switch { (true, false) => (sbyte)r.Way, (false, true) => (sbyte)r.Way.Opposite(), _ => (sbyte)-1 };
            foreach (var c in r.Cells) OneWay[Deck(Grid.Index(c))] = way;
        }
        Widen();
        Version++;
        _rewiring = false;

        void Join(int from, int dir, int to)
        {
            _wired[LinkId(from, dir)] = to + 1;
            _wired[LinkId(to, (dir + 2) & 3)] = from + 1;
        }
    }

    private void Close(int node, int d)
    {
        _wired[LinkId(node, d)] = -1;
        if (Grid.Neighbor(CellOf(node), d) is >= 0 and var beside) _wired[LinkId(IsDeck(node) ? Deck(beside) : beside, (d + 2) & 3)] = -1;
    }

    /// <summary>Metres right of the middle of a road at which the lanes of a street run, the innermost first.</summary>
    private static float LaneAt(int lane) => LaneWidth / 2 + lane * LaneWidth;

    /// <summary>
    /// Shares out the width of the road beside a ramp: the deck keeps its inner lane, the ramp has the place next to it, and the
    /// street what is left on either side. In the middle of the road the ramp has the innermost place. A deck of six lanes keeps
    /// two each way and the ramp has the outermost place, down to the street's outer lane: beyond it there is no room to pass.
    /// </summary>
    private void Track(Ramp r)
    {
        int way = (int)r.Way, right = (way + 1) & 3;
        var middle = InTheMiddle(r);
        var at = Enumerable.Range(0, Ramp.Length).Select(k => Grid.Index(r.Cell(k))).ToArray();
        int street = Narrowest(r, false), deck = Narrowest(r, true), kept = KeptBeside(r), place = middle ? 0 : kept;
        var outer = place == 2;
        // the lane of either road that leads on to it or that it leads to
        int below = outer ? street - 1 : middle || street < 3 ? 0 : 1, above = middle ? 0 : deck - 1;

        int leaves = r.Down ? above : below, joins = r.Down ? below : above;
        // beside the only lane it comes down, or up, next to that; who joins whom is settled where they meet
        var alone = (r.Down ? street : deck) == 1;
        var first = LinkId(r.From, right);
        var second = LinkId(LinkTo(first), way);
        _tracks[first] = [(LaneAt(leaves), LaneAt(place))];
        _tracks[second] = [(LaneAt(place), LaneAt(place))];
        _tracks[LinkId(LinkTo(second), (way + 3) & 3)] = [(LaneAt(place), LaneAt(alone ? Math.Min(place, 1) : joins))];

        // what stays on the street, and where it passes
        var stays = street == 1 ? [0] : Enumerable.Range(0, street).Where(l => l != below).ToArray();
        var room = Enumerable.Range(0, MaxLanes / 2).Where(p => p != place).ToArray();
        // under the deck where it need not go round
        if (!middle && !outer && street == 2) room = room[1..];
        for (var k = 0; k < Ramp.Length - 1; k++)
        {
            Beside(LinkId(at[k], way), [.. stays.Select((lane, i) => (
                LaneAt(k == 0 ? lane : room[i]),
                LaneAt(k == Ramp.Length - 2 && !(r.Down && street == 1) ? lane : room[i])))]);
            if (!middle) Beside(LinkId(Deck(at[k]), way), [.. Enumerable.Range(0, kept).Select(lane => (LaneAt(lane), LaneAt(lane)))]);
        }
        for (var k = 0; k < Ramp.Length; k++)
            foreach (var node in new[] { at[k], Deck(at[k]) })
                if (!IsDeck(node) || Lanes[node] > 0 && (!middle || node == r.From || node == r.To)) _beside[node] = Math.Max(_beside[node], (byte)(k is 0 or Ramp.Length - 1 ? 2 : 1));

        void Beside(int link, (float, float)[] lanes)
        {
            if (LinkExists(link)) _tracks[link] = lanes;
        }
    }
}
