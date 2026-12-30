namespace OpenCity.Sim;

/// <summary>
/// Where people can cross a street: at the junctions, beside bus stops, now and then along a stretch without either, and wherever
/// the player has laid a crosswalk; but not where the player has taken one away.
/// </summary>
public sealed class Crossings(RoadNetwork roads)
{
    /// <summary>Cells of street from one crossing to the next, about.</summary>
    public const int Apart = 5;
    /// <summary>A crossing closer ahead than this makes another one pointless.</summary>
    private const int TooClose = 3;
    /// <summary>Metres from the middle of the stop line back to the middle of the crosswalk before it.</summary>
    private const float BeforeLine = 1.95f;
    /// <summary>Metres from the middle of the last cell of a street to the middle of the crosswalk before a roundabout.</summary>
    public const float BeforeRoundabout = 9.3f;

    private readonly bool[] _midway = new bool[Grid.CellCount];
    private readonly HashSet<int> _placed = [], _taken = [], _bridges = [];
    /// <summary>Where a footbridge over the highway leads: from the end of a walkway, by <c>cell * 4 + direction</c>, to the one across.</summary>
    private readonly Dictionary<int, int> _spans = [];

    /// <summary>Cells where the player has laid a crossing, and those where one that came by itself was taken away.</summary>
    public IReadOnlyCollection<int> Placed => _placed;
    public IReadOnlyCollection<int> Taken => _taken;

    /// <summary>Cells the player has built a footbridge over.</summary>
    public IReadOnlyCollection<int> Bridges => _bridges;
    public bool Bridge(int cell) => _bridges.Count > 0 && _bridges.Contains(cell);

    /// <summary>The walkway on the other side of a highway that a footbridge leads to from here, or -1.</summary>
    public int Across(int cell, int arm) => _spans.Count > 0 && _spans.TryGetValue(cell * 4 + arm, out var to) ? to : -1;

    /// <summary>Goes up each time they have been laid afresh.</summary>
    public int Version { get; private set; }

    /// <summary>Whether a crossing lies across the middle of this stretch of street.</summary>
    public bool Midway(int cell) => _midway[cell];

    /// <summary>Whether a straight end of a street leads to a roundabout that way: people cross it there, not on the roundabout.</summary>
    public bool LeadsToRoundabout(int cell, int arm) =>
        !RoadNetwork.IsDeck(cell) && roads.IsRoad(cell) && !roads.IsRing(cell) && !roads.IsIntersection(cell) && !roads.IsBend(cell, out _, out _)
        && roads.Neighbor(cell, arm) is >= 0 and var next && (roads.IsSmallRoundabout(next) || roads.IsRingJoint(next));

    /// <summary>Metres from the middle of a junction, or of the last cell before a roundabout, to the middle of the crosswalk over one of its arms, or null when there is none.</summary>
    public float? OnArm(int cell, int arm) =>
        // people step on to a walkway wherever they like
        roads.WalkwayCells > 0 && (roads.Walkway[cell] || roads.Neighbor(cell, arm) is >= 0 and var walkway && roads.Walkway[walkway]) ? null
        : LeadsToRoundabout(cell, arm) ? BeforeRoundabout
        : roads.IsSmallRoundabout(cell) || roads.IsMerge(cell) || roads.Neighbor(cell, arm) is var next && (next < 0 || roads.Highway[next] || RoadNetwork.IsDeck(next)) ? null
            : roads.PaintedStopLine(cell, arm) - BeforeLine;

    /// <summary>Lays a crossing here; see <see cref="HasRoom"/>. To be followed by <see cref="Lay"/>, like all that changes them.</summary>
    public void Place(int cell)
    {
        _taken.Remove(cell);
        _placed.Add(cell);
    }

    /// <summary>Has none come by itself here.</summary>
    public void Leave(int cell) => _taken.Add(cell);

    /// <summary>Takes away the crossing here, for good.</summary>
    public void Take(int cell, ICollection<int> stops)
    {
        // where the player had laid it, those that come by themselves fall into place again, but not on this very cell
        if (_placed.Remove(cell))
        {
            Lay(stops);
            if (!_midway[cell]) return;
        }
        _taken.Add(cell);
    }

    /// <summary>Puts up a footbridge, which takes the place of a crossing on the street below; see <see cref="HasRoomForBridge"/>.</summary>
    public void PlaceBridge(int cell)
    {
        _placed.Remove(cell);
        _bridges.Add(cell);
    }

    public void TakeBridge(int cell) => _bridges.Remove(cell);

    /// <summary>What the player laid and took away is this from now on.</summary>
    public void Remember(IEnumerable<int> placed, IEnumerable<int> taken, IEnumerable<int> bridges)
    {
        _bridges.Clear();
        _bridges.UnionWith(bridges);
        _placed.Clear();
        _taken.Clear();
        _placed.UnionWith(placed);
        _taken.UnionWith(taken);
    }

    /// <summary>Forgets what the player did where a crossing no longer can be; to be called when the roads or stops have changed.</summary>
    public void Forget(ICollection<int> stops)
    {
        _bridges.RemoveWhere(c => stops.Contains(c) || !HasRoomForBridge(c));
        _placed.RemoveWhere(c => stops.Contains(c) || !HasRoom(c));
        _taken.RemoveWhere(c => stops.Contains(c) || !HasRoom(c));
    }

    /// <summary>Finds a place for the crossings between junctions; to be called again when a road or a stop has changed.</summary>
    /// <param name="stops">Cells with a bus stop.</param>
    public void Lay(IEnumerable<int> stops)
    {
        Version++;
        Array.Clear(_midway);
        _spans.Clear();
        var at = new HashSet<int>(stops);
        foreach (var cell in _bridges)
            if (roads.Highway[cell] && Span(cell) is var (one, other, dir))
            {
                _spans[one * 4 + dir] = other;
                _spans[other * 4 + (dir ^ 2)] = one;
            }
        foreach (var cell in _placed)
            if (!at.Contains(cell) && MayCross(cell)) _midway[cell] = true;
        // where a walkway meets the carriageway people come across
        if (roads.WalkwayCells > 0)
            for (var cell = 0; cell < Grid.CellCount; cell++)
                if (roads.IsRoad(cell) && roads.MeetsWalkway(cell) && !at.Contains(cell) && !_taken.Contains(cell) && MayCross(cell)) _midway[cell] = true;
        foreach (var stop in at.Order())
        {
            if (stop >= Grid.CellCount) continue;
            var room = -1;
            for (var d = 0; d < 4; d++)
            {
                if (roads.Neighbor(stop, d) is not (>= 0 and < Grid.CellCount and var next) || !roads.IsRoad(next)) continue;
                if (_midway[next] || Bridge(next) || _taken.Contains(next) || OnArm(next, (d + 2) & 3) is not null)
                {
                    room = -1;
                    break;
                }
                if (room < 0 && !at.Contains(next) && MayCross(next)) room = next;
            }
            if (room >= 0) _midway[room] = true;
        }
        for (var line = 0; line < Grid.Size; line++)
        {
            Along(line, (int)Dir4.E, at);
            Along(line, (int)Dir4.S, at);
        }
    }

    /// <summary>Along one row or column of the map: a crossing wherever the last one is far behind and the next one not near.</summary>
    private void Along(int line, int dir, HashSet<int> stops)
    {
        // where a street begins, people have not had to walk far yet
        const int begins = 2;
        var since = begins;
        for (var k = 0; k < Grid.Size; k++)
        {
            var cell = At(k);
            if (!roads.IsRoad(cell) || roads.Highway[cell] || roads.Walkway[cell] || !roads.IsRoad(roads.Neighbor(cell, dir)) && !roads.IsRoad(roads.Neighbor(cell, dir ^ 2)))
            {
                since = begins;
                continue;
            }
            if (Crosses(cell)) since = 0;
            else if (++since >= Apart && !stops.Contains(cell) && MayCross(cell) && roads.IsRoad(roads.Neighbor(cell, dir)) && !Soon(k))
            {
                _midway[cell] = true;
                since = 0;
            }
        }

        int At(int k) => dir == (int)Dir4.E ? Grid.Index(k, line) : Grid.Index(line, k);
        // where one was taken away none comes back, nor does one beside it
        bool Crosses(int cell) => _midway[cell] || Bridge(cell) || _taken.Contains(cell) || OnArm(cell, dir) is not null || OnArm(cell, dir ^ 2) is not null;
        bool Soon(int k)
        {
            for (var n = 1; n < TooClose && k + n < Grid.Size; n++)
                if (Crosses(At(k + n))) return true;
            return false;
        }
    }

    private bool MayCross(int cell) => !Bridge(cell) && HasRoom(cell);

    /// <summary>The widest highway a footbridge gets over, in cells.</summary>
    public const int WidestSpan = 3;

    /// <summary>Where a footbridge can stand: wherever a crosswalk could, and over the highway from one walkway to another.</summary>
    public bool HasRoomForBridge(int cell) => HasRoom(cell) || Span(cell) is not null;

    /// <summary>The walkways on either side of the highway here that a bridge would join, and the way from the one to the other.</summary>
    public (int From, int To, int Dir)? Span(int cell)
    {
        if (roads.WalkwayCells == 0 || !Flat(cell)) return null;
        for (var dir = 0; dir < 2; dir++)
        {
            int cells = 1, from = Side(dir ^ 2), to = Side(dir);
            if (cells <= WidestSpan && from >= 0 && to >= 0) return (from, to, dir);

            int Side(int d)
            {
                for (var at = Grid.Neighbor(cell, d); at >= 0 && cells <= WidestSpan; at = Grid.Neighbor(at, d))
                {
                    if (roads.Walkway[at]) return at;
                    if (!Flat(at)) return -1;
                    cells++;
                }
                return -1;
            }
        }
        return null;

        bool Flat(int c) => c < Grid.CellCount && roads.IsRoad(c) && roads.Highway[c] && roads.OneWay[c] < 0 && !roads.IsOverpass(c) && !roads.IsCovered(c) && !roads.IsBeside(c);
    }

    /// <summary>A straight stretch of ordinary street on dry land, with nothing over or beside it.</summary>
    public bool HasRoom(int cell)
    {
        if (!roads.IsRoad(cell) || roads.Highway[cell] || roads.Walkway[cell] || roads.IsIntersection(cell) || roads.IsBeside(cell) || roads.IsRamp(cell)
            || roads.IsOverpass(cell) || roads.IsMerge(cell) || roads.IsCovered(cell) || roads.IsWidened(cell)) return false;
        bool e = roads.RunsOnTo(cell, roads.Neighbor(cell, 0)), s = roads.RunsOnTo(cell, roads.Neighbor(cell, 1)), w = roads.RunsOnTo(cell, roads.Neighbor(cell, 2)), n = roads.RunsOnTo(cell, roads.Neighbor(cell, 3));
        if (!(e && w && !s && !n || s && n && !e && !w)) return false;
        for (var d = 0; d < 4; d++)
            if (roads.Level(RoadNetwork.LinkId(cell, d)) != 0 || LeadsToRoundabout(cell, d)) return false;
        return true;
    }
}
