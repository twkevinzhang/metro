using System.Diagnostics;
using System.IO.Compression;
using OpenCity.Sim;

/// <summary>
/// The player who builds too much of what brings cars: takes a city as it stands, adds so many blocks of one kind of industry at once, with homes for their staff,
/// and drives every car for some days to see what the city pays for it.
/// usage: overbuild small|roads|transit|FILE logistics|headquarters|manufacturing|electronics BLOCKS DAYS
///        [--homes=N] blocks of homes (default: enough for the new jobs, 24 at most)   [--ways=N] plain junctions with the highway (default 5 for small, as it is otherwise)
///        [--seats=4] [--lorries=3/6/9] [--signal=20|auto] the figures the city is tried under   [--save=FILE]
///        [--giveup=SECONDS] whoever has not moved at all for so long gives the trip up; left out, nobody ever does
///        [--loads=TIMES] factories pack so many times the loads   [--tolerate=SHARE] firms want out only when fewer of their staff than this get to work (0.5 as it is)
///        [--follow=SECONDS] drivers keep so much further behind one another, so fewer get through a green; left out, as the game has it
/// What is built at the start is paid for out of money handed over for it, so the treasury is what the city had; after that the city pays its own way.
/// One line an hour would be too many: a line a day gives, hour by hour from six in the morning, the share of street stretches slowed to under half of what they allow.
/// </summary>
internal static class Overbuild
{
    private const int X0 = 28, Y0 = 50, Lattice = 5;

    public static int Run(string[] args)
    {
        string? Option(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        var plain = args.Where(a => !a.StartsWith("--")).ToArray();
        if (plain.Length < 4)
        {
            Console.Error.WriteLine("usage: overbuild small|roads|transit|FILE KIND BLOCKS DAYS [--homes=N] [--ways=N] [--seats=4] [--lorries=3/6/9] [--signal=20|auto] [--giveup=SECONDS] [--follow=SECONDS] [--loads=TIMES] [--tolerate=SHARE] [--save=FILE]");
            return 2;
        }
        var w = plain[0] switch { "small" => DemoSave.Load(DemoSize.Small), "roads" => DemoSave.Load(DemoSize.Roads), "transit" => DemoSave.Load(DemoSize.Transit), var file => Load(file) };
        var kind = Enum.Parse<IndustryKind>(plain[1], true);
        int blocks = int.Parse(plain[2]), days = int.Parse(plain[3]);
        w.Tuning.CarSeats = int.Parse(Option("seats") ?? "4");
        w.Tuning.LogisticsLorries = (Option("lorries") ?? "3/6/9").Split('/').Select(int.Parse).ToArray();
        if ((Option("signal") ?? "20") is var signal && signal != "auto") (w.Traffic.FixedSignals, w.Traffic.SignalCycle) = (true, double.Parse(signal));
        w.Traffic.GivesUpAfter = float.Parse(Option("giveup") ?? "180");
        w.Traffic.FollowSeconds = float.Parse(Option("follow") ?? "0");
        w.Tuning.FactoryLoads = float.Parse(Option("loads") ?? "1");
        if (Option("tolerate") is { } tolerate) w.Tuning.ExitAttendance = float.Parse(tolerate);
        var perBlock = 12 * IndustrySpecs.Capacity(kind, 3);
        var homes = int.Parse(Option("homes") ?? Math.Min(24, (int)Math.Ceiling(blocks * perBlock / (11 * 160 * Shared.WorkerShare * 0.9))).ToString());
        var run = new Overbuilder(w);
        Console.WriteLine($"start: day {w.Clock.Day} {w.Clock.HourOfDay:00.0}, {w.Population} people, {w.Jobs} jobs, ${w.Budget.Money}; {w.Tuning.CarSeats} to a car, lorries {string.Join('/', w.Tuning.LogisticsLorries)}, lights {signal}, give up after {w.Traffic.GivesUpAfter} s, follow {w.Traffic.FollowSeconds} s behind, factory loads x{w.Tuning.FactoryLoads}, firms want out under {w.Tuning.ExitAttendance:P0} at work");
        run.Ways(int.Parse(Option("ways") ?? (plain[0] == "small" ? "5" : "0")));
        run.Build(kind, blocks, homes);
        Console.WriteLine($"built: {run.Built} of {blocks} blocks of {kind} ({perBlock} jobs each when grown), {run.Homes} of {homes} blocks of homes, handed ${run.Handed} for it");
        run.Drive(days);
        if (Option("save") is { } save)
        {
            using var f = File.Create(save);
            using var packed = new GZipStream(f, CompressionLevel.SmallestSize);
            SaveGame.Save(w, packed);
        }
        return 0;
    }

    private static SimWorld Load(string file)
    {
        using var f = File.OpenRead(file);
        using var unpacked = new GZipStream(f, CompressionMode.Decompress);
        return SaveGame.Load(unpacked);
    }

    private sealed class Overbuilder(SimWorld w)
    {
        public int Built, Homes;
        public long Handed;
        private bool _handing = true;
        private int _ahead;
        private readonly Player _report = new(w);
        private readonly HashSet<BuildingKind> _noRoom = [];

        private int Lanes(int x, int y) => Grid.InBounds(new(x, y)) ? w.Roads.Lanes[Grid.Index(x, y)] : 0;

        /// <summary>Pays for something; at the start with money handed over for it.</summary>
        private bool Pay(long cost, Func<bool> act)
        {
            if (_handing) { w.Budget.Money += cost; Handed += cost; }
            else if (w.Budget.Money < cost + 500) return false;
            if (act()) return true;
            if (_handing) { w.Budget.Money -= cost; Handed -= cost; }
            return false;
        }

        private bool Road(int x0, int y0, int x1, int y1, byte lanes)
        {
            Int2 a = new(x0, y0), b = new(x1, y1);
            return Pay(w.QuoteRoad(a, b, lanes), () => w.PlaceRoad(a, b, lanes));
        }

        private bool Put(int x, int y, BuildingKind k) => w.CanPlace(new(x, y), k) && Pay(Specs.UtilityCost(k), () => w.PlaceUtility(new(x, y), k));

        /// <summary>Plain junctions with the highway, up to so many: streets from it to the first street of the town.</summary>
        public void Ways(int wanted)
        {
            bool Joined(int y) => Lanes(12, y) > 0 && Lanes(27, y) > 0;
            var have = Enumerable.Range(0, Grid.Size).Count(Joined);
            foreach (var y in new[] { 75, 85, 70, 90, 65, 95, 60, 100, 55, 105 })
            {
                if (have >= wanted) break;
                if (Joined(y) || Lanes(28, y) == 0) continue;
                var why = w.WhyNoRoad(new(11, y), new(28, y), 4);
                if (why == Obstacle.None && Road(11, y, 28, y, 4)) have++;
                else Console.WriteLine($"  no way to the highway at {y}: {why}");
            }
            Console.WriteLine($"ways to the highway: {have}");
        }

        private bool Open(int x, int y) => Grid.InBounds(new(x, y)) && Grid.Index(x, y) is var i && !w.Water[i] && w.BuildingAt[i] < 0 && w.WhyNoRoad(new(x, y), new(x, y), 2) == Obstacle.None;

        /// <summary>A block of the lattice nothing stands on, streets around it there or free to lay.</summary>
        private bool Free(int bi, int bj)
        {
            int x = X0 + bi * Lattice, y = Y0 + bj * Lattice;
            for (var dx = 0; dx <= Lattice; dx++)
                for (var dy = 0; dy <= Lattice; dy++)
                {
                    var ring = dx is 0 or Lattice || dy is 0 or Lattice;
                    if (ring && Lanes(x + dx, y + dy) > 0) continue;
                    if (!Open(x + dx, y + dy)) return false;
                    if (ring) continue;
                    var i = Grid.Index(x + dx, y + dy);
                    if (Lanes(x + dx, y + dy) > 0 || w.Zones[i] != ZoneType.None || w.Industry[i] != IndustryKind.None) return false;
                }
            return true;
        }

        private bool Near(int bi, int bj)
        {
            int x = X0 + bi * Lattice, y = Y0 + bj * Lattice;
            return Lanes(x, y) > 0 || Lanes(x + Lattice, y) > 0 || Lanes(x, y + Lattice) > 0 || Lanes(x + Lattice, y + Lattice) > 0;
        }

        private bool Streets(int bi, int bj)
        {
            int x = X0 + bi * Lattice, y = Y0 + bj * Lattice;
            byte L(int k) => k % 2 == 0 ? (byte)4 : (byte)2;
            for (var d = 0; d <= Lattice; d++)
                foreach (var (cx, cy, lanes) in new[] { (x + d, y, L(bj)), (x + d, y + Lattice, L(bj + 1)), (x, y + d, L(bi)), (x + Lattice, y + d, L(bi + 1)) })
                    if (Lanes(cx, cy) == 0 && !Road(cx, cy, cx, cy, lanes)) return false;
            return true;
        }

        /// <summary>The blocks of industry first, next to the town; then the homes, with police, fire brigade, doctor and school for every five of them.</summary>
        public void Build(IndustryKind kind, int blocks, int homes)
        {
            var zoned = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }).Select(b => b!.Cell).ToList();
            double cx = zoned.Average(c => c.X), cy = zoned.Average(c => c.Y);
            (int I, int J)? Next()
            {
                (int, int)? best = null;
                var least = double.MaxValue;
                for (var bi = 0; X0 + (bi + 1) * Lattice < Grid.Size; bi++)
                    for (var bj = 0; Y0 + (bj + 1) * Lattice < Grid.Size; bj++)
                    {
                        double dx = X0 + bi * Lattice + 2.5 - cx, dy = Y0 + bj * Lattice + 2.5 - cy, far = dx * dx + dy * dy;
                        if (far < least && Near(bi, bj) && Free(bi, bj)) (best, least) = ((bi, bj), far);
                    }
                return best;
            }
            _ahead = (blocks + homes) * 90;
            var plan = Enumerable.Repeat('I', blocks).Concat(Enumerable.Range(0, homes + homes / 5).Select(n => n % 6 == 5 ? 'S' : 'R'));
            foreach (var what in plan)
            {
                if (Next() is not var (bi, bj)) { Console.WriteLine("  no room for another block"); break; }
                if (!Streets(bi, bj)) { Console.WriteLine($"  no streets for block {bi},{bj}"); break; }
                int x = X0 + bi * Lattice + 1, y = Y0 + bj * Lattice + 1;
                Int2 a = new(x, y), b = new(x + 3, y + 3);
                switch (what)
                {
                    case 'I':
                        if (Pay(w.QuoteIndustry(a, b, kind), () => w.PaintIndustry(a, b, kind))) Built++;
                        else Console.WriteLine($"  no {kind} at {bi},{bj}");
                        if (w.KindBlock(kind) is var block and not IndustryBlock.None && Built == 1) Console.WriteLine($"  {kind} will not come: {block}");
                        break;
                    case 'R':
                        w.PaintZone(a, b, ZoneType.Residential, false);
                        w.PaintZone(b, b, ZoneType.Commercial, true);
                        Put(x + 1, y + 1, BuildingKind.LargePark);
                        Homes++;
                        break;
                    default:
                        if (!(Put(x, y, BuildingKind.FireStation) & Put(x + 2, y, BuildingKind.Clinic) & Put(x, y + 2, BuildingKind.PoliceStation) & Put(x + 2, y + 2, BuildingKind.ElementarySchool)))
                            Console.WriteLine($"  services at {bi},{bj} are not complete");
                        break;
                }
                Console.WriteLine($"  block {bi},{bj} {(what == 'I' ? kind.ToString() : what == 'R' ? "homes" : "services")}");
            }
            Supplies();
        }

        /// <summary>Power, water, sewers and dumps ahead of what is needed, along the plant streets.</summary>
        private void Supplies()
        {
            var margin = Math.Max(40, w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned }) / 5) + _ahead;
            for (var n = 0; n < 40 && w.PowerSpare < margin; n++) if (!Supply(BuildingKind.PowerPlant)) break;
            for (var n = 0; n < 40 && w.WaterSpare < margin; n++) if (!Supply(BuildingKind.WaterPump)) break;
            for (var n = 0; n < 40 && w.SewerSpare < margin; n++) if (!Supply(BuildingKind.SewagePlant)) break;
            var dumps = w.Buildings.Count(b => b is { Kind: BuildingKind.GarbageDump });
            if (dumps == 0 || (w.Population + w.Jobs) / 9_000 >= dumps) Supply(BuildingKind.GarbageDump);
        }

        private bool Supply(BuildingKind k)
        {
            foreach (var x in new[] { 20, 25 })
                for (var y = 56; y <= 122; y += 2)
                {
                    if (Lanes(x, y) == 0) continue;
                    if (Put(x + 1, y, k) || Put(x - 2, y, k)) return true;
                }
            if (_noRoom.Add(k)) Console.WriteLine($"  [{w.Clock.Day} {w.Clock.HourOfDay:00.0}] no room or no money for {k}");
            return false;
        }

        private (int Slow, int All) Streets()
        {
            int slow = 0, all = 0;
            for (var cell = 0; cell < Grid.CellCount; cell++)
                for (var d = 0; d < 4; d++)
                {
                    if (w.Roads.Highway[cell] || RoadNetwork.LinkId(cell, d) is var link && !w.Roads.LinkExists(link)) continue;
                    all++;
                    if (w.Traffic.Congestion(link) >= 0.5f) slow++;
                }
            return (slow, all);
        }

        public void Drive(int days)
        {
            var clock = Stopwatch.StartNew();
            var cars = new List<VehicleView>();
            var hours = new List<int>();
            int peak = w.Population, standing = 0, busiest = 0, lorries = 0;
            var gaveUp = w.Traffic.GaveUp.ToArray();
            const int Hour = SimClock.TicksPerDay / 24;
            for (var end = w.Clock.Tick + days * (long)SimClock.TicksPerDay; w.Clock.Tick < end;)
            {
                if (w.Clock.Tick % (Hour / 2) == 0)
                {
                    Supplies();
                    // a day after the building, the city pays its own way
                    if (w.Clock.Tick % SimClock.TicksPerDay == 0 && hours.Count > 0) (_handing, _ahead) = (false, 0);
                }
                if (w.Clock.Tick % Hour == 0)
                {
                    if (hours.Count == 24)
                    {
                        Console.WriteLine($"slow% d{w.Clock.Day - 1} from 06: {string.Join(' ', hours.Select(h => $"{h,2}"))} | most cars {busiest}, most standing {standing}, most lorries {lorries} | {clock.Elapsed.TotalSeconds:F0} s");
                        hours.Clear();
                        (standing, busiest, lorries) = (0, 0, 0);
                    }
                    var (slow, all) = Streets();
                    hours.Add(slow * 100 / Math.Max(1, all));
                    cars.Clear();
                    w.SnapshotVehicles(cars);
                    busiest = Math.Max(busiest, cars.Count);
                    standing = Math.Max(standing, cars.Count(c => c.Speed < 0.5f));
                    lorries = Math.Max(lorries, cars.Count(c => c.Kind == VehicleKinds.Truck));
                }
                w.Step();
                if (w.Clock.Tick % SimClock.TicksPerDay == 45_000)
                {
                    Console.WriteLine(_report.Report());
                    Console.WriteLine(Costs());
                    Console.WriteLine(Freight());
                    var now = w.Traffic.GaveUp.ToArray();
                    int Since(params byte[] kinds) => kinds.Sum(k => now[k] - gaveUp[k]);
                    Console.WriteLine($"   gave up since yesterday 21:00: cars {Since(VehicleKinds.Car, VehicleKinds.Commuter, VehicleKinds.Visitor)}, lorries {Since(VehicleKinds.Truck)}, buses {Since(VehicleKinds.Bus)}, others {Since(VehicleKinds.Garbage, VehicleKinds.Police, VehicleKinds.FireEngine, VehicleKinds.Ambulance)}");
                    gaveUp = now;
                    peak = Math.Max(peak, w.Population);
                    Console.Out.Flush();
                }
            }
            Console.WriteLine($"slow% d{w.Clock.Day - 1} from 06: {string.Join(' ', hours.Select(h => $"{h,2}"))} | most cars {busiest}, most standing {standing}, most lorries {lorries}");
            Console.WriteLine($"end: day {w.Clock.Day}, {w.Population} people, highest {peak} ({(peak - w.Population) * 100 / Math.Max(1, peak)}% fewer), ${w.Budget.Money}{(w.Budget.Bankrupt ? " BANKRUPT" : "")}, {clock.Elapsed.TotalSeconds:F0} s");
        }

        /// <summary>Lorry trips ended since the day's figures were closed, and whether the parks keep up with what the factories bring.</summary>
        private string Freight()
        {
            var firms = w.Buildings.Where(b => b is { Abandoned: false } && IndustrySpecs.RunsLorries(b.Industry)).Select(b => b!).ToList();
            var parks = firms.Where(b => b.Industry == IndustryKind.Logistics).ToList();
            var factories = firms.Where(b => b.Industry != IndustryKind.Logistics).ToList();
            return $"   lorry trips today: factories {factories.Sum(b => b.FreightTripsToday)} from {factories.Count}, parks {parks.Sum(b => b.FreightTripsToday)} out of town and {parks.Sum(b => b.DeliveriesToday)} to malls from {parks.Count}"
                 + $" | loads in the parks' yards {parks.Sum(b => b.LoadsWaiting)} of room for {parks.Sum(b => b.Level * FirmSpecs.LoadsPerLevel)} | factories with a load nobody takes {factories.Count(b => b.FirmState.Stranded)}";
        }

        /// <summary>What the traffic costs the city today: who came late or not at all, lorries that took too long, shops without stock, firms that want out.</summary>
        private string Costs()
        {
            var work = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone != ZoneType.Residential && b.DueToday > 0).Select(b => b!).ToList();
            int due = work.Sum(b => b.DueToday), late = work.Where(b => b.CommuteCountToday > 0 && b.CommuteSumToday / b.CommuteCountToday > 30).Sum(b => b.DueToday);
            var firms = w.Buildings.Where(b => b is { Abandoned: false } && b.Industry != IndustryKind.None).Select(b => b!).ToList();
            var lorries = firms.Where(b => IndustrySpecs.RunsLorries(b.Industry) && b.FreightRatio > 0).ToList();
            var malls = w.Buildings.Where(b => b is { IsMall: true, Abandoned: false }).Select(b => b!).ToList();
            var zoned = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }).Select(b => b!).ToList();
            return $"   costs: at workplaces over 30 min on average {(due > 0 ? late * 100 / due : 0)}% of {due} due | lorries: firms at twice the empty-street time or worse {lorries.Count(b => b.FreightRatio >= 2)}/{lorries.Count}, by kind {string.Join(' ', IndustrySpecs.All.Select(k => $"{k.ToString()[0]}{w.FreightRatio(k):F1}"))}"
                 + $" | malls without stock {malls.Count(b => b.Stock <= 0)}/{malls.Count}, went away empty-handed yesterday {malls.Sum(b => b.EmptyYesterday)}"
                 + $" | want out {string.Join(' ', zoned.Where(b => b.Exit != ExitReason.None).GroupBy(b => b.Exit).Select(g => $"{g.Key}:{g.Count()}"))} | derelict homes {zoned.Count(b => b.Abandoned && b.Zone == ZoneType.Residential)} works {zoned.Count(b => b.Abandoned && b.Zone != ZoneType.Residential)}";
        }
    }
}
