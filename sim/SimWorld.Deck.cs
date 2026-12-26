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

    public bool CanPlaceDeck(Int2 c) => WhyNoDeck(c) == Obstacle.None;

    public bool CanPlaceDeck(Int2 a, Int2 b, byte lanes) => (a.X == b.X || a.Y == b.Y) && lanes is (2 or 4 or 6) && WhyNoDeck(a, b, lanes) == Obstacle.None;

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
    /// before it is empty, else within the road that runs on. That one is moved along to where it fits: to the end of the deck if
    /// that is on the way, else between the streets on both sides of where it was asked for.
    /// </summary>
    public Ramp RampFor(Int2 start, Dir4 way, bool down)
    {
        var straight = new Ramp(start, way, down, Side: false);
        if (Grid.InBounds(start) && straight.Cells.All(c => Grid.InBounds(c) && !Roads.IsRoad(c) && !Roads.IsCovered(Grid.Index(c))))
            return straight with { Lanes = Roads.Lanes[straight.From] };
        var off = Dirs.Offsets[(int)way];
        Ramp Moved(int by) => straight with { Side = true, Start = start + new Int2(off.X * by, off.Y * by) };
        var asked = Moved(0);
        if (asked.Cells.All(Grid.InBounds))
        {
            var over = asked.Cells.Select(c => Roads.IsCovered(Grid.Index(c))).ToArray();
            // cells on, or back, to where the end of the deck is that of the ramp
            asked = Moved(down ? over[0] ? Math.Max(0, Array.IndexOf(over, false) - 1) : 0 : over[0] ? 0 : Array.IndexOf(over, true) is > 0 and var k ? k - (Ramp.Length - 1) : 0);
        }
        // it still covers the cell that was asked for; from a crossing it is the street ahead
        var near = Grid.InBounds(start) && IsCrossing(start) ? [1] : new[] { 0, -1, -2, -3 };
        var others = near.Select(Moved).Where(r => r.Cells.All(Grid.InBounds)).ToArray();
        var fitting = others.Prepend(asked).Where(CanPlaceRamp).ToArray();
        // rather to the deck as it is than to one that has to be carried on
        foreach (var r in fitting)
            if (MissingDeck(r).Count == 0) return r;
        if (fitting.Length > 0) return fitting[0];
        // none fits: where it is only the direction, that is what to say
        foreach (var r in others.Prepend(asked))
            if (WhyNoRamp(r) == Obstacle.OneWay) return r;
        // else the one between the streets shows what is in the way
        foreach (var r in others)
            if (WhyNoRamp(r) is not (Obstacle.Junction or Obstacle.NoRoad)) return r;
        return asked;
    }

    /// <summary>The ramp for a pointer over a road: along that road, eastward or southward and <paramref name="turned"/>
    /// the other way, unless only one of the two fits. Null where there is no road.</summary>
    public Ramp? RampOver(Int2 cell, bool turned, bool down)
    {
        if (!Grid.InBounds(cell) || !Paved(cell)) return null;
        var ways = new[] { Dir4.E, Dir4.S }.Where(d => Paved(cell + Dirs.Offsets[(int)d]) || Paved(cell + Dirs.Offsets[(int)d.Opposite()])).ToArray();
        Ramp?[] ramps = [.. new[] { turned, !turned }.SelectMany(back => ways.Select(d => (Ramp?)RampFor(cell, back ? d.Opposite() : d, down)))];
        return ramps.FirstOrDefault(r => CanPlaceRamp(r!.Value))
            // what is in the way matters only where there is a deck to lead to
            ?? ramps.FirstOrDefault(r => WhyNoRamp(r!.Value) != Obstacle.NoDeck)
            ?? ramps.FirstOrDefault();

        bool Paved(Int2 c) => Roads.IsRoad(c) || Grid.InBounds(c) && Roads.IsCovered(Grid.Index(c));
    }

    /// <summary>Whether streets cross here; where lanes part for a ramp none does.</summary>
    private bool IsCrossing(Int2 c) => Roads.IsRoad(c) && Roads.IsIntersection(Grid.Index(c)) && !Roads.Parts(Grid.Index(c));

    /// <summary>
    /// The cells a deck is short of a ramp that has its upper end right after a crossing: the deck ends before that, or over it.
    /// They are built along with the ramp.
    /// </summary>
    public IReadOnlyList<Int2> MissingDeck(Ramp ramp)
    {
        if (!ramp.Side || !Grid.InBounds(ramp.Start) || !Grid.InBounds(ramp.End) || ramp.Cells.Any(c => Roads.IsCovered(Grid.Index(c)))) return [];
        var (top, crossing, beyond) = Upwards(ramp);
        return !Grid.InBounds(crossing) || !IsCrossing(crossing) ? []
            : IsDeck(crossing) ? [top]
            : IsDeck(beyond) ? [crossing, top]
            : [];
    }

    /// <summary>The upper end of a ramp and the two cells that follow on the deck.</summary>
    private static (Int2 Top, Int2 Next, Int2 Beyond) Upwards(Ramp ramp)
    {
        var on = Dirs.Offsets[(int)(ramp.Down ? ramp.Way.Opposite() : ramp.Way)];
        var top = ramp.Down ? ramp.Start : ramp.End;
        return (top, top + on, top + on + on);
    }

    private bool IsDeck(Int2 c) => Grid.InBounds(c) && Roads.IsCovered(Grid.Index(c)) && Roads.RampAt(c) is null;

    /// <summary>Lanes of the deck that is carried on to a ramp.</summary>
    private byte DeckBefore(Ramp ramp)
    {
        var (_, next, beyond) = Upwards(ramp);
        return Roads.Lanes[RoadNetwork.Deck(Grid.Index(IsDeck(next) ? next : beyond))];
    }

    public bool CanPlaceRamp(Ramp ramp) => WhyNoRamp(ramp) == Obstacle.None;

    public long QuoteRamp(Ramp ramp) =>
        Ramp.Length * RoadCost(ramp.Lanes) * DeckCostFactor + (ramp.Side ? 0 : Specs.BulldozeCost * ramp.Cells.Count(c => BuildingOn(c) is not null))
        + (MissingDeck(ramp) is { Count: > 0 } missing ? QuoteDeck(missing[0], missing[^1], DeckBefore(ramp)) : 0);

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
        if (MissingDeck(ramp) is { Count: > 0 } missing)
        {
            var lanes = DeckBefore(ramp);
            // it goes on the way the deck does
            var (_, next, beyond) = Upwards(ramp);
            var way = Roads.OneWay[RoadNetwork.Deck(Grid.Index(IsDeck(beyond) ? beyond : next))];
            foreach (var node in missing.Select(c => RoadNetwork.Deck(Grid.Index(c))))
            {
                Roads.Set(node, lanes);
                if (way == (sbyte)ramp.Way) Roads.SetOneWay(node, way);
            }
        }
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

    /// <summary>Takes away the ramps that have lost the road at one of their ends, and the small roundabouts where streets no longer cross.</summary>
    private void DropLoose()
    {
        foreach (var r in Roads.Roundabouts.ToArray())
            if (r.Size == RoundaboutSize.Small && !Roads.IsIntersection(Grid.Index(r.Centre))) Roads.RemoveRoundabout(Grid.Index(r.Centre));
        foreach (var r in Roads.Ramps.ToArray())
            if (Roads.Lanes[r.From] == 0 || Roads.Lanes[r.To] == 0) Roads.RemoveRamp(r);
    }

    private long DeckUpkeep()
    {
        // one at the side has no road of its own
        long sum = Specs.RoadUpkeepPer2Lanes * DeckUpkeepFactor * Ramp.Length * Roads.Ramps.Count(r => r.Side);
        // the ramps of an interchange are kept with it
        for (var c = 0; c < Grid.CellCount; c++)
            if (Roads.SlopeAt(RoadNetwork.Deck(c)) is null) sum += Specs.RoadUpkeepPer2Lanes * (Roads.Lanes[RoadNetwork.Deck(c)] / 2) * DeckUpkeepFactor;
        return sum;
    }
}
