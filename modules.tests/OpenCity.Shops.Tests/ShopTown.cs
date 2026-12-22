namespace OpenCity.Sim.Tests;

/// <summary>Buildings along one street, sixteen blocks of ten cells, and how long people take from one block to the shops of another.</summary>
internal sealed class ShopTown : IBuildings
{
    public const int Blocks = Grid.Size / 10, CarFreePercent = 30;

    public sealed class Place
    {
        public required Lot Lot;
        public byte Level = 1;
        public int People = 4;
        public bool Abandoned, Dark;
        public readonly MallState State = new();
    }

    public readonly List<Place?> All = [];
    public readonly Malls Malls;
    public readonly Restocking Restocking;
    public readonly CornerShops CornerShops;
    private readonly int[] _buildingAt = new int[Grid.CellCount];
    private readonly float[] _minutes = new float[Blocks * 2 * Blocks];

    public ShopTown()
    {
        Array.Fill(_buildingAt, -1);
        for (var shop = 0; shop < Blocks; shop++)
        for (var home = 0; home < Blocks; home++)
            SetMinutes(home, shop, 5);
        Malls = new(this, new States(All), new ShopMap(Blocks, [.. Enumerable.Range(0, Grid.CellCount).Select(c => c % Grid.Size / 10)], _minutes), CarFreePercent);
        Restocking = new(this, new States(All));
        CornerShops = new(this, _buildingAt);
    }

    /// <summary>The road cell in front of the building at column <paramref name="x"/>.</summary>
    public static int Street(int x) => Grid.Index(x, 80);

    /// <summary>How long it takes from one block to the shops of another, for those without a car as long unless told otherwise.</summary>
    public void SetMinutes(int home, int shop, float byCar, float? carFree = null)
    {
        _minutes[shop * 2 * Blocks + home] = byCar;
        _minutes[(shop * 2 + 1) * Blocks + home] = carFree ?? byCar;
    }

    public int Add(ZoneType zone, int x, byte level = 1, int people = 4, bool low = false, int y = 81, int? access = null)
    {
        var id = All.Count;
        All.Add(null);
        Rebuild(id, zone, x, level, people, low, y, access);
        return id;
    }

    /// <summary>Puts a building up under a number that is free, or was another's.</summary>
    public void Rebuild(int id, ZoneType zone, int x, byte level = 1, int people = 4, bool low = false, int y = 81, int? access = null)
    {
        All[id] = new() { Lot = new(id, id, new(x, y), 1, BuildingKind.Zoned, zone, IndustryKind.None, low, access ?? Street(x)), Level = level, People = people };
        _buildingAt[Grid.Index(x, y)] = id;
    }

    /// <summary>A mall that is open, counted, and has goods on its shelves.</summary>
    public int AddMall(int x, byte level = 1, int stock = 1000)
    {
        var id = Add(ZoneType.Commercial, x, level);
        this[id].Stock = stock;
        Malls.Add(id);
        return id;
    }

    /// <summary>So many people live in each of these blocks, and nobody elsewhere.</summary>
    public void Settle(params (int Block, int People)[] homes)
    {
        var people = new int[Blocks];
        foreach (var (block, n) in homes) people[block] = n;
        Malls.CountFootfall(people);
    }

    public MallState this[int id] => All[id]!.State;

    public int Count => All.Count;
    public bool Exists(int id) => id >= 0 && id < All.Count && All[id] is not null;
    public Lot Lot(int id) => All[id]!.Lot;
    public byte Level(int id) => All[id]!.Level;
    public int Occupants(int id) => All[id]!.People;
    public int Capacity(int id) => ShopSpecs.Capacity(All[id]!.Level, All[id]!.Lot.Low);
    public bool Abandoned(int id) => All[id]!.Abandoned;
    public bool HasUtilities(int id) => !All[id]!.Dark;

    private sealed class States(List<Place?> places) : IReadOnlyList<MallState?>
    {
        public int Count => places.Count;
        public MallState? this[int id] => places[id]?.State;
        public IEnumerator<MallState?> GetEnumerator() => places.Select(p => p?.State).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

/// <summary>Dice that come up as told, and count how often they were thrown.</summary>
internal sealed class Dice(params double[] rolls) : Random
{
    public int Thrown;
    public override double NextDouble() => rolls[Thrown++ % rolls.Length];
}
