namespace OpenCity.Sim;

/// <summary>Why something cannot be built where the player wants it.</summary>
public enum Obstacle
{
    None, Edge, NoRoad, NoStreet, NoDeck, Junction, BusStop, OneWay, Corner, WideDeck, HalfRamp, RoadEnds, AlongHighway, ThroughHighway,
    Highway, Interchange, Ramp, Deck, Road, Building, Water,
}

/// <summary>The rules for where things may be built, each with the reason it says no.</summary>
public sealed partial class SimWorld
{
    /// <summary>Lanes of a deck that still leave room for a ramp at its side.</summary>
    private const byte MostBesideRamp = 4;

    /// <summary>What keeps a hand-placed building off a cell; zoned ones give way. The one being moved is not in its own way.</summary>
    private Obstacle WhyNotOn(Int2 c, int moving = -1)
    {
        if (!Grid.InBounds(c)) return Obstacle.Edge;
        var i = Grid.Index(c);
        if (InterchangeAt(c) is not null) return Obstacle.Interchange;
        if (Roads.IsRoad(c)) return Obstacle.Road;
        if (Roads.RampAt(c) is not null) return Obstacle.Ramp;
        if (Roads.IsCovered(i)) return Obstacle.Deck;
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
        return HasStreet(cell, kind) ? Obstacle.None : Obstacle.NoStreet;
    }

    /// <summary>What keeps a street from being laid from cell to cell.</summary>
    public Obstacle WhyNoRoad(Int2 a, Int2 b, byte lanes)
    {
        if (!Grid.InBounds(a) || !Grid.InBounds(b)) return Obstacle.Edge;
        if (CrossesRamp(a, b)) return Obstacle.Ramp;
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (BuildingOn(c) is { Kind: not BuildingKind.Zoned }) return Obstacle.Building;
            // a street may cross the highway but not run alongside it: every cell would become a junction
            if (a.X == b.X && a.Y != b.Y && !Roads.Highway[i] && (HighwayAt(c + Dirs.Offsets[0]) || HighwayAt(c + Dirs.Offsets[2]))) return Obstacle.AlongHighway;
            if (Roads.RampAt(c) is not null) return Obstacle.Ramp;
            if (!Roads.Highway[i] && KeptByInterchange(c)) return Obstacle.Interchange;
        }
        return Obstacle.None;
    }

    /// <summary>What keeps an elevated road from passing over a cell: interchanges, ramps and public buildings; others make way.</summary>
    private Obstacle WhyNoDeck(Int2 c) =>
        !Grid.InBounds(c) ? Obstacle.Edge
        : InterchangeAt(c) is not null ? Obstacle.Interchange
        : Roads.RampAt(c) is not null ? Obstacle.Ramp
        : BuildingOn(c) is { Kind: not BuildingKind.Zoned } ? Obstacle.Building
        : Obstacle.None;

    /// <summary>The same for one with so many lanes from cell to cell: it goes along ramps at the side, over the whole of each, and leaves them room.</summary>
    public Obstacle WhyNoDeck(Int2 a, Int2 b, byte lanes)
    {
        if (!Grid.InBounds(a) || !Grid.InBounds(b)) return Obstacle.Edge;
        var over = Rect(a, b).ToHashSet();
        foreach (var c in over)
            if (WhyNoDeck(c) is var why and not Obstacle.None) return why;
        if (CrossesRamp(a, b)) return Obstacle.Ramp;
        var along = Roads.Ramps.Where(r => r.Side && r.Cells.Any(over.Contains)).ToArray();
        return along.Length > 0 && lanes > MostBesideRamp ? Obstacle.WideDeck
            : along.Any(r => !Reaches(r, over)) ? Obstacle.HalfRamp
            : Obstacle.None;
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
                : Obstacle.None;
        }
        var found = ramp.Cells.Select(Beside).Where(o => o != Obstacle.None).ToArray();
        // a street across it is what moving it along might help against, so that is said last
        if (found.Contains(Obstacle.Junction)) return Obstacle.Junction;
        if (found.Length > 0 && found.Min() is Obstacle.NoRoad) return Obstacle.NoRoad;
        var missing = MissingDeck(ramp);
        if (!Reaches(ramp, missing.ToHashSet())) return Obstacle.NoDeck;
        if (found.Length > 0) return found.Min();
        if (missing.Count > 0)
        {
            var lanes = DeckBefore(ramp);
            if (lanes > MostBesideRamp) return Obstacle.WideDeck;
            if (WhyNoDeck(missing[0], missing[^1], lanes) is var why and not Obstacle.None) return why;
        }
        // the end on the deck is as good as there when the deck is carried on to it
        bool leaves = missing.Count == 0 || !ramp.Down, arrives = missing.Count == 0 || ramp.Down;
        if (leaves && Joins(ramp.From) is var start and not Obstacle.None) return start;
        if (arrives && Joins(ramp.To) is var end and not Obstacle.None) return end;
        // the road has to come up to it and to go on after it
        var way = (int)ramp.Way;
        return (!leaves || Roads.Neighbor(ramp.From, (way + 2) & 3) is >= 0 and var before && Roads.LinkExists(RoadNetwork.LinkId(before, way))) && (!arrives || Roads.LinkExists(RoadNetwork.LinkId(ramp.To, way)))
            ? Obstacle.None
            : Obstacle.RoadEnds;

        // a street both ways without any other to its side, on either level, and room for the ramp on the deck
        Obstacle Beside(Int2 c)
        {
            if (!Roads.IsRoad(c)) return Obstacle.NoRoad;
            var i = Grid.Index(c);
            if (Roads.Highway[i]) return Obstacle.Highway;
            if (InterchangeAt(c) is not null) return Obstacle.Interchange;
            foreach (var side in new[] { 1, 3 })
                if (Grid.Neighbor(i, ((int)ramp.Way + side) & 3) is >= 0 and var beside && (Roads.Lanes[beside] > 0 || Roads.IsCovered(beside))) return Obstacle.Junction;
            if (IsGate(i)) return Obstacle.Edge;
            if (Buses.Stops.ContainsKey(i)) return Obstacle.BusStop;
            if (Roads.OneWay[i] >= 0) return Obstacle.OneWay;
            if (Roads.RampAt(c) is not null || Roads.RampsBeside(c).Any(r => r.Way == ramp.Way)) return Obstacle.Ramp;
            return Roads.Lanes[RoadNetwork.Deck(i)] > MostBesideRamp ? Obstacle.WideDeck : Obstacle.None;
        }

        Obstacle Joins(int road) =>
            !Roads.IsRoad(road) ? road >= Grid.CellCount ? Obstacle.NoDeck : Obstacle.NoRoad
            : Roads.IsRamp(road) ? Obstacle.Ramp
            : Roads.Highway[road] ? Obstacle.Highway
            : InterchangeAt(Grid.FromIndex(road)) is not null ? Obstacle.Interchange
            : Obstacle.None;
    }

    /// <summary>What keeps an interchange away from a crossing: other roads, water, public buildings, the edge of the map. A trumpet is for a street that ends at the highway.</summary>
    public Obstacle WhyNoInterchange(Int2 centre, InterchangeKind kind)
    {
        if (!HighwayAt(centre) || !Roads.HasLights(Grid.Index(centre))) return Obstacle.NoRoad;
        if (kind == InterchangeKind.Trumpet && Roads.IsRoad(centre + Dirs.Offsets[(int)Dir4.E]) && Roads.IsRoad(centre + Dirs.Offsets[(int)Dir4.W])) return Obstacle.ThroughHighway;
        var it = InterchangeFor(centre, kind);
        // the highway has to go on beyond the ramps
        if (!HighwayAt(new(centre.X, it.Low.Y - 1)) || !HighwayAt(new(centre.X, it.High.Y + 1))) return Obstacle.Edge;
        foreach (var c in Box(it))
        {
            if (!Grid.InBounds(c)) return Obstacle.Edge;
            if (Roads.IsCovered(Grid.Index(c))) return Obstacle.Deck;
            if (c.X == centre.X || c.Y == centre.Y && Roads.IsRoad(c)) continue;
            if (WhyNotOn(c) is var why and not Obstacle.None) return why;
        }
        // no ramp from a deck comes down on the street inside it
        if (Roads.Ramps.Any(r => it.Covers(r.Start) || it.Covers(r.End))) return Obstacle.Ramp;
        foreach (var (c, _) in it.Ramps())
            for (var d = 0; d < 4; d++)
                if (c + Dirs.Offsets[d] is var beside && !it.Covers(beside) && Roads.IsRoad(beside)) return Obstacle.Road;
        return Obstacle.None;
    }

    /// <summary>What keeps a bus stop off a cell.</summary>
    public Obstacle WhyNoBusStop(Int2 cell)
    {
        if (!Roads.IsRoad(cell)) return Obstacle.NoRoad;
        var i = Grid.Index(cell);
        return Roads.Highway[i] ? Obstacle.Highway
            : Roads.IsIntersection(i) ? Obstacle.Junction
            : Roads.IsBeside(i) ? Obstacle.Ramp
            : IsGate(i) ? Obstacle.Edge
            : Obstacle.None;
    }

    /// <summary>What keeps a street from being made one-way.</summary>
    public Obstacle WhyNoOneWay(Int2 cell)
    {
        if (!Roads.IsRoad(cell)) return Obstacle.NoRoad;
        var i = Grid.Index(cell);
        var horizontal = Roads.IsRoad(cell + Dirs.Offsets[0]) || Roads.IsRoad(cell + Dirs.Offsets[2]);
        var vertical = Roads.IsRoad(cell + Dirs.Offsets[1]) || Roads.IsRoad(cell + Dirs.Offsets[3]);
        return Roads.Highway[i] ? Obstacle.Highway
            : Roads.IsIntersection(i) ? Obstacle.Junction
            : Roads.IsBeside(i) ? Obstacle.Ramp
            : horizontal && vertical ? Obstacle.Corner
            : Obstacle.None;
    }
}
