namespace OpenCity.Sim;

/// <summary>Roundabouts: what the player puts in place of the lights where streets cross on the ground.</summary>
public sealed partial class SimWorld
{
    /// <summary>What keeps a roundabout away from a crossing. Homes, shops and firms in the way of a large one go, a small one becomes a large one.</summary>
    public Obstacle WhyNoRoundabout(Int2 centre, RoundaboutSize size)
    {
        if (!Grid.InBounds(centre)) return Obstacle.Edge;
        var i = Grid.Index(centre);
        var here = Roads.RoundaboutAt(centre);
        var grows = size == RoundaboutSize.Large && here is { Size: RoundaboutSize.Small };
        if (here is not null && !grows) return Obstacle.Roundabout;
        if (InterchangeAt(centre) is not null) return Obstacle.Interchange;
        if (Roads.Highway[i]) return Obstacle.Highway;
        if (!grows && !Roads.HasLights(i)) return Obstacle.NoLights;
        foreach (var c in new Roundabout(centre, size).Cells)
        {
            if (!Grid.InBounds(c)) return Obstacle.Edge;
            var on = Grid.Index(c);
            if (InterchangeAt(c) is not null) return Obstacle.Interchange;
            if (Roads.RoundaboutAt(c) is not null && !(grows && c == centre)) return Obstacle.Roundabout;
            if (Roads.Highway[on]) return Obstacle.Highway;
            if (Roads.Walkway[on]) return Obstacle.Walkway;
            if (IsGate(on)) return Obstacle.Edge;
            if (Roads.RampAt(c) is not null || Roads.IsBeside(on) || Roads.Ramps.Any(r => r.From == on || r.To == on)) return Obstacle.Ramp;
            if (Roads.IsCovered(on)) return Obstacle.Deck;
            if (Water[on] && size == RoundaboutSize.Large) return Obstacle.Water;
            if (Buses.Stops.ContainsKey(on)) return Obstacle.BusStop;
            if (BuildingOn(c) is { Kind: not BuildingKind.Zoned }) return Obstacle.Building;
            // only the two streets that cross lead on to it
            if (c.X != centre.X && c.Y != centre.Y && Roads.IsRoad(c)) return Obstacle.Road;
        }
        for (var d = 0; d < 4; d++)
        {
            if (size == RoundaboutSize.Small && Roads.Neighbor(i, d) is >= 0 and var arm && Roads.Lanes[arm] > 2) return Obstacle.TooWide;
            // the ring would open on to it
            if (size == RoundaboutSize.Large && HighwayAt(centre + Dirs.Offsets[d] + Dirs.Offsets[d])) return Obstacle.Highway;
        }
        return Obstacle.None;
    }

    /// <summary>The crossings that could be made into a roundabout of a size.</summary>
    public List<Int2> RoundaboutSites(RoundaboutSize size) =>
        [.. Enumerable.Range(0, Grid.CellCount).Where(i => MayTurnRound(i, size)).Select(Grid.FromIndex).Where(c => WhyNoRoundabout(c, size) == Obstacle.None)];

    private bool MayTurnRound(int cell, RoundaboutSize size) => Roads.HasLights(cell) || size == RoundaboutSize.Large && Roads.IsSmallRoundabout(cell);

    /// <summary>The crossing whose roundabout would take up a cell: that cell itself if it is one, or if none is.</summary>
    public Int2 RoundaboutCentre(Int2 cell, RoundaboutSize size)
    {
        if (size == RoundaboutSize.Small || !Grid.InBounds(cell) || MayTurnRound(Grid.Index(cell), size)) return cell;
        foreach (var c in new Roundabout(cell, size).Cells)
            if (Grid.InBounds(c) && MayTurnRound(Grid.Index(c), size)) return c;
        return cell;
    }

    /// <summary>What it costs, with the clearing of the buildings that lie there.</summary>
    public long QuoteRoundabout(Int2 centre, RoundaboutSize size) =>
        Specs.RoundaboutCost(size) + Specs.BulldozeCost * (long)new Roundabout(centre, size).Cells.Where(Grid.InBounds).Select(c => BuildingAt[Grid.Index(c)]).Where(id => id >= 0).Distinct().Count();

    public bool PlaceRoundabout(Int2 centre, RoundaboutSize size)
    {
        if (WhyNoRoundabout(centre, size) != Obstacle.None)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(QuoteRoundabout(centre, size)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        var round = new Roundabout(centre, size);
        foreach (var c in round.Cells) ClearFor(c);
        Roads.RemoveRoundabout(Grid.Index(centre));
        Roads.AddRoundabout(round);
        CityVersion++;
        AfterRoadsChanged();
        Emit(SimEvent.Built);
        return true;
    }
}
