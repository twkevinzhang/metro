namespace OpenCity.Sim;

/// <summary>Picking up a hand-placed building and putting it down somewhere else.</summary>
public sealed partial class SimWorld
{
    /// <summary>Share of the building price a move costs.</summary>
    public const float MoveCostShare = 0.2f;

    private Building? Movable(int id) => Buildings.ElementAtOrDefault(id) is { Kind: not (BuildingKind.Zoned or BuildingKind.MetroPortal) } b ? b : null;

    /// <summary>Whether this building can be picked up at all.</summary>
    public bool CanPickUp(int id) => Movable(id) is not null;

    private static IEnumerable<Int2> Lot(Int2 cell, int size) => Rect(cell, cell + new Int2(size - 1, size - 1));

    /// <summary>Whether this building may stand there, money aside. Its own lot counts as free.</summary>
    public bool CanMove(int id, Int2 to) => Movable(id) is { } b && to != b.Cell && WhyNoLot(to, b.Kind, id) == Obstacle.None;

    /// <summary>
    /// Price of the move: a fifth of the building, or for a metro station everything underground again, the station and
    /// its tunnels to the neighbouring stations.
    /// </summary>
    public long QuoteMove(int id, Int2 to)
    {
        if (Movable(id) is not { } b) return 0;
        if (b.Kind != BuildingKind.MetroStation) return (long)(Specs.UtilityCost(b.Kind) * MoveCostShare);
        var cells = 0;
        foreach (var n in Neighbours(id)) cells += to.ManhattanTo(Buildings[n]!.Cell);
        return MetroNetwork.StationCost + (long)cells * MetroNetwork.LineCostPerCell;
    }

    /// <summary>What the move of a station changes in the daily expenses: longer or shorter tunnels.</summary>
    public long QuoteMoveDaily(int id, Int2 to)
    {
        if (Movable(id) is not { Kind: BuildingKind.MetroStation } b) return 0;
        long cells = 0;
        foreach (var n in Neighbours(id)) cells += to.ManhattanTo(Buildings[n]!.Cell) - b.Cell.ManhattanTo(Buildings[n]!.Cell);
        return cells * MetroNetwork.TunnelUpkeepPerCell;
    }

    /// <summary>Stations a tunnel joins directly to this one.</summary>
    private HashSet<int> Neighbours(int station)
    {
        var found = new HashSet<int>();
        foreach (var l in Metro.Lines)
            for (var i = 0; i < l.Route.Length; i++)
            {
                int a = l.Route[i], b = l.Route[(i + 1) % l.Route.Length];
                if (a == station) found.Add(b);
                if (b == station) found.Add(a);
            }
        found.Remove(station);
        return found;
    }

    /// <summary>Moves a hand-placed building with its figures; vehicles it has out are called back. Only a station may go on a bond.</summary>
    public bool MoveBuilding(int id, Int2 to, bool bond = false)
    {
        if (!CanMove(id, to))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var b = Buildings[id]!;
        var station = b.Kind == BuildingKind.MetroStation;
        if (!Pay(QuoteMove(id, to), bond && station)) return false;
        Shift(b, to);
        Emit(SimEvent.Built);
        return true;
    }

    /// <summary>Has a hand-placed building stand somewhere else; whatever grew there makes way.</summary>
    private void Shift(Building b, Int2 to)
    {
        var id = b.Id;
        foreach (var c in Lot(b.Cell, b.Size)) Occupy(Grid.Index(c), -1);
        foreach (var c in Lot(to, b.Size))
        {
            var i = Grid.Index(c);
            if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
            _land.Clear(i);
            Occupy(i, id);
        }
        var oldAccess = b.AccessCell;
        if (b.IsMall) VoidDeliveries(id);
        _parks.Close(id);
        b.Cell = to;
        OpenDoors(b);
        if (b.Kind == BuildingKind.CoachTerminal) CoachesAfterChange();
        LookAtTheWayToTheFair(b);
        if (b.Kind == BuildingKind.MetroStation) Transit.Metro.MoveStation(id, oldAccess, Clock.PhysicsSeconds);
        if (b.Kind == BuildingKind.GarbageDump) RecallTrucks(id);
        if (b.Kind == BuildingKind.PoliceStation) RecallPatrols(id);
        if (b.Kind is BuildingKind.FireStation or BuildingKind.Clinic) RecallResponders(id);
        RecomputeUtilities();
        RecomputeCivic();
        CityVersion++;
    }
}
