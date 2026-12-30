namespace OpenCity.Sim;

/// <summary>Where people on foot get across the streets, and the crosswalks the player lays and takes away.</summary>
public sealed partial class SimWorld
{
    public const int CrosswalkCost = 50;

    private readonly Crossings _crossings;
    private (int Roads, int Stops) _crossingsOf = (-1, -1);

    /// <summary>The crossings as the roads and bus stops are now.</summary>
    public Crossings Crossings
    {
        get
        {
            if (_crossingsOf != (Roads.Version, Buses.StopsVersion)) LayCrossings();
            return _crossings;
        }
    }

    /// <summary>The bus stops in the city; not where coaches leave the map.</summary>
    private ICollection<int> StopCells => Buses.Coaches.Count == 0 ? Buses.Stops.Keys : [.. Buses.Stops.Keys.Where(c => !Buses.IsOutside(c))];

    private void LayCrossings()
    {
        _crossingsOf = (Roads.Version, Buses.StopsVersion);
        _crossings.Lay(StopCells);
    }

    /// <summary>Why no crosswalk can be laid here; none where there is one already.</summary>
    public Obstacle WhyNoCrosswalk(Int2 cell)
    {
        if (!Roads.IsRoad(cell)) return Obstacle.NoRoad;
        var i = Grid.Index(cell);
        if (Crossings.Midway(i)) return Obstacle.None;
        return Roads.Highway[i] ? Obstacle.Highway
            : Roads.Walkway[i] ? Obstacle.Walkway
            : _crossings.Bridge(i) ? Obstacle.Footbridge
            : InterchangeAt(cell) is not null ? Obstacle.Interchange
            : Roads.RoundaboutAt(cell) is not null || Enumerable.Range(0, 4).Any(d => _crossings.LeadsToRoundabout(i, d)) ? Obstacle.Roundabout
            : Roads.IsBeside(i) || Roads.IsRamp(i) ? Obstacle.Ramp
            : Roads.IsCovered(i) ? Obstacle.Deck
            : Roads.IsIntersection(i) ? Obstacle.Junction
            : IsGate(i) ? Obstacle.Edge
            : Buses.Stops.ContainsKey(i) ? Obstacle.BusStop
            : _crossings.HasRoom(i) ? Obstacle.None
            : Roads.IsBend(i, out _, out _) || Roads.NeighborCount(i) < 2 ? Obstacle.Corner
            : Obstacle.Ramp;
    }

    /// <summary>Lays a crosswalk across a street, or takes away the one that is there, whoever laid it.</summary>
    public bool ToggleCrosswalk(Int2 cell)
    {
        if (WhyNoCrosswalk(cell) != Obstacle.None)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var i = Grid.Index(cell);
        if (Crossings.Midway(i)) return TakeCrosswalk(i);
        if (!Budget.TrySpend(CrosswalkCost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        _crossings.Place(i);
        CrosswalksChanged();
        Emit(SimEvent.Built);
        return true;
    }

    private bool TakeCrosswalk(int cell)
    {
        _crossings.Take(cell, StopCells);
        CrosswalksChanged();
        return true;
    }

    private void CrosswalksChanged()
    {
        LayCrossings();
        CityVersion++;
    }

    private void ForgetCrosswalks() => _crossings.Forget(StopCells);

    private void RestoreCrosswalks(SaveGame.Data d)
    {
        static bool Known(int cell) => cell is >= 0 and < Grid.CellCount;
        foreach (var cell in (d.Crosswalks ?? []).Where(Known)) _crossings.Place(cell);
        foreach (var cell in (d.NoCrosswalks ?? []).Where(Known)) _crossings.Leave(cell);
        foreach (var cell in (d.Footbridges ?? []).Where(Known)) _crossings.PlaceBridge(cell);
        ForgetCrosswalks();
        LayCrossings();
    }
}
