namespace OpenCity.Sim;

public enum RoundaboutSize : byte { Small, Large }

/// <summary>
/// A crossing without lights that is driven round against the clock, by the cell where the roads cross. Small: within that cell, for
/// streets of two lanes. Large: a ring of eight cells round it, which roads of any width meet in the middle of its sides.
/// </summary>
public readonly record struct Roundabout(Int2 Centre, RoundaboutSize Size)
{
    /// <summary>Metres from the middle of a small one: the island, the middle of those who drive round it, and the outer kerb.</summary>
    public const float IslandRadius = 4f, PathRadius = 7.75f, OuterRadius = 9.5f;
    /// <summary>Lanes of the ring of a large one.</summary>
    public const byte RingLanes = 2;

    private int Reach => Size == RoundaboutSize.Large ? 1 : 0;

    public bool Covers(Int2 c) => Math.Abs(c.X - Centre.X) <= Reach && Math.Abs(c.Y - Centre.Y) <= Reach;

    /// <summary>All it takes up.</summary>
    public IEnumerable<Int2> Cells
    {
        get
        {
            for (var y = -Reach; y <= Reach; y++)
            for (var x = -Reach; x <= Reach; x++) yield return Centre + new Int2(x, y);
        }
    }

    /// <summary>The cells of the ring of a large one, each with the way one leaves it.</summary>
    public IEnumerable<(Int2 Cell, Dir4 Way)> Ring()
    {
        if (Size == RoundaboutSize.Small) yield break;
        var c = Centre + new Int2(1, -1);
        foreach (var way in (Dir4[])[Dir4.W, Dir4.S, Dir4.E, Dir4.N])
            for (var k = 0; k < 2; k++, c += Dirs.Offsets[(int)way]) yield return (c, way);
    }

    /// <summary>The cell in the middle of a side of the ring, where a road meets it.</summary>
    public Int2 Joint(int side) => Centre + Dirs.Offsets[side];
}

public sealed partial class RoadNetwork
{
    private enum Round : byte { No, Small, Island, Corner, Joint }

    private readonly List<Roundabout> _roundabouts = [];
    /// <summary>What a cell is to a roundabout.</summary>
    private readonly Round[] _round = new Round[NodeCount];
    /// <summary>Lanes of the road that ran where the ring of a large one now has the middle of a side.</summary>
    private readonly byte[] _under = new byte[NodeCount];

    public IReadOnlyList<Roundabout> Roundabouts => _roundabouts;

    /// <summary>The roundabout that takes up a cell.</summary>
    public Roundabout? RoundaboutAt(Int2 c)
    {
        foreach (var r in _roundabouts)
            if (r.Covers(c)) return r;
        return null;
    }

    /// <summary>Whether a cell is the island in the middle of a large roundabout.</summary>
    public bool IsIsland(int cell) => _round[cell] == Round.Island;
    public bool IsSmallRoundabout(int cell) => _round[cell] == Round.Small;
    /// <summary>Whether a cell is part of the ring of a large roundabout.</summary>
    public bool IsRing(int cell) => _round[cell] >= Round.Corner;
    /// <summary>Whether a road meets the ring of a large roundabout there, or could.</summary>
    public bool IsRingJoint(int cell) => _round[cell] == Round.Joint;

    /// <summary>Whether whoever drives this link comes to a roundabout from outside, and waits there for those in it.</summary>
    public bool ComesToRoundabout(int link) => LinkTo(link) is >= 0 and var to && (IsSmallRoundabout(to) || IsRingJoint(to) && !IsRing(LinkFrom(link)));

    /// <summary>Lanes of the roads that ran under the ring of a large one, by side.</summary>
    public int[] Under(Roundabout r) => [.. Enumerable.Range(0, 4).Select(side => (int)_under[Grid.Index(r.Joint(side))])];

    /// <summary>Lanes of the road that meets the ring at a joint. A junction right beside it does not say, see <see cref="LinkLanes"/>.</summary>
    private byte ArmLanes(int joint, int beside) => IsIntersection(beside) && _under[joint] > 0 ? _under[joint] : Lanes[beside];

    /// <param name="under">Lanes of the roads under the ring by side, where the ring lies there already.</param>
    internal void AddRoundabout(Roundabout r, IReadOnlyList<int>? under = null)
    {
        _roundabouts.Add(r);
        if (r.Size == RoundaboutSize.Small) _round[Grid.Index(r.Centre)] = Round.Small;
        else
        {
            for (var side = 0; side < 4; side++)
            {
                var joint = Grid.Index(r.Joint(side));
                _under[joint] = under is null ? Lanes[joint] : (byte)under[side];
            }
            // what was special about the roads there goes with them
            foreach (var c in r.Cells) Set(Grid.Index(c), 0);
            _round[Grid.Index(r.Centre)] = Round.Island;
            foreach (var (c, way) in r.Ring())
            {
                var cell = Grid.Index(c);
                Set(cell, Roundabout.RingLanes);
                SetOneWay(cell, (sbyte)way);
                _round[cell] = Round.Corner;
            }
            for (var side = 0; side < 4; side++)
            {
                var joint = Grid.Index(r.Joint(side));
                _round[joint] = Round.Joint;
                // the ring runs along the map's rows where a road from the north or the south meets it
                _meetings[joint] = ((Dir4)side).IsHorizontal() ? Meeting.Merge : Meeting.StreetMerge;
            }
        }
        Wire();
    }

    /// <summary>Takes the roundabout at a crossing away; the roads that met there cross at a junction again.</summary>
    internal void RemoveRoundabout(int centreCell)
    {
        var at = _roundabouts.FindIndex(r => Grid.Index(r.Centre) == centreCell);
        if (at < 0) return;
        var gone = _roundabouts[at];
        var arms = Enumerable.Range(0, 4).Select(side => Neighbor(Grid.Index(gone.Joint(side)), side)).ToArray();
        var wide = Enumerable.Range(0, 4).Select(side => arms[side] is >= 0 and var arm ? ArmLanes(Grid.Index(gone.Joint(side)), arm) : (byte)0).ToArray();
        _roundabouts.RemoveAt(at);
        foreach (var c in gone.Cells) _round[Grid.Index(c)] = Round.No;
        if (gone.Size == RoundaboutSize.Large)
        {
            foreach (var (c, _) in gone.Ring()) Set(Grid.Index(c), 0);
            byte widest = 0;
            var ways = new sbyte[4];
            for (var side = 0; side < 4; side++)
            {
                var joint = Grid.Index(gone.Joint(side));
                (_meetings[joint], ways[side], _under[joint]) = (Meeting.Junction, -1, 0);
                if (arms[side] is not (>= 0 and var arm) || Lanes[arm] == 0) continue;
                Set(joint, wide[side]);
                SetOneWay(joint, ways[side] = OneWay[arm]);
                BusLane[joint] = BusLane[arm];
                widest = Math.Max(widest, wide[side]);
            }
            Set(centreCell, widest);
            // one-way only where a one-way street runs right through
            for (var side = 1; side >= 0; side--)
                if (widest > 0 && ways[side] >= 0 && ways[side] == ways[side + 2]) SetOneWay(centreCell, ways[side]);
        }
        Wire();
    }

    /// <summary>Nothing that runs past the corners of a ring leads on to it.</summary>
    private void WallRings()
    {
        foreach (var r in _roundabouts)
        foreach (var (c, _) in r.Ring())
            for (var d = 0; d < 4 && _round[Grid.Index(c)] == Round.Corner; d++)
                if (!r.Covers(c + Dirs.Offsets[d])) Close(Grid.Index(c), d);
    }
}
