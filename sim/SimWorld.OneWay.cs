namespace OpenCity.Sim;

/// <summary>One-way roads, on the ground and above it.</summary>
public sealed partial class SimWorld
{
    /// <summary>Lanes of one that is laid where there was no road; a road that is there keeps its own.</summary>
    public const byte OneWayLanes = 2;

    private static Dir4 Toward(Int2 a, Int2 b) => a.Y == b.Y ? b.X > a.X ? Dir4.E : Dir4.W : b.Y > a.Y ? Dir4.S : Dir4.N;
    private static int NodeAt(Int2 c, bool raised) => raised ? RoadNetwork.Deck(Grid.Index(c)) : Grid.Index(c);
    private bool HasRoad(Int2 c, bool raised) => Grid.InBounds(c) && Roads.IsRoad(NodeAt(c, raised));

    /// <summary>Whether roads cross here: where lanes only part for a ramp a one-way road runs on.</summary>
    private bool Crosses(int node) => Roads.IsIntersection(node) && !Roads.Parts(node);

    /// <summary>Whether every ramp that can be driven along now still could, if these roads were driven that way.</summary>
    private bool RampsAllow(IReadOnlySet<int> turned, sbyte way) =>
        way < 0 || Roads.Ramps.All(r => Usable(r, Roads.Runs(r, node => turned.Contains(node) ? way : Roads.OneWay[node])) || !Usable(r, Roads.Runs(r)));

    private static bool Usable(Ramp r, (bool On, bool Back) runs) => runs.On || !r.Side && runs.Back;

    /// <summary>What keeps a one-way road from being laid from cell to cell, or the one that is there from being made one.</summary>
    public Obstacle WhyNoOneWay(Int2 a, Int2 b, bool raised)
    {
        var why = raised ? WhyNoDeck(a, b, OneWayLanes) : WhyNoRoad(a, b, OneWayLanes);
        if (why != Obstacle.None) return why;
        if (!raised && Rect(a, b).Any(c => Roads.Walkway[Grid.Index(c)])) return Obstacle.Walkway;
        if (Rect(a, b).Any(InElevated)) return Obstacle.Interchange;
        if (Rect(a, b).Any(c => Roads.IsRamp(NodeAt(c, raised)))) return Obstacle.Ramp;
        if (!raised && Rect(a, b).All(HighwayAt)) return Obstacle.Highway;
        // a click turns the whole run; a drag may begin anywhere
        if (a == b) return WhyNoOneWay(a, raised) == Obstacle.AgainstRamp ? Obstacle.AgainstRamp : Obstacle.None;
        return RunsOneWay(a, b, raised) || RampsAllow(Rect(a, b).Select(c => NodeAt(c, raised)).Where(Turns).ToHashSet(), (sbyte)Toward(a, b)) ? Obstacle.None : Obstacle.AgainstRamp;
    }

    /// <summary>Turning a road that is there costs nothing.</summary>
    public long QuoteOneWay(Int2 a, Int2 b, bool raised) =>
        Rect(a, b).Where(c => !HasRoad(c, raised)).Sum(c => raised ? QuoteDeck(c, c, OneWayLanes) : QuoteRoad(c, c, OneWayLanes));

    /// <summary>Whether all of a stretch is one-way in that direction already, so that dragging along it opens it both ways again.</summary>
    public bool RunsOneWay(Int2 a, Int2 b, bool raised)
    {
        if (a == b || Rect(a, b).Any(c => !HasRoad(c, raised))) return false;
        var way = (sbyte)Toward(a, b);
        var turned = Rect(a, b).Select(c => NodeAt(c, raised)).Where(Turns).ToArray();
        return turned.Length > 0 && turned.All(n => Roads.OneWay[n] == way);
    }

    /// <summary>Junctions stay open to every side, and the highway is not the city's to change.</summary>
    private bool Turns(int node) => !Roads.Highway[node] && !Crosses(node);

    /// <summary>
    /// Lays a one-way road that is driven from <paramref name="a"/> to <paramref name="b"/>. Where there is a road it only gets that
    /// direction, or is opened both ways again if it had it. A single cell has no direction: there the whole stretch is turned.
    /// </summary>
    public bool PlaceOneWay(Int2 a, Int2 b, bool raised)
    {
        if (a == b)
        {
            if (ToggleOneWay(a, raised)) return true;
            Emit(SimEvent.Invalid);
            return false;
        }
        if (a.X != b.X && a.Y != b.Y || WhyNoOneWay(a, b, raised) != Obstacle.None)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var cost = QuoteOneWay(a, b, raised);
        // a city in debt may still turn its roads
        if (cost > 0 && !Budget.TrySpend(cost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        var way = RunsOneWay(a, b, raised) ? (sbyte)-1 : (sbyte)Toward(a, b);
        foreach (var c in Rect(a, b))
        {
            if (HasRoad(c, raised)) continue;
            ClearFor(c);
            Roads.Set(NodeAt(c, raised), OneWayLanes);
        }
        // only now is it known where it crosses others
        foreach (var node in Rect(a, b).Select(c => NodeAt(c, raised)))
            if (!Roads.Highway[node]) Roads.SetOneWay(node, Turns(node) ? way : (sbyte)-1);
        AfterRoadsChanged();
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>What keeps a stretch of road from being turned at a cell.</summary>
    public Obstacle WhyNoOneWay(Int2 cell, bool raised = false)
    {
        if (!HasRoad(cell, raised)) return Obstacle.NoRoad;
        var node = NodeAt(cell, raised);
        var (horizontal, vertical) = Along(cell, raised);
        return Roads.Highway[node] ? Obstacle.Highway
            : Roads.Walkway[node] ? Obstacle.Walkway
            : InElevated(cell) ? Obstacle.Interchange
            : Roads.IsRamp(node) ? Obstacle.Ramp
            : Roads.IsRing(node) ? Obstacle.Roundabout
            : Crosses(node) ? Obstacle.Junction
            : horizontal && vertical ? Obstacle.Corner
            : NextWay(cell, raised) == Roads.OneWay[node] ? Obstacle.AgainstRamp
            : Obstacle.None;
    }

    private (bool Horizontal, bool Vertical) Along(Int2 c, bool raised) =>
        (HasRoad(c + Dirs.Offsets[0], raised) || HasRoad(c + Dirs.Offsets[2], raised), HasRoad(c + Dirs.Offsets[1], raised) || HasRoad(c + Dirs.Offsets[3], raised));

    /// <summary>Cycles two-way → one direction → the other → two-way along the whole straight run.</summary>
    public bool ToggleOneWay(Int2 cell, bool raised = false)
    {
        if (WhyNoOneWay(cell, raised) != Obstacle.None) return false;
        var next = NextWay(cell, raised);
        foreach (var node in Run(cell, raised)) Roads.SetOneWay(node, next);
        AfterRoadsChanged();
        return true;
    }

    /// <summary>The way a click turns a run of road to: the next one that is not against a ramp, or the one it has if there is no other.</summary>
    private sbyte NextWay(Int2 cell, bool raised)
    {
        var (fwd, back) = Axis(cell, raised) == Dir4.E ? (Dir4.E, Dir4.W) : (Dir4.S, Dir4.N);
        var run = Run(cell, raised);
        var next = Roads.OneWay[NodeAt(cell, raised)];
        do next = next == -1 ? (sbyte)fwd : next == (sbyte)fwd ? (sbyte)back : (sbyte)-1;
        while (!RampsAllow(run, next));
        return next;
    }

    private Dir4 Axis(Int2 cell, bool raised) => Along(cell, raised) is (false, true) ? Dir4.S : Dir4.E;

    private HashSet<int> Run(Int2 cell, bool raised) => [.. StraightRun(cell, Axis(cell, raised), raised).Select(c => NodeAt(c, raised)).Where(node => !Roads.Highway[node])];

    private IEnumerable<Int2> StraightRun(Int2 start, Dir4 axis, bool raised)
    {
        yield return start;
        foreach (var d in new[] { axis, axis.Opposite() })
        {
            var step = Dirs.Offsets[(int)d];
            for (var c = start + step; HasRoad(c, raised) && !Roads.Walkway[NodeAt(c, raised)] && !Crosses(NodeAt(c, raised)) && !Roads.IsRamp(NodeAt(c, raised)) && !InElevated(c) && IsStraight(c); c += step) yield return c;
        }

        bool IsStraight(Int2 c)
        {
            // the highway passes over: the street goes on on the other side
            if (Roads.IsOverpass(NodeAt(c, raised))) return true;
            return !HasRoad(c + Dirs.Offsets[((int)axis + 1) & 3], raised) && !HasRoad(c + Dirs.Offsets[((int)axis + 3) & 3], raised);
        }
    }
}
