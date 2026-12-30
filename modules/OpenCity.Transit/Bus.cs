namespace OpenCity.Sim;

/// <summary>A bus line: stops in the order the player clicked; buses drive the fastest road path between them.</summary>
public sealed class BusLine
{
    public int Id;
    /// <summary>Palette slot, 0..<see cref="BusNetwork.MaxLines"/>-1.</summary>
    public int Color;
    public List<int> Stops = [];
    public bool Loop;
    /// <summary>How many buses run all day (1..20).</summary>
    public int Buses = BusNetwork.DefaultBuses;
    /// <summary>How many run in the rush hours, those that run all day among them: never fewer than <see cref="Buses"/>.</summary>
    public int RushBuses = BusNetwork.DefaultBuses;
    /// <summary>Dollars a day for them all.</summary>
    public long Upkeep => (long)Buses * BusNetwork.BusUpkeep + (long)(RushBuses - Buses) * BusNetwork.RushUpkeep;
    internal int Wanted(bool rush) => rush ? RushBuses : Buses;
    public int RidersToday, RidersYesterday;
    /// <summary>The coach terminal whose coaches these are, by its building; -1 for a line of the city's own buses.</summary>
    public int Terminal = -1;
    /// <summary>The stops at the doors of that terminal, the main one first: whoever is at one of them is at all of them.</summary>
    public int[] Doors = [];
    /// <summary>The doors its coaches leave the terminal by, and come back in by.</summary>
    internal Footing Out = new(-1), In = new(-1);
    /// <summary>Yesterday's fares less what its vehicles cost; null before it has seen a midnight.</summary>
    public long? BalanceYesterday;
    /// <summary>Fullest any bus of the line got (0..1), today so far and over yesterday.</summary>
    public float PeakLoadToday, PeakLoadYesterday;
    /// <summary>How full the buses are on average as they leave a stop (0..1).</summary>
    public float AvgLoadToday => LoadCountToday > 0 ? LoadSumToday / LoadCountToday : 0;
    public float AvgLoadYesterday;
    /// <summary>Whether anything has run today that could be counted.</summary>
    public bool RanToday => LoadCountToday > 0;
    internal float LoadSumToday;
    internal int LoadCountToday;
    /// <summary>When a bus last left each route position; the next one holds back to keep the line evenly spaced.</summary>
    internal double[] LastDeparture = [];

    /// <summary>Stop cells in driving order; a back-and-forth line repeats its inner stops on the way back. Stops on a closed road are passed by.</summary>
    public int[] Route = [];
    /// <summary>Measured physics seconds from Route[i] to Route[i+1] (moving average; 0 = not driven yet).</summary>
    public float[] SegSeconds = [];
    public bool[] SegBroken = [];

    public bool Broken => Array.IndexOf(SegBroken, true) >= 0;

    /// <summary>Whether too few of its stops can be reached for a bus to go anywhere; so is a coach line without a way out of the map.</summary>
    internal bool Idle { get; private set; }

    /// <param name="closed">Roads that no bus may call at, by cell.</param>
    internal void Rebuild(bool[]? closed = null)
    {
        Route = Way(closed, out var idle);
        Idle = idle;
        SegSeconds = new float[Route.Length];
        SegBroken = new bool[Route.Length];
        LastDeparture = new double[Route.Length];
        Array.Fill(LastDeparture, double.NegativeInfinity);
    }

    /// <summary>What <see cref="Route"/> is to be. With fewer than two stops left it is that of the whole line, which then stands idle.</summary>
    internal int[] Way(bool[]? closed, out bool idle)
    {
        var open = closed is null ? Stops : Stops.FindAll(c => !closed[c]);
        idle = open.Count < 2;
        if (idle) open = Stops;
        var way = new List<int>(open);
        if (!Loop)
            for (var i = open.Count - 2; i >= 1; i--) way.Add(open[i]);
        return [.. way];
    }
}

public sealed class BusStop
{
    public int Cell;
    internal readonly List<BusRider> Queue = [];
    public int Waiting => Queue.Count;
}

internal struct BusRider
{
    public int Token;
    public int DestStop;
    public Doorsteps Dest;
    /// <summary>Physics time the whole trip began (waiting and riding count toward the commute).</summary>
    public double Start;
    public double WaitingSince;
    public int Line, BoardPos, AlightPos;
    /// <summary>Where and when the walk to the stop began.</summary>
    public WalkEnd FootFrom;
    public double FootLeft;
    /// <summary>Set while this bus ride only leads to the metro: what comes after <see cref="DestStop"/>.</summary>
    public RidePlan? Onward;
}

public sealed class BusNetwork
{
    private ITravelTimes _drives;
    private readonly Func<IReadOnlyList<int>> _gates;
    private readonly HashSet<int> _outside = [];

    /// <param name="drives">How long a bus takes between two stops that it has not driven yet.</param>
    /// <param name="gates">The road cells that lead out of the map.</param>
    private readonly Walk _onFoot;
    internal BusNetwork(ITravelTimes drives, Func<IReadOnlyList<int>> gates, Walk onFoot) => (_drives, _gates, _onFoot) = (drives, gates, onFoot);

    internal IReadOnlyList<int> Gates => _gates();

    /// <summary>Whether this stop is where coaches leave the map: people from outside get on there, and nobody in the city can walk to it.</summary>
    public bool IsOutside(int cell) => _outside.Contains(cell);

    /// <summary>Has coaches call at a way out of the map.</summary>
    internal void OpenGate(int cell)
    {
        if (_outside.Add(cell)) Stops[cell] = new BusStop { Cell = cell };
    }

    internal bool CloseGate(int cell, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out BusStop stop)
    {
        stop = null;
        return _outside.Remove(cell) && Stops.Remove(cell, out stop);
    }

    public const int StopCost = 300;
    public const int LaneCostPerCell = 20;
    public const int BusUpkeep = 80;
    /// <summary>For a bus that runs in the rush hours only: less a day, but more an hour.</summary>
    public const int RushUpkeep = 40;
    public const int Capacity = 40;
    public const int Fare = 2;
    public const int MinBuses = 1, MaxBuses = 20, DefaultBuses = 3;
    public const int MaxLines = 12;
    /// <summary>The colour of all coaches, one more than the lines of the city can have.</summary>
    public const int CoachColor = MaxLines;
    public const int WalkRadiusCells = 5;
    /// <summary>15 game minutes, in physics seconds.</summary>
    public const float MaxWaitSeconds = 15 * 60 / (float)SimClock.CalendarPerPhysics;
    public const float DwellSeconds = 5f;
    /// <summary>Physics seconds from when a bus leaves the map to when it turns back; the way up to the gate comes on top.</summary>
    public const float AwaySeconds = Shared.ApproachSeconds;
    public const float BoardSeconds = 0.25f;
    public const float RetrySeconds = 30f;
    /// <summary>Longest a bus waits at a stop to restore its spacing from the bus ahead.</summary>
    public const float MaxHoldSeconds = 45f;
    /// <summary>Seconds counted for a leg that no road leads along.</summary>
    private const float NoRoadSeconds = 600f;

    public readonly Dictionary<int, BusStop> Stops = [];
    /// <summary>The lines the player draws.</summary>
    public readonly List<BusLine> Lines = [];
    /// <summary>The coaches of each terminal, there and back between its door and a way out of the map. One that cannot run has no more than the door.</summary>
    public readonly List<BusLine> Coaches = [];
    internal IEnumerable<BusLine> All => Coaches.Count == 0 ? Lines : Lines.Concat(Coaches);
    public int Version { get; private set; }
    /// <summary>Bumps only when lines or stops change, not with traffic or the daily figures.</summary>
    public int StopsVersion { get; private set; }
    public int RidersToday { get; internal set; }
    public int RidersYesterday { get; internal set; }
    /// <summary>Buses of the city's lines, and the coaches; those that only run in the rush hours too.</summary>
    public int TotalBuses => All.Sum(l => l.RushBuses);
    /// <summary>Dollars a day for them all.</summary>
    public long Upkeep => All.Sum(l => l.Upkeep);

    /// <summary>Whether lines run their rush-hour buses at this minute of the day: 06:00 to 09:30 and 16:00 to 19:00, half an hour before people set out, so that the buses are spread out by then.</summary>
    public static bool IsRush(int minute) => minute is >= 6 * 60 and < 9 * 60 + 30 or >= 16 * 60 and < 19 * 60;

    /// <summary>Whether it is rush hour now.</summary>
    public bool Rush { get; internal set; }

    internal int Epoch;
    private readonly Dictionary<int, int> _stopIndex = [];
    private int[] _stopCells = [];
    /// <summary>The quickest ways to each stop by the buses that run all day, and by those of the rush hours.</summary>
    private Dictionary<int, Tree> _trees = [], _rushTrees = [];
    /// <summary>Whether any line has more buses in the rush hours. While none has, there is but one kind of way.</summary>
    private bool _extra;
    private int _indexVersion = -1;
    /// <summary>The stops in walking reach of a building, by its doors, which are replaced and never changed.</summary>
    private readonly Dictionary<Doorway[], int[]> _near = [];
    private const int MostNear = 8192;

    private sealed class Tree
    {
        public float[] Dist = [];
        public (int line, int board, int alight)[] Next = [];
        public int Epoch;
    }

    internal void LinesChanged()
    {
        StopsVersion++;
        Touch();
    }

    internal void Touch()
    {
        Version++;
        Epoch++;
    }

    public BusLine? Line(int id) => Lines.Find(l => l.Id == id) ?? Coaches.Find(l => l.Id == id);

    public BusLine? CoachesOf(int terminal) => Coaches.Find(l => l.Terminal == terminal);

    /// <summary>Colour the next new line will get (for previews).</summary>
    public int FreeColorOrDefault() => Math.Max(0, FreeColor());

    internal int FreeColor()
    {
        for (var c = 0; c < MaxLines; c++)
            if (!Lines.Exists(l => l.Color == c)) return c;
        return -1;
    }

    private readonly Dictionary<int, int[]> _places = [];

    /// <summary>To be called when a terminal has got other doors: terminals that share a stop make one place.</summary>
    internal void Regroup()
    {
        _places.Clear();
        foreach (var line in Coaches)
        {
            if (line.Doors.Length < 2) continue;
            int[] all = [.. line.Doors.SelectMany(StationOf).Distinct()];
            foreach (var stop in all) _places[stop] = all;
        }
    }

    /// <summary>All the stops of the coach terminal this one is at; of any other stop just itself.</summary>
    public IReadOnlyList<int> StationOf(int stop) => _places.TryGetValue(stop, out var all) ? all : [stop];

    /// <summary>Whether somebody at one stop need not go anywhere to be at the other.</summary>
    internal bool SamePlace(int a, int b) => a == b || _places.TryGetValue(a, out var all) && Array.IndexOf(all, b) >= 0;

    /// <summary>The stops within a walk of any of these doors; for somebody outside, those where buses leave the map, which nobody else can walk to.</summary>
    internal void StopsNear(Doorsteps from, List<int> into)
    {
        into.Clear();
        if (from.Cell == RidePlan.OffMap)
        {
            into.AddRange(_outside);
            return;
        }
        Number();
        if (from.Building is { } doors && _near.TryGetValue(doors, out var known))
        {
            into.AddRange(known);
            return;
        }
        foreach (var stop in Stops.Keys)
            if (!IsOutside(stop) && Near(stop)) into.Add(stop);
        if (from.Building is not { } its) return;
        // doors that are gone are never asked about again
        if (_near.Count >= MostNear) _near.Clear();
        _near[its] = [.. into];

        bool Near(int stop)
        {
            for (var i = 0; i < from.Count; i++)
                if (from[i].Cell >= 0 && _onFoot.Within(from[i], stop, WalkRadiusCells)) return true;
            return false;
        }
    }

    /// <summary>Expected physics seconds to wait for a bus of this line.</summary>
    private float HalfHeadway(BusLine l, bool rush) =>
        l.Wanted(rush) <= 0 ? float.PositiveInfinity : CycleSeconds(l) / (2f * l.Wanted(rush));

    internal float CycleSeconds(BusLine l)
    {
        float s = 0;
        for (var i = 0; i < l.Route.Length; i++) s += StopAndLeg(l, i);
        return s;
    }

    /// <summary>Physics seconds from when a bus gets to Route[i] to when it gets to the stop after that.</summary>
    internal float StopAndLeg(BusLine l, int i) => Seg(l, i) + (IsOutside(l.Route[i]) ? AwaySeconds + Shared.ApproachSeconds : DwellSeconds);

    /// <summary>The drive alone.</summary>
    internal float Seg(BusLine l, int i)
    {
        if (l.SegSeconds[i] > 0) return l.SegSeconds[i];
        var est = _drives.TravelSeconds(l.Route[i], l.Route[(i + 1) % l.Route.Length]);
        return float.IsFinite(est) ? est : NoRoadSeconds;
    }

    /// <summary>
    /// Seconds from stop <paramref name="fromStop"/> to stop <paramref name="destStop"/> by bus (waits included), and the first leg.
    /// At a coach terminal that may set off from another of its stops.
    /// </summary>
    /// <param name="atRush">By the buses of the rush hours whatever the time is, not by those that run now.</param>
    internal float Plan(int fromStop, int destStop, out (int line, int board, int alight) leg, bool atRush = false)
    {
        leg = default;
        if (SamePlace(fromStop, destStop)) return float.PositiveInfinity;
        var t = TreeFor(destStop, atRush || Rush);
        if (t is null || !_stopIndex.TryGetValue(fromStop, out var s)) return float.PositiveInfinity;
        leg = t.Next[s];
        return t.Dist[s];
    }

    /// <summary>What <see cref="Plan"/> says from every stop to this one, for <see cref="Ride"/>; null when it is no stop.</summary>
    internal float[]? TimesTo(int destStop, bool atRush) => TreeFor(destStop, atRush || Rush)?.Dist;

    /// <summary>The number a stop goes by in <see cref="TimesTo"/>, as long as neither lines nor stops change; -1 for none.</summary>
    internal int NumberOf(int stop)
    {
        Number();
        return _stopIndex.TryGetValue(stop, out var i) ? i : -1;
    }

    /// <summary>It takes no time to the stops of the same place, where nobody rides.</summary>
    internal static float Ride(float[]? times, int number) => times is null || number < 0 || times[number] == 0 ? float.PositiveInfinity : times[number];

    /// <summary>How many buses <see cref="Plan"/> has somebody get on between two stops: each takes a fare.</summary>
    internal int Boardings(int fromStop, int destStop, bool atRush = false)
    {
        var n = 0;
        // no way calls at a stop twice
        for (var at = fromStop; !SamePlace(at, destStop) && n < _stopCells.Length; n++)
        {
            if (!float.IsFinite(Plan(at, destStop, out var leg, atRush)) || Line(leg.line) is not { } line) return n;
            at = line.Route[leg.alight];
        }
        return n;
    }

    /// <summary>Has everything asked meanwhile worked out by other driving times and forgotten afterwards.</summary>
    internal void Aside(ITravelTimes drives, Action look)
    {
        Number();
        var (usual, trees, rushTrees) = (_drives, _trees, _rushTrees);
        (_drives, _trees, _rushTrees) = (drives, [], []);
        try
        {
            look();
        }
        finally
        {
            (_drives, _trees, _rushTrees) = (usual, trees, rushTrees);
        }
    }

    private void Number()
    {
        if (_indexVersion == Version) return;
        _indexVersion = Version;
        _stopIndex.Clear();
        _stopCells = Stops.Keys.ToArray();
        for (var i = 0; i < _stopCells.Length; i++) _stopIndex[_stopCells[i]] = i;
        _trees.Clear();
        _rushTrees.Clear();
        _near.Clear();
        _extra = All.Any(l => l.RushBuses != l.Buses);
    }

    private Tree? TreeFor(int destStop, bool rush)
    {
        Number();
        rush &= _extra;
        var trees = rush ? _rushTrees : _trees;
        if (!_stopIndex.ContainsKey(destStop)) return null;
        if (!trees.TryGetValue(destStop, out var t)) trees[destStop] = t = new Tree { Epoch = int.MinValue };
        if (t.Epoch == Epoch) return t;

        var n = _stopCells.Length;
        t.Dist = new float[n];
        t.Next = new (int, int, int)[n];
        Array.Fill(t.Dist, float.PositiveInfinity);
        var pq = new PriorityQueue<int, float>();
        Reach(destStop, 0, default);
        while (pq.TryDequeue(out var x, out var d))
        {
            if (d > t.Dist[x]) continue;
            var xCell = _stopCells[x];
            // nobody rides out of the city to come back into it
            if (d > 0 && IsOutside(xCell)) continue;
            foreach (var l in All)
            {
                var len = l.Route.Length;
                if (l.Wanted(rush) <= 0 || len < 2) continue;
                var wait = HalfHeadway(l, rush);
                for (var q = 0; q < len; q++)
                {
                    if (l.Route[q] != xCell) continue;
                    float ride = 0;
                    for (var k = 1; k < len; k++)
                    {
                        var p = (q - k + len) % len;
                        if (l.SegBroken[p]) break;
                        ride += Seg(l, p) + (k > 1 ? DwellSeconds : 0);
                        var sCell = l.Route[p];
                        if (sCell == xCell) break;
                        Reach(sCell, d + wait + ride, (l.Id, p, q));
                        if (IsOutside(sCell)) break;
                    }
                }
            }
        }
        t.Epoch = Epoch;
        return t;

        void Reach(int stop, float seconds, (int, int, int) leg)
        {
            if (!_places.TryGetValue(stop, out var all)) To(_stopIndex[stop]);
            else
                foreach (var one in all)
                    if (_stopIndex.TryGetValue(one, out var i)) To(i);

            void To(int s)
            {
                if (seconds >= t.Dist[s]) return;
                (t.Dist[s], t.Next[s]) = (seconds, leg);
                pq.Enqueue(s, seconds);
            }
        }
    }
}
