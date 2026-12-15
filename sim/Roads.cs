namespace OpenCity.Sim;

/// <summary>Roads occupy grid cells. Directed links connect neighbouring road cells (center to center, 24 m).</summary>
public sealed class RoadNetwork
{
    public const int MaxLanes = 6;
    public const float LinkLength = Grid.CellMeters;

    public readonly byte[] Lanes = new byte[Grid.CellCount];
    /// <summary>-1 = two-way, otherwise the Dir4 of allowed travel.</summary>
    public readonly sbyte[] OneWay = new sbyte[Grid.CellCount];

    /// <summary>Outermost lane reserved for buses (only takes effect with two or more lanes in a direction).</summary>
    public readonly bool[] BusLane = new bool[Grid.CellCount];

    /// <summary>Part of the highway to the outside world: fast, free to keep, and not the city's to change.</summary>
    public readonly bool[] Highway = new bool[Grid.CellCount];

    public const float HighwaySpeed = 25f;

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
    private int LinkLanes(int from, int to)
    {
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
    public static int LinkTo(int link) => Grid.Neighbor(link >> 2, link & 3);

    public bool LinkExists(int link)
    {
        var from = link >> 2;
        if (Lanes[from] == 0) return false;
        var to = LinkTo(link);
        if (to < 0 || Lanes[to] == 0) return false;
        var opp = (sbyte)((Dir4)(link & 3)).Opposite();
        return OneWay[from] != opp && OneWay[to] != opp;
    }

    public int LanesForward(int link)
    {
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
        if (Highway[link >> 2] && Highway[to]) return HighwaySpeed;
        var l = LinkLanes(link >> 2, to);
        return l >= 6 ? 17f : l >= 4 ? 14f : 11f;
    }

    public int NeighborCount(int cell)
    {
        var n = 0;
        for (var d = 0; d < 4; d++)
            if (IsRoad(Grid.Neighbor(cell, d))) n++;
        return n;
    }

    public bool IsIntersection(int cell) => Lanes[cell] > 0 && NeighborCount(cell) >= 3;

    /// <summary>A corner: exactly two road neighbours at right angles. Drawn and driven as a quarter-circle.</summary>
    public bool IsBend(int cell, out int dirA, out int dirB)
    {
        dirA = dirB = -1;
        if (cell < 0 || Lanes[cell] == 0) return false;
        var n = 0;
        for (var d = 0; d < 4; d++)
        {
            if (!IsRoad(Grid.Neighbor(cell, d))) continue;
            if (n == 0) dirA = d; else dirB = d;
            n++;
        }
        return n == 2 && ((dirA ^ dirB) & 1) == 1;
    }

    internal void Set(int cell, byte lanes)
    {
        if (Lanes[cell] == 0 && lanes > 0) RoadCellCount++;
        if (Lanes[cell] > 0 && lanes == 0) { RoadCellCount--; OneWay[cell] = -1; BusLane[cell] = false; Highway[cell] = false; }
        Lanes[cell] = lanes;
        Version++;
    }

    internal void SetOneWay(int cell, sbyte dir)
    {
        OneWay[cell] = dir;
        Version++;
    }

    internal void Touch() => Version++;
}
