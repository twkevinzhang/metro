namespace OpenCity.Sim.Tests;

/// <summary>Workplaces that stand nowhere in particular, what the drives between them take, and a list of the lorries sent.</summary>
internal sealed class Firms : IBuildings, ITravelTimes
{
    public sealed class Firm
    {
        public required Lot Lot;
        public byte Level = 1;
        public int Staff = 5;
        public int Jobs = 10;
        public bool Abandoned, Dark;
        public readonly FirmState State = new();
    }

    public readonly List<Firm?> All = [];
    public readonly SimClock Clock = new();
    public readonly LorryFleet Fleet = new();
    public readonly List<TripRequest> Trips = [];
    /// <summary>Seconds between two cells; what is not in here cannot be driven.</summary>
    public readonly Dictionary<(int From, int To), float> Drives = [];
    /// <summary>Every drive that was asked about, in order.</summary>
    public readonly List<(int From, int To)> Asked = [];
    public readonly FreightDesk Desk;
    /// <summary>What happens the moment a lorry is sent, besides being written down.</summary>
    public Action<TripRequest>? OnTrip;

    public Firms() => Desk = new FreightDesk(this, new States(All), this, Clock, Fleet, trip =>
    {
        Trips.Add(trip);
        OnTrip?.Invoke(trip);
    });

    /// <summary>The road cell in front of building number <paramref name="x"/>, all on one street.</summary>
    public static int Street(int x) => Grid.Index(x, 80);

    public int Add(IndustryKind kind, int x, byte level = 1, int staff = 5, int jobs = 10, ZoneType zone = ZoneType.Industrial, int? access = null)
    {
        All.Add(NewFirm(All.Count, kind, x, level, staff, jobs, zone, access));
        return All.Count - 1;
    }

    /// <summary>Pulls a building down and puts another one up under its number.</summary>
    public void Rebuild(int id, IndustryKind kind, int x) => All[id] = NewFirm(id, kind, x, 1, 5, 10, ZoneType.Industrial, null);

    private static Firm NewFirm(int id, IndustryKind kind, int x, byte level, int staff, int jobs, ZoneType zone, int? access) =>
        new() { Lot = new Lot(id, 0, new(x, 81), 1, BuildingKind.Zoned, zone, kind, false, access ?? Street(x)), Level = level, Staff = staff, Jobs = jobs };

    public int Count => All.Count;
    public bool Exists(int id) => id >= 0 && id < All.Count && All[id] is not null;
    public Lot Lot(int id) => All[id]!.Lot;
    public byte Level(int id) => All[id]!.Level;
    public int Occupants(int id) => All[id]!.Staff;
    public int Capacity(int id) => All[id]!.Jobs;
    public bool Abandoned(int id) => All[id]!.Abandoned;
    public bool HasUtilities(int id) => !All[id]!.Dark;

    public float TravelSeconds(int from, int to)
    {
        Asked.Add((from, to));
        return Drives.GetValueOrDefault((from, to), float.PositiveInfinity);
    }
    public int NextLink(int from, int to) => throw new NotSupportedException();
    public float LinkCost(int link) => throw new NotSupportedException();

    public IReadOnlyList<FirmState?> StatesNow => new States(All);

    private sealed class States(List<Firm?> firms) : IReadOnlyList<FirmState?>
    {
        public int Count => firms.Count;
        public FirmState? this[int id] => firms[id]?.State;
        public IEnumerator<FirmState?> GetEnumerator() => firms.Select(f => f?.State).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

/// <summary>Dice that come up as told, and count how often they were thrown.</summary>
internal sealed class Dice(params double[] rolls) : Random
{
    public int Thrown;
    public override double NextDouble() => rolls[Thrown++ % rolls.Length];
}
