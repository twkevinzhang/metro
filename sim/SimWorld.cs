namespace OpenCity.Sim;

public sealed partial class SimWorld
{
    public const int CongestionRefreshTicks = 1500;
    public const int CityStepTicks = 625;
    public const byte KindCar = 0, KindCommuter = 1, KindTruck = 2;

    public SimClock Clock { get; } = new();
    public RoadNetwork Roads { get; } = new();
    public Budget Budget { get; } = new();
    public Traffic Traffic { get; }
    public Residents People { get; } = new();
    public ZoneType[] Zones { get; } = new ZoneType[Grid.CellCount];
    public int[] BuildingAt { get; } = new int[Grid.CellCount];
    public List<Building?> Buildings { get; } = [];
    public List<SimEvent> Events { get; } = [];

    public float DemandR { get; private set; }
    public float DemandC { get; private set; }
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

    private SimWorld(int seed)
    {
        Rng = new Random(seed);
        Array.Fill(BuildingAt, -1);
        Traffic = new Traffic(Roads) { OnArrive = OnArrive };
        _lastDay = Clock.Day;
    }

    public static SimWorld CreateEmpty(int seed) => new(seed);

    /// <summary>New city: a free 4-lane highway enters from the west edge.</summary>
    public static SimWorld CreateNew(int seed)
    {
        var w = new SimWorld(seed);
        var y = Grid.Size / 2;
        for (var x = 0; x < 28; x++) w.Roads.Set(Grid.Index(x, y), 4);
        w.OutsideCell = Grid.Index(0, y);
        w.AfterRoadsChanged();
        return w;
    }

    public void Step()
    {
        Clock.Advance();
        Traffic.Step(Clock.PhysicsSeconds, (float)SimClock.PhysicsPerTick);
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
