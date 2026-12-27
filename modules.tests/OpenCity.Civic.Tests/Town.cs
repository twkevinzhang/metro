namespace OpenCity.Sim.Tests;

/// <summary>A made-up city: buildings that stand where a test puts them, and a list of what the services asked for.</summary>
internal sealed class Town : IBuildings
{
    internal sealed class House
    {
        public required Lot Lot;
        public byte Level = 1;
        public int Occupants;
        public bool Abandoned;
        public float LandValue = 0.5f, Pollution;
        public int Outsiders;
        public bool TrashPile, Watered = true, Sewered = true;
    }

    private sealed class Drives : ITravelTimes
    {
        public readonly Dictionary<int, float> From = [];
        public float TravelSeconds(int from, int to) => From.GetValueOrDefault(from, 60);
        public int NextLink(int from, int to) => -1;
        public float LinkCost(int link) => 10;
    }

    private readonly Drives _drives = new();
    private readonly RoadComponents _components;
    private readonly int[] _buildingAt = new int[Grid.CellCount];
    public readonly List<House?> Houses = [];
    public readonly List<CivicState?> States = [];
    public readonly RoadNetwork Roads = new();
    public readonly SimClock Clock = new();
    public readonly List<ServiceOrder> Orders = [];
    public readonly Dice Streets, Emergencies;
    public readonly CivicServices Civic;
    /// <summary>What happens the moment an order is given, besides being written down.</summary>
    public Action<ServiceOrder>? OnOrder;
    /// <summary>A village unless a test says otherwise.</summary>
    public Headcount People = new(100, 100, 0, 0);

    /// <summary>One street along y = 80, from x = 40 to 120.</summary>
    public Town(int seed = 1)
    {
        Array.Fill(_buildingAt, -1);
        for (var x = 40; x <= 120; x++) Roads.Set(Street(x), 2);
        _components = new RoadComponents(Roads);
        _components.Recompute();
        Streets = new Dice(seed * 31 + 7);
        Emergencies = new Dice(seed * 31 + 11);
        Civic = new CivicServices(this, States, _buildingAt, Roads, _components, _drives, Clock, Streets, Emergencies, order =>
        {
            Orders.Add(order);
            if (order is ServiceOrder.BurnedDown burned) Remove(burned.Building);
            OnOrder?.Invoke(order);
        });
    }

    public static int Street(int x) => Grid.Index(x, 80);

    /// <summary>Puts a building down beside the street; <paramref name="access"/> -1 leaves it without a road.</summary>
    public int Add(BuildingKind kind, int x, int y = 81, int size = 1, int? access = null)
    {
        var id = Houses.IndexOf(null);
        if (id < 0)
        {
            id = Houses.Count;
            Houses.Add(null);
            States.Add(null);
        }
        var cell = new Int2(x, y);
        Houses[id] = new House { Lot = new(id, 0, cell, size, kind, ZoneType.None, IndustryKind.None, false, access ?? Street(x)) };
        States[id] = new();
        for (var dy = 0; dy < size; dy++)
        for (var dx = 0; dx < size; dx++)
            _buildingAt[Grid.Index(x + dx, y + dy)] = id;
        return id;
    }

    public int AddZoned(ZoneType zone, int x, int y = 81, int occupants = 10, int? access = null)
    {
        var id = Add(BuildingKind.Zoned, x, y, access: access);
        Houses[id]!.Lot = Houses[id]!.Lot with { Zone = zone };
        Houses[id]!.Occupants = occupants;
        return id;
    }

    public int AddHome(int x, int y = 81, int occupants = 10, int? access = null) => AddZoned(ZoneType.Residential, x, y, occupants, access);

    public void Remove(int id)
    {
        for (var i = 0; i < _buildingAt.Length; i++)
            if (_buildingAt[i] == id) _buildingAt[i] = -1;
        Houses[id] = null;
        States[id] = null;
    }

    public void SetAccess(int id, int access) => Houses[id]!.Lot = Houses[id]!.Lot with { AccessCell = access };
    public void SetDrive(int from, float seconds) => _drives.From[from] = seconds;

    public Conditions[] ConditionsNow() =>
        [.. Houses.Select(h => h is null ? default : new Conditions(h.LandValue, h.TrashPile, h.Watered, h.Sewered, h.Pollution, h.Outsiders))];

    /// <summary>By building number: how schooled the people of a home are, as the residents' side would tell the services.</summary>
    public float[] HomeEducation = new float[64];

    public void LookOver()
    {
        Civic.Survey(People.Heads);
        Civic.Assess(People, ConditionsNow(), HomeEducation);
    }

    /// <summary>The start of a day, counted from 0 = the first Monday.</summary>
    public void AtDay(int day) => Clock.Tick = (long)day * SimClock.TicksPerDay;

    public void AtMinute(int minute) => Clock.Tick = (long)minute * SimClock.TicksPerGameMinute;

    public List<TripRequest> Trips => [.. Orders.OfType<ServiceOrder.Go>().Select(g => g.Trip)];

    public int Count => Houses.Count;
    public bool Exists(int id) => id >= 0 && id < Houses.Count && Houses[id] is not null;
    public Lot Lot(int id) => Houses[id]!.Lot;
    public byte Level(int id) => Houses[id]!.Level;
    public int Occupants(int id) => Houses[id]!.Occupants;
    public int Capacity(int id) => 1000;
    public bool Abandoned(int id) => Houses[id]!.Abandoned;
    public bool HasUtilities(int id) => Houses[id]!.Watered;
}

/// <summary>Dice that keep a list of the throws, and can be told what to show next.</summary>
internal sealed class Dice(int seed) : Random
{
    private readonly Random _random = new(seed);
    public readonly List<string> Throws = [];
    public readonly Queue<double> Doubles = new();
    public readonly Queue<int> Ints = new();

    public override double NextDouble()
    {
        Throws.Add("double");
        return Doubles.TryDequeue(out var d) ? d : _random.NextDouble();
    }

    public override int Next(int maxValue)
    {
        Throws.Add($"next {maxValue}");
        return Ints.TryDequeue(out var n) ? n : _random.Next(maxValue);
    }
}
