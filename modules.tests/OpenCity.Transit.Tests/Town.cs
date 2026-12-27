namespace OpenCity.Sim.Tests.Transit;

/// <summary>Streets, stations and depots with nobody living there: enough of a city to run buses and trains in.</summary>
internal sealed class Town : IBuildings
{
    public const int Day = 1440 * SimClock.TicksPerGameMinute, Minute = SimClock.TicksPerGameMinute;

    private readonly List<Lot?> _lots = [];
    private readonly Dictionary<int, BoardingState> _boardings = [];
    private readonly Pathfinder _streets;
    private readonly PriorityQueue<int, double> _driving = new();
    private readonly HashSet<int> _out = [];
    private int _nextToken;

    public Town()
    {
        _streets = new Pathfinder(Roads, Roads.SpeedLimit);
        Transit = new TransitSystem(Roads, this, Hear, gates: () => Gates);
    }

    public RoadNetwork Roads { get; } = new();
    /// <summary>Road cells that lead out of the map.</summary>
    public List<int> Gates { get; } = [];
    public TransitSystem Transit { get; }
    public MetroService Metro => Transit.Metro;
    public BusService Buses => Transit.Buses;
    public List<TransitEvent> Heard { get; } = [];
    /// <summary>Every bus trip fails while this is set.</summary>
    public bool RoadsBlocked;
    /// <summary>Buses set off but never get anywhere.</summary>
    public bool Standstill;
    public long Tick { get; private set; } = 0;
    public double Now => Tick * SimClock.PhysicsPerTick;

    // ---- what a traffic model would do ----

    private void Hear(TransitEvent e)
    {
        Heard.Add(e);
        switch (e)
        {
            case BusGo { Trip: var trip }:
                Assert.Equal((TripPurpose.Bus, VehicleKinds.Bus), (trip.Owner.Purpose, trip.Kind));
                Assert.True(!trip.FromOutside || Gates.Contains(trip.From));
                _out.Add(trip.Owner.Id);
                if (trip.From == trip.To) Buses.Arrived(trip.Owner.Id, false, Now);
                else if (!Standstill) _driving.Enqueue(trip.Owner.Id, Now + (trip.FromOutside ? Shared.ApproachSeconds : 0) + Math.Min(60, _streets.TravelSeconds(trip.From, trip.To)));
                break;
            case BusRecall { Bus.Id: var id }: _out.Remove(id); break;
        }
    }

    public void Step()
    {
        Tick++;
        while (_driving.TryPeek(out var bus, out var at) && at <= Now)
        {
            _driving.Dequeue();
            if (_out.Contains(bus)) Buses.Arrived(bus, RoadsBlocked, Now);
        }
        Metro.Step(Now);
        Buses.Step(Now);
        if (Tick % Minute != 0) return;
        Buses.Minute((int)(Tick / Minute % 1440), Now);
        Metro.Minute(Now);
    }

    public void Run(int ticks)
    {
        for (var i = 0; i < ticks; i++) Step();
    }

    public bool RunUntil(Func<bool> done, int ticks)
    {
        for (var i = 0; i < ticks && !done(); i++) Step();
        return done();
    }

    /// <summary>Sets the clock of a town that nothing runs in yet; it starts at midnight.</summary>
    public Town At(int minute)
    {
        Tick = minute * (long)Minute;
        Buses.SetTime(minute, Now);
        return this;
    }

    /// <summary>Goes on until the clock shows this minute of the day, today or tomorrow.</summary>
    public void RunTo(int minute)
    {
        do Step();
        while (Tick % Day != minute * (long)Minute);
    }

    // ---- building ----

    public Town Street(Int2 a, Int2 b, byte lanes = 2)
    {
        for (var y = Math.Min(a.Y, b.Y); y <= Math.Max(a.Y, b.Y); y++)
        for (var x = Math.Min(a.X, b.X); x <= Math.Max(a.X, b.X); x++)
            Roads.Set(Grid.Index(x, y), lanes);
        return this;
    }

    public int Build(BuildingKind kind, Int2 cell, int access = -1)
    {
        var id = _lots.IndexOf(null) is >= 0 and var free ? free : _lots.Count;
        if (id == _lots.Count) _lots.Add(null);
        _lots[id] = new Lot(id, 0, cell, 1, kind, ZoneType.None, IndustryKind.None, false, access);
        if (kind is BuildingKind.MetroStation or BuildingKind.MetroPortal) Metro.CountBoardings(id, _boardings[id] = new BoardingState());
        return id;
    }

    /// <summary>The same with several doors, by the road cells before them, the main one first.</summary>
    public int Build(BuildingKind kind, Int2 cell, params Int2[] doors)
    {
        var id = Build(kind, cell, Grid.Index(doors[0]));
        Doors(id, doors);
        return id;
    }

    public void Doors(int id, params Int2[] at) =>
        _lots[id] = Lot(id) with { AccessCell = Grid.Index(at[0]), AllDoors = [.. at.Select(d => new Doorway(Grid.Index(d), OpenCity.Sim.Doors.SideOf(Lot(id).Cell, 1, Grid.Index(d)), true))] };

    /// <summary>A coach terminal with this many coaches, whose door is the road cell at <paramref name="access"/>.</summary>
    public int Terminal(Int2 cell, int access, int coaches = BusNetwork.DefaultBuses)
    {
        var id = Build(BuildingKind.CoachTerminal, cell, access);
        Buses.AddTerminal(id, coaches, Now);
        return id;
    }

    public int Station(Int2 cell, int access = -1)
    {
        var id = Build(BuildingKind.MetroStation, cell, access);
        Metro.AddStation(id, Now);
        return id;
    }

    public int[] Stations(params Int2[] cells) => cells.Select(c => Station(c)).ToArray();

    public void Demolish(int id)
    {
        var lot = Lot(id);
        _lots[id] = null;
        if (lot.Kind == BuildingKind.CoachTerminal) Buses.RemoveTerminal(id, Now);
        if (lot.Kind is BuildingKind.MetroStation or BuildingKind.MetroPortal) Metro.RemoveStation(id, lot.AccessCell, Now);
    }

    public void Move(int id, Int2 to, int access = -1)
    {
        var old = Lot(id);
        _lots[id] = old with { Cell = to, AccessCell = access };
        if (old.Kind == BuildingKind.CoachTerminal) Buses.RouteCoaches(Now);
        else Metro.MoveStation(id, old.AccessCell, Now);
    }

    public BoardingState Boarded(int station) => _boardings[station];

    /// <summary>A line through these stations; a cell on the edge that no portal stands on gets one.</summary>
    public MetroLine Line(bool loop, params int[] stops)
    {
        var plan = Metro.Plan(stops, loop);
        Assert.NotNull(plan);
        PutPortals(plan);
        Metro.Open(plan, Now);
        return Metro.Network.Lines[^1];
    }

    public void PutPortals(MetroPlan plan)
    {
        for (var i = 0; i < plan.Stops.Count; i++)
            if (plan.Stops[i] < 0) plan.Stops[i] = Build(BuildingKind.MetroPortal, Grid.FromIndex(~plan.Stops[i]));
    }

    public BusLine BusLine(bool loop, params Int2[] stops)
    {
        foreach (var s in stops)
            if (!Buses.Network.Stops.ContainsKey(Grid.Index(s))) Buses.AddStop(Grid.Index(s), Now);
        Assert.True(Buses.AddLine(stops.Select(Grid.Index).ToArray(), loop, Now));
        return Buses.Network.Lines[^1];
    }

    // ---- passengers ----

    public int Board(Int2 from, Int2 to, RidePlan plan)
    {
        Transit.Board(_nextToken, Grid.Index(from), Grid.Index(to), plan, Now);
        return _nextToken++;
    }

    /// <summary>Someone at one station who wants to go to another.</summary>
    public int Rider(int from, int to) => Board(Lot(from).Cell, Lot(to).Cell, RidePlan.ByMetro(from, to));

    public int Underway => Metro.TripsInProgress + Buses.TripsInProgress;

    /// <summary>How each passenger's trip ended, in the order they got there or gave up.</summary>
    public List<TransitEvent> Ends => Heard.Where(e => e is RideArrived or Stranded).ToList();

    public TransitEvent End(int token) => Assert.Single(Ends, e => TokenOf(e) == token);

    /// <summary>Every passenger so far has one end to their trip, no more and no less.</summary>
    public void EverybodyIsAccountedFor()
    {
        Assert.Equal(0, Underway);
        Assert.Equal(Enumerable.Range(0, _nextToken), Ends.Select(TokenOf).Order());
    }

    private static int TokenOf(TransitEvent e) => e switch { RideArrived a => a.Token, Stranded s => s.Token, _ => -1 };

    // ---- the buildings as the module sees them ----

    public int Count => _lots.Count;
    public bool Exists(int id) => id >= 0 && id < _lots.Count && _lots[id] is not null;
    public Lot Lot(int id) => _lots[id]!.Value;
    public byte Level(int id) => 1;
    public int Occupants(int id) => 0;
    public int Capacity(int id) => 0;
    public bool Abandoned(int id) => false;
    public bool HasUtilities(int id) => true;
}

internal static class Unpack
{
    public static void Deconstruct(this int[] s, out int a, out int b) => (a, b) = (s[0], s[1]);
    public static void Deconstruct(this int[] s, out int a, out int b, out int c) => (a, b, c) = (s[0], s[1], s[2]);
    public static void Deconstruct(this int[] s, out int a, out int b, out int c, out int d) => (a, b, c, d) = (s[0], s[1], s[2], s[3]);
    public static void Deconstruct(this int[] s, out int a, out int b, out int c, out int d, out int e) => (a, b, c, d, e) = (s[0], s[1], s[2], s[3], s[4]);
}
