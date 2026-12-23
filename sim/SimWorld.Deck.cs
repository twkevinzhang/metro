namespace OpenCity.Sim;

/// <summary>Elevated roads: over streets, open land and the river, with ramps down to the ground.</summary>
public sealed partial class SimWorld
{
    /// <summary>How many times as much as a street it costs to build and to keep.</summary>
    public const int DeckCostFactor = 5, DeckUpkeepFactor = 3;

    public long QuoteDeck(Int2 a, Int2 b, byte lanes)
    {
        long cost = 0;
        foreach (var c in Rect(a, b))
        {
            var i = Grid.Index(c);
            if (Roads.Lanes[RoadNetwork.Deck(i)] == lanes) continue;
            cost += RoadCost(lanes) * DeckCostFactor;
            if (BuildingAt[i] >= 0) cost += Specs.BulldozeCost;
        }
        return cost;
    }

    /// <summary>Whether an elevated road may pass over a cell: over anything but interchanges, ramps and public buildings; others make way.</summary>
    public bool CanPlaceDeck(Int2 c) =>
        Grid.InBounds(c) && InterchangeAt(c) is null && Roads.RampAt(c) is null && (BuildingOn(c) is not { } b || b.Kind == BuildingKind.Zoned);

    /// <summary>The same for one with so many lanes from cell to cell: it goes along ramps at the side, over the whole of each, and leaves them room.</summary>
    public bool CanPlaceDeck(Int2 a, Int2 b, byte lanes)
    {
        if (a.X != b.X && a.Y != b.Y || lanes is not (2 or 4 or 6) || !Grid.InBounds(a) || !Grid.InBounds(b)) return false;
        var over = Rect(a, b).ToHashSet();
        return over.All(CanPlaceDeck) && !CrossesRamp(a, b) && !Roads.Ramps.Any(r => r.Side && r.Cells.Any(over.Contains) && (lanes > MostBesideRamp || !Reaches(r, over)));
    }

    /// <summary>Lanes of a deck that still leave room for a ramp at its side.</summary>
    private const byte MostBesideRamp = 4;

    /// <summary>Whether a road from cell to cell would run across a ramp at the side of another.</summary>
    private bool CrossesRamp(Int2 a, Int2 b) => a != b && Rect(a, b).Any(c => Roads.RampsBeside(c).Any(r => r.Way.IsHorizontal() != (a.Y == b.Y)));

    /// <summary>Whether there is a deck, with some more cells of it, over the whole of a ramp at the side, or over no more of it than its upper end.</summary>
    private bool Reaches(Ramp r, IReadOnlySet<Int2>? more = null)
    {
        var over = r.Cells.Select(c => Roads.IsCovered(Grid.Index(c)) || more?.Contains(c) == true).ToArray();
        return over[r.Down ? 0 : ^1] && (over.All(o => o) || over.Count(o => o) == 1);
    }

    public bool PlaceDeck(Int2 a, Int2 b, byte lanes)
    {
        if (!CanPlaceDeck(a, b, lanes))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(QuoteDeck(a, b, lanes)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        foreach (var c in Rect(a, b))
        {
            ClearFor(c);
            if (RoadNetwork.Deck(Grid.Index(c)) is var node && Roads.Lanes[node] != lanes) Roads.Set(node, lanes);
        }
        AfterRoadsChanged();
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>
    /// The ramp that begins at a road and leads the given way to the other level: straight on where the road ends and the ground
    /// before it is empty, else within the road that runs on. If the deck ends on the way, or begins there, it is moved to that end.
    /// </summary>
    public Ramp RampFor(Int2 start, Dir4 way, bool down)
    {
        var straight = new Ramp(start, way, down, Side: false);
        if (!Grid.InBounds(start) || !straight.Cells.All(c => Grid.InBounds(c) && !Roads.IsRoad(c) && !Roads.IsCovered(Grid.Index(c))))
        {
            var beside = straight with { Side = true };
            if (!beside.Cells.All(Grid.InBounds)) return beside;
            var over = beside.Cells.Select(c => Roads.IsCovered(Grid.Index(c))).ToArray();
            var off = Dirs.Offsets[(int)way];
            // cells on, or back, to where the end of the deck is that of the ramp
            var move = down ? over[0] ? Math.Max(0, Array.IndexOf(over, false) - 1) : 0 : over[0] ? 0 : Array.IndexOf(over, true) is > 0 and var k ? k - (Ramp.Length - 1) : 0;
            return beside with { Start = start + new Int2(off.X * move, off.Y * move) };
        }
        return straight with { Lanes = Roads.Lanes[straight.From] };
    }

    /// <summary>Whether there are roads at both ends of a ramp for it to join, and nothing in its way that does not give way.</summary>
    public bool CanPlaceRamp(Ramp ramp)
    {
        if (!Grid.InBounds(ramp.Start) || !Grid.InBounds(ramp.End) || !Joins(ramp.From) || !Joins(ramp.To)) return false;
        if (!ramp.Side) return ramp.Cells.All(CanBuildOn) && !Roads.IsBeside(ramp.From) && !Roads.IsBeside(ramp.To);
        if (!Reaches(ramp) || !ramp.Cells.All(Plain) || ramp.Cells.Any(c => Roads.RampsBeside(c).Any(r => r.Way == ramp.Way))) return false;
        // the road has to come up to it and to go on after it
        var way = (int)ramp.Way;
        return Roads.Neighbor(ramp.From, (way + 2) & 3) is >= 0 and var before && Roads.LinkExists(RoadNetwork.LinkId(before, way)) && Roads.LinkExists(RoadNetwork.LinkId(ramp.To, way));

        // a street both ways without any other to its side, on either level, and room for the ramp on the deck
        bool Plain(Int2 c)
        {
            var i = Grid.Index(c);
            if (!Roads.IsRoad(c) || Roads.Highway[i] || Roads.OneWay[i] >= 0 || IsGate(i) || InterchangeAt(c) is not null || Roads.RampAt(c) is not null) return false;
            if (Buses.Stops.ContainsKey(i) || Roads.Lanes[RoadNetwork.Deck(i)] > MostBesideRamp) return false;
            foreach (var side in new[] { 1, 3 })
                if (Grid.Neighbor(i, ((int)ramp.Way + side) & 3) is >= 0 and var beside && (Roads.Lanes[beside] > 0 || Roads.IsCovered(beside))) return false;
            return true;
        }

        bool Joins(int road) => Roads.IsRoad(road) && !Roads.IsRamp(road) && !Roads.Highway[road] && InterchangeAt(Grid.FromIndex(road)) is null;
    }

    public long QuoteRamp(Ramp ramp) =>
        Ramp.Length * RoadCost(ramp.Lanes) * DeckCostFactor + (ramp.Side ? 0 : Specs.BulldozeCost * ramp.Cells.Count(c => BuildingOn(c) is not null));

    public bool PlaceRamp(Ramp ramp)
    {
        if (!CanPlaceRamp(ramp))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(QuoteRamp(ramp)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        if (!ramp.Side)
            foreach (var c in ramp.Cells) ClearFor(c);
        Roads.AddRamp(ramp);
        AfterRoadsChanged();
        Emit(SimEvent.Built);
        return true;
    }

    private void ClearFor(Int2 c)
    {
        var i = Grid.Index(c);
        if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
        _land.Clear(i);
    }

    /// <summary>Takes away the ramps that have lost the road at one of their ends.</summary>
    private void DropLooseRamps()
    {
        foreach (var r in Roads.Ramps.ToArray())
            if (Roads.Lanes[r.From] == 0 || Roads.Lanes[r.To] == 0) Roads.RemoveRamp(r);
    }

    private long DeckUpkeep()
    {
        // one at the side has no road of its own
        long sum = Specs.RoadUpkeepPer2Lanes * DeckUpkeepFactor * Ramp.Length * Roads.Ramps.Count(r => r.Side);
        for (var c = 0; c < Grid.CellCount; c++) sum += Specs.RoadUpkeepPer2Lanes * (Roads.Lanes[RoadNetwork.Deck(c)] / 2) * DeckUpkeepFactor;
        return sum;
    }
}
