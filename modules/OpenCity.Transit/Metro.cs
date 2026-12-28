namespace OpenCity.Sim;

/// <summary>What metro works cost at once and every day, and the riders a day whose fares would carry them.</summary>
public sealed record MetroWorks(long Cost, long Daily, int BreakEven);

/// <summary>A line as it could be built, or drawn on: its stops, where a portal still to be built goes by <see cref="MetroNetwork.PlannedPortal"/>.</summary>
public sealed record MetroPlan(List<int> Stops, bool Loop, MetroWorks Works);

/// <summary>A metro line: stations in the order the player clicked; trains run in straight tunnels between them.</summary>
public sealed class MetroLine
{
    public int Id;
    /// <summary>Palette slot, 0..<see cref="MetroNetwork.MaxLines"/>-1.</summary>
    public int Color;
    /// <summary>Station building ids.</summary>
    public List<int> Stations = [];
    public bool Loop;
    /// <summary>Target number of trains (<see cref="MetroNetwork.MinTrains"/>..<see cref="MetroNetwork.MaxTrains"/>).</summary>
    public int Trains = MetroNetwork.DefaultTrains;
    /// <summary>Boardings on this line (a transfer counts on both lines).</summary>
    public int RidersToday, RidersYesterday;
    /// <summary>Riders whose trip began on this line: it gets the fare.</summary>
    internal int FaresToday;
    /// <summary>Yesterday's fares, and what the line cost: its trains plus its share of the tunnels and stations it uses.</summary>
    public long IncomeYesterday, CostYesterday;
    /// <summary>Riders a day whose fares would cover <see cref="CostYesterday"/>.</summary>
    public int BreakEvenRiders => (int)Math.Ceiling(CostYesterday / (double)MetroNetwork.Fare);
    /// <summary>Fullest any train of the line got (0..1), today so far and over yesterday.</summary>
    public float PeakLoadToday, PeakLoadYesterday;
    /// <summary>How full the trains are on average as they leave a station (0..1).</summary>
    public float AvgLoadToday => LoadCountToday > 0 ? LoadSumToday / LoadCountToday : 0;
    public float AvgLoadYesterday;
    /// <summary>Whether anything has run today that could be counted.</summary>
    public bool RanToday => LoadCountToday > 0;
    /// <summary>People on platforms waiting for this line right now.</summary>
    public int Waiting;
    internal float LoadSumToday;
    internal int LoadCountToday;
    /// <summary>When a train last left each route position; the next one holds back to keep the line evenly spaced.</summary>
    internal double[] LastDeparture = [];

    /// <summary>Station ids in running order; a back-and-forth line repeats its inner stations on the way back.</summary>
    public int[] Route = [];
    /// <summary>Physics seconds a train takes from Route[i] to Route[i+1].</summary>
    public float[] SegSeconds = [];
    /// <summary>World position of each route station's centre.</summary>
    internal float[] X = [], Z = [];
    /// <summary>The track from Route[i] to Route[i+1].</summary>
    public MetroHop[] Track = [];
    /// <summary>Physics seconds into the round at which a train gets to each route station.</summary>
    internal double[] Arrives = [];
    /// <summary>Physics seconds for one full round, dwells included.</summary>
    internal float CycleSeconds;

    internal void Rebuild(IBuildings buildings)
    {
        var r = new List<int>(Stations);
        if (!Loop)
            for (var i = Stations.Count - 2; i >= 1; i--) r.Add(Stations[i]);
        Route = r.ToArray();
        var n = Route.Length;
        SegSeconds = new float[n];
        X = new float[n];
        Z = new float[n];
        LastDeparture = new double[n];
        Array.Fill(LastDeparture, double.NegativeInfinity);
        for (var i = 0; i < n; i++)
        {
            if (!buildings.Exists(Route[i])) continue;
            var b = buildings.Lot(Route[i]);
            X[i] = (b.Cell.X + b.Size / 2f) * Grid.CellMeters;
            Z[i] = (b.Cell.Y + b.Size / 2f) * Grid.CellMeters;
        }
        var hops = MetroTrack.Lay(Stations.Select(id => buildings.Lot(id)).Select(b => (b.Cell, b.Kind == BuildingKind.MetroPortal)).ToArray(), Loop);
        Track = Loop ? hops : [.. hops, .. hops.AsEnumerable().Reverse().Select(h => h.Back())];
        CycleSeconds = 0;
        Arrives = new double[n];
        for (var i = 0; i < n; i++)
        {
            Arrives[i] = CycleSeconds;
            SegSeconds[i] = MathF.Max(MetroNetwork.MinHopSeconds, Track[i].Length / MetroNetwork.TrainSpeed);
            CycleSeconds += SegSeconds[i] + MetroNetwork.DwellSeconds + (buildings.Exists(Route[i]) && buildings.Lot(Route[i]).Kind == BuildingKind.MetroPortal ? MetroNetwork.OffMapSeconds : 0);
        }
    }
}

internal struct MetroRider
{
    public int Token;
    /// <summary>Where the trip began: at a bus stop if <see cref="FromStop"/>.</summary>
    public Doorsteps From;
    public int DestStation;
    public Doorsteps Dest;
    /// <summary>Physics time the whole trip began (walking, waiting and riding count toward the commute).</summary>
    public double Start;
    public double WaitingSince;
    public int Line, BoardPos, AlightPos;
    public bool FromStop;
    /// <summary>The walk to the station: when it began, and between which doors it goes.</summary>
    public double FootLeft;
    public WalkEnd FootFrom, FootTo;
    /// <summary>Fare paid: set at the first boarding, so a transfer is not charged again.</summary>
    public bool Paid;
    /// <summary>Set when a bus ride follows after <see cref="DestStation"/>.</summary>
    public RidePlan? Onward;
}

/// <summary>A train for drawing: world position, direction of travel in radians (0 = +X, π/2 = +Z) and load.</summary>
public struct MetroTrainView
{
    public float X, Z, Heading;
    public int Id, Line, Color, Riders;
    public bool AtStation;
}

/// <summary>
/// Underground lines through stations, each with its own trains. A traveller takes the metro when walking + waiting
/// + riding beats the current (congestion-aware) driving estimate; riders and trains never touch the road network.
/// </summary>
public sealed class MetroNetwork
{
    public const int StationCost = 50_000;
    public const int StationUpkeep = 1_800;
    /// <summary>The end of a line that leaves the map; built along with the line.</summary>
    public const int PortalCost = 50_000;
    /// <summary>Length of the track beyond the edge, out and back, in cells: a train is away that long at a portal.</summary>
    public const int OffMapCells = 20;
    internal const float OffMapSeconds = OffMapCells * Grid.CellMeters / TrainSpeed;
    internal const float MinHopSeconds = 1f;
    public const int LineCostPerCell = 1_200;
    /// <summary>Per cell of tunnel per day, however many lines share it.</summary>
    public const int TunnelUpkeepPerCell = 40;
    /// <summary>Paid once for each train the player adds.</summary>
    public const int TrainCost = 10_000;
    /// <summary>What a train that is no longer wanted brings in: half, or selling them for the night would save its upkeep.</summary>
    public const int TrainResale = TrainCost / 2;
    /// <summary>Per train per day.</summary>
    public const int TrainUpkeep = 1_300;
    public const int TrainCapacity = 180;
    public const int MinTrains = 1, MaxTrains = 8, DefaultTrains = 2;
    public const int MaxLines = 8;
    public const int WalkRadiusCells = 8;
    /// <summary>Land value added within walking distance of a station that is on a line.</summary>
    public const float StationLandBonus = 0.25f;
    public const float WalkSpeed = 1.4f;
    public const float TrainSpeed = 22f;
    public const int Fare = 3;
    /// <summary>Longest anyone stands on a platform before giving up, in game minutes.</summary>
    public const int MaxWaitMinutes = 20;
    public const float MaxWaitSeconds = MaxWaitMinutes * 60 / (float)SimClock.CalendarPerPhysics;
    public const float DwellSeconds = 10f;
    public const float BoardSeconds = 0.02f;
    /// <summary>Longest a train waits at a station to restore its spacing from the train ahead.</summary>
    public const float MaxHoldSeconds = 30f;

    /// <summary>What a portal goes by while its line is only being planned and it has no building yet: the negative of its cell.</summary>
    public static int PlannedPortal(Int2 cell) => ~Grid.Index(cell);

    public readonly List<MetroLine> Lines = [];
    public int Version { get; private set; }
    /// <summary>Bumps only when lines or stations change, not with the daily figures.</summary>
    public int StopsVersion { get; private set; }
    /// <summary>Trips by metro (a transfer does not count twice); each pays one fare.</summary>
    public int RidersToday { get; internal set; }
    public int RidersYesterday { get; internal set; }
    public int TotalTrains => Lines.Sum(l => l.Trains);
    public int WaitingTotal => Platforms.Values.Sum(q => q.Count);

    /// <summary>Riders walking away from their last station: (owner, door-to-door travel) by arrival time.</summary>
    internal readonly PriorityQueue<WalkHome, double> InTransit = new();
    /// <summary>Waiting riders by station id, in order of arrival.</summary>
    internal readonly Dictionary<int, List<MetroRider>> Platforms = [];
    /// <summary>Every station that is on a line.</summary>
    internal int[] Served = [];
    private readonly Dictionary<int, int> _index = [];
    private readonly Dictionary<int, Tree> _trees = [];

    /// <summary>Every tunnelled station pair: its length in cells and the lines that run through it.</summary>
    private readonly Dictionary<(int, int), (int cells, List<MetroLine> lines)> _tunnels = [];

    /// <summary>Length of all tunnels, each counted once.</summary>
    public int TunnelCells { get; private set; }

    private sealed class Tree
    {
        public float[] Dist = [];
        public (int line, int board, int alight)[] Next = [];
    }

    /// <summary>Lines or trains changed: redraw, and plan routes afresh.</summary>
    internal void Touch()
    {
        Version++;
        StopsVersion++;
        _trees.Clear();
        _index.Clear();
        foreach (var l in Lines)
        foreach (var s in l.Stations)
            _index.TryAdd(s, _index.Count);
        Served = [.. _index.Keys];
        _tunnels.Clear();
        foreach (var l in Lines)
            for (var i = 0; i < l.Route.Length; i++)
            {
                var j = (i + 1) % l.Route.Length;
                var pair = (Math.Min(l.Route[i], l.Route[j]), Math.Max(l.Route[i], l.Route[j]));
                if (!_tunnels.TryGetValue(pair, out var t))
                    _tunnels[pair] = t = ((int)MathF.Round((MathF.Abs(l.X[j] - l.X[i]) + MathF.Abs(l.Z[j] - l.Z[i])) / Grid.CellMeters), []);
                if (!t.lines.Contains(l)) t.lines.Add(l);
            }
        TunnelCells = _tunnels.Values.Sum(t => t.cells);
    }

    /// <summary>What it would cost to build the line again: its trains and the tunnels only it uses.</summary>
    public long Worth(MetroLine line) =>
        (long)line.Trains * TrainCost + _tunnels.Values.Where(t => t.lines.Count == 1 && t.lines[0] == line).Sum(t => (long)t.cells * LineCostPerCell);

    /// <summary>What the line costs per day; tunnels and stations that several lines use are split evenly between them.</summary>
    public long DailyCost(MetroLine line)
    {
        double cost = (double)line.Trains * TrainUpkeep;
        foreach (var (cells, lines) in _tunnels.Values)
            if (lines.Contains(line)) cost += (double)cells * TunnelUpkeepPerCell / lines.Count;
        foreach (var s in line.Stations.Distinct())
            cost += (double)StationUpkeep / Lines.Count(l => l.Stations.Contains(s));
        return (long)Math.Round(cost);
    }

    /// <summary>Statistics changed only.</summary>
    internal void Bump() => Version++;

    public MetroLine? Line(int id) => Lines.Find(l => l.Id == id);

    /// <summary>Colour the next new line will get (for previews).</summary>
    public int FreeColorOrDefault() => Math.Max(0, FreeColor());

    internal int FreeColor()
    {
        for (var c = 0; c < MaxLines; c++)
            if (!Lines.Exists(l => l.Color == c)) return c;
        return -1;
    }

    /// <summary>People waiting at a station, for any line.</summary>
    public int Waiting(int stationId) => Platforms.TryGetValue(stationId, out var q) ? q.Count : 0;

    /// <summary>People waiting at a station for one line.</summary>
    public int Waiting(int stationId, int lineId)
    {
        var n = 0;
        if (Platforms.TryGetValue(stationId, out var q))
            foreach (var r in q)
                if (r.Line == lineId) n++;
        return n;
    }

    /// <summary>Expected gap between trains at a station, in game minutes.</summary>
    public float HeadwayMinutes(MetroLine l) =>
        (float)(l.CycleSeconds / Math.Max(1, l.Trains) * SimClock.CalendarPerPhysics / 60);

    /// <summary>Whether some line already tunnels directly between the two stations.</summary>
    public bool Connected(int a, int b)
    {
        foreach (var l in Lines)
            for (var i = 0; i < l.Route.Length; i++)
            {
                int x = l.Route[i], y = l.Route[(i + 1) % l.Route.Length];
                if ((x == a && y == b) || (x == b && y == a)) return true;
            }
        return false;
    }

    /// <summary>Physics seconds from station to station by train (waits and transfers included), and the first leg.</summary>
    internal float Plan(int from, int dest, out (int line, int board, int alight) leg)
    {
        leg = default;
        if (from == dest || !_index.TryGetValue(from, out var s) || !_index.TryGetValue(dest, out var target)) return float.PositiveInfinity;
        if (!_trees.TryGetValue(dest, out var t)) _trees[dest] = t = Build(target);
        leg = t.Next[s];
        return t.Dist[s];
    }

    private Tree Build(int target)
    {
        var n = Served.Length;
        var t = new Tree { Dist = new float[n], Next = new (int, int, int)[n] };
        Array.Fill(t.Dist, float.PositiveInfinity);
        t.Dist[target] = 0;
        var pq = new PriorityQueue<int, float>();
        pq.Enqueue(target, 0);
        while (pq.TryDequeue(out var x, out var d))
        {
            if (d > t.Dist[x]) continue;
            var xId = Served[x];
            foreach (var l in Lines)
            {
                var len = l.Route.Length;
                if (l.Trains <= 0 || len < 2) continue;
                var wait = l.CycleSeconds / (2f * l.Trains);
                for (var q = 0; q < len; q++)
                {
                    if (l.Route[q] != xId) continue;
                    float ride = 0;
                    for (var k = 1; k < len; k++)
                    {
                        var p = (q - k + len) % len;
                        ride += l.SegSeconds[p] + (k > 1 ? DwellSeconds : 0);
                        var sId = l.Route[p];
                        if (sId == xId) break;
                        var s = _index[sId];
                        var cand = d + wait + ride;
                        if (cand < t.Dist[s])
                        {
                            t.Dist[s] = cand;
                            t.Next[s] = (l.Id, p, q);
                            pq.Enqueue(s, cand);
                        }
                    }
                }
            }
        }
        return t;
    }
}
