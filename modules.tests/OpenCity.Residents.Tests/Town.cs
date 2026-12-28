namespace OpenCity.Sim.Tests;

/// <summary>Buildings beside two streets that do not meet, people in them, and a list of everything the people asked for.</summary>
internal sealed class Town : IBuildings, ICommutes
{
    /// <summary>Rows the two streets run along.</summary>
    public const int Main = 80, Island = 84;

    private sealed record Entry(Lot Lot, int Capacity, StaffState Staff)
    {
        public bool Abandoned, Dark;
    }

    private readonly List<Entry?> _buildings = [];
    private readonly RoadComponents _components;
    public readonly Residents People = new();
    public readonly SimClock Clock = new();
    public readonly List<ResidentEvent> Told = [];
    public readonly ResidentLife Life;
    /// <summary>What the rest of the city does the moment it is told something.</summary>
    public Action<ResidentEvent>? Answer;

    public Town()
    {
        var roads = new RoadNetwork();
        for (var x = 20; x <= 140; x++)
        {
            roads.Set(Grid.Index(x, Main), 2);
            roads.Set(Grid.Index(x, Island), 2);
        }
        _components = new RoadComponents(roads);
        _components.Recompute();
        Life = new ResidentLife(People, this, new Staff(this), _components, Clock, this, e =>
        {
            Told.Add(e);
            Answer?.Invoke(e);
        });
    }

    private sealed class Staff(Town town) : IReadOnlyList<StaffState?>
    {
        public int Count => town._buildings.Count;
        public StaffState? this[int id] => town._buildings[id]?.Staff;
        public IEnumerator<StaffState?> GetEnumerator() => town._buildings.Select(b => b?.Staff).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public int NetworkAt(int street) => _components.Of(Grid.Index(50, street));
    public HashSet<int> Linked(params int[] streets) => [.. streets.Select(NetworkAt)];
    public StaffState StaffOf(int id) => _buildings[id]!.Staff;

    public int Add(ZoneType zone, int x, int capacity, int street = Main, IndustryKind industry = IndustryKind.None)
    {
        var id = _buildings.Count;
        _buildings.Add(new Entry(new Lot(id, 0, new(x, street + 1), 1, BuildingKind.Zoned, zone, industry, false, Grid.Index(x, street)), capacity, new StaffState()));
        return id;
    }

    public int AddHome(int x, int capacity = 100, int street = Main) => Add(ZoneType.Residential, x, capacity, street);
    public int AddFirm(int x, int capacity = 100, int street = Main, IndustryKind industry = IndustryKind.Manufacturing) => Add(ZoneType.Industrial, x, capacity, street, industry);
    public void Darken(int id) => _buildings[id]!.Dark = true;
    public void GiveUp(int id) => _buildings[id]!.Abandoned = true;

    /// <summary>Everybody makes plans for the day, with these malls this near to every home.</summary>
    public void PlanShopping(int fromMinute = 0, float near = 1, params int[] malls) => Life.PlanShopping(malls, (_, _) => [.. malls.Select(_ => near)], fromMinute);

    /// <summary>Everybody plans the day's outing, with these parks this near to every home.</summary>
    public void PlanOutings(int fromMinute = 0, float near = 1, params int[] parks) => Life.PlanOutings(parks, (_, _) => [.. parks.Select(_ => near)], fromMinute);

    /// <summary>The midnight a day begins with, counted from 0 = the first Monday.</summary>
    public void AtMidnight(int day) => Clock.Tick = ((long)day * 1440 - 360) * SimClock.TicksPerGameMinute;

    /// <summary>Lets every commuter of the day set out; those who are not answered stay on the road.</summary>
    public void CommuteDay()
    {
        for (var m = 0; m < 1440; m++) Life.CommuteMinute(m);
    }

    /// <summary>Somebody on their way gets there after this many game minutes.</summary>
    public void Arrive(int r, float minutes) => Life.TripEnded(People.Token(r), false, minutes * 60 / (float)SimClock.CalendarPerPhysics);
    public void Fail(int r) => Life.TripEnded(People.Token(r), true, 0);

    /// <summary>What the way to a firm takes from every home by car and by train; to all others it is a drive of <see cref="PerCell"/> a cell.</summary>
    public readonly Dictionary<int, (float Drive, float Metro)> WayTo = [];
    public readonly List<RideEnd> Trains = [];
    private const float PerCell = 0.4f;

    /// <summary>In a city where people need a space: the firms nobody new can drive to.</summary>
    public readonly HashSet<int> NoSpace = [];
    public bool CountsSpaces => NoSpace.Count > 0;
    public bool MayDriveTo(int firm) => !NoSpace.Contains(firm);
    public readonly List<(int Resident, int Firm, ShopMode By)> Hired = [];
    public void Took(int resident, int firm, ShopMode by) => Hired.Add((resident, firm, by));
    /// <summary>What it costs people from outside to get to a firm by car, 10 where nothing else is said; and those they come to by train.</summary>
    public readonly Dictionary<int, float> FromOutside = [];
    public readonly HashSet<int> TrainFromOutside = [];
    public CommuteChoice? ComesFromOutside(int firm) => TrainFromOutside.Contains(firm) ? new(ShopMode.Metro, 20) : MayDriveTo(firm) ? new(ShopMode.Car, FromOutside.GetValueOrDefault(firm, 10)) : null;

    public CommuteChoice Choose(int resident, int home, int firm, bool carFree, float jam)
    {
        var (drive, metro) = (MayDriveTo(firm) ? DriveMinutes(home, firm) * jam : float.PositiveInfinity, WayTo.TryGetValue(firm, out var way) ? way.Metro : float.PositiveInfinity);
        return metro < drive ? new(ShopMode.Metro, metro) : new(ShopMode.Car, drive, DriveMoney);
    }

    /// <summary>What getting to work costs everybody by car, in minutes.</summary>
    public float DriveMoney;
    public float ParkingMinutes { get; set; }
    public float MoneyFor(int resident, ShopMode by, float minutes) => by == ShopMode.Car ? DriveMoney : 0;
    public float DriveMinutes(int home, int firm) => WayTo.TryGetValue(firm, out var way) ? way.Drive : Lot(firm).Cell.ManhattanTo(Lot(home).Cell) * PerCell;
    public IReadOnlyList<RideEnd> RidesFrom(int home) => Trains;

    /// <summary>Everybody with a job gets home from work on this day; those already there have done so.</summary>
    public void ComeHome(int day)
    {
        AtMidnight(day);
        foreach (var r in Everybody.Where(r => People.State[r] == ResidentState.Home && People.Job[r] != Residents.None).ToList())
        {
            People.State[r] = ResidentState.ToHome;
            Life.TripEnded(People.Token(r), false, 0);
        }
    }

    public IEnumerable<int> Everybody => Enumerable.Range(0, People.Capacity).Where(r => People.Alive[r]);

    public int Count => _buildings.Count;
    public bool Exists(int id) => id >= 0 && id < _buildings.Count && _buildings[id] is not null;
    public Lot Lot(int id) => _buildings[id]!.Lot;
    public byte Level(int id) => 1;
    public int Occupants(int id) => _buildings[id]!.Staff.Occupants;
    public int Capacity(int id) => _buildings[id]!.Capacity;
    public bool Abandoned(int id) => _buildings[id]!.Abandoned;
    public bool HasUtilities(int id) => !_buildings[id]!.Dark;
}
