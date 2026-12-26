namespace OpenCity.Sim;

/// <summary>One-way roads, on the ground and above it.</summary>
public sealed partial class SimWorld
{
    /// <summary>Lanes of one that is laid where there was no road; a road that is there keeps its own.</summary>
    public const byte OneWayLanes = 2;

    private static Dir4 Toward(Int2 a, Int2 b) => a.Y == b.Y ? b.X > a.X ? Dir4.E : Dir4.W : b.Y > a.Y ? Dir4.S : Dir4.N;
    private static int NodeAt(Int2 c, bool raised) => raised ? RoadNetwork.Deck(Grid.Index(c)) : Grid.Index(c);
    private bool HasRoad(Int2 c, bool raised) => Grid.InBounds(c) && Roads.IsRoad(NodeAt(c, raised));

    /// <summary>Whether a road leads past a ramp or on to one: those are driven both ways.</summary>
    private bool MeetsRamp(Int2 c, bool raised) =>
        Roads.RampsBeside(c).Any() || NodeAt(c, raised) is var node && (Roads.IsRamp(node) || Roads.Ramps.Any(r => !r.Side && (r.From == node || r.To == node)));

    /// <summary>What keeps a one-way road from being laid from cell to cell, or the one that is there from being made one.</summary>
    public Obstacle WhyNoOneWay(Int2 a, Int2 b, bool raised)
    {
        var why = raised ? WhyNoDeck(a, b, OneWayLanes) : WhyNoRoad(a, b, OneWayLanes);
        if (why != Obstacle.None) return why;
        if (Rect(a, b).Any(InElevated)) return Obstacle.Interchange;
        if (Rect(a, b).Any(c => MeetsRamp(c, raised))) return Obstacle.Ramp;
        return !raised && Rect(a, b).All(HighwayAt) ? Obstacle.Highway : Obstacle.None;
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
    private bool Turns(int node) => !Roads.Highway[node] && !Roads.IsIntersection(node);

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
            : InElevated(cell) ? Obstacle.Interchange
            : MeetsRamp(cell, raised) ? Obstacle.Ramp
            : Roads.IsRing(node) ? Obstacle.Roundabout
            : Roads.IsIntersection(node) ? Obstacle.Junction
            : horizontal && vertical ? Obstacle.Corner
            : Obstacle.None;
    }

    private (bool Horizontal, bool Vertical) Along(Int2 c, bool raised) =>
        (HasRoad(c + Dirs.Offsets[0], raised) || HasRoad(c + Dirs.Offsets[2], raised), HasRoad(c + Dirs.Offsets[1], raised) || HasRoad(c + Dirs.Offsets[3], raised));

    /// <summary>Cycles two-way → one direction → the other → two-way along the whole straight run.</summary>
    public bool ToggleOneWay(Int2 cell, bool raised = false)
    {
        if (WhyNoOneWay(cell, raised) != Obstacle.None) return false;
        var (horizontal, vertical) = Along(cell, raised);
        var (fwd, back) = horizontal || !vertical ? (Dir4.E, Dir4.W) : (Dir4.S, Dir4.N);
        var cur = Roads.OneWay[NodeAt(cell, raised)];
        sbyte next = cur == -1 ? (sbyte)fwd : cur == (sbyte)fwd ? (sbyte)back : (sbyte)-1;

        foreach (var c in StraightRun(cell, fwd, raised))
            if (NodeAt(c, raised) is var node && !Roads.Highway[node]) Roads.SetOneWay(node, next);
        AfterRoadsChanged();
        return true;
    }

    private IEnumerable<Int2> StraightRun(Int2 start, Dir4 axis, bool raised)
    {
        yield return start;
        foreach (var d in new[] { axis, axis.Opposite() })
        {
            var step = Dirs.Offsets[(int)d];
            for (var c = start + step; HasRoad(c, raised) && !Roads.IsIntersection(NodeAt(c, raised)) && !MeetsRamp(c, raised) && !InElevated(c) && IsStraight(c); c += step) yield return c;
        }

        bool IsStraight(Int2 c)
        {
            // the highway passes over: the street goes on on the other side
            if (Roads.IsOverpass(NodeAt(c, raised))) return true;
            return !HasRoad(c + Dirs.Offsets[((int)axis + 1) & 3], raised) && !HasRoad(c + Dirs.Offsets[((int)axis + 3) & 3], raised);
        }
    }
}
