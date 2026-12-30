namespace OpenCity.Sim;

/// <summary>
/// Roads occupy grid cells, on the ground and on a deck above it: each cell has a place for a road (a node) on either, the deck's
/// numbered after all those on the ground, and one for the ramps between the two after that. Directed links connect neighbouring roads (center to center, 24 m).
/// </summary>
public sealed partial class RoadNetwork
{
    public const int MaxLanes = 6;
    public const float LinkLength = Grid.CellMeters;

    public const int NodeCount = 3 * Grid.CellCount;
    public const int LinkCount = NodeCount * 4;

    public readonly byte[] Lanes = new byte[NodeCount];
    /// <summary>-1 = two-way, otherwise the Dir4 of allowed travel.</summary>
    public readonly sbyte[] OneWay = new sbyte[NodeCount];

    /// <summary>Outermost lane reserved for buses (only takes effect with two or more lanes in a direction).</summary>
    public readonly bool[] BusLane = new bool[NodeCount];

    /// <summary>Part of the highway to the outside world: fast, free to keep, and not the city's to change.</summary>
    public readonly bool[] Highway = new bool[NodeCount];

    /// <summary>Nobody may drive on to it for now but the ambulance and the fire engine; whoever is there already may leave.</summary>
    public readonly bool[] Closed = new bool[NodeCount];

    /// <summary>A street for people on foot (see section 75). Only the fire engine, the ambulance and the police drive on to it; whoever is there already may leave.</summary>
    public readonly bool[] Walkway = new bool[NodeCount];

    /// <summary>How many cells of it there are.</summary>
    public int WalkwayCells { get; private set; }

    /// <summary>Whether a link leads from the carriageway on to a walkway.</summary>
    public bool LeadsOffRoad(int link) => WalkwayCells > 0 && !Walkway[link >> 2] && LinkTo(link) is >= 0 and var to && Walkway[to];

    /// <summary>Whether a walkway joins the carriageway here. For cars that is no junction: the road runs on as if it were not there.</summary>
    public bool MeetsWalkway(int cell)
    {
        if (WalkwayCells == 0 || Walkway[cell]) return false;
        for (var d = 0; d < 4; d++)
            if (Neighbor(cell, d) is >= 0 and var next && Walkway[next] && Lanes[next] > 0 && Meets(cell, next)) return true;
        return false;
    }

    /// <summary>Whether two roads side by side lead into each other: a walkway only joins other walkways and plain streets on the ground.</summary>
    public bool Meets(int a, int b) => WalkwayCells == 0 || Walkway[a] == Walkway[b] || TakesWalkway(Walkway[a] ? b : a);

    private bool TakesWalkway(int street) =>
        street < Grid.CellCount && !Highway[street] && !IsRing(street) && !IsSmallRoundabout(street) && !IsOverpass(street) && !IsMerge(street) && !IsBeside(street) && !IsRamp(street);

    /// <summary>Whether the road goes on for cars from one cell to the next.</summary>
    public bool RunsOnTo(int cell, int next) => IsRoad(next) && (WalkwayCells == 0 || (Walkway[cell] ? Meets(cell, next) : !Walkway[next]));

    /// <summary>Whether a link leads from an open road on to a closed one.</summary>
    public bool ShutsOut(int link) => LinkTo(link) is >= 0 and var to && Closed[to] && !Closed[link >> 2];

    /// <summary>Which street has priority at each junction on the ground: bit 1 the one from east to west, bit 2 the one from north to south.</summary>
    public readonly byte[] Arterial = new byte[Grid.CellCount];

    /// <summary>Whether priority counts for anything now: not while the lights go by whoever waits. Traffic says so.</summary>
    public bool ArterialsCount { get; private set; } = true;

    public void SetArterialsCount(bool on)
    {
        if (ArterialsCount == on) return;
        ArterialsCount = on;
        if (Arterial.AsSpan().ContainsAnyExcept((byte)0)) Version++;
    }

    /// <summary>Gives the street along an axis (0 east to west, 1 north to south) priority at a junction, or takes it away.</summary>
    internal bool SetArterial(int cell, int axis, bool on)
    {
        var now = (byte)(on ? Arterial[cell] | 1 << axis : Arterial[cell] & ~(1 << axis));
        if (now == Arterial[cell]) return false;
        Arterial[cell] = now;
        Version++;
        return true;
    }

    /// <summary>Takes priority away where there are no lights any more.</summary>
    internal bool ForgetArterials()
    {
        var gone = false;
        for (var cell = 0; cell < Arterial.Length; cell++)
        {
            if (Arterial[cell] == 0 || HasLights(cell)) continue;
            Arterial[cell] = 0;
            gone = true;
        }
        if (gone) Version++;
        return gone;
    }

    public const float HighwaySpeed = 25f;
    /// <summary>Speed limits of the city's streets by how many lanes they have, in metres per second.</summary>
    private const float SixLaneSpeed = 17f, FourLaneSpeed = 14f, TwoLaneSpeed = 11f;

    public RoadNetwork() => Array.Fill(OneWay, (sbyte)-1);

    public bool BusLaneActive(int link)
    {
        if (!LinkExists(link)) return false;
        int from = link >> 2, to = LinkTo(link);
        // a link leaving a junction follows the road it runs onto
        var cell = IsIntersection(from) && !IsIntersection(to) ? to : from;
        return BusLane[cell] && LanesForward(link) >= 2;
    }

    /// <summary>
    /// Lanes of the road a link belongs to. A junction cell stores the lane count of whichever road was drawn last,
    /// so it does not count: otherwise a side street drawn across an avenue would pinch the avenue to one lane.
    /// </summary>
    public int LinkLanes(int from, int to)
    {
        if (IsRingJoint(from) && !IsRing(to)) return ArmLanes(from, to);
        if (IsRingJoint(to) && !IsRing(from)) return ArmLanes(to, from);
        bool fi = IsIntersection(from), ti = IsIntersection(to);
        if (fi == ti) return Math.Min(Lanes[from], Lanes[to]);
        return fi ? Lanes[to] : Lanes[from];
    }

    public int Version { get; private set; }
    public int RoadCellCount { get; private set; }

    public bool IsRoad(int cell) => cell >= 0 && Lanes[cell] > 0;
    public bool IsRoad(Int2 c) => Grid.InBounds(c) && Lanes[Grid.Index(c)] > 0;

    public static int LinkId(int cell, int dir) => cell * 4 + dir;
    public static int LinkFrom(int link) => link >> 2;
    public static int LinkDir(int link) => link & 3;
    public int LinkTo(int link) => Neighbor(link >> 2, link & 3);

    public bool LinkExists(int link)
    {
        var from = link >> 2;
        if (Lanes[from] == 0) return false;
        var to = LinkTo(link);
        if (to < 0 || Lanes[to] == 0) return false;
        // a ramp at the side is driven one way only, though another may use the same place the other way
        if (IsAside(from) || IsAside(to)) return _tracks[link] is not null;
        if (!Meets(from, to)) return false;
        var opp = (sbyte)((Dir4)(link & 3)).Opposite();
        return OneWay[from] != opp && OneWay[to] != opp;
    }

    public int LanesForward(int link)
    {
        if (_tracks[link] is { } tracks) return tracks.Length;
        var from = link >> 2;
        var to = LinkTo(link);
        var l = LinkLanes(from, to);
        var d = (sbyte)(link & 3);
        var oneWay = OneWay[from] == d || OneWay[to] == d;
        return oneWay ? l : Math.Max(1, l / 2);
    }

    /// <summary>Speed limit in m/s by road class.</summary>
    public float SpeedLimit(int link)
    {
        var to = LinkTo(link);
        if (Highway[link >> 2] && Highway[to]) return OneWay[link >> 2] < 0 && OneWay[to] < 0 ? HighwaySpeed : RampSpeed;
        if (_sideOn[link] != 0 || IsRamp(link >> 2) || IsRamp(to) || _slopes[link >> 2] is not null || _slopes[to] is not null) return RampSpeed;
        if (IsDeck(link >> 2)) return DeckSpeed;
        var l = LinkLanes(link >> 2, to);
        return l >= 6 ? SixLaneSpeed : l >= 4 ? FourLaneSpeed : TwoLaneSpeed;
    }

    public int NeighborCount(int cell)
    {
        var n = 0;
        for (var d = 0; d < 4; d++)
            if (RunsOnTo(cell, Neighbor(cell, d))) n++;
        return n;
    }

    public bool IsIntersection(int cell)
    {
        if (!Remembered()) return Crosses(cell);
        var known = _crossing[cell];
        if (known == 0) _crossing[cell] = known = Crosses(cell) ? (byte)2 : (byte)1;
        return known == 2;
    }

    private bool Crosses(int cell) => Lanes[cell] > 0 && (Parts(cell) || !IsAside(cell) && !IsOverpass(cell) && NeighborCount(cell) >= 3);

    /// <summary>A corner: exactly two road neighbours at right angles. Drawn and driven as a quarter-circle.</summary>
    public bool IsBend(int cell, out int dirA, out int dirB)
    {
        if (cell < 0 || !Remembered()) return Bends(cell, out dirA, out dirB);
        // bit 7: known; bit 6: a bend; below them the two directions, one more than each
        int known = _bends[cell];
        if (known == 0)
        {
            known = 128 | (Bends(cell, out dirA, out dirB) ? 64 : 0) | (dirA + 1) | (dirB + 1) << 3;
            _bends[cell] = (byte)known;
        }
        dirA = (known & 7) - 1;
        dirB = (known >> 3 & 7) - 1;
        return (known & 64) != 0;
    }

    // What a road is by its neighbours is asked for every vehicle at every step, and changes only when a road does.
    private readonly byte[] _crossing = new byte[NodeCount];
    private readonly byte[] _bends = new byte[NodeCount];
    private volatile int _shapesOf = -1;
    /// <summary>While ramps are being joined to their roads the tables change under one <see cref="Version"/>: nothing is remembered then.</summary>
    private bool _rewiring;
    private readonly object _forgetting = new();

    private bool Remembered()
    {
        if (_rewiring) return false;
        if (_shapesOf == Version) return true;
        // vehicles are driven on many cores at once: one of them forgets, the others wait for it
        lock (_forgetting)
        {
            if (_shapesOf == Version) return true;
            Array.Clear(_crossing);
            Array.Clear(_bends);
            _shapesOf = Version;
        }
        return true;
    }

    private bool Bends(int cell, out int dirA, out int dirB)
    {
        dirA = dirB = -1;
        if (cell < 0 || Lanes[cell] == 0 || Parts(cell) || IsAside(cell)) return false;
        var n = 0;
        for (var d = 0; d < 4; d++)
        {
            if (!RunsOnTo(cell, Neighbor(cell, d))) continue;
            if (n == 0) dirA = d; else dirB = d;
            n++;
        }
        return n == 2 && ((dirA ^ dirB) & 1) == 1;
    }

    /// <summary>
    /// World position of a point on a link, <paramref name="lateral"/> metres right of the centre line.
    /// Links run cell centre to cell centre; where either end is a bend, that half follows a quarter-circle
    /// around the cell's inner corner instead of turning on the spot.
    /// </summary>
    public void Place(int link, float pos, float lateral, out float x, out float z, out float heading)
    {
        const float half = LinkLength / 2;
        int fromCell = LinkFrom(link), d = Way(link);
        var from = Grid.FromIndex(fromCell);
        var off = Dirs.Offsets[d];
        float cx = (from.X + 0.5f) * Grid.CellMeters, cz = (from.Y + 0.5f) * Grid.CellMeters;

        // (bend cell centre, direction driven into it, direction driven out of it, progress 0..1 through the bend)
        int inDir = -1, outDir = -1;
        float bx = 0, bz = 0, t = 0;
        if (pos > half && IsBend(LinkTo(link), out var a, out var b) && (a == ((d + 2) & 3) || b == ((d + 2) & 3)))
        {
            inDir = d;
            outDir = a == ((d + 2) & 3) ? b : a;
            bx = cx + off.X * LinkLength;
            bz = cz + off.Y * LinkLength;
            t = (pos - half) / half * 0.5f;
        }
        else if (pos <= half && IsBend(fromCell, out a, out b) && (a == d || b == d))
        {
            outDir = d;
            inDir = ((a == d ? b : a) + 2) & 3;
            bx = cx;
            bz = cz;
            t = 0.5f + pos / half * 0.5f;
        }
        if (inDir < 0)
        {
            x = cx + off.X * pos - off.Y * lateral;
            z = cz + off.Y * pos + off.X * lateral;
            heading = d * MathF.PI / 2;
            return;
        }
        Int2 i = Dirs.Offsets[inDir], o = Dirs.Offsets[outDir];
        var right = outDir == ((inDir + 1) & 3);
        var radius = half + (right ? -lateral : lateral);
        var theta = t * MathF.PI / 2;
        float sin = MathF.Sin(theta), cos = MathF.Cos(theta);
        // centre of the arc: the cell corner between the side driven in through and the side driven out through
        float kx = bx + (o.X - i.X) * half, kz = bz + (o.Y - i.Y) * half;
        x = kx + (-o.X * cos + i.X * sin) * radius;
        z = kz + (-o.Y * cos + i.Y * sin) * radius;
        heading = MathF.Atan2(o.Y * sin + i.Y * cos, o.X * sin + i.X * cos);
    }

    /// <summary>The link a road runs on into: straight on, or round the bend. -1 when it ends.</summary>
    public int Onward(int link)
    {
        int to = LinkTo(link), d = Way(link);
        if (IsAside(to))
        {
            // its last link has a number of its own
            var last = LinkId(to, (d + 3) & 3);
            return LinkExists(LinkId(to, d)) ? LinkId(to, d) : LinkExists(last) ? last : -1;
        }
        if (IsBend(to, out var a, out var b)) d = a == ((d + 2) & 3) ? b : a;
        var on = LinkId(to, d);
        return LinkExists(on) && !LeadsOffRoad(on) ? on : -1;
    }

    public const float LaneWidth = 3.5f;

    /// <summary>Half the width of the widest road crossing a given direction at a junction.</summary>
    public float HalfAcross(int cell, int dir)
    {
        if (IsSmallRoundabout(cell)) return Roundabout.OuterRadius;
        var half = LaneWidth;
        if (Parts(cell)) return half;
        for (var d = 0; d < 4; d++)
            if (((d ^ dir) & 1) == 1 && Neighbor(cell, d) is >= 0 and var n && Lanes[n] > 0) half = Math.Max(half, Lanes[n] * LaneWidth / 2);
        return half;
    }

    /// <summary>Metres from the edge of the road that crosses to the middle of the stop line, with the crosswalk between them; and to where the lanes begin.</summary>
    private const float LineBeyond = 4.25f;
    public const float LanesBeyondLine = 0.35f;

    /// <summary>
    /// Metres from the middle of a junction to the middle of the stop line on its side <paramref name="arm"/>. Before a wide road the
    /// line lies in the next cell, and there is none if that is more than a plain stretch of road. Where ramps meet a road nothing is
    /// painted, but those who wait there keep as far back.
    /// </summary>
    public float? PaintedStopLine(int cell, int arm)
    {
        if (!IsIntersection(cell) || Parts(cell)) return null;
        if (IsSmallRoundabout(cell)) return Roundabout.OuterRadius + 1;
        var line = (IsMerge(cell) ? Lanes[cell] * LaneWidth / 2 : HalfAcross(cell, arm)) + LineBeyond;
        return line + LanesBeyondLine <= LinkLength / 2 || !IsMerge(cell) && IsPlain(Neighbor(cell, arm)) ? line : null;
    }

    /// <summary>A stretch of road on the level that leads straight on, with no ramp in it or beside it.</summary>
    private bool IsPlain(int cell) =>
        IsRoad(cell) && !IsIntersection(cell) && !IsBend(cell, out _, out _) && !IsAside(cell) && !IsBeside(cell) && !IsRamp(cell) && !IsOverpass(cell)
        && Level(LinkId(cell, (int)Dir4.S)) <= 0 && Level(LinkId(cell, (int)Dir4.N)) <= 0;

    /// <summary>Metres a lane's middle lies to the right of the centre line; lane 0 is the innermost.</summary>
    public float Lateral(int link, int lane)
    {
        var d = LinkDir(link);
        var oneWay = OneWay[LinkFrom(link)] == d || OneWay[LinkTo(link)] == d;
        return oneWay ? (lane - (LanesForward(link) - 1) / 2f) * LaneWidth : LaneWidth / 2 + lane * LaneWidth;
    }

    /// <summary>The same at a place along the link: beside a ramp lanes move over for it.</summary>
    public float Lateral(int link, int lane, float pos)
    {
        if (_tracks[link] is not { } tracks) return Lateral(link, lane);
        var (from, to) = tracks[Math.Min(lane, tracks.Length - 1)];
        var t = Math.Clamp(pos / LinkLength, 0, 1);
        return from + (to - from) * t * t * (3 - 2 * t);
    }

    internal void Set(int cell, byte lanes)
    {
        Lay(cell, lanes);
        // the lanes beside a ramp depend on how many there are
        if (_ramps.Count > 0 && RampsBeside(Grid.FromIndex(cell)).Any() || NearSlip(cell)) Wire();
    }

    private void Lay(int cell, byte lanes)
    {
        if (Lanes[cell] == 0 && lanes > 0) RoadCellCount++;
        if (Lanes[cell] > 0 && lanes == 0) { RoadCellCount--; OneWay[cell] = -1; BusLane[cell] = false; Highway[cell] = false; if (cell < Grid.CellCount) Arterial[cell] = 0; }
        if (Walkway[cell])
        {
            Walkway[cell] = false;
            WalkwayCells--;
        }
        Lanes[cell] = lanes;
        Version++;
    }

    /// <summary>Makes a street on the ground, or open land, a street for people on foot.</summary>
    internal void SetWalkway(int cell)
    {
        Set(cell, 2);
        (OneWay[cell], BusLane[cell], Arterial[cell], Walkway[cell]) = (-1, false, 0, true);
        WalkwayCells++;
        Version++;
    }

    internal void SetOneWay(int cell, sbyte dir)
    {
        OneWay[cell] = dir;
        Version++;
    }

    internal void Touch() => Version++;
}
