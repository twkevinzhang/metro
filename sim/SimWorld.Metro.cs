namespace OpenCity.Sim;

public sealed partial class SimWorld
{
    public bool PlaceStation(Int2 cell)
    {
        if (!Grid.InBounds(cell) || Roads.IsRoad(cell))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        var i = Grid.Index(cell);
        if (BuildingAt[i] >= 0 && Buildings[BuildingAt[i]]!.Kind != BuildingKind.Zoned)
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(MetroNetwork.StationCost))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        if (BuildingAt[i] >= 0) Demolish(BuildingAt[i]);
        Zones[i] = ZoneType.None;
        var b = NewBuilding(cell, BuildingKind.MetroStation, ZoneType.None, 1);
        BuildingAt[i] = b.Id;
        b.AccessCell = FindAccess(b);
        Metro.Touch();
        Emit(SimEvent.Built);
        return true;
    }

    public long QuoteMetro(Int2 a, Int2 b) => (long)MetroNetwork.LineCostPerCell * a.ManhattanTo(b);

    public bool ConnectMetro(Int2 a, Int2 b)
    {
        if (BuildingOn(a) is not { Kind: BuildingKind.MetroStation } sa || BuildingOn(b) is not { Kind: BuildingKind.MetroStation } sb || sa.Id == sb.Id || Metro.Connected(sa.Id, sb.Id))
        {
            Emit(SimEvent.Invalid);
            return false;
        }
        if (!Budget.TrySpend(QuoteMetro(sa.Cell, sb.Cell)))
        {
            Emit(SimEvent.NotEnoughMoney);
            return false;
        }
        Metro.Lines.Add((sa.Id, sb.Id));
        Metro.Touch();
        Emit(SimEvent.Built);
        return true;
    }

    private Building? NearestStation(int cell)
    {
        if (Metro.Lines.Count == 0) return null;
        var c = Grid.FromIndex(cell);
        Building? best = null;
        var bestD = MetroNetwork.WalkRadiusCells + 1;
        foreach (var (a, b) in Metro.Lines)
        {
            foreach (var id in new[] { a, b })
            {
                if (Buildings[id] is not { } s) continue;
                var d = s.Cell.ManhattanTo(c);
                if (d < bestD) { bestD = d; best = s; }
            }
        }
        return best;
    }

    /// <summary>Send a traveller by metro when it is faster than driving right now.</summary>
    private bool TryMetro(int r, int from, int to, double now)
    {
        var s1 = NearestStation(from);
        var s2 = NearestStation(to);
        if (s1 is null || s2 is null || s1.Id == s2.Id) return false;
        var route = Metro.Route(s1.Id, s2.Id, Buildings);
        if (route is not { } rt) return false;
        var walkCells = s1.Cell.ManhattanTo(Grid.FromIndex(from)) + s2.Cell.ManhattanTo(Grid.FromIndex(to));
        var metro = walkCells * Grid.CellMeters / MetroNetwork.WalkSpeed
                    + MetroNetwork.WaitSeconds
                    + rt.cells * Grid.CellMeters / MetroNetwork.TrainSpeed
                    + rt.hops * MetroNetwork.StopSeconds;
        var car = Traffic.Paths.TravelSeconds(from, to) + MetroNetwork.ParkingSeconds;
        if (metro >= car) return false;
        Metro.InTransit.Enqueue((r, metro), now + metro);
        Metro.RidersToday++;
        return true;
    }

    private void DeliverMetroRiders()
    {
        var now = Clock.PhysicsSeconds;
        while (Metro.InTransit.TryPeek(out var rider, out var at) && at <= now)
        {
            Metro.InTransit.Dequeue();
            OnArrive(rider.owner, false, rider.travel);
        }
    }
}
