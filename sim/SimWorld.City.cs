namespace OpenCity.Sim;

public sealed partial class SimWorld
{
    private readonly int[] _component = new int[Grid.CellCount];
    private readonly bool[] _powerReach = new bool[Grid.CellCount];
    private readonly bool[] _waterReach = new bool[Grid.CellCount];
    private readonly bool[] _sewerReach = new bool[Grid.CellCount];
    private int _powerSpare, _waterSpare, _sewerSpare;
    private readonly List<int> _commercial = [];
    private readonly List<int> _vacant = [];

    public int OutsideJobs { get; private set; }
    public int PowerSpare => _powerSpare;
    public int WaterSpare => _waterSpare;
    public bool PowerReaches(int roadCell) => _powerReach[roadCell];
    public bool WaterReaches(int roadCell) => _waterReach[roadCell];
    public bool SewerReaches(int roadCell) => _sewerReach[roadCell];
    public int SewerSpare => _sewerSpare;

    internal void AfterRoadsChanged()
    {
        _highwayDistance = null;
        var gates = _gates.ToArray();
        FindGates();
        ComputeComponents();
        GatesAfterRoadsChanged(gates);
        Traffic.OnRoadsChanged();
        foreach (var b in Buildings)
            if (b is not null) b.AccessCell = FindAccess(b);
        RecomputeUtilities();
        RecomputeCivic();
        BusesAfterRoadsChanged();
        CityVersion++;
    }

    private void ComputeComponents()
    {
        Array.Fill(_component, -1);
        var next = 0;
        var stack = new Stack<int>();
        for (var c = 0; c < Grid.CellCount; c++)
        {
            if (Roads.Lanes[c] == 0 || _component[c] >= 0) continue;
            _component[c] = next;
            stack.Push(c);
            while (stack.Count > 0)
            {
                var u = stack.Pop();
                for (var d = 0; d < 4; d++)
                {
                    var n = Grid.Neighbor(u, d);
                    if (n < 0 || Roads.Lanes[n] == 0 || _component[n] >= 0) continue;
                    _component[n] = next;
                    stack.Push(n);
                }
            }
            next++;
        }
    }

    public int ComponentOf(int roadCell) => roadCell < 0 ? -1 : _component[roadCell];

    internal int FindAccess(Building b) => AccessFor(b.Cell, b.Size);

    /// <summary>The road cell a square lot would open onto, or -1.</summary>
    public int AccessFor(Int2 cell, int size)
    {
        for (var dy = -1; dy <= size; dy++)
        for (var dx = -1; dx <= size; dx++)
        {
            var inside = dx >= 0 && dy >= 0 && dx < size && dy < size;
            var corner = (dx == -1 || dx == size) && (dy == -1 || dy == size);
            if (inside || corner) continue;
            var c = new Int2(cell.X + dx, cell.Y + dy);
            if (Roads.IsRoad(c) && !Roads.Highway[Grid.Index(c)]) return Grid.Index(c);
        }
        return -1;
    }

    private int AdjacentRoad(int cell)
    {
        for (var d = 0; d < 4; d++)
        {
            var n = Grid.Neighbor(cell, d);
            if (n >= 0 && Roads.Lanes[n] > 0 && !Roads.Highway[n]) return n;
        }
        return -1;
    }

    internal void RecomputeUtilities()
    {
        Array.Clear(_powerReach);
        Array.Clear(_waterReach);
        Array.Clear(_sewerReach);
        foreach (var b in Buildings)
        {
            if (b is null) continue;
            b.Powered = b.Kind == BuildingKind.PowerPlant;
            b.Watered = b.Kind == BuildingKind.WaterPump;
            b.Sewered = b.Kind == BuildingKind.SewagePlant;
        }
        _powerSpare = Supply(BuildingKind.PowerPlant, _powerReach, static b => b.Powered = true);
        _waterSpare = Supply(BuildingKind.WaterPump, _waterReach, static b => b.Watered = true);
        _sewerSpare = Supply(BuildingKind.SewagePlant, _sewerReach, static b => b.Sewered = true);
    }

    /// <summary>BFS along roads from each plant; nearer buildings get served first until capacity runs out.</summary>
    private int Supply(BuildingKind kind, bool[] reach, Action<Building> mark)
    {
        var capacity = 0;
        var queue = new Queue<int>();
        foreach (var b in Buildings)
        {
            if (b is null || b.Kind != kind) continue;
            capacity += Specs.UtilityCapacity;
            for (var dy = -1; dy <= b.Size; dy++)
            for (var dx = -1; dx <= b.Size; dx++)
            {
                var c = new Int2(b.Cell.X + dx, b.Cell.Y + dy);
                if (!Roads.IsRoad(c)) continue;
                var i = Grid.Index(c);
                if (reach[i]) continue;
                reach[i] = true;
                queue.Enqueue(i);
            }
        }
        if (capacity == 0) return 0;
        var served = new HashSet<int>();
        while (queue.Count > 0)
        {
            var u = queue.Dequeue();
            for (var d = 0; d < 4; d++)
            {
                var n = Grid.Neighbor(u, d);
                if (n < 0) continue;
                if (Roads.Lanes[n] > 0)
                {
                    if (!reach[n]) { reach[n] = true; queue.Enqueue(n); }
                    continue;
                }
                var id = BuildingAt[n];
                if (id < 0 || !served.Add(id)) continue;
                var b = Buildings[id]!;
                var load = b.UtilityLoad;
                if (load == 0 || load > capacity) continue;
                capacity -= load;
                mark(b);
            }
        }
        return capacity;
    }

    /// <summary>Run city growth without traffic (used to hand the player a grown sample town).</summary>
    public void Prebuild(int citySteps)
    {
        for (var i = 0; i < citySteps; i++) CityStep();
    }

    private void CityStep()
    {
        FreightDestinations.Clear();
        RecomputeUtilities();
        KeepShopTimes();
        UpdateDemand();
        if (CoverHomes()) RevalueLand();
        Grow();
        MoveIn();
        MatchJobs();
        SendFreight();
        RestockMalls();
        CityVersion++;
    }

    private void UpdateDemand()
    {
        int pop = 0, employed = 0, unemployed = 0, external = 0, outsideJobs = 0;
        var p = People;
        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r]) continue;
            if (p.Home[r] == Residents.Outside) { external++; continue; }
            pop++;
            if (!p.Worker[r]) continue;
            if (p.Job[r] == Residents.None) unemployed++;
            else employed++;
            if (p.Job[r] == Residents.Outside) outsideJobs++;
        }
        int jobsC = 0, jobsI = 0, filled = 0, customers = 0;
        _commercial.Clear();
        _malls.Clear();
        foreach (var b in Buildings)
        {
            if (b is null || b.Kind != BuildingKind.Zoned || b.Abandoned) continue;
            if (b.Zone == ZoneType.Commercial) 
            {
                jobsC += b.Capacity;
                _commercial.Add(b.Id);
                if (b.IsMall)
                {
                    _malls.Add(b.Id);
                    customers += CommerceSpecs.CustomersNeeded(b.Level);
                }
            }
            if (b.Zone == ZoneType.Industrial) jobsI += b.Capacity;
            if (b.Zone != ZoneType.Residential) filled += b.Occupants;
        }
        Population = pop;
        Employed = employed;
        Unemployed = unemployed;
        ExternalWorkers = external;
        OutsideJobs = outsideJobs;
        Jobs = jobsC + jobsI;
        var vacant = Jobs - filled;
        // people come for jobs (those who commute in from outside would rather live here), shops come for people:
        // only industry grows on its own account
        var outsideLeft = _gates.Count > 0 ? Math.Max(0, IndustrySpecs.OutsideJobs - outsideJobs) : 0;
        DemandR = Math.Clamp((vacant + external + outsideLeft - unemployed) / (60 + pop * 0.15f), -1, 1) - (Budget.TaxR - 9) * 0.04f;
        // shown to the player: shoppers no mall is there for yet
        DemandC = Math.Clamp((pop * CommerceSpecs.ShopperShare - customers) / (30 + pop * 0.1f), -1, 1) - (Budget.TaxC - 9) * 0.04f;
        UpdateIndustryDemand();
        CountFootfall();
    }

    public float Demand(ZoneType z) => z switch
    {
        ZoneType.Residential => DemandR,
        ZoneType.Commercial => DemandC,
        ZoneType.Industrial => DemandI,
        _ => 0,
    };

    private void Grow()
    {
        for (var i = 0; i < Grid.CellCount; i++)
        {
            var z = Zones[i];
            if (z == ZoneType.None || BuildingAt[i] >= 0 || Roads.Lanes[i] > 0 || Water[i]) continue;
            // shops ask who would come to this very spot, not for demand in the city at large
            var mall = z == ZoneType.Commercial && !LowDensity[i];
            var corner = z == ZoneType.Commercial && LowDensity[i];
            var demand = mall || corner ? 1 : z == ZoneType.Industrial ? IndustryDemand(Industry[i]) : Demand(z);
            if (demand <= 0) continue;
            var road = AdjacentRoad(i);
            if (road < 0 || !_powerReach[road] || !_waterReach[road]) continue;
            // a firm the grid cannot supply would stand dark, take nothing, and leave the same gap for the next one
            var load = z == ZoneType.Industrial ? IndustrySpecs.LoadPerLevel(Industry[i]) : 1;
            if (_powerSpare < load || _waterSpare < load) continue;
            if (Rng.NextDouble() > demand * 0.12 * GrowthPace) continue;
            if (z == ZoneType.Industrial && IndustryBlockAt(i) != IndustryBlock.None) continue;
            if (mall && ExpectedCustomers(i, 1) < CommerceSpecs.CustomersNeeded(1)) continue;
            if (corner && CornerShopBlockAt(i) != IndustryBlock.None) continue;
            var b = Build(Grid.FromIndex(i));
            if (mall) MallGrew(b);
            if (corner) Mark(b, CommerceSpecs.CornerShopRadius, _shopPlanned);
        }

        foreach (var b in Buildings)
        {
            if (b is null || !CanGrow(b) || UpgradeNeeds(b) != UpgradeNeed.None || Rng.NextDouble() > 0.03 * GrowthPace) continue;
            var extra = b.LoadPerLevel;
            _powerSpare -= extra;
            _waterSpare -= extra;
            _sewerSpare -= extra;
            b.Level++;
            if (b.IsMall) MallGrew(b);
            (b.Grace, b.WeakDays) = (CommerceSpecs.GraceDays, 0);
            CityVersion++;
        }
    }

    /// <summary>Puts the smallest building its zone allows on an empty cell beside a street.</summary>
    internal Building Build(Int2 cell)
    {
        var i = Grid.Index(cell);
        var b = NewBuilding(cell, BuildingKind.Zoned, Zones[i], 1);
        BuildingAt[i] = b.Id;
        if (b.Zone == ZoneType.Industrial) b.Industry = Industry[i];
        else b.Low = LowDensity[i];
        Revalue(b);
        var road = b.AccessCell = AdjacentRoad(i);
        var load = b.LoadPerLevel;
        _powerSpare -= load;
        _waterSpare -= load;
        b.Powered = b.Watered = true;
        if (road >= 0 && _sewerReach[road] && _sewerSpare >= load)
        {
            _sewerSpare -= load;
            b.Sewered = true;
        }
        return b;
    }

    /// <summary>Whether a higher level is open to this building at all: one whose land was repainted to the other density stays as it is.</summary>
    public bool CanGrow(Building b) =>
        b is { Kind: BuildingKind.Zoned, Abandoned: false, Level: < 3 } && (b.Industry != IndustryKind.None || b.Low == LowDensity[Grid.Index(b.Cell)]);

    /// <summary>What this building still lacks for its next level; none when it lacks nothing or cannot grow further.</summary>
    public UpgradeNeed UpgradeNeeds(Building b)
    {
        if (!CanGrow(b)) return UpgradeNeed.None;
        var need = UpgradeNeed.None;
        var extra = b.LoadPerLevel;
        if (b.Occupants < b.Capacity * 0.9f) need |= UpgradeNeed.Full;
        if (b.IsMall)
        {
            if (ExpectedCustomers(Grid.Index(b.Cell), b.Level + 1, b) < CommerceSpecs.CustomersNeeded(b.Level + 1)) need |= UpgradeNeed.Customers;
        }
        else if (b.IsCornerShop)
        {
            if (ResidentsServed(b) < (b.Level == 1 ? CommerceSpecs.ResidentsForLevel2 : CommerceSpecs.ResidentsForLevel3)) need |= UpgradeNeed.Homes;
        }
        else if ((b.Industry != IndustryKind.None ? IndustryDemand(b.Industry) : Demand(b.Zone)) < 0.25f) need |= UpgradeNeed.Demand;
        var land = 0.45f + 0.15f * b.Level;
        if (b.LandValue < land) need |= b.Zone == ZoneType.Residential && !_shopNear[Grid.Index(b.Cell)] && MeritOf(b) >= land ? UpgradeNeed.Shop : UpgradeNeed.LandValue;
        if (!b.Powered || _powerSpare < extra) need |= UpgradeNeed.Power;
        if (!b.Watered || _waterSpare < extra) need |= UpgradeNeed.Water;
        if (!b.Sewered || _sewerSpare < extra) need |= UpgradeNeed.Sewage;
        if (b.TrashPile) need |= UpgradeNeed.Trash;
        return need;
    }

    private void MoveIn()
    {
        if (DemandR <= 0) return;
        // how far the search for commuters has come, for each road network
        var from = new Dictionary<int, int>();
        foreach (var b in Buildings)
        {
            if (b is null || b.Zone != ZoneType.Residential || b.Abandoned || !b.HasUtilities) continue;
            var room = b.Capacity - b.Occupants;
            if (room <= 0) continue;
            var n = Math.Min(room, Math.Max(1, b.Capacity * GrowthPace / 6));
            var comp = ComponentOf(b.AccessCell);
            var linked = LeadsOutside(comp);
            for (var k = 0; k < n; k++)
            {
                var worker = Rng.NextDouble() < WorkerShare;
                if (worker && linked && NextCommuter(from, comp) is var r and >= 0)
                {
                    People.Home[r] = b.Id;
                    People.LastDrive[r] = 0;
                    b.Occupants++;
                }
                else NewResident(b.Id, Residents.None, worker);
            }
        }
    }

    /// <summary>The next person who works on this road network, lives off the map and is at home just now, or -1.</summary>
    private int NextCommuter(Dictionary<int, int> from, int comp)
    {
        var p = People;
        for (var r = from.GetValueOrDefault(comp); r < p.Capacity; r++)
        {
            if (!p.Alive[r] || p.Home[r] != Residents.Outside || p.Job[r] < 0 || p.State[r] != ResidentState.Home) continue;
            if (ComponentOf(Buildings[p.Job[r]]!.AccessCell) != comp) continue;
            from[comp] = r + 1;
            return r;
        }
        from[comp] = p.Capacity;
        return -1;
    }

    private const double WorkerShare = 0.55;
    /// <summary>One day on the sky clock reads as a month (§21), so the city grows this many times faster than it once did each day.</summary>
    public const int GrowthPace = 3;

    internal int NewResident(int home, int job, bool worker = true)
    {
        var r = People.Add(home, job, (short)Rng.Next(390, 511), (short)Rng.Next(990, 1111), worker);
        if (home >= 0) Buildings[home]!.Occupants++;
        if (job >= 0) Buildings[job]!.Occupants++;
        _departWork[People.WorkMinute[r]].Add(r);
        _departHome[People.HomeMinute[r]].Add(r);
        if (job >= 0) KeepOfficeHours(r, job);
        return r;
    }

    private void MatchJobs()
    {
        _vacant.Clear();
        foreach (var b in Buildings)
            if (b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone != ZoneType.Residential && b.HasUtilities && b.Occupants < b.Capacity && b.AccessCell >= 0)
                _vacant.Add(b.Id);

        var p = People;
        var outsideJobsLeft = IndustrySpecs.OutsideJobs - OutsideJobs;
        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r] || !p.Worker[r] || p.Job[r] != Residents.None || p.Home[r] < 0) continue;
            var home = Buildings[p.Home[r]]!;
            var comp = ComponentOf(home.AccessCell);
            if (comp < 0) continue;
            var best = -1;
            var bestDist = int.MaxValue;
            for (var k = 0; k < 6 && _vacant.Count > 0; k++)
            {
                var idx = Rng.Next(_vacant.Count);
                var j = Buildings[_vacant[idx]]!;
                if (j.Occupants >= j.Capacity)
                {
                    _vacant[idx] = _vacant[^1];
                    _vacant.RemoveAt(_vacant.Count - 1);
                    continue;
                }
                if (ComponentOf(j.AccessCell) != comp) continue;
                var dist = j.Cell.ManhattanTo(home.Cell);
                if (dist < bestDist) { bestDist = dist; best = j.Id; }
            }
            if (best >= 0)
            {
                p.Job[r] = best;
                Buildings[best]!.Occupants++;
                KeepOfficeHours(r, best);
                p.UnemployedDays[r] = 0;
            }
            else if (_vacant.Count == 0 && LeadsOutside(comp) && outsideJobsLeft > 0 && Rng.NextDouble() < 0.25)
            {
                outsideJobsLeft--;
                p.Job[r] = Residents.Outside;
                p.UnemployedDays[r] = 0;
            }
        }

        // Commuters from outside fill what locals leave open.
        if (Unemployed > Population / 20) return;
        var left = OutsiderLimit - ExternalWorkers;
        var budget = Math.Min(40 * GrowthPace, left);
        foreach (var id in _vacant)
        {
            var j = Buildings[id]!;
            if (!LeadsOutside(ComponentOf(j.AccessCell))) continue;
            var room = (j.Capacity - j.Occupants) / 4;
            for (var k = 0; k < room && budget > 0; k++, budget--, left--) NewResident(Residents.Outside, id);
            if (budget <= 0) break;
        }
        HireByMetro(ref left);
    }

    private void SendFreight()
    {
        foreach (var b in Buildings)
        {
            if (b is not { Zone: ZoneType.Industrial, Abandoned: false } || b.Occupants == 0 || b.AccessCell < 0) continue;
            // a park's own fleet runs to the highway whether or not malls order from it; their restocking comes on top
            if (Rng.NextDouble() > IndustrySpecs.FreightRate(b.Industry) * b.Level * Tuning.Pace(b.Industry) || LorriesOut(b.Id) >= Tuning.Lorries(b.Industry, b.Level)) continue;
            var dest = b.Industry != IndustryKind.Logistics && NearestPark(b.AccessCell) is >= 0 and var park ? Buildings[park]!.AccessCell
                // a firm that cannot reach any gate still tries, and the failed delivery counts against its site
                : GateFor(b.AccessCell, b.Id, inbound: false) is >= 0 and var gate ? gate : _gates.Count > 0 ? _gates[0] : -1;
            if (dest < 0) continue;
            FreightDestinations.Add(dest);
            SendLorry(b, dest);
        }
    }

    /// <summary>For tests: where each of this step's freight lorries was sent.</summary>
    internal List<int> FreightDestinations { get; } = [];

    private int CellOf(int place) => place >= 0 ? Buildings[place]?.AccessCell ?? -1 : -1;

    /// <summary>Road cells a trip between two places starts and ends at; whichever of them lies outside is a gate.</summary>
    private (int from, int to) TripBetween(int from, int to, int who) =>
        from == Residents.Outside ? (GateFor(CellOf(to), who, inbound: true), CellOf(to))
        : to == Residents.Outside ? (CellOf(from), GateFor(CellOf(from), who, inbound: false))
        : (CellOf(from), CellOf(to));

    private void OnMinute(int minute)
    {
        var p = People;
        var now = Clock.PhysicsSeconds;
        _departWork[minute].RemoveAll(r => !p.Alive[r] || p.WorkMinute[r] != minute);
        _departHome[minute].RemoveAll(r => !p.Alive[r] || p.HomeMinute[r] != minute);
        foreach (var r in _departWork[minute])
        {
            if (!p.Alive[r] || p.WorkMinute[r] != minute || p.Job[r] == Residents.None) continue;
            if (p.Job[r] >= 0) Buildings[p.Job[r]]!.DueToday++;
            if (p.State[r] != ResidentState.Home) continue;
            p.State[r] = ResidentState.ToWork;
            StartTrip(r, p.Home[r], p.Job[r], p.Home[r] == Residents.Outside ? KindCommuter : KindCar, now);
        }
        foreach (var r in _departHome[minute])
        {
            if (!p.Alive[r] || p.HomeMinute[r] != minute || p.State[r] != ResidentState.Work) continue;
            p.State[r] = ResidentState.ToHome;
            StartTrip(r, p.Job[r], p.Home[r], p.Home[r] == Residents.Outside ? KindCommuter : KindCar, now);
        }
        if (minute % 30 == 0) DispatchGarbageTrucks();
        if (minute % 60 == 0 && minute != 0) Budget.PayHour();
        SafetyMinute(minute);
        EmergencyMinute(minute);
        LeisureMinute(minute, now);
        ShopTimesMinute(minute);
        ThroughTraffic(minute);
        BusMinute(minute);
        MetroMinute();
        ShoppingMinute(minute, now);
        CarsLeave();
    }

    /// <summary>How much of a bad drive is still remembered after each commute made some other way: half of it after a week.</summary>
    private const float DriveMemory = 0.95f;

    private void StartTrip(int r, int place, int destination, byte kind, double now)
    {
        var token = People.Token(r);
        var (from, to) = TripBetween(place, destination, r);
        // by transit, an end outside is not a gate but any portal
        int start = place == Residents.Outside ? OffMap : from, end = destination == Residents.Outside ? OffMap : to;
        if (start == -1 || end == -1)
        {
            People.Drives[r] = false; // nobody drove: nothing to remember
            OnArrive(token, true, 0);
            return;
        }
        var comingIn = place == Residents.Outside;
        var road = from >= 0 && to >= 0;
        var drive = road ? Traffic.Paths.TravelSeconds(from, to) + (comingIn ? GateWait(from) : 0) : float.PositiveInfinity;
        // the road looks empty before the rush: commuters go by what it was like last time, or all of them would
        // pick the car every morning and jam it again
        var commute = People.State[r] is ResidentState.ToWork or ResidentState.ToHome;
        if (commute) drive = Math.Max(drive, People.LastDrive[r] * 60 / (float)SimClock.CalendarPerPhysics);
        var trip = ChooseTrip(start, end, from, to, Residents.CarFree(r), drive, commute ? MetroNetwork.ParkingSeconds : CommerceSpecs.ShopParkingSeconds);
        People.Ride[r] = trip.Mode;
        if (trip.Mode == ShopMode.Car)
        {
            People.Drives[r] = road;
            if (!road) OnArrive(token, true, 0);
            else Share(from, to, token, kind, comingIn);
            return;
        }
        if (trip.Plan is { } plan) StartTransitTrip(token, start, end, plan, now);
        else if (trip.Mode == ShopMode.Bus) StartBusTrip(token, start, end, trip.A, trip.B, now);
        else StartMetroTrip(token, start, end, trip.A, trip.B, now);
        People.Drives[r] = false;
        if (commute) People.LastDrive[r] *= DriveMemory;
    }

    /// <summary>A way to make a trip. A and B: the stops or stations to ride between; Plan: a bus and the metro together.</summary>
    internal readonly record struct TripChoice(ShopMode Mode, float Seconds, int A = -1, int B = -1, TransitPlan? Plan = null);

    /// <summary>The best of each kind of ride between two places, +inf where there is none.</summary>
    private readonly record struct TransitOffer(float Metro, int M1, int M2, float Bus, int S1, int S2, float Both, TransitPlan Plan);

    private TransitOffer FindTransit(int start, int end)
    {
        var metro = MetroSeconds(start, end, out var m1, out var m2);
        var bus = BusSeconds(start, end, out var s1, out var s2);
        var both = TransitSeconds(start, end, out var plan);
        return new(metro, m1, m2, bus, s1, s2, both, plan);
    }

    /// <summary>Whichever is fastest door to door right now: car, metro, bus, or bus and metro together. An unreachable place is a car trip of endless length.</summary>
    /// <param name="start">Where a ride would start; <paramref name="from"/> is where a car would, -1 for nowhere. Likewise the ends.</param>
    internal TripChoice ChooseTrip(int start, int end, int from, int to, bool carFree, float drive, float parking) => Choose(FindTransit(start, end), from, to, carFree, drive, parking);

    private static TripChoice Choose(in TransitOffer o, int from, int to, bool carFree, float drive, float parking)
    {
        var car = drive + parking;
        // people without a car ride whenever transit is not absurdly slower; drivers only when it is faster
        var limit = carFree ? car * 2 + 120 : car;
        // on a long trip a train is worth a little extra time to a driver: no traffic, no parking
        var railLimit = carFree || from < 0 || to < 0 ? limit : car + MetroNetwork.DriverSlack(Grid.FromIndex(from).ManhattanTo(Grid.FromIndex(to)));
        if (o.Both < railLimit && o.Both < o.Bus && o.Both < o.Metro) return new(ShopMode.Metro, o.Both, Plan: o.Plan);
        if (o.Bus < limit && o.Bus <= o.Metro) return new(ShopMode.Bus, o.Bus, o.S1, o.S2);
        return o.Metro < railLimit ? new(ShopMode.Metro, o.Metro, o.M1, o.M2) : new(ShopMode.Car, car);
    }

    private void OnArrive(int token, bool failed, float travelPhysics)
    {
        if (token <= PartyOwnerBase)
        {
            OnPartyArrive(PartyOwnerBase - token, failed, travelPhysics);
            return;
        }
        if (token <= BusOwnerBase)
        {
            OnBusArrive(BusOwnerBase - token, failed);
            return;
        }
        if (token <= VisitorOwnerBase)
        {
            OnVisitorArrive(VisitorOwnerBase - token, failed);
            return;
        }
        if (token <= FireOwnerBase)
        {
            OnResponderArrive(token, failed);
            return;
        }
        if (token <= PoliceOwnerBase)
        {
            OnPatrolArrive(PoliceOwnerBase - token, failed);
            return;
        }
        if (token <= FreightOwnerBase)
        {
            OnLorryArrive(FreightOwnerBase - token, failed, travelPhysics);
            return;
        }
        if (token <= DeliveryOwnerBase)
        {
            OnDeliveryArrive(DeliveryOwnerBase - token, failed, travelPhysics);
            return;
        }
        if (token <= GarbageOwnerBase)
        {
            OnGarbageTruckArrive(GarbageOwnerBase - token, failed);
            return;
        }
        if (token < 0) return;
        var p = People;
        if (!p.TryResolve(token, out var r)) return;
        var minutes = failed ? Specs.CommuteFailMinutes : travelPhysics * (float)SimClock.CalendarPerPhysics / 60f;
        if (p.Drives[r] && p.State[r] is (ResidentState.ToWork or ResidentState.ToHome)) p.LastDrive[r] = Math.Min(minutes, Specs.CommuteFailMinutes);
        switch (p.State[r])
        {
            case ResidentState.ToWork:
                p.State[r] = ResidentState.Work;
                p.LastCommute[r] = minutes;
                var bad = failed || minutes > Specs.CommuteFailMinutes;
                if (p.Job[r] >= 0 && !bad) Buildings[p.Job[r]]!.ArrivalsToday++;
                if (p.Job[r] >= 0) CountJobCommute(Buildings[p.Job[r]]!, minutes);
                if (p.Home[r] >= 0 && Buildings[p.Home[r]] is { } home)
                {
                    home.CommuteSumToday += Math.Min(minutes, Specs.CommuteFailMinutes);
                    home.CommuteCountToday++;
                }
                p.FailDays[r] = bad ? (byte)(p.FailDays[r] + 1) : (byte)0;
                if (p.FailDays[r] >= 3) QuitJob(r);
                break;
            case ResidentState.ToHome:
                p.State[r] = ResidentState.Home;
                if (p.Home[r] == Residents.Outside && p.Job[r] == Residents.None) RemoveResident(r);
                break;
            case ResidentState.ToShop:
                ArriveAtMall(r, failed);
                break;
            case ResidentState.FromShop:
                p.State[r] = ResidentState.Home;
                break;
        }
    }

    private void QuitJob(int r)
    {
        var p = People;
        if (p.Job[r] >= 0 && Buildings[p.Job[r]] is { } job) job.Occupants--;
        p.FailDays[r] = 0;
        p.LastDrive[r] = 0;
        if (p.Home[r] == Residents.Outside)
        {
            // off-map commuters simply stop coming
            p.Job[r] = Residents.None;
            if (p.State[r] != ResidentState.ToHome) RemoveResident(r);
            return;
        }
        p.Job[r] = Residents.None;
    }

    private void DailyStep()
    {
        long income = 0, expense = 0, tickets = 0;
        var p = People;
        SafetyDaily();
        EmergencyDaily();
        RecomputeCivic();
        IndustryDaily();
        CountIdleLand();

        for (var bi = 0; bi < Buildings.Count; bi++)
        {
            var b = Buildings[bi];
            if (b is null) continue;
            if (b.Kind != BuildingKind.Zoned)
            {
                expense += Specs.UtilityUpkeep(b.Kind);
                if (Specs.IsPark(b.Kind))
                {
                    if (b.Kind == BuildingKind.AmusementPark) tickets += (long)b.VisitorsToday * Specs.AmusementTicket;
                    b.VisitorsYesterday = b.VisitorsToday;
                    b.VisitorsToday = 0;
                }
                continue;
            }
            if (b.Abandoned)
            {
                b.TaxPaid = 0;
                if (++b.AbandonedDays >= 3) Demolish(b.Id);
                continue;
            }
            bool bad, fullDay = false;
            if (b.Zone == ZoneType.Residential)
            {
                if (b.CommuteCountToday > 0)
                {
                    var avg = b.CommuteSumToday / b.CommuteCountToday;
                    var target = Math.Clamp(1.15f - avg / 60f - ServicePenalty(b) - ServiceGap(b) + Specs.EducationLandValue * b.Education, 0.1f, 1f);
                    b.OwnValue = b.OwnValue * 0.5f + target * 0.5f;
                    Revalue(b);
                    b.CommuteYesterday = avg;
                    bad = avg > 75;
                }
                else
                {
                    b.CommuteYesterday = 0;
                    bad = false;
                }
                income += b.TaxPaid = TaxOf(b);
            }
            else
            {
                // people hired after the morning were never due, so they are not absent
                b.CommuteYesterday = b.CommuteCountToday > 0 ? b.CommuteSumToday / b.CommuteCountToday : 0;
                fullDay = b.IsMall && CloseTheTill(b);
                b.Attendance = b.DueToday > 0 ? Math.Min(1f, b.ArrivalsToday / (float)b.DueToday) : 1f;
                b.OwnValue = b.OwnValue * 0.5f + Math.Clamp(b.Attendance - ServicePenalty(b) - ServiceGap(b), 0.1f, 1f) * 0.5f;
                Revalue(b);
                b.Exit = b.Industry != IndustryKind.None ? ExitReasonOf(b, Budget.Tax(b.Industry)) : ExitReason.None;
                bad = b.Exit != ExitReason.None || b.Occupants > 0 && b.Attendance < 0.3f;
                income += b.TaxPaid = TaxOf(b);
            }
            if (!b.HasUtilities) bad = true;
            DailyGarbage(b);
            b.BadDays = bad ? b.BadDays + 1 : 0;
            // no water or power, or too much tax: they go at once. Bad traffic drives them out a few at a time,
            // and each one that goes leaves the road a little emptier for the rest.
            var jammed = b.HasUtilities && b.Exit != ExitReason.Tax;
            if (b.BadDays >= IndustrySpecs.ExitDays && (!jammed || Rng.NextDouble() < IndustrySpecs.JamExitChance)) Abandon(b);
            else if (fullDay) ReviewMall(b);
            b.ArrivalsToday = 0;
            b.DeliveriesToday = 0;
            b.ServedMalls.Clear();
            b.DueToday = 0;
            b.CommuteSumToday = 0;
            b.CommuteCountToday = 0;
        }

        for (var c = 0; c < Grid.CellCount; c++)
            if (Roads.Lanes[c] > 0 && !IsFixedGate(c) && !Roads.Highway[c])
                expense += Specs.RoadUpkeepPer2Lanes * (Roads.Lanes[c] / 2) * (Water[c] ? BridgeUpkeepFactor : 1);

        for (var c = 0; c < Grid.CellCount; c++)
            if (Industry[c] != IndustryKind.None) expense += IndustrySpecs.CellUpkeep(Industry[c]);

        for (var r = 0; r < p.Capacity; r++)
        {
            if (!p.Alive[r] || p.Home[r] < 0) continue;
            if (p.Worker[r] && p.Job[r] == Residents.None && ++p.UnemployedDays[r] >= 5) RemoveResident(r);
        }
        PlanShopping();

        foreach (var d in Buildings)
            if (d is { Kind: BuildingKind.GarbageDump }) d.CollectedToday = 0;
        ThroughToday = 0;
        MetroDaily(ref income, ref expense);
        BusDaily(ref income, ref expense);
        income += tickets;
        Budget.LastTickets = tickets;
        if (Budget.Settle(income, expense)) Emit(SimEvent.Bankrupt);
        CityVersion++;
    }

    /// <summary>Land value from what is nearby: the river, parks and metro stations.</summary>
    /// <summary>Small buildings hold fewer, better-off households and shops: each pays more tax.</summary>
    private float DensityTax(Building b) => b.Low ? LowDensityTaxFactor : 1f;

    private void Abandon(Building b)
    {
        if (b.IsMall) VoidDeliveries(b.Id);
        EvictOccupants(b);
        b.Abandoned = true;
        b.AbandonedDays = 0;
        CityVersion++;
    }
}
