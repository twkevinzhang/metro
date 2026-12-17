namespace OpenCity.Sim;

/// <summary>Malls order restocking lorries once stock runs low; for now they come from outside the map through a gate.</summary>
public sealed partial class SimWorld
{
    /// <summary>Vehicle owners at or below this value (and above the freight base) are restocking lorries (owner = base - delivery id).</summary>
    internal const int DeliveryOwnerBase = -400_000_000;

    private sealed class Delivery
    {
        public int Id, Mall, Gate, Load, Dest, ParkSeed;
        /// <summary>The source building of a lorry from inside the city; -1 for one from outside.</summary>
        public int Park = -1;
        /// <summary>Seconds the trip takes on an empty road.</summary>
        public float Free;
        /// <summary>The mall is gone or closed: the lorry only drives off and is forgotten.</summary>
        public bool Void;
    }

    private readonly Dictionary<int, Delivery> _deliveries = [];
    private int _nextDeliveryId;
    /// <summary>How much longer than empty roads the last lorry from each gate took.</summary>
    private readonly Dictionary<int, float> _gateRatio = [];

    public int DeliveriesOut => _deliveries.Count;

    private void RestockMalls()
    {
        foreach (var b in Buildings)
        {
            if (b is not { IsMall: true } mall || !IsOpen(mall)) continue;
            if (mall.Stock + mall.OnTheWay < CommerceSpecs.StockCap(mall.Level) * CommerceSpecs.ReorderShare) Order(mall);
        }
    }

    /// <summary>Picks the quickest source for one lorry and sends it; false when none can reach the mall.</summary>
    private bool Order(Building mall)
    {
        var gateEstimate = float.PositiveInfinity;
        var gate = GateFor(mall.AccessCell, mall.Id, inbound: true);
        if (gate >= 0)
            gateEstimate = (Traffic.Paths.TravelSeconds(gate, mall.AccessCell) + GateWait(gate)) * _gateRatio.GetValueOrDefault(gate, 1f);

        Building? park = null;
        var parkEstimate = float.PositiveInfinity;
        foreach (var p in Buildings)
        {
            if (p is not { Industry: IndustryKind.Logistics } || !IsOpen(p) || p.DeliveriesToday >= p.Level * IndustrySpecs.DeliveriesPerLevel) continue;
            var estimate = Traffic.Paths.TravelSeconds(p.AccessCell, mall.AccessCell) * p.LastDeliveryRatio;
            if (estimate >= parkEstimate) continue;
            (park, parkEstimate) = (p, estimate);
        }
        if (!float.IsFinite(Math.Min(gateEstimate, parkEstimate))) return false;

        var load = CommerceSpecs.LoadSize(mall.Level);
        var delivery = new Delivery { Id = _nextDeliveryId++, Mall = mall.Id, Load = load, Dest = mall.AccessCell };
        var owner = DeliveryOwnerBase - delivery.Id;
        // registered before the lorry sets out: a trip to the cell it starts from arrives inside Spawn
        _deliveries[delivery.Id] = delivery;
        mall.OnTheWay += load;
        if (park is not null && parkEstimate <= gateEstimate)
        {
            delivery.Park = park.Id;
            delivery.ParkSeed = park.Seed;
            delivery.Free = FreeSeconds(park.AccessCell, mall.AccessCell);
            park.DeliveriesToday++;
            NoteFreightSent(park, delivery.Free);
            Traffic.Spawn(park.AccessCell, mall.AccessCell, owner, KindTruck, Clock.PhysicsSeconds);
        }
        else
        {
            delivery.Gate = gate;
            delivery.Free = FreeSeconds(gate, mall.AccessCell);
            EnterCity(gate, mall.AccessCell, owner, KindTruck);
        }
        return true;
    }

    /// <summary>The open logistics park a lorry from this cell reaches soonest, whatever its load; -1 when none can be reached.</summary>
    private int NearestPark(int cell)
    {
        var best = float.PositiveInfinity;
        var found = -1;
        foreach (var p in Buildings)
        {
            if (p is not { Industry: IndustryKind.Logistics } || !IsOpen(p)) continue;
            var time = Traffic.Paths.TravelSeconds(cell, p.AccessCell);
            if (time >= best) continue;
            (best, found) = (time, p.Id);
        }
        return found;
    }

    private static float FreeSeconds(int from, int to) =>
        Math.Max(1, Grid.FromIndex(from).ManhattanTo(Grid.FromIndex(to))) * Grid.CellMeters / IndustrySpecs.FreeFlowSpeed;

    private void OnDeliveryArrive(int id, bool failed, float travel)
    {
        if (!_deliveries.Remove(id, out var d) || d.Void) return;
        if (Buildings.ElementAtOrDefault(d.Mall) is { IsMall: true } mall)
        {
            if (!failed)
            {
                mall.Stock = Math.Min(CommerceSpecs.StockCap(mall.Level), mall.Stock + d.Load);
                if (d.Park < 0) mall.OutsideLoadsToday++;
                else mall.ParkLoadsToday++;
            }
            mall.OnTheWay = Math.Max(0, mall.OnTheWay - d.Load);
        }
        var ratio = failed ? IndustrySpecs.FreightAwful : travel > 0 ? travel / d.Free : 1f;
        if (d.Park < 0)
        {
            if (d.Gate >= 0) _gateRatio[d.Gate] = ratio;
        }
        // the park may be gone, or its number reused by another building: then nobody is scored
        else if (Buildings.ElementAtOrDefault(d.Park) is { Industry: IndustryKind.Logistics } park && park.Seed == d.ParkSeed)
        {
            NoteFreightDone(park, failed, travel > 0 ? travel : d.Free);
            park.LastDeliveryRatio = ratio;
            if (!failed) park.ServedMalls.Add(d.Mall);
        }
    }

    /// <summary>The lorries bound for a mall that is gone or closed turn round for where they came from.</summary>
    private void VoidDeliveries(int mallId)
    {
        var mine = new Dictionary<int, Delivery>();
        foreach (var d in _deliveries.Values)
            if (d.Mall == mallId && !d.Void)
            {
                d.Void = true;
                mine[DeliveryOwnerBase - d.Id] = d;
            }
        if (mine.Count == 0) return;
        Traffic.Redirect(mine.Values.Select(d => d.Dest).Distinct().ToArray(),
            (at, owner) => mine.TryGetValue(owner, out var d) ? d.Park < 0 ? GateFor(at, owner, inbound: false) : Buildings.ElementAtOrDefault(d.Park)?.AccessCell ?? -1 : -1);
        if (Buildings.ElementAtOrDefault(mallId) is { } mall) mall.OnTheWay = 0;
    }
}
