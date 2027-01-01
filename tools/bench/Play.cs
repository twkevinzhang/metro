using System.IO.Compression;
using OpenCity.Sim;

/// <summary>Plays the cities of the start screen from an empty map and packs them: `play small sim/Demo/small.city.gz`, `play cars sim/Demo/roads.city.gz 45`, `play transit sim/Demo/transit.city.gz 45`; `play large` is the city with roads and metro both, which the start screen no longer has. They play at the fastest speed, so journeys are estimated; with `--real` every car drives. `play cars FILE` plays the large city on roads: an elevated ring off the highway, car parks, coaches and the buses that meet them, for thirty days and until the ring is open; `play transit FILE` the same city with buses and trains instead of more ways to the highway.</summary>
internal static class Play
{
    public static int Run(string[] args)
    {
        const int seed = 42;
        Player.Real = args.Contains("--real");
        // --peek=36.18,36.21: the map of standing cars at those days and hours of the play
        if (args.FirstOrDefault(a => a.StartsWith("--peek=")) is { } peek)
            foreach (var at in peek["--peek=".Length..].Split(','))
            {
                var dh = at.Split('.');
                Player.Peeks.Add(int.Parse(dh[0]) * (long)SimClock.TicksPerDay + (int.Parse(dh[1]) + 18) % 24 * (long)SimClock.TicksPerDay / 24);
            }
        // --keep=NAME: a save of every morning of the last weeks, as NAME36.gz
        _keep = args.FirstOrDefault(a => a.StartsWith("--keep="))?["--keep=".Length..];
        args = args.Where(a => !a.StartsWith("--")).ToArray();
        if (args[0] == "where") return Where(args[1], args.Length > 2 ? double.Parse(args[2]) : 0);
        if (args[0] == "after") return After(args[1], args.Length > 2 ? int.Parse(args[2]) : 2);
        var w = args[0] switch
        {
            "small" => SmallTown.Play(seed, args.Length > 2 ? int.Parse(args[2]) : SmallTown.Friday, args.Length > 3 ? int.Parse(args[3]) : SmallTown.Works.Length),
            "cars" => LargeCity.PlayOnRoads(seed, args.Length > 2 ? int.Parse(args[2]) : 30),
            "transit" => LargeCity.PlayOnTransit(seed, args.Length > 2 ? int.Parse(args[2]) : 30),
            _ => LargeCity.Play(seed),
        };
        Pack(w, args[1]);
        return 0;
    }

    private static string? _keep;

    /// <summary>Keeps the city of this morning, when asked for.</summary>
    public static void Keep(Player p)
    {
        if (_keep is not null) Pack(p.W, $"{_keep}{p.Day}.gz");
    }

    private static void Pack(SimWorld w, string to)
    {
        using var file = File.Create(to);
        using var packed = new GZipStream(file, CompressionLevel.SmallestSize);
        SaveGame.Save(w, packed);
    }

    /// <summary>`play after FILE [DAYS]`: how a saved city gets on by itself, with nobody to build anything.</summary>
    private static int After(string file, int days)
    {
        using var f = File.OpenRead(file);
        using var unpacked = new GZipStream(f, CompressionMode.Decompress);
        var p = new Player(SaveGame.Load(unpacked)) { Hands = false };
        // a car is known by its seed: how many go along each stretch of elevated road between two streets
        var seen = new Dictionary<(int, int), HashSet<int>>();
        var cars = new List<VehicleView>();
        p.Watch = () =>
        {
            if (p.W.Clock.Tick % 5 != 0) return;
            cars.Clear();
            p.W.SnapshotVehicles(cars);
            foreach (var v in cars)
            {
                int x = (int)MathF.Floor(v.X / Grid.CellMeters), y = (int)MathF.Floor(v.Z / Grid.CellMeters);
                if (x < 28 || v.Y < 4) continue;
                if (!seen.TryGetValue((x / 5 * 5, y / 5 * 5), out var s)) seen[(x / 5 * 5, y / 5 * 5)] = s = [];
                s.Add(v.Seed);
            }
        };
        p.RunTo(p.Day + days);
        if (seen.Count > 0) Console.WriteLine($"cars a day on the elevated roads, by place: {string.Join("  ", seen.OrderBy(s => s.Key.Item2).ThenBy(s => s.Key.Item1).Select(s => $"{s.Key.Item1},{s.Key.Item2}:{s.Value.Count / days}"))}");
        var terminal = p.W.Buildings.FirstOrDefault(b => b is { Kind: BuildingKind.CoachTerminal })?.Id ?? -1;
        LargeCity.Tell(p, terminal);
        return 0;
    }

    /// <summary>`play where FILE [HOURS]`: where the cars of a saved city stand still, after so many hours more, on a map of one letter a cell.</summary>
    private static int Where(string file, double hours)
    {
        using var f = File.OpenRead(file);
        using var unpacked = new GZipStream(f, CompressionMode.Decompress);
        var w = SaveGame.Load(unpacked);
        for (var i = 0L; i < (long)(hours * SimClock.TicksPerDay / 24); i++) w.Step();
        Map(w);
        return 0;
    }

    /// <summary>Where the vehicles of a city stand still at this moment.</summary>
    public static void Map(SimWorld w)
    {
        var cars = new List<VehicleView>();
        w.SnapshotVehicles(cars);
        var still = new Dictionary<(int X, int Y), int>();
        foreach (var c in cars.Where(c => c.Speed < 0.5f))
        {
            var at = ((int)MathF.Floor(c.X / Grid.CellMeters), (int)MathF.Floor(c.Z / Grid.CellMeters));
            still[at] = still.GetValueOrDefault(at) + 1;
        }
        Console.WriteLine($"day {w.Clock.Day} {w.Clock.HourOfDay:00.0}, {w.Population} people: {cars.Count} vehicles, {still.Values.Sum()} standing; by kind {string.Join(' ', cars.GroupBy(c => c.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))}");
        if (still.Count == 0) return;
        int x0 = still.Keys.Min(k => k.X), x1 = still.Keys.Max(k => k.X), y0 = still.Keys.Min(k => k.Y), y1 = still.Keys.Max(k => k.Y);
        Console.WriteLine($"x {x0}..{x1}, y {y0}..{y1}; . road, 1-9 standing cars, # ten or more");
        for (var y = y0; y <= y1; y++)
        {
            var row = new char[x1 - x0 + 1];
            for (var x = x0; x <= x1; x++)
            {
                var n = still.GetValueOrDefault((x, y));
                row[x - x0] = n >= 10 ? '#' : n > 0 ? (char)('0' + n) : Grid.InBounds(new(x, y)) && w.Roads.Lanes[Grid.Index(x, y)] > 0 ? '.' : ' ';
            }
            Console.WriteLine($"{y,3} {new string(row)}");
        }
        foreach (var (at, n) in still.OrderByDescending(k => k.Value).Take(12)) Console.WriteLine($"  {at.X},{at.Y}: {n} standing, {w.Roads.Lanes[Grid.Index(at.X, at.Y)]} lanes");
        // two that stand nose to nose
        var stood = cars.Where(c => c.Speed < 0.5f).ToList();
        var pairs = 0;
        for (var i = 0; i < stood.Count; i++)
            for (var j = i + 1; j < stood.Count; j++)
            {
                var (a, b) = (stood[i], stood[j]);
                float dx = b.X - a.X, dz = b.Z - a.Z, d = MathF.Sqrt(dx * dx + dz * dz);
                if (d > 8 || MathF.Cos(a.Heading - b.Heading) > -0.9f) continue;
                // each has the other before it, and hardly to the side
                float ahead = dx * MathF.Cos(a.Heading) + dz * MathF.Sin(a.Heading), side = MathF.Abs(-dx * MathF.Sin(a.Heading) + dz * MathF.Cos(a.Heading));
                if (ahead < 2 || side > 1.6f) continue;
                pairs++;
                if (pairs <= 8) Console.WriteLine($"  nose to nose at {a.X / Grid.CellMeters:F1},{a.Z / Grid.CellMeters:F1}: {d:F1} m apart, {side:F1} m to the side, kinds {a.Kind}/{b.Kind}, {w.Roads.Lanes[Grid.Index((int)(a.X / Grid.CellMeters), (int)(a.Z / Grid.CellMeters))]} lanes");
            }
        Console.WriteLine($"  nose to nose: {pairs} pairs");
    }
}

/// <summary>Plays a city by the commands a player has, out of the money it earns. Never touches a figure of the game.</summary>
internal sealed class Player(SimWorld w)
{
    public readonly SimWorld W = Lit(w);
    /// <summary>The lights keep to a fixed round, as they do in the game unless the player switches that off.</summary>
    private static SimWorld Lit(SimWorld w) { w.Traffic.FixedSignals = true; return w; }
    /// <summary>Every car drives, as at the slowest speed; otherwise journeys are estimated.</summary>
    public static bool Real;
    public static readonly HashSet<long> Peeks = [];
    private readonly List<(string Name, Func<bool> When, Func<bool> Do)> _plan = new();
    private readonly List<(Int2 At, bool Used)> _sites = [];
    public long Reserve = 3_000;
    /// <summary>Supplies to have in hand for what is about to be built.</summary>
    public int Ahead;
    public int Day => W.Clock.Day;
    public void Say(string s) { Console.WriteLine($"  [{Day} {W.Clock.HourOfDay:00.0}] {s} (${W.Budget.Money})"); }
    public void Plan(string name, Func<bool> act, Func<bool>? when = null) => _plan.Add((name, when ?? (() => true), act));
    public int Left => _plan.Count;
    public string Next => _plan.Count > 0 ? _plan[0].Name : "-";

    /// <summary>True when done; false when there is no money yet. Anything else that is refused is a mistake in the plan.</summary>
    public bool Pay(long cost, Func<bool> act, string what)
    {
        if (W.Budget.Money < cost + Reserve) return false;
        W.Events.Clear();
        if (act()) return true;
        if (W.Events.Contains(SimEvent.NotEnoughMoney)) return false;
        throw new Exception($"refused: {what} on day {Day}");
    }
    public bool Road(int x0, int y0, int x1, int y1, byte lanes) { Int2 a = new(x0, y0), b = new(x1, y1); return Pay(W.QuoteRoad(a, b, lanes), () => W.PlaceRoad(a, b, lanes), $"road {a} {b} {W.WhyNoRoad(a, b, lanes)}"); }
    public bool Put(int x, int y, BuildingKind k) => W.BuildingOn(new(x, y)) is { } b && b.Kind == k || Pay(Specs.UtilityCost(k), () => W.PlaceUtility(new(x, y), k), $"{k} at {x},{y}");
    public bool Zone(int x0, int y0, int x1, int y1, ZoneType z, bool low = false) { W.PaintZone(new(x0, y0), new(x1, y1), z, low); return true; }
    public bool Works(int x0, int y0, int x1, int y1, IndustryKind k) { Int2 a = new(x0, y0), b = new(x1, y1); return Pay(W.QuoteIndustry(a, b, k), () => W.PaintIndustry(a, b, k), $"{k} land"); }
    public void Site(int x, int y) => _sites.Add((new(x, y), false));

    /// <summary>Lays a street or widens one, never narrows it: where two streets cross, the wider one decides.</summary>
    public bool Lay(int x0, int y0, int x1, int y1, byte lanes)
    {
        for (var x = x0; x <= x1; x++)
            for (var y = y0; y <= y1; y++)
                if (W.Roads.Lanes[Grid.Index(x, y)] < lanes && !Road(x, y, x, y, lanes)) return false;
        return true;
    }

    bool Supply(BuildingKind k)
    {
        for (var i = 0; i < _sites.Count; i++)
        {
            if (_sites[i].Used || !W.CanPlace(_sites[i].At, k)) continue;
            if (W.Budget.Money < Specs.UtilityCost(k) + 500) return false;
            if (!W.PlaceUtility(_sites[i].At, k)) return false;
            _sites[i] = (_sites[i].At, true);
            Say($"built {k}");
            return true;
        }
        // nowhere left to put one: nothing to save up for
        return true;
    }

    /// <summary>Nothing derelict comes down by itself: the player has it pulled down, and marks the land out again for what stood there.</summary>
    private void Clear()
    {
        foreach (var b in W.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: true }).Select(b => b!).ToList())
        {
            var (zone, kind, low, why) = (b.Zone, b.Industry, W.LowDensity[Grid.Index(b.Cell)], b.Exit);
            var cost = Specs.BulldozeCost + (kind != IndustryKind.None ? W.QuoteIndustry(b.Cell, b.Cell, kind) : 0);
            if (W.Budget.Money < cost + Reserve || !W.Bulldoze(b.Cell, b.Cell, new Scope(Zone: zone))) return;
            if (kind != IndustryKind.None) W.PaintIndustry(b.Cell, b.Cell, kind);
            else W.PaintZone(b.Cell, b.Cell, zone, low);
            Say($"pulled down a derelict {(kind != IndustryKind.None ? kind.ToString() : zone.ToString())} at {b.Cell.X},{b.Cell.Y}, given up for {why}");
        }
    }

    /// <summary>Looks on after every step.</summary>
    public Action? Watch;
    /// <summary>What comes right after the supplies; false while money is being put aside for it.</summary>
    public Func<bool>? First;
    /// <summary>What a city shows off besides, see <see cref="global::Extras"/>.</summary>
    public Action? Extras;
    /// <summary>Whether the player still does anything.</summary>
    public bool Hands = true;
    public int Dumps => W.Buildings.Count(b => b is { Kind: BuildingKind.GarbageDump });
    /// <summary>One look at supplies and plans; false while money is being put aside for one of them.</summary>
    public bool Act()
    {
        Clear();
        var margin = Math.Max(40, W.Buildings.Count(b => b is { Kind: BuildingKind.Zoned }) / 5) + Ahead;
        var ok = true;
        if (W.PowerSpare < margin) ok &= Supply(BuildingKind.PowerPlant);
        if (W.WaterSpare < margin) ok &= Supply(BuildingKind.WaterPump);
        if (W.SewerSpare < margin) ok &= Supply(BuildingKind.SewagePlant);
        if (Dumps == 0 || (W.Population + W.Jobs) / 9_000 >= Dumps) ok &= Supply(BuildingKind.GarbageDump);
        if (!ok) return false; // supplies come first
        if (First is { } first && !first()) return false;
        for (var i = 0; i < _plan.Count; i++)
        {
            var step = _plan[i];
            if (!step.When()) continue;
            if (!step.Do()) return false; // saving up for it
            _plan.RemoveAt(i--);
            Say(step.Name);
        }
        return true;
    }

    public string Report()
    {
        var b = W.Buildings.Where(x => x is { Kind: BuildingKind.Zoned }).Select(x => x!).ToList();
        var work = b.Where(x => x.Zone != ZoneType.Residential && x.DueToday > 0).ToList();
        int due = work.Sum(x => x.DueToday), here = work.Sum(x => x.ArrivalsToday);
        var n = work.Sum(x => x.CommuteCountToday);
        string Kind(IndustryKind k) => string.Join('/', Enumerable.Range(1, 3).Select(l => b.Count(x => x.Industry == k && x.Level == l && !x.Abandoned)));
        return $"d{Day} {"一二三四五六日"[W.Clock.Weekday]} {W.Clock.HourOfDay:00.0} pop {W.Population} jobs {W.Jobs} ext {W.ExternalWorkers} unemp {W.Unemployed} $ {W.Budget.Money} net {W.Budget.LastIncome - W.Budget.LastExpense} | came {(due > 0 ? here * 100 / due : 100)}% of {due} commute {(n > 0 ? work.Sum(x => x.CommuteSumToday) / n : 0):F0} by car/bus/train/foot {work.Sum(x => x.CameBy[0])}/{work.Sum(x => x.CameBy[1])}/{work.Sum(x => x.CameBy[2])}/{work.Sum(x => x.CameBy[3])} | cars {W.Traffic.Count} | homes {string.Join('/', Enumerable.Range(1, 3).Select(l => b.Count(x => x.Zone == ZoneType.Residential && x.Level == l)))} malls {string.Join('/', Enumerable.Range(1, 3).Select(l => b.Count(x => x.IsMall && x.Level == l)))} M {Kind(IndustryKind.Manufacturing)} L {Kind(IndustryKind.Logistics)} E {Kind(IndustryKind.Electronics)} HQ {Kind(IndustryKind.Headquarters)} derelict {b.Count(x => x.Abandoned)} edu {W.Education:F2} health {Homes(x => x.Health):F2} out {Homes(x => x.OutShareYesterday):F2} R {W.DemandR:F2} plan {Left}:{Next}";

        float Homes(Func<Building, float> of) { var h = b.Where(x => x.Zone == ZoneType.Residential && x.Occupants > 0).ToList(); return h.Count > 0 ? h.Sum(x => of(x) * x.Occupants) / h.Sum(x => x.Occupants) : 1; }
    }

    /// <summary>Runs to six in the morning of a day, looking in every half hour as a player would.</summary>
    /// <param name="look">What the player does besides seeing to supplies and plans, when there is money to spare.</param>
    public void RunTo(int day, Action? look = null)
    {
        while (W.Clock.Tick < day * (long)SimClock.TicksPerDay)
        {
            if (Hands && W.Clock.Tick % (SimClock.TicksPerDay / 48) == 0)
            {
                if (Act()) look?.Invoke();
                Extras?.Invoke();
            }
            if (!Real) W.BeginLeap();
            W.Step();
            Watch?.Invoke();
            if (Peeks.Contains(W.Clock.Tick)) Play.Map(W);
            if (W.Clock.Tick % SimClock.TicksPerDay == 45_000) Console.WriteLine(Report());
            if (W.Budget.Bankrupt) throw new InvalidOperationException("bankrupt");
        }
        W.EndLeap();
    }
}

/// <summary>The small town: a grid east of the entry, homes and works side by side, with police, fire brigade and doctors for all, a park within a walk of every home, and schools enough for the children but not for the firms that want graduates.</summary>
internal static class SmallTown
{
    private const int X0 = 28, Y0 = 60;
    private static void Block(Player p, int bi, int bj, char what, Func<bool>? when = null)
    {
        int x = X0 + bi * 5, y = Y0 + bj * 5;
        p.Plan($"block {bi},{bj} {what}", () =>
            p.Lay(x, y, x + 5, y, L(bj)) && p.Lay(x, y + 5, x + 5, y + 5, L(bj + 1)) && p.Lay(x, y, x, y + 5, L(bi)) && p.Lay(x + 5, y, x + 5, y + 5, L(bi + 1)) && (what switch
            {
                'R' => p.Zone(x + 1, y + 1, x + 4, y + 4, ZoneType.Residential) && p.Zone(x + 4, y + 4, x + 4, y + 4, ZoneType.Commercial, true),
                'C' => p.Zone(x + 1, y + 1, x + 4, y + 4, ZoneType.Commercial),
                'M' => p.Works(x + 1, y + 1, x + 4, y + 4, IndustryKind.Manufacturing),
                'L' => p.Works(x + 1, y + 1, x + 4, y + 4, IndustryKind.Logistics),
                // garages for the works around; without a space nobody comes from outside
                'G' => p.Put(x + 1, y + 1, BuildingKind.ParkingGarage) && p.Put(x + 3, y + 3, BuildingKind.ParkingGarage),
                // police, fire brigade and doctor for the blocks around; 'S' has a school as well
                _ => p.Put(x + 1, y + 1, BuildingKind.FireStation) && p.Put(x + 3, y + 1, BuildingKind.Clinic) && p.Put(x + 1, y + 3, BuildingKind.PoliceStation) && p.Put(x + 3, y + 3, what == 'S' ? BuildingKind.ElementarySchool : BuildingKind.Clinic),
            }), when);
        // no street reaches the middle of a block of homes: a park there is in walking distance of all of them, once the town can afford it
        if (what is 'R' or 'r') p.Plan($"park {bi},{bj}", () => p.W.BuildingOn(new(x + 2, y + 2)) is { Kind: BuildingKind.CarPark or BuildingKind.ParkingGarage } || !p.W.CanPlace(new(x + 2, y + 2), BuildingKind.LargePark) || p.Put(x + 2, y + 2, BuildingKind.LargePark), () => p.W.Budget.Money > 30_000 && p.W.Zones[Grid.Index(x + 1, y + 1)] == ZoneType.Residential);
    }
    private static byte L(int k) => k == 4 ? (byte)6 : k % 2 == 0 ? (byte)4 : (byte)2;

    /// <summary>The Friday on whose evening the new works go in, and where: the player takes over the morning after.</summary>
    public const int Friday = 39;
    public static readonly string[] Works = "5,3,M 5,4,M 5,2,M 5,5,M 6,3,M 6,4,M 6,2,G 6,5,G 5,1,M 5,6,M 6,1,M 6,6,M 7,3,M 7,4,M 7,2,M 7,5,M".Split(' ');

    /// <summary>Weeks of steady growth; then, on a Friday evening, a great deal of factory land with garages in between and no homes to go with it. Handed over on the morning after: that Saturday still runs, and on the Sunday the new works have grown and their staff come in from outside.</summary>
    public static SimWorld Play(int seed, int friday, int works)
    {
        var p = Start(seed);
        p.First = new CarParks(p, () => Enumerable.Range(0, Grid.CellCount).Where(c => p.W.Zones[c] != ZoneType.None).Select(Grid.FromIndex).Where(c => (c.X - X0) % 5 is >= 1 and <= 3 && (c.Y - Y0) % 5 is >= 1 and <= 3)).Park;
        foreach (var s in "0,3,R 0,4,M 1,3,R 1,4,R 2,3,C 2,4,M 0,2,R 0,5,L 1,2,S 2,2,R 1,5,R 3,3,R 3,4,R 2,5,S 3,5,C 0,1,R 1,1,R 2,1,R 3,2,S 3,1,R 4,4,M 4,3,T 4,2,R 4,5,R 4,1,M 0,6,M 1,6,R 2,6,R 3,6,R 4,6,M".Split(' ')) Add(s);
        p.Plan("supplies for the new works", () => { p.Ahead = works * 90; return true; }, () => p.Day >= friday - 1);
        p.Plan("fire station and police for the new works", () => p.Put(59, 81, BuildingKind.FireStation) && p.Put(61, 81, BuildingKind.PoliceStation), () => p.Day > friday || p.Day == friday && p.W.Clock.HourOfDay >= 21);
        foreach (var s in Works.Take(works)) Add(s, () => p.Day == friday && p.W.Clock.HourOfDay >= 20 || p.Day > friday);
        global::Extras.For(p)
            .Landmark(0, BuildingKind.WholesaleMarket, new(X0 + 20, Y0 + 17), Planned)
            .Landmark(1, BuildingKind.CentralPark, new(X0 + 20, Y0 + 17), Planned)
            .Roundabout(6_000, Planned)
            .QuietFrom(friday);
        p.RunTo(friday + 1);
        LargeCity.Tell(p);
        return p.W;

        static bool Planned(Int2 c) => c.X is >= X0 and <= X0 + 40 && c.Y is >= Y0 and <= Y0 + 35;

        void Add(string s, Func<bool>? when = null)
        {
            var a = s.Split(',');
            Block(p, int.Parse(a[0]), int.Parse(a[1]), a[2][0], when);
        }
    }

    private static Player Start(int seed)
    {
        var p = new Player(SimWorld.CreateNew(seed));
        // plants in their own street south of the way in, out of the way of the traffic
        if (!p.Road(14, 80, 28, 80, 4) || !p.Road(20, 80, 20, 92, 2)) throw new InvalidOperationException("street");
        for (var y = 82; y <= 90; y += 2) { p.Site(21, y); p.Site(18, y); }
        p.Plan("service street", () => p.Road(20, 92, 20, 116, 2), () => p.W.Population > 2500);
        for (var y = 92; y <= 114; y += 2) { p.Site(21, y); p.Site(18, y); }
        return p;
    }
}

/// <summary>The large city: homes ahead of jobs, schools and parks as it grows, and wide streets through it before anybody needs them.</summary>
internal sealed partial class LargeCity
{
    private const int X0 = 28, Y0 = 50;
    // R homes, C malls, M works, L logistics, E electronics, H headquarters, S schools and services, P parks, U university, A amusement park
    private static readonly string[] Map =
    [
        "RRSRRRSRR",
        "RCRRPRRCR",
        "RRMEEMRRR",
        "SRPRRRPRS",
        "RRHPRRHRR",
        "LMCRSRCRR",
        "LMCRURCRR",
        "RREEPRHRR",
        "SRPRRRPRS",
        "RRMMMMRRR",
        "RCRRARRCR",
        "RRSRRRSRR",
    ];
    private readonly string[] _map;
    private readonly Player p;
    private readonly Dictionary<char, List<(int I, int J)>> _todo = [];
    private readonly int _people;
    private int _civic;
    /// <summary>Jobs for each who will live and work here: above 1 the rest come in from outside.</summary>
    private double _jobsAhead = 1;
    /// <summary>The middles of blocks, where no street reaches: room for a park.</summary>
    private readonly List<(int X, int Y)> _yards = [];
    private SimWorld W => p.W;

    /// <param name="highway">Whether a second and a third street lead to the highway as the city grows.</param>
    /// <param name="ring">An elevated ring off the highway instead of those, with all else that belongs to a city of roads.</param>
    private LargeCity(int seed, int people, bool highway = true, bool ring = false)
    {
        _people = people;
        _map = ring ? RoadMap : Map;
        p = new Player(SimWorld.CreateNew(seed));
        Must(p.Road(14, 80, ring ? 73 : 53, 80, 4) && p.Road(20, 80, 20, 92, 2));
        for (var y = 82; y <= 90; y += 2) { p.Site(21, y); p.Site(18, y); }
        for (var j = 0; j < _map.Length; j++)
            for (var i = 0; i < _map[j].Length; i++)
            {
                if (!_todo.TryGetValue(_map[j][i], out var l)) _todo[_map[j][i]] = l = [];
                l.Add((i, j));
            }
        // from the main street outwards
        foreach (var l in _todo.Values) l.Sort((a, b) => Far(a).CompareTo(Far(b)));
        // plants stay together, in streets of their own between the highway and the town
        p.Plan("plant street S", () => p.Road(20, 92, 20, 98, 2) && p.Road(25, 80, 25, 98, 2), () => W.Population > 3_000);
        p.Plan("plant street N", () => p.Road(20, 80, 20, 62, 2) && p.Road(25, 80, 25, 62, 2), () => W.Population > 9_000);
        foreach (var x in new[] { 20, 25 })
        {
            for (var y = x == 20 ? 92 : 82; y <= 96; y += 2) { p.Site(x + 1, y); p.Site(x - 2, y); }
            for (var y = 62; y <= 76; y += 2) { p.Site(x + 1, y); p.Site(x - 2, y); }
        }
        // the wide streets through town before the rush needs them
        p.Plan("street south", () => p.Road(48, 80, 48, Y0 + 60, 4), () => W.Population > 6_000);
        p.Plan("trumpet at the entry", () => Trumpet(80), () => W.Population > 8_000);
        p.Plan("street north", () => p.Road(48, 80, 48, Y0, 4), () => W.Population > 12_000);
        p.Plan("street east", () => p.Road(28, 80, X0 + 45, 80, 6), () => W.Population > 18_000);
        if (ring) { PlanRing(); return; }
        if (!highway) return;
        p.Plan("second street to the highway", () => p.Road(11, 100, 28, 100, 4) && Trumpet(100), () => W.Population > 24_000);
        p.Plan("third street to the highway", () => p.Road(11, 60, 28, 60, 4) && Trumpet(60), () => W.Population > 30_000);
    }

    private bool Trumpet(int y) => p.Pay(W.QuoteInterchange(new(10, y), InterchangeKind.Trumpet), () => W.PlaceInterchange(new(10, y), InterchangeKind.Trumpet), $"trumpet {y} {W.WhyNoInterchange(new(10, y), InterchangeKind.Trumpet)}");
    private static void Must(bool ok) { if (!ok) throw new InvalidOperationException("start"); }
    private static int Far((int I, int J) b) => b.I * 2 + Math.Abs(2 * b.J - 11);
    private static byte Lanes(int k, bool row) => row && k == 6 ? (byte)6 : k % 2 == 0 ? (byte)4 : (byte)2;

    private bool Streets(int i, int j)
    {
        int x = X0 + i * 5, y = Y0 + j * 5;
        return p.Lay(x, y, x + 5, y, Lanes(j, true)) && p.Lay(x, y + 5, x + 5, y + 5, Lanes(j + 1, true)) && p.Lay(x, y, x, y + 5, Lanes(i, false)) && p.Lay(x + 5, y, x + 5, y + 5, Lanes(i + 1, false));
    }
    private bool Build(char what)
    {
        if (!_todo.TryGetValue(what, out var l) || l.Count == 0) return false;
        // next to what is there already
        (int i, int j) = l.Exists(b => Near(b.I, b.J)) ? l.Find(b => Near(b.I, b.J)) : (-1, -1);
        if (i < 0) return false;
        if (!Streets(i, j)) return false;
        int x = X0 + i * 5 + 1, y = Y0 + j * 5 + 1;
        var ok = what switch
        {
            'R' => p.Zone(x, y, x + 3, y + 3, ZoneType.Residential) && p.Zone(x + 3, y + 3, x + 3, y + 3, ZoneType.Commercial, true),
            'C' => p.Zone(x, y, x + 3, y + 3, ZoneType.Commercial),
            'M' => p.Works(x, y, x + 3, y + 3, IndustryKind.Manufacturing),
            'L' => p.Works(x, y, x + 3, y + 3, IndustryKind.Logistics),
            'E' => p.Works(x, y, x + 3, y + 3, IndustryKind.Electronics),
            'H' => p.Works(x, y, x + 3, y + 3, IndustryKind.Headquarters),
            'S' => p.Put(x, y, BuildingKind.ElementarySchool) && p.Put(x + 2, y, BuildingKind.Clinic) && p.Put(x, y + 2, BuildingKind.PoliceStation) && p.Put(x + 2, y + 2, BuildingKind.FireStation),
            'P' => p.Put(x, y, BuildingKind.LargePark) && p.Put(x + 2, y, BuildingKind.HighSchool) && p.Put(x, y + 2, BuildingKind.ElementarySchool) && p.Put(x + 2, y + 2, BuildingKind.LargePark),
            'U' => p.Put(x, y, BuildingKind.University) && p.Put(x + 3, y, BuildingKind.Playground) && p.Put(x, y + 3, BuildingKind.SmallPark) && p.Put(x + 3, y + 3, BuildingKind.SmallPark),
            _ => p.Put(x, y, BuildingKind.AmusementPark) && p.Put(x + 3, y, BuildingKind.SmallPark),
        };
        if (!ok) return false;
        l.Remove((i, j));
        if (what is 'R' or 'H' or 'C') _yards.Add((x + 1, y + 1));
        p.Say($"block {i},{j} {what}");
        return true;
    }
    private bool Near(int i, int j)
    {
        int x = X0 + i * 5, y = Y0 + j * 5;
        return new[] { (x, y), (x + 5, y), (x, y + 5), (x + 5, y + 5) }.Any(c => W.Roads.Lanes[Grid.Index(c.Item1, c.Item2)] > 0);
    }

    private int Empty(Func<int, bool> which) { var n = 0; for (var c = 0; c < Grid.CellCount; c++) if (W.Zones[c] != ZoneType.None && W.BuildingAt[c] < 0 && which(c) && W.LandBlockAt(c) == IndustryBlock.None) n++; return n; }
    private bool Reachable(char k) => _todo.TryGetValue(k, out var l) && l.Exists(b => Near(b.I, b.J));
    private int Built(char k) => _map.Sum(r => r.Count(c => c == k)) - (_todo.TryGetValue(k, out var l) ? l.Count : 0);

    /// <summary>One look at the city: what it lacks most is built next, if there is the money.</summary>
    void Look()
    {
        if (W.PowerSpare < 60 || W.WaterSpare < 60 || W.SewerSpare < 60) return;
        if (_yards.Count > 0 && W.Budget.Money > 40_000 && W.Budget.LastIncome - W.Budget.LastExpense > 20_000 && (!W.CanPlace(new(_yards[0].X, _yards[0].Y), BuildingKind.LargePark) || p.Put(_yards[0].X, _yards[0].Y, BuildingKind.LargePark))) _yards.RemoveAt(0);
        var pop = W.Population;
        // schools and services go with the people, and come before more of them
        int civic = Built('S') + Built('P') + Built('U') + Built('A');
        if (pop > 2_500 + civic * 2_800 && civic < 21)
        {
            // the university once there is a school or two; then schools and parks in turn
            foreach (var k in civic == 3 ? "UPSA" : _civic % 2 == 0 ? "SPA" : "PSA")
            {
                if (!Reachable(k)) continue;
                if (Build(k)) _civic++;
                return;
            }
        }
        // homes for everybody who will work here once every firm has grown up, and only then the firm
        var works = Empty(c => W.Zones[c] == ZoneType.Industrial);
        var next = Next().FirstOrDefault(Reachable);
        double workers = Built('R') * 11 * 160 * Shared.WorkerShare * 0.9, jobs = "MLEHC".Sum(k => Built(k) * Jobs(k));
        if (next != default && works < 8 && jobs + Jobs(next) <= workers * _jobsAhead) { Build(next); return; }
        // nobody new while there is no work for those who are here
        if (_jobsAhead > 1 && W.Unemployed > Math.Max(200, pop / 25)) return;
        if (Built('R') * 11 * 160 < _people && Empty(c => W.Zones[c] == ZoneType.Residential) < 90) Build('R');
    }
    /// <summary>In a block of twelve lots on a street, all grown up.</summary>
    private static int Jobs(char k) => 12 * (k switch { 'M' => 120, 'L' => 60, 'E' => 200, 'H' => 400, _ => 80 });
    private string Next()
    {
        if (Built('M') == 0) return "MLC";
        if (Built('C') < 1 + W.Population / 9_000) return "CMLEH";
        if (W.Hireable(IndustryKind.Headquarters) >= FirmSpecs.TalentNeeded(IndustryKind.Headquarters) && Built('H') < 3) return "HEMLC";
        if (W.Hireable(IndustryKind.Electronics) >= FirmSpecs.TalentNeeded(IndustryKind.Electronics) && Built('E') < 4) return "EMLC";
        if (Built('L') < 1) return "LMC";
        return "MLEH";
    }

    private static readonly Int2 Middle = new(X0 + 22, Y0 + 30);
    /// <summary>The ground the blocks of the plan take up.</summary>
    private static bool Planned(Int2 c) => c.X is >= X0 and <= X0 + 45 && c.Y is >= Y0 and <= Y0 + 60;

    private const int MetroAt = 28_000;

    /// <summary>What a city that has earned the last stage puts everything aside for.</summary>
    private void TakeTheMetro() => p.Plan("the metro, not a highway", () => p.Pay(SimWorld.LastStageCost, W.ChooseMetro, "metro"), () => W.MayChooseLast);

    /// <summary>Lays a metro to the doors of the headquarters before the streets fill up, plays on until every kind of industry has grown up, and hands over on a Wednesday.</summary>
    public static SimWorld Play(int seed)
    {
        var city = new LargeCity(seed, 50_000);
        Must(city.Build('R'));
        var p = city.p;
        // the streets of the middle fill up for good at some 35,000 people: the trains run before that
        while (!city.GrownUp() && p.W.Population < MetroAt && p.Day < 120) p.RunTo(p.Day + 1, city.Look);
        city.Metro("west to east", new(37, 64), new(37, 74), new(47, 79), new(57, 74));
        city.Metro("south", new(32, 99), new(37, 89), new(47, 84), new(57, 89), new(57, 74));
        city.Metro("north", new(47, 64), new(37, 74), new(37, 89));
        while ((p.Left > 0 || !city.GrownUp()) && p.Day < 140) p.RunTo(p.Day + 1, city.Look);
        // a few days for people to find the trains
        p.RunTo(p.Day + 3, city.Look);
        while (p.W.Clock.Weekday != 2) p.RunTo(p.Day + 1, city.Look);
        return city.W;
    }

    /// <summary>The same city on buses and trains: one street to the highway, buses along the main streets as soon as they are there, and once the city has earned the choice of the last stage everything saved up for the metro. Handed over no sooner than after so many days, and a few days after the last line opens, for people to find the trains.</summary>
    public static SimWorld PlayOnTransit(int seed, int days)
    {
        var city = new LargeCity(seed, 48_000, highway: false);
        city._jobsAhead = 1.25;
        // where a train stops nobody needs a space, and elsewhere there has to be a want of them for a while
        var parks = new CarParks(city.p, city.Lots, 6, b => b.AccessCell >= 0 && city.W.Metro.Lines.Count > 0 && city.W.Buildings.Any(s => s is { Kind: BuildingKind.MetroStation } && s.Cell.ManhattanTo(Grid.FromIndex(b.AccessCell)) <= WalkingDistance.MaxCells));
        city.p.First = () =>
        {
            if (city.W.Population > 8_000) city.Lights();
            return parks.Park();
        };
        Must(city.Build('R'));
        city.p.Plan("bus depot", city.Depot, () => city.W.Population > 3_000 && city.W.Budget.Money > 20_000);
        city.Bus("main street", 3_000, (30, 80), (36, 80), (41, 80), (46, 80), (51, 80));
        city.Bus("north to south", 6_000, (48, 62), (48, 67), (48, 72), (48, 77), (48, 83), (48, 88), (48, 93), (48, 98));
        city.Bus("headquarters", 9_000, (30, 70), (36, 70), (41, 70), (46, 70), (51, 70), (56, 70), (61, 70));
        city.Bus("south side", 9_000, (30, 90), (36, 90), (41, 90), (46, 90), (51, 90), (56, 90), (61, 90));
        city.TakeTheMetro();
        Extras.For(city.p)
            .Landmark(0, BuildingKind.NightMarket, Middle, Planned)
            .Landmark(1, BuildingKind.ConventionCenter, Middle, Planned)
            .Landmark(2, BuildingKind.Airport, Middle, Planned)
            .WalkingStreet(() => city.W.Metro.Lines.Count >= 3, new(X0, Y0), 80);
        bool Town() => city.W.MetroOpen;
        city.MetroWhen("west to east", Town, new(37, 64), new(37, 74), new(47, 79), new(57, 74));
        city.p.Plan("coaches at a station", city.CoachesAtStation, () => city.W.Metro.Lines.Count > 0);
        city.MetroWhen("south", Town, new(32, 99), new(37, 89), new(47, 84), new(57, 89), new(57, 74));
        city.MetroWhen("north", Town, new(47, 64), new(37, 74), new(37, 89));
        city.p.RunTo(days + 1, city.Look);
        while ((city.W.Metro.Lines.Count < 3 || city._terminal < 0) && city.p.Day < 90) city.p.RunTo(city.p.Day + 1, city.Look);
        city.HandOver();
        return city.W;
    }

    /// <summary>A bus line along a street, once the street is there and the town is that large.</summary>
    private void Bus(string name, int people, params (int X, int Y)[] stops)
    {
        var cells = stops.Select(s => new Int2(s.X, s.Y)).ToArray();
        p.Plan($"bus {name}", () =>
        {
            foreach (var c in cells)
                if (!W.Buses.Stops.ContainsKey(Grid.Index(c)) && !W.ToggleBusStop(c)) { p.Say($"no stop at {c}: {W.WhyNoBusStop(c)}"); return true; }
            if (!W.CreateBusLine(cells, false)) { p.Say($"no line {name}"); return true; }
            W.SetLineBuses(W.Buses.Lines[^1].Id, 6);
            return true;
        }, () => W.Population > people && W.Budget.Money > 10_000 && cells.All(W.Roads.IsRoad));
    }

    /// <summary>Whether it is a city by now: every kind of industry there, nearly all its firms at the third level.</summary>
    private bool GrownUp()
    {
        var firms = W.Buildings.Where(b => b is { Abandoned: false } && b.Industry != IndustryKind.None).ToList();
        return W.Population >= 40_000 && FirmSpecs.All.All(k => firms.Any(b => b!.Industry == k)) && firms.Count(b => b!.Level == LandSpecs.MaxLevel) >= firms.Count * 0.9;
    }

    private void Metro(string name, params Int2[] stops) => MetroWhen(name, null, stops);

    /// <param name="ready">When the city starts on the line, a piece at a time, saving up for each that can be built by then; null to build it at once, in order.</param>
    private void MetroWhen(string name, Func<bool>? ready, params Int2[] stops)
    {
        bool Station(Int2 s) => W.BuildingOn(s) is { Kind: BuildingKind.MetroStation };
        Func<bool>? Can(Func<bool> also) => ready == null ? null : () => ready() && also();
        foreach (var s in stops)
            p.Plan($"station {s.X},{s.Y}", () => Station(s) || p.Pay(W.MetroBill(MetroNetwork.StationCost), () => W.PlaceStation(s), $"station {s}"), Can(() => Station(s) || W.CanPlaceStation(s)));
        var line = -1;
        p.Plan($"line {name}", () =>
        {
            if (!p.Pay(W.MetroBill(W.QuoteMetroLine(stops, false)), () => W.CreateMetroLine(stops, false), $"line {name}")) return false;
            line = W.Metro.Lines[^1].Id;
            return true;
        }, Can(() => stops.All(Station)));
        for (var n = MetroNetwork.DefaultTrains + 2; n <= MetroNetwork.MaxTrains; n += 2)
        {
            var trains = n;
            p.Plan($"{name}: {trains} trains", () => p.Pay(W.MetroBill(2 * MetroNetwork.TrainCost), () => { W.SetMetroTrains(line, trains); return true; }, "trains"), Can(() => line >= 0 && W.Metro.Lines.First(l => l.Id == line).Trains == trains - 2));
        }
    }
}
