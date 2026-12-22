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
    public Traffic Traffic { get; }
    public Residents People { get; } = new();
    public MetroNetwork Metro { get; } = new();
    public BusNetwork Buses { get; } = new();
    public Tuning Tuning { get; } = new();
    public ZoneType[] Zones { get; } = new ZoneType[Grid.CellCount];
    public int[] BuildingAt { get; } = new int[Grid.CellCount];
    public List<Building?> Buildings { get; } = [];
    /// <summary>The same buildings, the way the modules see them.</summary>
    internal IBuildings View { get; }
    public List<SimEvent> Events { get; } = [];

    public float DemandR { get; private set; }
    public float DemandC { get; private set; }
    /// <summary>The keenest kind of industry's <see cref="IndustryDemand"/>.</summary>
    public float DemandI { get; private set; }
    public int Population { get; private set; }
    public int Jobs { get; private set; }
    public int Employed { get; private set; }
    public int Unemployed { get; private set; }
    public int ExternalWorkers { get; private set; }
    public int OutsideCell { get; private set; } = -1;
    /// <summary>Bumps whenever buildings or zones change (for renderers).</summary>
    public int CityVersion { get; private set; }

    internal Random Rng;
    private readonly Stack<int> _freeBuildingIds = new();
    private readonly List<int>[] _departWork = NewBuckets();
    private readonly List<int>[] _departHome = NewBuckets();
    private readonly List<int>[] _shopBucket = NewBuckets();
    private int _lastDay;

    public int Seed { get; }

    private SimWorld(int seed)
    {
        Seed = seed;
        Rng = new Random(seed);
        Array.Fill(BuildingAt, -1);
        View = new BuildingView(Buildings);
        _components = new RoadComponents(Roads);
        Traffic = new Traffic(Roads) { OnArrive = OnArrive, OnExit = OnExit, HasLot = HasLot };
        _lastDay = Clock.Day;
        _civic = NewCivicServices();
        _garbage = NewGarbageTrucks();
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
        for (var i = 0; i < Grid.CellCount; i++)
        {
            if (d.Lanes[i] > 0) w.Roads.Set(i, d.Lanes[i]);
            w.Roads.OneWay[i] = d.OneWay[i];
            w.Zones[i] = (ZoneType)d.Zones[i];
            w.Water[i] = d.Water is { Length: Grid.CellCount } && d.Water[i] != 0;
            w.LowDensity[i] = d.LowDensity is { Length: Grid.CellCount } && d.LowDensity[i] != 0 && d.Zones[i] != 0;
            w.Industry[i] = w.Zones[i] != ZoneType.Industrial ? IndustryKind.None
                : d.Industry is { Length: Grid.CellCount } && d.Industry[i] is >= 1 and < IndustrySpecs.Kinds ? (IndustryKind)d.Industry[i] : IndustryKind.Manufacturing;
        }
        w.AfterWaterChanged();
        foreach (var cell in d.Highway ?? [])
            if (cell >= 0 && cell < Grid.CellCount && w.Roads.Lanes[cell] > 0) w.Roads.Highway[cell] = true;
        foreach (var cell in d.BusLanes ?? [])
            if (cell >= 0 && cell < Grid.CellCount && w.Roads.Lanes[cell] > 0) w.Roads.BusLane[cell] = true;
        var maxId = d.Buildings.Count == 0 ? -1 : d.Buildings.Max(b => b.Id);
        for (var i = 0; i <= maxId; i++) w.Buildings.Add(null);
        foreach (var bd in d.Buildings)
        {
            var b = new Building
            {
                Id = bd.Id, Cell = new Int2(bd.X, bd.Y), Size = bd.Size, Kind = (BuildingKind)bd.Kind, Zone = (ZoneType)bd.Zone,
                Level = bd.Level, LandValue = bd.LandValue, OwnValue = bd.OwnValue ?? bd.LandValue, BadDays = bd.BadDays, Abandoned = bd.Abandoned, AbandonedDays = bd.AbandonedDays, Seed = bd.Seed,
                Garbage = bd.Garbage, LastCollectedDay = bd.LastCollectedDay ?? w.Clock.Day, TrashPile = bd.TrashPile,
                Attendance = bd.Attendance, FreightRatio = bd.FreightRatio, Exit = (ExitReason)bd.Exit, CommuteYesterday = bd.CommuteYesterday, TaxPaid = bd.TaxPaid,
                ArrivalsToday = bd.Arrivals, DueToday = bd.Due, CommuteSumToday = bd.CommuteSum, CommuteCountToday = bd.CommuteCount,
                FreightMean = bd.FreightMean, FreightActualToday = bd.FreightActual, FreightTripsToday = bd.FreightTrips,
                DeliveriesToday = bd.Deliveries, LastDeliveryRatio = bd.DeliveryRatio ?? 1f,
            };
            if (b.Zone is ZoneType.Residential or ZoneType.Commercial) b.Low = bd.Low ?? (b.Level == 1 && w.LowDensity[Grid.Index(b.Cell)]);
            if (b.Zone == ZoneType.Industrial) b.Industry = w.Industry[Grid.Index(b.Cell)] is var k and not IndustryKind.None ? k : IndustryKind.Manufacturing;
            if (b.IsMall)
            {
                b.Stock = CommerceSpecs.StockCap(b.Level); // old saves have no shelves: such a mall loads full
                if (bd.Mall is { } mall) RestoreMall(b, mall);
            }
            w.Buildings[b.Id] = b;
            for (var dy = 0; dy < b.Size; dy++)
            for (var dx = 0; dx < b.Size; dx++)
                w.BuildingAt[Grid.Index(b.Cell.X + dx, b.Cell.Y + dy)] = b.Id;
        }
        for (var i = 0; i <= maxId; i++)
            if (w.Buildings[i] is null) w._freeBuildingIds.Push(i);
        w.RestoreIndustry(d.IndustryTraffic);
        var bg = w.Budget;
        bg.Money = d.Money;
        (bg.TaxR, bg.TaxC) = (d.Taxes[0], d.Taxes[1]);
        bg.SetTax(ZoneType.Industrial, d.Taxes[2]);
        if (d.IndustryTaxes is { Length: IndustrySpecs.Kinds } it)
            foreach (var k in IndustrySpecs.All) bg.SetIndustryTax(k, it[(int)k]);
        bg.Loans = d.Loans;
        bg.NegativeDays = d.NegativeDays;
        bg.Bankrupt = d.Bankrupt;
        (bg.LastIncome, bg.LastExpense) = (d.LastIncome, d.LastExpense);
        foreach (var bond in d.Bonds ?? [])
            if (bond is [> 0, > 0]) bg.Bonds.Add(new Budget.Bond { Daily = bond[0], DaysLeft = (int)bond[1] });
        bg.DailyHistory.AddRange(d.History);
        foreach (var rd in d.Residents)
        {
            var r = w.People.Add(rd.Home, rd.Job, rd.WorkMinute, rd.HomeMinute, rd.Worker);
            w.People.State[r] = (ResidentState)rd.State;
            w.People.LastDrive[r] = rd.Drive;
            if (rd.Home >= 0) w.Buildings[rd.Home]!.Occupants++;
            if (rd.Job >= 0) w.Buildings[rd.Job]!.Occupants++;
            w._departWork[rd.WorkMinute].Add(r);
            w._departHome[rd.HomeMinute].Add(r);
        }
        // saves made before metro lines had trains hold station pairs: each becomes a two-station line
        foreach (var ld in d.Metro ?? d.MetroLines.Where(l => l.Length == 2).Select(l => new SaveGame.MetroLineData { Stations = l, Trains = MetroNetwork.DefaultTrains, Color = -1 }))
        {
            var ids = ld.Stations.Where(s => w.Stop(s) is not null).ToList();
            for (var i = ids.Count - 1; i > 0; i--)
                if (ids[i] == ids[i - 1]) ids.RemoveAt(i);
            if (ids.Count > 1 && ids[0] == ids[^1]) ids.RemoveAt(ids.Count - 1);
            // an old save may hold more pairs than there are colours: they all stay, sharing colours
            if (ids.Count < 2 || (d.Metro is not null && w.Metro.Lines.Count >= MetroNetwork.MaxLines)) continue;
            var color = w.Metro.Lines.Exists(l => l.Color == ld.Color) || ld.Color is < 0 or >= MetroNetwork.MaxLines ? w.Metro.FreeColor() : ld.Color;
            w.AddMetroLine(ids, ld.Loop && ids.Count > 2, ld.Trains, color < 0 ? w.Metro.Lines.Count % MetroNetwork.MaxLines : color);
        }
        w.TouchMetro();
        w.AfterRoadsChanged();
        foreach (var cell in d.BusStops ?? [])
            if (cell >= 0 && cell < Grid.CellCount && w.Roads.Lanes[cell] > 0) w.Buses.Stops[cell] = new BusStop { Cell = cell };
        foreach (var ld in d.BusLines ?? [])
        {
            var stops = ld.Stops.Where(w.Buses.Stops.ContainsKey).ToList();
            if (stops.Count < 2 || w.Buses.Lines.Count >= BusNetwork.MaxLines) continue;
            var color = w.Buses.Lines.Exists(l => l.Color == ld.Color) || ld.Color is < 0 or >= BusNetwork.MaxLines ? w.Buses.FreeColor() : ld.Color;
            var line = new BusLine { Id = w._nextLineId++, Color = color, Stops = stops, Loop = ld.Loop, Buses = Math.Clamp(ld.Buses, BusNetwork.MinBuses, BusNetwork.MaxBuses) };
            line.Rebuild();
            w.Buses.Lines.Add(line);
            w.SpawnBuses(line, 0);
        }
        w.Buses.Touch();
        w.KeepShopTimes();
        w.UpdateDemand();
        // crime needs the head count, which only now is known
        w.RecomputeCivic();
        w.PlanShopping(w.Clock.MinuteOfDay + 1);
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
        Traffic.Step(Clock.PhysicsSeconds, (float)SimClock.PhysicsPerTick);
        StepMetro();
        StepBuses();
        StepGates();
        if (Clock.Tick % PatrolSampleTicks == 0) StepPatrols();
        if (Clock.Tick % SimClock.TicksPerGameMinute == 0) OnMinute(Clock.MinuteOfDay);
        if (Clock.Tick % CongestionRefreshTicks == 0) Traffic.RefreshCongestion();
        if (Clock.Tick % CityStepTicks == 0) CityStep();
        if (Clock.Day != _lastDay)
        {
            _lastDay = Clock.Day;
            DailyStep();
        }
    }

    public Building? BuildingOn(Int2 c) => Grid.InBounds(c) && BuildingAt[Grid.Index(c)] is var id and >= 0 ? Buildings[id] : null;

    private static List<int>[] NewBuckets()
    {
        var b = new List<int>[1440];
        for (var i = 0; i < b.Length; i++) b[i] = [];
        return b;
    }

    private void Emit(SimEvent e)
    {
        if (Events.Count < 64) Events.Add(e);
    }
}
