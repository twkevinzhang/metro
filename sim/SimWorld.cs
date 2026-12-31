namespace OpenCity.Sim;

public sealed partial class SimWorld
{
    public const int CongestionRefreshTicks = 1500;
    public const int CityStepTicks = 300;
    public const byte KindCar = VehicleKinds.Car, KindCommuter = VehicleKinds.Commuter, KindTruck = VehicleKinds.Truck, KindGarbage = VehicleKinds.Garbage, KindBus = VehicleKinds.Bus;
    public const byte KindPolice = VehicleKinds.Police, KindVisitor = VehicleKinds.Visitor, KindFireEngine = VehicleKinds.FireEngine, KindAmbulance = VehicleKinds.Ambulance;

    public SimClock Clock { get; } = new();
    public RoadNetwork Roads { get; } = new();
    public Budget Budget { get; } = new();
    /// <summary>What the city has to show for itself so far.</summary>
    public Milestones Milestones { get; } = new();
    public Traffic Traffic { get; }
    public Residents People { get; } = new();
    public TransitSystem Transit { get; }
    public MetroNetwork Metro => Transit.Metro.Network;
    public BusNetwork Buses => Transit.Buses.Network;
    public Tuning Tuning { get; } = new();
    public ZoneType[] Zones => _land.Zones;
    public int[] BuildingAt { get; } = new int[Grid.CellCount];
    public List<Building?> Buildings { get; } = [];
    /// <summary>The same buildings, the way the modules see them.</summary>
    internal IBuildings View { get; }
    public List<SimEvent> Events { get; } = [];

    public float DemandR { get; private set; }
    /// <summary>How much malls are wanted, -1..1.</summary>
    public float DemandC { get; private set; }
    /// <summary>How much corner shops are wanted: the share of the residents without one nearby, 0..1.</summary>
    public float DemandCorner { get; private set; }
    /// <summary>The keenest kind of industry's <see cref="IndustryDemand"/>.</summary>
    public float DemandI { get; private set; }
    public int Population { get; internal set; }
    public int Jobs { get; private set; }
    public int Employed { get; private set; }
    public int Unemployed { get; private set; }
    public int ExternalWorkers { get; private set; }
    public int OutsideCell { get => Traffic.HighwayEnd; private set => Traffic.HighwayEnd = value; }
    /// <summary>Bumps whenever buildings or zones change (for renderers).</summary>
    public int CityVersion { get; private set; }

    internal readonly Random Rng;
    private readonly Stack<int> _freeBuildingIds = new();
    private int _lastDay;

    public int Seed { get; }

    private SimWorld(int seed)
    {
        Seed = seed;
        Rng = new Random(seed);
        Array.Fill(BuildingAt, -1);
        View = new BuildingView(Buildings);
        _crossings = new Crossings(Roads);
        _onFootTo = new WalkingDistance(Roads, () => Crossings, new Footpaths(Roads, _crossings, (cell, side) => StreetLife.OutFrom(this, cell, side)), (cell, across) => Traffic!.LetAcross(cell, Clock.PhysicsSeconds, across));
        Transit = new TransitSystem(Roads, View, OnTransit, _onFootTo, () => Traffic!.Gates);
        _components = new RoadComponents(Roads);
        Traffic = new Traffic(Roads, _components, OnTripEnd);
        _lastDay = Clock.Day;
        _civic = NewCivicServices();
        _garbage = NewGarbageTrucks();
        Life = NewResidentLife();
        Crowd = NewCrowd();
        Fair = new(Clock, Residents.CarFreePercent, OnFair);
        _footCommute = new FootCommute(OnWalked);
        _carpool = new Carpool(_components, Clock, Tuning.Carpool, OnCarLeaves);
        _parks = new CarParks(SpacesOf, Tuning.Carpool);
        _shopTimes = new ShopTimes(Roads);
        _industryLand = new IndustryLand(Industry, BuildingAt);
        _industryDemand = new IndustryDemand(seed);
        var mallStates = new StateView<MallState>(Buildings, b => b.MallState);
        _malls = new Malls(View, mallStates, MapOf(_shopTimes), Residents.CarFreePercent);
        Outsiders = new(View, mallStates, Clock, (from, to, share) => ResidentLife.BusyMinute(from, to, Clock.Weekday, share), OnOutsider);
        _restocking = new Restocking(View, mallStates, OnHaulEnded);
        Rail = new(Clock);
        WholesaleGoods = new Wholesale(View, mallStates, _restocking, Clock);
        _points = NewServicePoints();
        _cornerShops = new CornerShops(View, BuildingAt);
        _freight = new FreightDesk(View, FirmStates, Traffic.Paths, Clock, Tuning.Fleet, trip => Dispatch(trip), OnHaulEnded);
    }

    public static SimWorld CreateEmpty(int seed) => new(seed);

    /// <summary>New city: a river in the east, the highway along the west edge and a street leading in from it.</summary>
    public static SimWorld CreateNew(int seed)
    {
        var w = new SimWorld(seed);
        w.GenerateRiver(seed);
        w.BuildHighway();
        w.AfterRoadsChanged();
        return w;
    }

    internal static SimWorld Restore(SaveGame.Data d)
    {
        var w = new SimWorld(d.Seed ^ (int)d.Tick);
        w.Clock.Tick = d.Tick;
        w._lastDay = w.Clock.Day;
        w.OutsideCell = d.OutsideCell;
        w.OutsideCell2 = d.OutsideCell2 ?? -1;
        w.OwnHighwayEnd = d.OwnHighwayEnd ?? -1;
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (d.Lanes[i] > 0) w.Roads.Set(i, d.Lanes[i]);
            w.Roads.OneWay[i] = d.OneWay[i];
            w.Water[i] = d.Water is { Length: Grid.CellCount } && d.Water[i] != 0;
        }
        w._land.Restore(d.Zones, d.LowDensity, d.Industry);
        w.AfterWaterChanged();
        foreach (var cell in d.Highway ?? [])
            if (cell >= 0 && cell < Grid.CellCount && w.Roads.Lanes[cell] > 0) w.Roads.Highway[cell] = true;
        var elevated = new List<Interchange>();
        for (var k = 0; k < (d.Interchanges?.Count ?? 0); k++)
        {
            var kind = d.InterchangeKinds is { } kinds && k < kinds.Count ? kinds[k] : [0, 0, 0, 0];
            var it = new Interchange(Grid.FromIndex(d.Interchanges![k]), (InterchangeKind)kind[0], kind[1] == 1, kind[2], kind[3], kind.Length > 5 && kind[5] == 1, kind.Length > 6 ? (Aloft)kind[6] : Aloft.None);
            if (it.Aloft != Aloft.None)
            {
                // once there are elevated roads
                elevated.Add(it);
                continue;
            }
            // a save from when the cloverleaf was longer or wider has its ramps where they were
            var shape = kind.Length > SaveGame.Shortened ? kind[SaveGame.Shortened] : 0;
            foreach (var c in it.FormerRamps(shape)) w.Roads.Set(Grid.Index(c), 0);
            if (it.Kind == InterchangeKind.Cloverleaf && shape < Interchange.Shapes - 1)
            {
                // and a cell more of the street at either end, if the street was laid with it
                var (west, east) = it.Street;
                if (it.LaidWest > 0)
                {
                    it = it with { LaidWest = it.LaidWest - 1 };
                    if (!w.Roads.IsRoad(it.OnBelow(west - 2))) w.Roads.Set(Grid.Index(it.OnBelow(west - 1)), 0);
                }
                if (it.LaidEast > 0)
                {
                    it = it with { LaidEast = it.LaidEast - 1 };
                    if (!w.Roads.IsRoad(it.OnBelow(east + 2))) w.Roads.Set(Grid.Index(it.OnBelow(east + 1)), 0);
                }
            }
            w.Roads.AddInterchange(it);
        }
        foreach (var r in d.Roundabouts ?? [])
            if (r is [>= 0 and < Grid.CellCount, 0 or 1, .. { Length: 0 or 4 } under] && new Roundabout(Grid.FromIndex(r[0]), (RoundaboutSize)r[1]) is var round
                && round.Cells.All(c => Grid.InBounds(c) && w.Roads.RoundaboutAt(c) is null && w.InterchangeAt(c) is null)
                && (round.Size == RoundaboutSize.Small ? w.Roads.IsIntersection(r[0]) : round.Ring().All(k => w.Roads.OneWay[Grid.Index(k.Cell)] == (sbyte)k.Way)))
                w.Roads.AddRoundabout(round, under.Length == 4 ? under : new int[4]);
        foreach (var deck in d.Decks ?? [])
        {
            w.Roads.Set(RoadNetwork.Deck(deck[0]), (byte)deck[1]);
            if (deck.Length > 2) w.Roads.SetOneWay(RoadNetwork.Deck(deck[0]), (sbyte)deck[2]);
        }
        foreach (var it in elevated) w.Roads.AddInterchange(it);
        foreach (var r in d.Ramps ?? [])
            if (r[3] != 1) w.Roads.AddRamp(new(Grid.FromIndex(r[0]), (Dir4)r[1], r[2] == 1, r[3] == 2, (byte)r[4]));
        foreach (var cell in d.BusLanes ?? [])
            if (cell >= 0 && cell < Grid.CellCount && w.Roads.Lanes[cell] > 0) w.Roads.BusLane[cell] = true;
        foreach (var cell in d.Walkways ?? [])
            if (cell >= 0 && cell < Grid.CellCount && w.Roads.Lanes[cell] > 0 && !w.Roads.Highway[cell]) w.Roads.SetWalkway(cell);
        w.RestoreArterials(d.Arterials);
        var maxId = d.Buildings.Count == 0 ? -1 : d.Buildings.Max(b => b.Id);
        for (var i = 0; i <= maxId; i++) w.Buildings.Add(null);
        foreach (var bd in d.Buildings)
        {
            var b = new Building
            {
                Id = bd.Id, Cell = new Int2(bd.X, bd.Y), Size = bd.Size, Kind = (BuildingKind)bd.Kind, Zone = (ZoneType)bd.Zone,
                Level = bd.Level, BadDays = bd.BadDays, GoodDays = bd.GoodDays, Abandoned = bd.Abandoned, Seed = bd.Seed,
                Garbage = bd.Garbage, LastCollectedDay = bd.LastCollectedDay ?? w.Clock.Day, TrashPile = bd.TrashPile,
                Attendance = bd.Attendance, FreightRatio = bd.FreightRatio, Exit = (ExitReason)bd.Exit is var exit && exit == ExitReason.Tax ? ExitReason.None : exit, CommuteYesterday = bd.CommuteYesterday, TaxPaid = bd.TaxPaid,
                ArrivalsToday = bd.Arrivals, DueToday = bd.Due, IdleToday = bd.Idle ?? 0, CommuteSumToday = bd.CommuteSum, CommuteCountToday = bd.CommuteCount,
                FreightMean = bd.FreightMean, FreightActualToday = bd.FreightActual, FreightTripsToday = bd.FreightTrips,
                DeliveriesToday = bd.Deliveries, LastDeliveryRatio = bd.DeliveryRatio ?? 1f,
                ExportsToday = bd.Exports, ExportsYesterday = bd.ExportsYesterday,
                Packed = bd.Packed ?? -1f, LoadsWaiting = bd.Waiting,
            };
            // those who walk or park and ride were not always counted
            if (bd.CameBy is { Length: >= 3 and <= ShopModes.ToWork }) bd.CameBy.CopyTo(b.CameBy, 0);
            if (bd.CameByYesterday is { Length: >= 3 and <= ShopModes.ToWork }) bd.CameByYesterday.CopyTo(b.CameByYesterday, 0);
            if (b.Zone == ZoneType.Commercial) b.Low = bd.Low ?? (b.Level == 1 && w.LowDensity[Grid.Index(b.Cell)]);
            // homes used to come in a low density too: the largest of those is a small block of flats now, not a tower
            if (b.Zone == ZoneType.Residential && bd.Low == true) b.Level = Math.Min(b.Level, (byte)2);
            if (b.Zone == ZoneType.Industrial) b.Industry = w.Industry[Grid.Index(b.Cell)] is var k and not IndustryKind.None ? k : IndustryKind.Manufacturing;
            if (b.IsMall)
            {
                b.Stock = CommerceSpecs.StockCap(b.Level); // old saves have no shelves: such a mall loads full
                if (bd.Mall is { } mall) RestoreMall(b, mall);
            }
            else if (b.Kind == BuildingKind.NightMarket && bd.Mall is { } night) RestoreMall(b, night);
            b.LandState.MendedDays = bd.MendedDays;
            (b.CivicState.GotAway, b.CivicState.Unsaved) = (bd.Thefts, bd.Unsaved);
            b.OpenedDay = bd.OpenedDay ?? b.OpenedDay;
            b.Look = bd.Look is { } look ? Math.Clamp(look, 0, Looks.Ages * Looks.Tones - 1) : -1;
            b.ServiceState.LoadsToday = bd.ServiceLoads ?? 0;
            b.CivicState.Leisure = bd.Leisure ?? 1f;
            b.Happiness.Value = bd.Happiness ?? -1;
            if (bd.HappyBefore is [var commute, var health, var leisure, var atWork]) b.Happiness.Before = new(commute, health, leisure, atWork);
            if (bd is { HoursRead: { } read, Hours: { } hours }) b.LastDay.Restore(read, hours);
            else b.LastDay.Reckon(b, (int)w.Clock.HourOfDay);
            PastDay.Restore(bd.Past, b.Past);
            w.Buildings[b.Id] = b;
            if (b.Kind == BuildingKind.CoachTerminal || Specs.IsCarPark(b.Kind)) b.AccessCell = bd.Door ?? -1;
            if (b.Kind is BuildingKind.MetroStation or BuildingKind.MetroPortal) w.Transit.Metro.CountBoardings(b.Id, b.BoardingState);
            for (var dy = 0; dy < b.Size; dy++)
            for (var dx = 0; dx < b.Size; dx++)
                w.Occupy(Grid.Index(b.Cell.X + dx, b.Cell.Y + dy), b.Id);
        }
        for (var i = 0; i <= maxId; i++)
            if (w.Buildings[i] is null) w._freeBuildingIds.Push(i);
        w.RestoreIndustry(d.IndustryTraffic);
        w.CrimeLossYesterday = d.TheftLoss;
        (w.ExportsToday, w.Budget.LastExports, w.Budget.LastParking, w.Budget.LastOutsideTrade) = (d.ExportsToday, d.LastExports, d.LastParking, d.LastOutsideTrade);
        w.Budget.Restore(new SavedBudget(d.Money, d.Taxes, d.IndustryTaxes, d.Loans, d.NegativeDays, d.Bankrupt, d.LastIncome, d.LastExpense, d.Bonds, d.History, d.EventsToday, d.LastEvents));
        w.Milestones.Restore((d.MilestoneWeek ?? []).Where(x => x.Length == 3).Select(x => new MilestoneDay(x[0], (int)x[1], (int)x[2])), d.MilestonesReached ?? []);
        w.DressAll();
        // ramps of a kind there no longer is are paid back
        w.Budget.Money += (d.Ramps ?? []).Where(r => r[3] == 1).Sum(r => Ramp.Length * RoadCost((byte)r[4]) * DeckCostFactor);
        var tokens = new List<int>();
        foreach (var rd in d.Residents) tokens.Add(w.Life.Restore(new(rd.Home, rd.Job, rd.WorkMinute, rd.HomeMinute, rd.Worker, (ResidentState)rd.State, rd.Drive,
            (Schooling)rd.Schooled, rd.StudyDays, rd.Enrolled, rd.Waiting ?? -1, Commute: rd.Commute, WorkRide: (ShopMode?)rd.By)));
        w.RestoreMetro(d);
        w.AfterRoadsChanged();
        w.RestoreBuses(d);
        w.RestoreParking(d, tokens);
        w.RestoreCrosswalks(d);
        if (d.Mood is { } mood) w.RestoreMood(mood);
        w.RestoreMarkets(d);
        w.RestorePorts(d);
        w.KeepShopTimes();
        w.UpdateDemand();
        // crime needs the head count, which only now is known
        w.RecomputeCivic();
        w.RestoreHappyDays();
        w.CountBustle();
        w.CountHireable();
        w.PlanShopping(w.Clock.MinuteOfDay + 1);
        w.Outsiders.Schedule(w._malls.Standing, w.Clock.Day, w.Clock.MinuteOfDay + 1);
        // before the outings: a park that holds an event today takes none
        w.RestoreEvents(d);
        w.RestoreFair(d);
        w.RestoreLastStage(d);
        w.PlanOutings(w.Clock.MinuteOfDay + 1);
        w._outingsUnknown = true;
        w.Trips.Restore(d.Trips);
        w.Trips.Hour = (byte)w.Clock.HourOfDay;
        w.Jams.Restore(d.Jams);
        return w;
    }

    /// <summary>Whether journeys are being estimated instead of driven.</summary>
    public bool Leaping => Traffic.Leaping;

    /// <summary>From here on time passes without traffic on the roads, many times as fast; everything else goes by its usual rules.</summary>
    public void BeginLeap() => Traffic.BeginLeap(Clock.PhysicsSeconds);

    public void EndLeap() => Traffic.EndLeap();

    public void Step()
    {
        Clock.Advance();
        _onFootTo.Step(Clock.PhysicsSeconds);
        Traffic.Step(Clock.PhysicsSeconds, (float)SimClock.PhysicsPerTick);
        StepMetro();
        StepBuses();
        _footCommute.Step(Clock.PhysicsSeconds);
        StepHandcarts();
        Traffic.AdmitFromOutside(Clock.PhysicsSeconds);
        if (Clock.Tick % PatrolSampleTicks == 0) StepPatrols();
        if (Clock.Tick % SimClock.TicksPerGameMinute == 0) OnMinute(Clock.MinuteOfDay);
        if (Clock.Tick % CongestionRefreshTicks == 0) Traffic.RefreshCongestion();
        if (Clock.Tick % CityStepTicks == 0) CityStep();
        if (Clock.Tick % (60 * SimClock.TicksPerGameMinute) == 0) HourEnds();
        if (Clock.Day != _lastDay)
        {
            _lastDay = Clock.Day;
            DailyStep();
        }
    }

    public Building? BuildingOn(Int2 c) => Grid.InBounds(c) && BuildingAt[Grid.Index(c)] is var id and >= 0 ? Buildings[id] : null;

    private void Emit(SimEvent e)
    {
        if (Events.Count < 64) Events.Add(e);
    }
}
