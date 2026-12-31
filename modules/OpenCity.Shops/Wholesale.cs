namespace OpenCity.Sim;

/// <summary>What a save keeps of the wholesale market. Whatever was on the road is back where it came from: goods for the malls in the hall, those for the hall not bought yet.</summary>
/// <param name="Owed">What each mall is still to get tonight, as building number and shares.</param>
/// <param name="Night">Lorries that got to a mall in time and too late since the last night began, and what the first of them brought.</param>
/// <param name="Unpaid">Shares that got there in time and that the city has not been paid for.</param>
public sealed record SavedWholesale(int Stock, int[][] Owed, int[] Night, int Unpaid);

/// <summary>A lorry of the wholesale market, or one on the way to it, has ended its trip.</summary>
/// <param name="Mall">The mall it was for, -1 for the hall itself.</param>
/// <param name="Park">The logistics park it came from; -1 for one from outside, and for the hall's own.</param>
/// <param name="Seed">Tells the mall or the park from a later building under its number.</param>
/// <param name="Gate">The way in it took from outside, or -1.</param>
/// <param name="Free">Seconds the trip takes on empty streets; <paramref name="Took"/> what it did.</param>
/// <param name="CalledOff">The mall is gone or closed: the goods are back in the hall.</param>
public readonly record struct MarketTrip(int Mall, int Park, int Seed, int Gate, int From, int To, int Shares, int Day, float Free, float Took, bool Failed, bool CalledOff);

/// <summary>
/// The wholesale market: before dawn it buys what the malls have sold, from logistics parks and from outside, and its own lorries take
/// it round. Which way they drive is not its business.
/// </summary>
/// <param name="states">What is kept about each mall, by building number.</param>
public sealed class Wholesale(IBuildings buildings, IReadOnlyList<MallState?> states, Restocking malls, SimClock clock)
{
    private sealed class Lorry
    {
        public int Mall = -1, Park = -1, Seed, Gate = -1, From, To, Shares, Day;
        public float Free;
        public bool Void;
    }

    private readonly Dictionary<int, Lorry> _out = [];
    private int _nextId;
    /// <summary>What each mall is still to get, by building number.</summary>
    private readonly SortedDictionary<int, int> _owed = [];
    /// <summary>When each of its lorries that is on the way back or loading can leave again.</summary>
    private readonly List<double> _resting = [];
    private int _own, _toBuy, _bought;

    /// <summary>Shares in the hall, and those on their way to it.</summary>
    public int Stock { get; private set; }
    public int Coming { get; private set; }
    /// <summary>Lorries that got to a mall in time and too late since the last night began, and the shares that came in time.</summary>
    public int InTime { get; private set; }
    public int Late { get; private set; }
    public int SharesInTime { get; private set; }
    private int _unpaid;

    /// <summary>What the malls are still to get, those lorries on the road not included.</summary>
    public int Owed => _owed.Values.Sum();
    /// <summary>Its own lorries on the road.</summary>
    public int LorriesOut => _own;
    /// <summary>Everything on the road, by the id of its <see cref="TripOwner"/>.</summary>
    public IReadOnlyCollection<int> Out => _out.Keys;

    public int FreeLorries => Math.Max(0, MarketSpecs.Lorries - _own - _resting.Count(until => until > clock.PhysicsSeconds));

    /// <summary>A new night: what each mall lacks is what it is to get, whatever was left of the night before.</summary>
    public void NightFalls(IEnumerable<int> open)
    {
        _owed.Clear();
        foreach (var mall in open)
            if (malls.Lacks(mall) is > 0 and var shares) _owed[mall] = shares;
        (InTime, Late, SharesInTime) = (0, 0, 0);
        Plan();
    }

    private void Plan() => (_toBuy, _bought) = (Math.Max(0, Owed - Stock - Coming), 0);

    // ---- buying ----

    /// <summary>Whether another load should be on its way by this minute: they are sent for evenly over the night, not all at once.</summary>
    public bool Buys(int minute) => minute is >= MarketSpecs.BuysFrom and < MarketSpecs.BuysTo
        && _bought < _toBuy * Math.Min(1.0, (minute + 1 - MarketSpecs.BuysFrom) / (double)(MarketSpecs.BoughtBy - MarketSpecs.BuysFrom));

    /// <summary>A load is sent for. It is on the books by the time this returns, so the lorry may arrive the moment it is sent.</summary>
    /// <param name="to">The road cell at the door of the hall.</param>
    public Shipment Buy(int hall, in Offer from, int to)
    {
        var inside = from.Park >= 0;
        var shares = MarketSpecs.LoadSize * (inside ? 1 : MarketSpecs.LoadsFromOutside);
        var id = Leave(new() { Park = from.Park, Seed = from.Seed, Gate = inside ? -1 : from.Cell, From = from.Cell, To = to, Shares = shares });
        Coming += shares;
        _bought += shares;
        return new(new(new(TripPurpose.Wholesale, id), VehicleKinds.Truck, from.Cell, to, FromOutside: !inside && from.Station < 0, FromLot: inside ? from.Park : from.Station, ToLot: hall), from.Park, _out[id].Free);
    }

    private int Leave(Lorry lorry)
    {
        var id = _nextId++;
        (lorry.Day, lorry.Free) = (clock.Day, Restocking.FreeSeconds(lorry.From, lorry.To));
        _out[id] = lorry;
        return id;
    }

    // ---- taking it round ----

    /// <summary>The mall that lacks most, and how much one lorry takes there now; null when there is nothing to send, or it is worth waiting for more goods. Malls that need nothing any more are struck off.</summary>
    public (int Mall, int Shares)? Next()
    {
        if (FreeLorries == 0) return null;
        while (_owed.Count > 0)
        {
            var (mall, most) = (-1, 0);
            foreach (var (id, owed) in _owed)
                if (Math.Min(owed, malls.Lacks(id)) is var lacks && lacks > most) (mall, most) = (id, lacks);
            if (mall < 0)
            {
                _owed.Clear();
                return null;
            }
            var load = Math.Min(MarketSpecs.LoadSize, most);
            if (Stock < load && Coming > 0) return null;
            if (Stock == 0)
            {
                // nothing more will come: the malls see to it themselves
                if (clock.MinuteOfDay >= MarketSpecs.BuysTo) _owed.Clear();
                return null;
            }
            return (mall, Math.Min(load, Stock));
        }
        return null;
    }

    /// <summary>No lorry gets to a mall: it is not to get anything tonight.</summary>
    public void GiveUp(int mall) => _owed.Remove(mall);

    /// <summary>One of its lorries is off to a mall; on the books at once, like <see cref="Buy"/>.</summary>
    /// <param name="from">The road cell at the door of the hall; <paramref name="to"/> the one where it unloads.</param>
    public TripRequest Send(int hall, int mall, int shares, int from, int to)
    {
        var id = Leave(new() { Mall = mall, Seed = buildings.Lot(mall).Seed, From = from, To = to, Shares = shares });
        _own++;
        Stock -= shares;
        if ((_owed[mall] -= shares) <= 0) _owed.Remove(mall);
        malls.Expect(mall, shares);
        return new(new(TripPurpose.Wholesale, id), VehicleKinds.Truck, from, to, FromLot: hall, ToLot: mall);
    }

    /// <summary>A lorry is where it was going, or failed to get there. Goods for the hall are in it, those that found no mall are back; what a mall got is up to <see cref="Unloaded"/>.</summary>
    public MarketTrip? Finish(int id, bool failed, float travel)
    {
        if (!_out.Remove(id, out var l)) return null;
        var took = failed ? l.Free * Shared.FreightAwful : travel > 0 ? travel : l.Free;
        if (l.Mall < 0)
        {
            Coming -= l.Shares;
            if (failed) _bought -= l.Shares;
            else Stock += l.Shares;
        }
        else
        {
            _own--;
            _resting.RemoveAll(until => until <= clock.PhysicsSeconds);
            _resting.Add(clock.PhysicsSeconds + (l.Void ? 0 : took) + MarketSpecs.LoadMinutes * SimClock.TicksPerGameMinute * SimClock.PhysicsPerTick);
            if (l.Void) Stock += l.Shares;
            else if (Stands(l.Mall, l.Seed)) states[l.Mall]!.LastLoadRatio = took / l.Free;
        }
        return new(l.Mall, l.Park, l.Seed, l.Gate, l.From, l.To, l.Shares, l.Day, l.Free, took, failed, l.Void);
    }

    private bool Stands(int mall, int seed) => buildings.Exists(mall) && buildings.Lot(mall) is var lot && lot.Seed == seed && ShopRules.IsMall(lot);

    /// <summary>The goods are at the mall, or lost on the way: then they are back in the hall.</summary>
    public void Unloaded(in MarketTrip trip, bool lost)
    {
        var stands = Stands(trip.Mall, trip.Seed);
        if (stands) malls.Receive(trip.Mall, trip.Shares, lost);
        if (lost || !stands)
        {
            Stock += trip.Shares;
            return;
        }
        if (clock.Day == trip.Day && clock.MinuteOfDay < MarketSpecs.PaidUntil)
        {
            InTime++;
            SharesInTime += trip.Shares;
            _unpaid += trip.Shares;
        }
        else Late++;
    }

    /// <summary>A mall is gone or closed: it gets nothing more, and its lorries are to turn round for the hall.</summary>
    public List<TripOwner> Cancel(int mall)
    {
        _owed.Remove(mall);
        var mine = new List<TripOwner>();
        foreach (var (id, l) in _out)
        {
            if (l.Mall != mall || l.Void) continue;
            l.Void = true;
            mine.Add(new(TripPurpose.Wholesale, id));
        }
        return mine;
    }

    /// <summary>Midnight: what the city is owed for the goods that were there in time.</summary>
    public long CloseDay()
    {
        var paid = (long)_unpaid * MarketSpecs.CentsPerShare / 100;
        _unpaid = 0;
        return paid;
    }

    // ---- saves ----

    public SavedWholesale Capture()
    {
        var (stock, owed) = (Stock, new SortedDictionary<int, int>(_owed));
        foreach (var l in _out.Values)
        {
            if (l.Mall < 0) continue;
            stock += l.Shares;
            if (!l.Void && Stands(l.Mall, l.Seed)) owed[l.Mall] = owed.GetValueOrDefault(l.Mall) + l.Shares;
        }
        return new(stock, [.. owed.Select(o => new[] { o.Key, o.Value })], [InTime, Late, SharesInTime], _unpaid);
    }

    public void Restore(SavedWholesale d)
    {
        Stock = Math.Max(0, d.Stock);
        foreach (var o in d.Owed)
            if (o is [var mall, > 0 and var shares] && buildings.Exists(mall) && ShopRules.IsMall(buildings.Lot(mall))) _owed[mall] = shares;
        if (d.Night is [var early, var late, var brought]) (InTime, Late, SharesInTime) = (early, late, brought);
        _unpaid = Math.Max(0, d.Unpaid);
        Plan();
    }
}
