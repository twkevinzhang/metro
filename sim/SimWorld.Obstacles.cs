namespace OpenCity.Sim;

/// <summary>Why something cannot be built where the player wants it.</summary>
public enum Obstacle
{
    None, Edge, NoRoad, NoStreet, NoDeck, Junction, BusStop, OneWay, Corner, HalfRamp, RoadEnds, AlongHighway, ThroughHighway,
    Highway, Interchange, Ramp, Deck, Road, Building, Water, NoLights, NoThrough, BesideHighway, Roundabout, TooWide,
    OnThisLine, LinesFull, NoWay, WrongKind, BothThrough, UnderDeck, StreetToHighway, SignalsOff, TerminalStop, AgainstRamp,
    DoorAtJunction, DoorAtRoundabout, DoorAtRamp, DoorAtEdge, DoorAtOneWayEnd, DoorAtStub,
    Walkway, DoorAtWalkway, BusLane, NeedsCars, NoWalkway, NoWalkwayAcross, Footbridge,
    OnlyHighway, FromEdge, TooShort, AlongStreet, OffEdge, NoStreetInward,
}

/// <summary>The rules for where things may be built, each with the reason it says no.</summary>
public sealed partial class SimWorld
{
    /// <summary>What keeps a hand-placed building off a cell; zoned ones give way. The one being moved is not in its own way.</summary>
    private Obstacle WhyNotOn(Int2 c, int moving = -1)
    {
        if (!Grid.InBounds(c)) return Obstacle.Edge;
        var i = Grid.Index(c);
        if (InterchangeAt(c) is not null) return Obstacle.Interchange;
        if (Roads.RoundaboutAt(c) is not null) return Obstacle.Roundabout;
        if (Roads.IsRoad(c)) return Obstacle.Road;
        if (Roads.RampAt(c) is not null) return Obstacle.Ramp;
        if (Roads.IsCovered(i)) return Obstacle.Deck;
        if (Roads.IsBeside(i)) return Obstacle.Ramp;
        if (Water[i]) return Obstacle.Water;
        return BuildingAt[i] is >= 0 and var id && id != moving && Buildings[id]!.Kind != BuildingKind.Zoned ? Obstacle.Building : Obstacle.None;
    }

    /// <summary>What keeps a hand-placed building off a lot, money aside.</summary>
    public Obstacle WhyNoLot(Int2 cell, BuildingKind kind, int moving = -1)
    {
        var size = Specs.Size(kind);
        for (var dy = 0; dy < size; dy++)
        for (var dx = 0; dx < size; dx++)
            if (WhyNotOn(cell + new Int2(dx, dy), moving) is var why and not Obstacle.None) return why;
        var rail = kind == BuildingKind.FreightStation;
        if (rail && !Lot(cell, size).Any(OnEdge)) return Obstacle.OffEdge;
        if (Lot(cell, size).Any(TouchesHighway) && !Lot(cell, size).Any(c => AdjacentRoad(Grid.Index(c)) >= 0)) return Obstacle.BesideHighway;
        if (!HasStreet(cell, kind)) return Obstacle.NoStreet;
        if (WhyNoDoors(cell, kind) is var doors and not Obstacle.None) return doors;
        if (rail && !RoadsAround(cell, size).Any(r => !Roads.Walkway[r] && FacesInward(cell, size, r))) return Obstacle.NoStreetInward;
        if (Specs.IsCarPark(kind)) return WhyNoCarParkDoor(cell, moving);
        return kind == BuildingKind.CoachTerminal ? WhyNoTerminalDoor(cell, moving) : Obstacle.None;
    }

    /// <summary>Whether the highway itself runs here, not one of the ramps that lead to it.</summary>
    private bool Through(Int2 c) => HighwayAt(c) && Roads.OneWay[Grid.Index(c)] < 0;

    /// <summary>What keeps zoning off a cell; zoned buildings give way.</summary>
    public Obstacle WhyNoZone(Int2 c) => WhyNotOn(c) is var why and not Obstacle.None ? why : IsBesideHighway(c) ? Obstacle.BesideHighway : Obstacle.None;

    /// <summary>Whether a cell has the highway beside it and no ordinary street: nothing new is built or zoned there.</summary>
    public bool IsBesideHighway(Int2 c) => TouchesHighway(c) && AdjacentRoad(Grid.Index(c)) < 0;

    /// <summary>Whether a cell touches the highway itself, not just one of its ramps.</summary>
    private bool TouchesHighway(Int2 c)
    {
        foreach (var d in Dirs.Offsets)
            if (Through(c + d)) return true;
        return false;
    }

    /// <summary>Whether a highway next to a cell goes the same way as a street through it would.</summary>
    private bool RunsAlongHighway(Int2 c, Int2 way)
    {
        var (side, back) = (new Int2(way.Y, way.X), new Int2(-way.X, -way.Y));
        return Beside(c + side) || Beside(c + new Int2(-side.X, -side.Y));

        bool Beside(Int2 n) => Through(n) && (Through(n + way) || Through(n + back));
    }

    /// <summary>What keeps a street from being laid from cell to cell.</summary>
    public Obstacle WhyNoRoad(Int2 a, Int2 b, byte lanes)
    {
        if (!Grid.InBounds(a) || !Grid.InBounds(b)) return Obstacle.Edge;
        if (CrossesRamp(a, b)) return Obstacle.Ramp;
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (OnEdge(c) && !Roads.IsRoad(i)) return Obstacle.OnlyHighway;
            if (BuildingOn(c) is { Kind: not BuildingKind.Zoned }) return Obstacle.Building;
            // a street may cross the highway but not run alongside it: every cell would become a junction
            if (a != b && !Roads.Highway[i] && RunsAlongHighway(c, a.X == b.X ? new(0, 1) : new(1, 0))) return Obstacle.AlongHighway;
            if (Roads.RampAt(c) is not null) return Obstacle.Ramp;
            if (KeptByInterchange(c)) return Obstacle.Interchange;
            if (Roads.RoundaboutAt(c) is { Size: RoundaboutSize.Large }) return Obstacle.Roundabout;
            if (lanes > 2 && (Roads.IsSmallRoundabout(i) || Dirs.Offsets.Any(d => Grid.InBounds(c + d) && Roads.IsSmallRoundabout(Grid.Index(c + d))))) return Obstacle.TooWide;
        }
        return Obstacle.None;
    }

    /// <summary>What keeps an elevated road from passing over a cell: interchanges, ramps and public buildings; others make way.</summary>
    private Obstacle WhyNoDeck(Int2 c) =>
        !Grid.InBounds(c) ? Obstacle.Edge
        : OnEdge(c) ? Obstacle.OnlyHighway
        : KeptByInterchange(c, true) ? Obstacle.Interchange
        : Roads.RoundaboutAt(c) is not null ? Obstacle.Roundabout
        : Roads.RampAt(c) is not null ? Obstacle.Ramp
        : BuildingOn(c) is { Kind: not BuildingKind.Zoned } ? Obstacle.Building
        : Obstacle.None;

    /// <summary>The same for one with so many lanes from cell to cell: it goes along ramps at the side, and over the whole of each.</summary>
    public Obstacle WhyNoDeck(Int2 a, Int2 b, byte lanes)
    {
        if (!Grid.InBounds(a) || !Grid.InBounds(b)) return Obstacle.Edge;
        var over = Rect(a, b).ToHashSet();
        foreach (var c in over)
            if (WhyNoDeck(c) is var why and not Obstacle.None) return why;
        if (CrossesRamp(a, b)) return Obstacle.Ramp;
        return Roads.Ramps.Any(r => r.Side && r.Cells.Any(over.Contains) && !Reaches(r, over)) ? Obstacle.HalfRamp : Obstacle.None;
    }

    /// <summary>What keeps a ramp away: roads at both ends for it to join, and nothing in its way that does not give way.</summary>
    public Obstacle WhyNoRamp(Ramp ramp)
    {
        if (!Grid.InBounds(ramp.Start) || !Grid.InBounds(ramp.End)) return Obstacle.Edge;
        if (!ramp.Side)
        {
            foreach (var c in ramp.Cells)
                if (WhyNotOn(c) is var why and not Obstacle.None) return why;
            return Joins(ramp.From) is var from and not Obstacle.None ? from
                : Joins(ramp.To) is var to and not Obstacle.None ? to
                : Roads.IsBeside(ramp.From) || Roads.IsBeside(ramp.To) ? Obstacle.Ramp
                : !Roads.Runs(ramp).On ? Obstacle.OneWay
                : Obstacle.None;
        }
        // the upper end may hang over open ground; its lower one stands on the street
        var found = ramp.Upwards.Select((c, k) => k >= Ramp.OnStreet && Grid.InBounds(c) && !Roads.IsRoad(c) ? Above(c) : Beside(c)).Where(o => o != Obstacle.None).ToArray();
        // a street across it is what moving it along might help against, so that is said last
        if (found.Contains(Obstacle.Junction)) return Obstacle.Junction;
        if (found.Length > 0 && found.Min() is Obstacle.NoRoad) return Obstacle.NoRoad;
        var missing = MissingDeck(ramp);
        if (!Reaches(ramp, missing.ToHashSet())) return Obstacle.NoDeck;
        if (found.Length > 0) return found.Min();
        if (missing.Count > 0 && WhyNoDeck(missing[0], missing[^1], DeckBefore(ramp)) is var no and not Obstacle.None) return no;
        if (missing.Count > 0 && Reached() is var closed and not Obstacle.None) return closed;
        // the end on the deck is as good as there when the deck is carried on to it
        bool leaves = missing.Count == 0 || !ramp.Down, arrives = missing.Count == 0 || ramp.Down;
        if (leaves && Joins(ramp.From) is var start and not Obstacle.None) return start;
        if (arrives && Joins(ramp.To) is var end and not Obstacle.None) return end;
        // nobody drives against a one-way road, nor against the deck that is carried on to it
        if (!Roads.Runs(ramp).On || missing.Count > 0 && Roads.OneWay[RoadNetwork.Deck(Grid.Index(DeckAhead(ramp)))] == (sbyte)ramp.Way.Opposite()) return Obstacle.OneWay;
        // the road has to come up to it and to go on after it
        var way = (int)ramp.Way;
        return (!leaves || Roads.Neighbor(ramp.From, (way + 2) & 3) is >= 0 and var before && Roads.LinkExists(RoadNetwork.LinkId(before, way))) && (!arrives || Roads.LinkExists(RoadNetwork.LinkId(ramp.To, way)))
            ? Obstacle.None
            : Obstacle.RoadEnds;

        // open ground, or homes and shops that make way
        Obstacle Above(Int2 c) => WhyNoDeck(c) is var why and not Obstacle.None ? why : Sideways(c, false) ? Obstacle.Junction : Obstacle.None;

        // whether another road lies beside it: over open ground only one on the deck is in the way
        bool Sideways(Int2 c, bool street)
        {
            foreach (var side in new[] { 1, 3 })
                if (Grid.Neighbor(Grid.Index(c), ((int)ramp.Way + side) & 3) is >= 0 and var beside && (street && Roads.Lanes[beside] > 0 || Roads.IsCovered(beside))) return true;
            return false;
        }

        // the deck that this one is carried on from can be joined from here
        Obstacle Reached()
        {
            var c = DeckAhead(ramp);
            return InterchangeAt(c) is not null ? Obstacle.Interchange
                : Roads.RampsBeside(c).Any(r => r.Way.IsHorizontal() != ramp.Way.IsHorizontal()) ? Obstacle.Ramp
                : Obstacle.None;
        }

        // a street without any other to its side, on either level
        Obstacle Beside(Int2 c)
        {
            if (!Roads.IsRoad(c)) return Obstacle.NoRoad;
            var i = Grid.Index(c);
            if (Roads.Highway[i]) return Obstacle.Highway;
            if (Roads.Walkway[i]) return Obstacle.Walkway;
            if (InterchangeAt(c) is not null) return Obstacle.Interchange;
            if (Roads.RoundaboutAt(c) is not null) return Obstacle.Roundabout;
            if (Sideways(c, true)) return Obstacle.Junction;
            if (IsGate(i)) return Obstacle.Edge;
            if (Buses.Stops.ContainsKey(i)) return Obstacle.BusStop;
            if (Roads.RampAt(c) is not null || Roads.RampsBeside(c).Any(r => r.Way == ramp.Way)) return Obstacle.Ramp;
            return Obstacle.None;
        }

        Obstacle Joins(int road) =>
            !Roads.IsRoad(road) ? road >= Grid.CellCount ? Obstacle.NoDeck : Obstacle.NoRoad
            : Roads.IsRamp(road) ? Obstacle.Ramp
            : Roads.Highway[road] ? Obstacle.Highway
            : Roads.Walkway[road] ? Obstacle.Walkway
            : InterchangeAt(Grid.FromIndex(road)) is not null ? Obstacle.Interchange
            : Roads.RoundaboutAt(Grid.FromIndex(road)) is not null ? Obstacle.Roundabout
            : Obstacle.None;
    }

    /// <summary>
    /// What keeps an interchange away from a crossing. The road that is lifted has to run straight on beyond the ramps, both ways;
    /// homes, shops, firms and other streets in its way go, public buildings, the river and elevated roads do not.
    /// </summary>
    public Obstacle WhyNoInterchange(Int2 centre, InterchangeKind kind, bool across = false)
    {
        if (!Grid.InBounds(centre)) return Obstacle.Edge;
        if (InterchangeAt(centre) is not null) return Obstacle.Interchange;
        if (Roads.RoundaboutAt(centre) is not null) return Obstacle.Roundabout;
        if (!Roads.HasLights(Grid.Index(centre))) return Roads.IsRoad(centre) && Roads.IsCovered(Grid.Index(centre)) ? WhyNoElevated(centre, kind, across) : Obstacle.NoLights;
        // streets meet below the deck, so one of them runs along right under it: with that gone the deck itself could be joined
        if (IsDeck(centre) && !Roads.IsIntersection(RoadNetwork.Deck(Grid.Index(centre)))) return Obstacle.UnderDeck;
        var it = InterchangeFor(centre, kind, across);
        var (low, high) = it.Span;
        if (!Grid.InBounds(it.OnAbove(low - 1)) || !Grid.InBounds(it.OnAbove(high + 1))) return Obstacle.Edge;
        if (!Roads.IsRoad(it.OnBelow(1)) && !Roads.IsRoad(it.OnBelow(-1))) return Obstacle.NoThrough;
        if (kind == InterchangeKind.Trumpet && Roads.IsRoad(it.OnBelow(1)) && Roads.IsRoad(it.OnBelow(-1))) return Obstacle.ThroughHighway;
        // the road above goes on beyond the ramps, and is driven both ways
        for (var k = low - 1; k <= high + 1; k++)
        {
            var on = Grid.Index(it.OnAbove(k));
            if (EndsAtEdge(it, k)) continue;
            if (InterchangeAt(it.OnAbove(k)) is not null) return Obstacle.Interchange;
            if (Roads.RoundaboutAt(it.OnAbove(k)) is not null) return Obstacle.Roundabout;
            if (Roads.Lanes[on] == 0) return Obstacle.NoThrough;
            if (Roads.Walkway[on]) return Obstacle.Walkway;
            if (Roads.OneWay[on] >= 0) return Obstacle.OneWay;
        }
        foreach (var c in Box(it))
        {
            if (!Grid.InBounds(c)) return Obstacle.Edge;
            var i = Grid.Index(c);
            if (InterchangeAt(c) is not null) return Obstacle.Interchange;
            if (Roads.IsCovered(i) || Roads.IsBeside(i)) return Obstacle.Deck;
            if (Roads.RoundaboutAt(c) is not null) return Obstacle.Roundabout;
            if (Roads.IsRoad(c))
            {
                if (Buses.Stops.ContainsKey(i) && (it.IsAbove(c) || it.IsBelow(c))) return Obstacle.BusStop;
                if (Roads.Walkway[i] && (it.IsAbove(c) || it.IsBelow(c))) return Obstacle.Walkway;
                // streets in its way go with the buildings, the highway and the way out of the city do not
                if (!it.IsAbove(c) && !it.IsBelow(c) && (Roads.Highway[i] || IsGate(i))) return Obstacle.Highway;
                continue;
            }
            if (WhyNotOn(c) is var why and not Obstacle.None) return why;
        }
        // no ramp from a deck comes down on a road inside it
        if (Roads.Ramps.Any(r => it.Covers(r.Start) || it.Covers(r.End))) return Obstacle.Ramp;
        return BesideAnother(it) ? Obstacle.Interchange : Obstacle.None;
    }

    /// <summary>Whether the longer of its roads may end at the outermost ramps on one side: only a highway can take the cell beyond, the last of the map.</summary>
    private bool EndsAtEdge(Interchange it, int k)
    {
        var (low, high) = it.Span;
        return (k == low - 1 || k == high + 1) && OnEdge(it.OnAbove(k)) && Roads.Lanes[it.AboveNode(it.OnAbove(k))] == 0;
    }

    /// <summary>Whether ramps of another interchange lie right beside its own: they are not to be told from each other there.</summary>
    private bool BesideAnother(Interchange it)
    {
        foreach (var (c, _) in it.Ramps())
            for (var d = 0; d < 4; d++)
                if (c + Dirs.Offsets[d] is var beside && Grid.InBounds(beside) && !it.Covers(beside)
                    && (HighwayAt(beside) && Roads.OneWay[Grid.Index(beside)] >= 0 || Roads.SlopeAt(RoadNetwork.Deck(Grid.Index(beside))) is not null)) return true;
        return false;
    }

    /// <summary>The same where an elevated road passes over a street: both stay as they are, and only the ramps between them are new.</summary>
    private Obstacle WhyNoElevated(Int2 centre, InterchangeKind kind, bool across)
    {
        if (PassesOver(centre) is null)
        {
            var i = Grid.Index(centre);
            return Roads.IsBeside(i) || Roads.RampAt(centre) is not null ? Obstacle.Ramp
                : Roads.IsIntersection(i) || Roads.IsIntersection(RoadNetwork.Deck(i)) ? Obstacle.Junction
                : Roads.IsBend(i, out _, out _) || Roads.IsBend(RoadNetwork.Deck(i), out _, out _) ? Obstacle.Corner
                : Obstacle.UnderDeck;
        }
        if (kind is not (InterchangeKind.Trumpet or InterchangeKind.Cloverleaf)) return Obstacle.WrongKind;
        var it = InterchangeFor(centre, kind, across);
        if (kind == InterchangeKind.Trumpet && Leads(it, 1) && Leads(it, -1)) return Obstacle.BothThrough;
        var (low, high) = it.Span;
        if (!Grid.InBounds(it.OnAbove(low - 1)) || !Grid.InBounds(it.OnAbove(high + 1)) || Box(it).Any(c => !Grid.InBounds(c))) return Obstacle.Edge;
        for (var k = low - 1; k <= high + 1; k++)
            if (!EndsAtEdge(it, k) && OnTheWay(it.OnAbove(k), it.AboveNode(it.OnAbove(k)), true) is var why and not Obstacle.None) return why;
        var (west, east) = it.Street;
        for (var k = west - 1; k <= east + 1; k++)
            if (Grid.InBounds(it.OnBelow(k)) && OnTheWay(it.OnBelow(k), it.BelowNode(it.OnBelow(k)), false) is var why and not Obstacle.None) return why;
        foreach (var c in Box(it))
        {
            var i = Grid.Index(c);
            if (InterchangeAt(c) is not null) return Obstacle.Interchange;
            if (Roads.RoundaboutAt(c) is not null) return Obstacle.Roundabout;
            if (Roads.RampAt(c) is not null || Roads.IsBeside(i)) return Obstacle.Ramp;
            var deck = OnRoad(it, c, true);
            if (Roads.IsCovered(i) && !deck) return Obstacle.Deck;
            if (Roads.IsRoad(c))
            {
                if (OnRoad(it, c, false)) continue;
                // the street below may be the only one that leads to the highway: it is not taken in passing
                var way = it.Aloft == Aloft.Long ? it.Above : it.Below;
                if (deck && (Roads.IsRoad(c + Dirs.Offsets[(int)way]) || Roads.IsRoad(c + Dirs.Offsets[(int)way.Opposite()]))) return Obstacle.UnderDeck;
                if (Roads.Highway[i] || IsGate(i)) return Obstacle.Highway;
                if (TouchesHighway(c)) return Obstacle.StreetToHighway;
                continue;
            }
            if (!Roads.IsCovered(i) && WhyNotOn(c) is var why and not Obstacle.None) return why;
        }
        if (Roads.Ramps.Any(r => it.Covers(r.Start) || it.Covers(r.End))) return Obstacle.Ramp;
        return BesideAnother(it) ? Obstacle.Interchange : Obstacle.None;

        // both roads are driven both ways, and nothing leads off them to the other level or stops on them
        Obstacle OnTheWay(Int2 c, int road, bool needed) =>
            InterchangeAt(c) is not null ? Obstacle.Interchange
            : Roads.RoundaboutAt(c) is not null ? Obstacle.Roundabout
            : Roads.Lanes[road] == 0 ? needed ? Obstacle.NoThrough : Obstacle.None
            : Roads.Walkway[road] ? Obstacle.Walkway
            : Roads.IsRamp(road) || Roads.IsBeside(road) ? Obstacle.Ramp
            : Roads.OneWay[road] >= 0 ? Obstacle.OneWay
            : Buses.Stops.ContainsKey(road) ? Obstacle.BusStop
            : Obstacle.None;
    }

    /// <summary>What keeps a bus stop off a cell.</summary>
    public Obstacle WhyNoBusStop(Int2 cell)
    {
        if (!Roads.IsRoad(cell)) return Obstacle.NoRoad;
        var i = Grid.Index(cell);
        return Roads.Highway[i] ? Obstacle.Highway
            : Roads.Walkway[i] ? Obstacle.Walkway
            : InElevated(cell) ? Obstacle.Interchange
            : Roads.RoundaboutAt(cell) is not null ? Obstacle.Roundabout
            : Roads.IsIntersection(i) ? Obstacle.Junction
            : Roads.IsBeside(i) ? Obstacle.Ramp
            : IsGate(i) ? Obstacle.Edge
            : Obstacle.None;
    }

    /// <summary>What keeps a bus stop that stands from being taken away by itself.</summary>
    public Obstacle WhyBusStopStays(Int2 cell) =>
        Transit.Buses.IsTerminalDoor(Grid.Index(cell)) ? Obstacle.TerminalStop : Buses.IsOutside(Grid.Index(cell)) ? Obstacle.Edge : Obstacle.None;
}
