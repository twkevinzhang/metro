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
    private readonly HashSet<int> _placed = [], _taken = [];

    /// <summary>Cells where the player has laid a crossing, and those where one that came by itself was taken away.</summary>
    public IReadOnlyCollection<int> Placed => _placed;
    public IReadOnlyCollection<int> Taken => _taken;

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
        LeadsToRoundabout(cell, arm) ? BeforeRoundabout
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

    /// <summary>What the player laid and took away is this from now on.</summary>
    public void Remember(IEnumerable<int> placed, IEnumerable<int> taken)
    {
        _placed.Clear();
        _taken.Clear();
        _placed.UnionWith(placed);
        _taken.UnionWith(taken);
    }

    /// <summary>Forgets what the player did where a crossing no longer can be; to be called when the roads or stops have changed.</summary>
    public void Forget(ICollection<int> stops)
    {
        _placed.RemoveWhere(c => stops.Contains(c) || !HasRoom(c));
        _taken.RemoveWhere(c => stops.Contains(c) || !HasRoom(c));
    }

    /// <summary>Finds a place for the crossings between junctions; to be called again when a road or a stop has changed.</summary>
    /// <param name="stops">Cells with a bus stop.</param>
    public void Lay(IEnumerable<int> stops)
    {
        Version++;
        Array.Clear(_midway);
        var at = new HashSet<int>(stops);
        foreach (var cell in _placed)
            if (!at.Contains(cell) && HasRoom(cell)) _midway[cell] = true;
        foreach (var stop in at.Order())
        {
            if (stop >= Grid.CellCount) continue;
            var room = -1;
            for (var d = 0; d < 4; d++)
            {
                if (roads.Neighbor(stop, d) is not (>= 0 and < Grid.CellCount and var next) || !roads.IsRoad(next)) continue;
                if (_midway[next] || _taken.Contains(next) || OnArm(next, (d + 2) & 3) is not null)
                {
                    room = -1;
                    break;
                }
                if (room < 0 && !at.Contains(next) && HasRoom(next)) room = next;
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
            if (!roads.IsRoad(cell) || roads.Highway[cell] || !roads.IsRoad(roads.Neighbor(cell, dir)) && !roads.IsRoad(roads.Neighbor(cell, dir ^ 2)))
            {
                since = begins;
                continue;
            }
            if (Crosses(cell)) since = 0;
            else if (++since >= Apart && !stops.Contains(cell) && HasRoom(cell) && roads.IsRoad(roads.Neighbor(cell, dir)) && !Soon(k))
            {
                _midway[cell] = true;
                since = 0;
            }
        }

        int At(int k) => dir == (int)Dir4.E ? Grid.Index(k, line) : Grid.Index(line, k);
        // where one was taken away none comes back, nor does one beside it
        bool Crosses(int cell) => _midway[cell] || _taken.Contains(cell) || OnArm(cell, dir) is not null || OnArm(cell, dir ^ 2) is not null;
        bool Soon(int k)
        {
            for (var n = 1; n < TooClose && k + n < Grid.Size; n++)
                if (Crosses(At(k + n))) return true;
            return false;
        }
    }

    /// <summary>A straight stretch of ordinary street on dry land, with nothing over or beside it.</summary>
    public bool HasRoom(int cell)
    {
        if (!roads.IsRoad(cell) || roads.Highway[cell] || roads.IsIntersection(cell) || roads.IsBeside(cell) || roads.IsRamp(cell)
            || roads.IsOverpass(cell) || roads.IsMerge(cell) || roads.IsCovered(cell) || roads.IsWidened(cell)) return false;
        bool e = roads.IsRoad(roads.Neighbor(cell, 0)), s = roads.IsRoad(roads.Neighbor(cell, 1)), w = roads.IsRoad(roads.Neighbor(cell, 2)), n = roads.IsRoad(roads.Neighbor(cell, 3));
        if (!(e && w && !s && !n || s && n && !e && !w)) return false;
        for (var d = 0; d < 4; d++)
            if (roads.Level(RoadNetwork.LinkId(cell, d)) != 0 || LeadsToRoundabout(cell, d)) return false;
        return true;
    }
}
