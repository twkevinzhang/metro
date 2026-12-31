namespace OpenCity.Sim;

/// <summary>Where a mall could get a load from.</summary>
/// <param name="Park">The logistics park's building number; -1 for goods from beyond the edge of the map.</param>
/// <param name="Seed">Tells the park from a later building under the same number.</param>
/// <param name="Cell">The road cell the lorry would start from: the park's, or a gate. -1 when there is none.</param>
/// <param name="To">The road cell at the door of the mall that is quickest from there, -1 for the main one.</param>
/// <param name="Station">The freight station it would start from, by its building number; -1 for a gate or a park.</param>
/// <param name="Seconds">What the trip to the mall takes just now, any wait at the gate included. A park's is already made longer by how its last one went.</param>
public readonly record struct Offer(int Park, int Seed, int Cell, float Seconds, int To = -1, int Station = -1)
{
    /// <summary>From outside, by way of this gate, or of the road cell at the door of the freight station; -1 when none leads to the mall.</summary>
    public static Offer FromOutside(int gate, float seconds, int to = -1, int station = -1) => new(-1, 0, gate, seconds, to, station);
}

/// <summary>A load that has been ordered, for somebody to send.</summary>
/// <param name="Park">The park whose lorry it is, -1 for one from outside.</param>
/// <param name="Free">Seconds the trip takes on an empty road.</param>
public readonly record struct Shipment(TripRequest Trip, int Park, float Free);

/// <summary>How a park's lorry did on its way to a mall. The park may be gone by now: compare the seed.</summary>
/// <param name="Seconds">What the trip took; what it should have where that is not known.</param>
/// <param name="Ratio">How much longer that is than on an empty road.</param>
public readonly record struct ParkTrip(int Park, int Seed, int Mall, bool Failed, float Seconds, float Ratio);

/// <summary>A load nobody wants any more, still on the road.</summary>
/// <param name="Park">The park it came from, -1 for one from outside.</param>
public readonly record struct VoidLoad(TripOwner Lorry, int Park);

/// <summary>Malls order lorries once stock runs low, from a logistics park or from outside, whichever is quicker.</summary>
/// <param name="states">What is kept about each mall, by building number.</param>
/// <param name="ended">Hears how each load that was still wanted ended; nothing comes of it here.</param>
public sealed class Restocking(IBuildings buildings, IReadOnlyList<MallState?> states, Action<HaulEnded>? ended = null)
{
    private sealed class Delivery
    {
        public int Mall, Gate, Load, From, Dest, ParkSeed;
        /// <summary>The source building of a lorry from inside the city; -1 for one from outside.</summary>
        public int Park = -1;
        /// <summary>Seconds the trip takes on an empty road.</summary>
        public float Free;
        /// <summary>The mall is gone or closed: the lorry only drives off and is forgotten.</summary>
        public bool Void;
    }

    private readonly Dictionary<int, Delivery> _deliveries = [];
    private int _nextId;
    /// <summary>How much longer than empty roads the last lorry from each gate took.</summary>
    private readonly Dictionary<int, float> _gateRatio = [];

    /// <summary>The loads on the road, by the id of their <see cref="TripOwner"/>.</summary>
    public IReadOnlyCollection<int> Out => _deliveries.Keys;

    /// <summary>How much longer than on empty roads the last lorry took, for each gate that one has come through.</summary>
    public IReadOnlyCollection<float> GateRatios => _gateRatio.Values;

    /// <summary>A wholesale market fills the malls up every night: they have larger shelves, and send for more themselves only with less than one load left.</summary>
    public bool Bulk { get; set; }

    /// <summary>Shares a mall of this level holds when full.</summary>
    public int CapOf(int level) => ShopSpecs.StockCap(level) * (Bulk ? MarketSpecs.ShelfFactor : 1);

    /// <summary>Whether an open mall is short of goods, those on their way included.</summary>
    public bool IsDue(int mall) => ShopRules.IsOpen(buildings, mall) && buildings.Level(mall) is var level
        && states[mall]!.Stock + states[mall]!.OnTheWay < (Bulk ? ShopSpecs.LoadSize(level) : ShopSpecs.StockCap(level) * ShopSpecs.ReorderShare);

    /// <summary>What it takes to fill the shelves of an open mall, beyond what is on its way there.</summary>
    public int Lacks(int mall) => buildings.Exists(mall) && ShopRules.IsMall(buildings.Lot(mall)) && ShopRules.IsOpen(buildings, mall)
        ? Math.Max(0, CapOf(buildings.Level(mall)) - states[mall]!.Stock - states[mall]!.OnTheWay) : 0;

    /// <summary>More goods on the shelves, as far as they hold them. Shelves that were larger until now keep what is on them.</summary>
    private void Shelve(int mall, int load) =>
        states[mall]!.Stock = Math.Max(states[mall]!.Stock, Math.Min(CapOf(buildings.Level(mall)), states[mall]!.Stock + load));

    /// <summary>What a load from outside is likely to take, going by how the last one from there did; endless when there is no way.</summary>
    public float Expected(in Offer outside) => outside.Cell >= 0 ? outside.Seconds * _gateRatio.GetValueOrDefault(outside.Cell, 1f) : float.PositiveInfinity;

    /// <summary>The quickest source of a load, a park before a gate and the first park when they are equal; null when none can get there.</summary>
    /// <param name="parks">Those with a lorry to spare.</param>
    public Offer? Quickest(in Offer outside, ReadOnlySpan<Offer> parks)
    {
        var gateEstimate = Expected(outside);
        Offer? park = null;
        var parkEstimate = float.PositiveInfinity;
        foreach (var p in parks)
        {
            if (p.Seconds >= parkEstimate) continue;
            (park, parkEstimate) = (p, p.Seconds);
        }
        return !float.IsFinite(Math.Min(gateEstimate, parkEstimate)) ? null : park is not null && parkEstimate <= gateEstimate ? park : outside;
    }

    /// <summary>A lorry has come in by a gate and taken so many times as long as on empty streets.</summary>
    public void CameIn(int gate, float ratio) => _gateRatio[gate] = ratio;

    /// <summary>
    /// Has one load sent from the <see cref="Quickest"/> source; null when none can reach the mall.
    /// It is on the books by the time this returns, so the lorry may arrive the moment it is sent.
    /// </summary>
    /// <inheritdoc cref="Quickest"/>
    public Shipment? Order(int mall, in Offer outside, ReadOnlySpan<Offer> parks)
    {
        if (Quickest(outside, parks) is not { } from) return null;
        var load = ShopSpecs.LoadSize(buildings.Level(mall));
        var delivery = new Delivery { Mall = mall, Load = load };
        var id = _nextId++;
        _deliveries[id] = delivery;
        states[mall]!.OnTheWay += load;
        var inside = from.Park >= 0;
        if (inside) (delivery.Park, delivery.ParkSeed) = (from.Park, from.Seed);
        else delivery.Gate = from.Cell;
        (delivery.From, delivery.Dest) = (from.Cell, from.To >= 0 ? from.To : buildings.Lot(mall).AccessCell);
        delivery.Free = FreeSeconds(from.Cell, delivery.Dest);
        return new(new TripRequest(new(TripPurpose.Delivery, id), VehicleKinds.Truck, from.Cell, delivery.Dest, FromOutside: !inside && from.Station < 0, FromLot: inside ? from.Park : from.Station, ToLot: mall), delivery.Park, delivery.Free);
    }

    internal static float FreeSeconds(int from, int to) =>
        Math.Max(1, Grid.FromIndex(from).ManhattanTo(Grid.FromIndex(to))) * Grid.CellMeters / Shared.FreeFlowSpeed;

    /// <summary>The mall a load is for that is still wanted, or -1.</summary>
    public int MallOf(int id) => _deliveries.TryGetValue(id, out var d) && !d.Void ? d.Mall : -1;

    /// <summary>A lorry is at its mall, or failed to get there. Returns what the park it came from has to know, null for one from outside or one that was called off.</summary>
    public ParkTrip? Finish(int id, bool failed, float travel)
    {
        if (!_deliveries.Remove(id, out var d) || d.Void) return null;
        var ratio = failed ? Shared.FreightAwful : travel > 0 ? travel / d.Free : 1f;
        if (buildings.Exists(d.Mall) && ShopRules.IsMall(buildings.Lot(d.Mall)))
        {
            var mall = states[d.Mall]!;
            if (!failed)
            {
                Shelve(d.Mall, d.Load);
                if (d.Park < 0) mall.OutsideLoadsToday++;
                else mall.ParkLoadsToday++;
            }
            mall.OnTheWay = Math.Max(0, mall.OnTheWay - d.Load);
            mall.LastLoadRatio = ratio;
        }
        ended?.Invoke(new(d.Park >= 0 ? d.Park : HaulEnded.Outside, d.Mall, d.From, d.Dest, d.Free, d.Free * ratio, failed));
        if (d.Park >= 0) return new(d.Park, d.ParkSeed, d.Mall, failed, travel > 0 ? travel : d.Free, ratio);
        if (d.Gate >= 0) _gateRatio[d.Gate] = ratio;
        return null;
    }

    /// <summary>A factory sends a load of its own accord, which counts like one that was ordered. Returns how much it is.</summary>
    public int Expect(int mall) => Expect(mall, ShopSpecs.LoadSize(buildings.Level(mall)));

    /// <summary>The same for a load of the wholesale market, of any size.</summary>
    public int Expect(int mall, int load)
    {
        states[mall]!.OnTheWay += load;
        return load;
    }

    /// <summary>A lorry of a factory or of the wholesale market is at the mall, or failed to get there.</summary>
    public void Receive(int mall, int load, bool failed)
    {
        if (!buildings.Exists(mall) || !ShopRules.IsMall(buildings.Lot(mall))) return;
        var state = states[mall]!;
        if (!failed)
        {
            Shelve(mall, load);
            state.ParkLoadsToday++;
        }
        state.OnTheWay = Math.Max(0, state.OnTheWay - load);
    }

    /// <summary>A mall is gone or closed: its loads on the road are of no use any more, and somebody has to turn them round. Nothing else comes of them.</summary>
    public List<VoidLoad> Cancel(int mall)
    {
        var mine = new List<VoidLoad>();
        foreach (var (id, d) in _deliveries)
        {
            if (d.Mall != mall || d.Void) continue;
            d.Void = true;
            mine.Add(new(new(TripPurpose.Delivery, id), d.Park));
        }
        // those of a wholesale market too, which turns its own lorries round
        if (buildings.Exists(mall)) states[mall]!.OnTheWay = 0;
        return mine;
    }
}
