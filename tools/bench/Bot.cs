using System.Diagnostics;
using System.Text;
using OpenCity.Sim;

/// <summary>
/// Players who look at the city every morning and decide what to build next, from an empty map, out of the money the city earns. They are one
/// and the same player with other habits; each plays many cities, with journeys estimated, and one table says how they fared, with a verdict under it.
/// usage: bots [--games=10] [--days=60] [--styles=Aaron,Bob,Carol,Dave,Eve,Frank] [--seed=1] [--real=3] [--without=priority,coaches,deck,parking,walkways,streetparks,pause,moredecks,roundabouts,shuttle,junction,edgeroads,spend,haste,morelines,earlymetro,stationside,hold,landmarks,buslanes,measure,mixed] [--with=rushcoaches,oneway] [--dollar=1] [--fuel=0.2] [--bustle=500] [--log]
///   --real=N   the first city of each style drives every car for its last N days, to see the colours of the traffic map (0: none); whoever
///              has not moved for 180 seconds gives the trip up, as in an estimate, which the game itself does not have
///   --without  what nobody gets to build, to see which of it makes the difference; walkways, and the car parks beside them (streetparks), are Eve's and Frank's, morelines, earlymetro, stationside and all after it are Eve's, and all else but parking is Frank's alone
///   --with     what Frank does not do by himself, since it was measured to be no help: coaches for the rush hours only, and pairs of one-way streets
///   --dollar   game minutes a dollar is worth to somebody on the way; 0: they look at nothing but the time
///   --fuel     dollars a game minute at the wheel burns
///   --bustle   people a day who have to come near a building before it grows to the third level; 0: nobody
///   --log      what each player did, day by day
/// </summary>
internal static partial class Bots
{
    /// <summary>What sets one player apart from another.</summary>
    /// <param name="Supplies">Keeps power, water, sewers and dumps ahead of the city.</param>
    /// <param name="Services">Answers the calls for police, fire brigade, doctors and schools.</param>
    /// <param name="Balanced">Keeps homes up with the jobs before looking at what else is wanted.</param>
    /// <param name="WorksOnly">Looks at nothing but what industry wants.</param>
    /// <param name="Roads">Widens the way in, and adds others, when people do not get to work.</param>
    /// <param name="ReserveDays">Days of expenses left in the treasury.</param>
    /// <param name="Blocks">Stops for good after so many blocks.</param>
    /// <param name="Transit">Tries buses and then the metro before the roads. Nobody has said yet how well that has to go, so no verdict on him.</param>
    /// <param name="Highways">Brings workers and goods in by road, and builds before there is a want of it. No verdict either: he is there to be held against Eve.</param>
    /// <param name="Means">What he builds besides blocks, services and wider streets.</param>
    public sealed record Style(string Name, bool Supplies, bool Services, bool Balanced, bool WorksOnly, bool Roads, int ReserveDays, int Blocks = int.MaxValue, bool Transit = false, bool Highways = false, Means Means = Means.None);

    /// <summary>They go by name, so that nobody has to call a player by what he does: Aaron plans, Bob chases whatever is wanted most,
    /// Carol builds only what pays, Dave lays out a town and leaves it alone, Eve plans like Aaron but gets people out of their cars first,
    /// Frank plans like Aaron but lives off the highway.</summary>
    private static readonly Style[] Styles =
    [
        new("Aaron", true, true, true, false, true, 3, Means: Means.Parking),
        new("Bob", true, true, false, false, false, 1, Means: Means.Parking),
        new("Carol", true, false, false, true, false, 0),
        new("Dave", true, false, true, false, false, 0, Blocks: 6),
        new("Eve", true, true, true, false, true, 3, Transit: true, Means: Means.Parking | Means.Walkways | Means.StreetParks | Means.MoreLines | Means.EarlyMetro | Means.Stationside | Means.Hold | Means.Landmarks | Means.BusLanes | Means.Measure | Means.Mixed),
        new("Frank", true, true, true, false, true, 3, Highways: true, Means: Means.All),
    ];

    private static IEnumerable<Style> Judged => Styles.Where(s => !s.Transit && !s.Highways);

    private sealed record Outcome(string Style, int Seed, int Came, int Commute, int Population, int Peak, int Jobs, int Outsiders, long Money, long Net, int Bankrupt, int Derelict, int Blocks, int Happy, int Protests, Rides Rides, Haul Haul, Spots Spots, Strolls Strolls, Tracks Tracks, RoadWork Work, Causes Causes, Pace Pace, int[] Stages, string Colours, string Log, int Homes, int Towers);

    private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    public static int Run(string[] args)
    {
        string? Option(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
        int games = int.Parse(Option("games") ?? "10"), days = int.Parse(Option("days") ?? "60"), first = int.Parse(Option("seed") ?? "1"), real = int.Parse(Option("real") ?? "3");
        var styles = Option("styles") is { } names ? names.Split(',').Select(n => Styles.First(s => s.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).ToArray() : Styles;
        Means Named(string option) => (Option(option) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Aggregate(Means.None, (all, name) => all | Enum.Parse<Means>(name, true));
        Means without = Named("without"), with = Named("with");
        styles = [.. styles.Select(s => s with { Means = (s.Highways ? s.Means | with : s.Means) & ~without })];
        float dollar = float.Parse(Option("dollar") ?? TripPrices.MinutesPerDollar.ToString(Inv), Inv), fuel = float.Parse(Option("fuel") ?? TripPrices.FuelPerMinute.ToString(Inv), Inv);
        var bustle = int.Parse(Option("bustle") ?? LandSpecs.BustleNeeded.ToString(Inv));
        var clock = Stopwatch.StartNew();
        var plays = styles.SelectMany(s => Enumerable.Range(0, games).Select(g => (Style: s, Seed: first + g, Real: g == 0 ? real : 0))).ToArray();
        var outcomes = new Outcome[plays.Length];
        // a city is nobody's business but its own: which of them is played on which core changes nothing
        Parallel.For(0, plays.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, i =>
        {
            outcomes[i] = Play(plays[i].Style, plays[i].Seed, days, plays[i].Real, dollar, fuel, bustle);
            Console.Error.WriteLine($"[{clock.Elapsed.TotalSeconds:F0} s] {plays[i].Style.Name} {plays[i].Seed}: {outcomes[i].Population} people");
        });
        if (args.Contains("--log")) foreach (var o in outcomes) Console.WriteLine($"==== {o.Style} {o.Seed}\n{o.Log}");
        Console.WriteLine($"{games} cities a style, {days} days from an empty map, journeys estimated, the game's own figures; median, and the worst city in brackets");
        Console.WriteLine($"{"style",-10} {"at work % 7d",12} {"commute",12} {"people",16} {"jobs",16} {"outsiders",14} {"money",22} {"net a day",18} {"derelict",10} {"blocks",10} {"happy % 7d",12} {"protest days",14} bankrupt");
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).ToList();
            Console.WriteLine($"{s.Name,-10} {Both(x => x.Came),12} {Both(x => x.Commute, high: true),12} {Both(x => x.Population),16} {Both(x => x.Jobs),16} {Both(x => x.Outsiders, high: true),14} {Both(x => x.Money),22} {Both(x => x.Net),18} {Both(x => x.Derelict, high: true),10} {Both(x => x.Blocks),10} {Both(x => x.Happy),12} {Both(x => x.Protests, high: true),14} {o.Count(x => x.Bankrupt > 0)}/{o.Count}{(o.Any(x => x.Bankrupt > 0) ? $" on day {string.Join(',', o.Where(x => x.Bankrupt > 0).Select(x => x.Bankrupt).Order())}" : "")}");
            string Both(Func<Outcome, long> of, bool high = false) => $"{Median(o.Select(of))} ({(high ? o.Max(of) : o.Min(of))})";
        }
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).ToList();
            Console.WriteLine($"{s.Name,-10} homes {Median(o.Select(x => (long)x.Homes))}, of the third level {Median(o.Select(x => (long)x.Towers))}");
        }
        TellRides(styles, outcomes);
        TellHaul(styles, outcomes);
        TellSpots(styles, outcomes);
        TellStrolls(styles, outcomes);
        TellTracks(styles, outcomes);
        TellRoadWork(styles, outcomes);
        TellCauses(styles, outcomes);
        TellPace(styles, outcomes);
        TellStages(styles, outcomes);
        if (days == JudgedDays && without == Means.None && with == Means.None) TellEven(outcomes);
        foreach (var o in outcomes.Where(o => o.Colours != "")) Console.WriteLine($"{o.Style} {o.Seed}, every car driven: {o.Colours}");
        Console.WriteLine($"{clock.Elapsed.TotalSeconds:F0} s");
        if (days == JudgedDays && Judged.All(styles.Contains)) return Judge([.. outcomes.Where(o => Judged.Any(s => s.Name == o.Style))]) ? 0 : 1;
        Console.WriteLine($"not judged: that takes {string.Join(", ", Judged.Select(s => s.Name))} and {JudgedDays} days");
        return 0;
    }

    /// <summary>What the player had in mind when he set these: whoever builds askew is plainly worse off, but no city collapses. They were taken from the
    /// first full report (2026-12-25), so what they catch is a change of rules that makes cities worse.</summary>
    private const int JudgedDays = 60, AaronCame = 80, AaronCameWorst = 70, AaronPeople = 35_000, FewPeople = 5;

    /// <returns>Whether every range was met.</returns>
    private static bool Judge(Outcome[] outcomes)
    {
        long Of(string style, Func<Outcome, long> of) => Median(outcomes.Where(o => o.Style == style).Select(of));
        long came = Of("Aaron", o => o.Came), worst = outcomes.Where(o => o.Style == "Aaron").Min(o => o.Came), people = Of("Aaron", o => o.Population);
        long net = Of("Aaron", o => o.Net), bob = Of("Bob", o => o.Net), carol = Of("Carol", o => o.Population), dave = Of("Dave", o => o.Population);
        int bankrupt = outcomes.Count(o => o.Bankrupt > 0), protests = outcomes.Where(o => o.Style == "Aaron").Max(o => o.Protests);
        (bool Met, string What)[] ranges =
        [
            (bankrupt == 0, $"nobody goes bankrupt: {bankrupt}"),
            (came >= AaronCame, $"Aaron at work, median, at least {AaronCame}%: {came}%"),
            (worst >= AaronCameWorst, $"Aaron at work, worst city, at least {AaronCameWorst}%: {worst}%"),
            (people >= AaronPeople, $"Aaron people, median, at least {AaronPeople}: {people}"),
            (net > bob, $"Aaron nets more a day than Bob: {net} against {bob}"),
            (protests == 0, $"Aaron has no protest in any city: {protests} days in the worst"),
            (carol * FewPeople < people, $"Carol has under 1/{FewPeople} of Aaron's people: {carol}"),
            (dave * FewPeople < people, $"Dave has under 1/{FewPeople} of Aaron's people: {dave}"),
        ];
        foreach (var (met, what) in ranges) Console.WriteLine($"{(met ? "pass" : "FAIL")}  {what}");
        var all = ranges.All(x => x.Met);
        Console.WriteLine(all ? "PASS" : "FAIL");
        return all;
    }

    private static long Median(IEnumerable<long> of) { var s = of.Order().ToArray(); return s[s.Length / 2]; }

    private static Outcome Play(Style style, int seed, int days, int real, float dollar, float fuel, int bustle)
    {
        var city = SimWorld.CreateNew(seed);
        (city.Tuning.MinutesPerDollar, city.Tuning.FuelPerMinute, city.Tuning.BustleNeeded) = (dollar, fuel, bustle);
        var bot = new Bot(city, style);
        int bankrupt = 0, peak = 0;
        bot.Until(days - real, estimate: true, ref bankrupt, ref peak);
        var colours = "";
        if (real > 0 && bankrupt == 0)
        {
            bot.W.EndLeap();
            colours = bot.Until(days, estimate: false, ref bankrupt, ref peak);
        }
        var w = bot.W;
        return new(style.Name, seed, bot.CameLately, bot.Commute, w.Population, peak, w.Jobs, w.ExternalWorkers, w.Budget.Money, w.Budget.LastIncome - w.Budget.LastExpense, bankrupt,
            w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Abandoned: true }), bot.Blocks, bot.HappyLately, bot.Protests, bot.RidesLately, bot.HaulLately, bot.SpotsLately, bot.StrollsNow, bot.TracksNow, bot.WorkNow, bot.CausesNow, Pace.Of(bot.Purses), [.. w.Milestones.Reached], colours, bot.Log.ToString(),
            w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false }), w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Zone: ZoneType.Residential, Abandoned: false, Level: LandSpecs.MaxLevel }));
    }

    private sealed partial class Bot
    {
        private const int X0 = 28, Entry = 80, Lattice = 5, FirstRow = 30, Rows = 20;
        /// <summary>Things done in one morning, at most.</summary>
        private const int ADay = 3;
        /// <summary>A want below this is not worth a block; and so many lots already waiting for somebody to build are enough.</summary>
        private const float Wanted = 0.25f;
        private const int LotsWaiting = 8;
        /// <summary>Share of the jobs filled from outside from which a careful player sees to homes before anything else.</summary>
        private const float OutsidersTolerated = 0.1f;
        private static readonly (ZoneType Zone, IndustryKind Kind)[] Opening =
            [(ZoneType.Residential, IndustryKind.None), (ZoneType.Industrial, IndustryKind.Manufacturing), (ZoneType.Industrial, IndustryKind.Logistics), (ZoneType.Commercial, IndustryKind.None)];
        /// <summary>Fewer at work than this, or longer on the way there, and it is the roads' turn; and the days a new road is given to show.</summary>
        private const float FewAtWork = 0.85f, LongCommute = 30;
        private const int RoadDays = 3;
        /// <summary>Streets to the highway besides the first, in the order they are laid; the plants leave room for them.</summary>
        private static readonly int[] Ways = [70, 60, 100, 50, 110];

        public readonly SimWorld W;
        private readonly Style _style;
        private readonly List<Int2> _lots = [];
        private int _way, _roadDay = -RoadDays;
        private bool _widened;
        public int Blocks;
        /// <summary>Of those due yesterday, the percentage who got to work, and the minutes it took them.</summary>
        public int Came = 100, Commute;
        private int _due;
        private readonly List<int> _cameByDay = [];
        /// <summary>The same over the last seven days: a single one goes up and down too much to judge by.</summary>
        public int CameLately => _cameByDay.Count == 0 ? 0 : (int)Math.Round(_cameByDay.TakeLast(7).Average());
        private readonly List<float> _happyByDay = [];
        /// <summary>How happy the city was over the last seven days, in percent.</summary>
        public int HappyLately => _happyByDay.Count == 0 ? 0 : (int)Math.Round(_happyByDay.TakeLast(7).Average() * 100);
        /// <summary>Days on which people stood on a road.</summary>
        public int Protests;
        /// <summary>The treasury day by day.</summary>
        public readonly List<Purse> Purses = [];
        public readonly StringBuilder Log = new();

        public Bot(SimWorld w, Style style)
        {
            (W, _style) = (w, style);
            // as in the game unless the player switches it off
            W.Traffic.FixedSignals = true;
            // the way in, a main street with room for a few blocks, and a street for the plants
            Road(14, Entry, 43, Entry, 4);
            Road(20, Entry, 20, 122, 2);
        }

        private void Say(string what) => Log.AppendLine($"  [{W.Clock.Day}] {what} (${W.Budget.Money})");

        // ---- what a player can do

        private long Reserve => Math.Max(2_000, W.Budget.LastExpense * _style.ReserveDays);
        private bool Pay(long cost, Func<bool> act) => W.Budget.Money >= cost + Reserve && act();
        private int Lanes(int x, int y) => Grid.InBounds(new(x, y)) ? W.Roads.Lanes[Grid.Index(x, y)] : 0;
        private bool Road(int x0, int y0, int x1, int y1, byte lanes)
        {
            Int2 a = new(x0, y0), b = new(x1, y1);
            return W.WhyNoRoad(a, b, lanes) == Obstacle.None && Pay(W.QuoteRoad(a, b, lanes), () => W.PlaceRoad(a, b, lanes));
        }
        private bool Put(Int2 at, BuildingKind k) => W.CanPlace(at, k) && Pay(Specs.UtilityCost(k), () => W.PlaceUtility(at, k));

        // ---- where

        private bool Open(int x, int y) => Grid.InBounds(new(x, y)) && Grid.Index(x, y) is var i && !W.Water[i] && W.BuildingAt[i] < 0 && W.Zones[i] == ZoneType.None && W.Industry[i] == IndustryKind.None;

        /// <summary>A block of the lattice nothing is planned on, with a street at one of its corners and room for the rest.</summary>
        private bool Free(int x, int y)
        {
            if (Lanes(x, y) == 0 && Lanes(x + Lattice, y) == 0 && Lanes(x, y + Lattice) == 0 && Lanes(x + Lattice, y + Lattice) == 0) return false;
            return Unplanned(x, y);
        }

        /// <summary>A block of the lattice nothing is planned on, whether or not a street gets there yet.</summary>
        private bool Unplanned(int x, int y)
        {
            for (var dx = 0; dx <= Lattice; dx++)
                for (var dy = 0; dy <= Lattice; dy++)
                {
                    var street = dx is 0 or Lattice || dy is 0 or Lattice;
                    if (Lanes(x + dx, y + dy) > 0) { if (street) continue; return false; }
                    if (!Open(x + dx, y + dy)) return false;
                }
            return true;
        }

        /// <summary>The nearest free block: works on the side of the highway, everything else beyond them, and the other side only when one's own is full.</summary>
        private Int2? Block(bool works, Int2? near = null)
        {
            Int2? best = null;
            var least = double.MaxValue;
            var from = near ?? (works ? new Int2(X0, Entry) : new Int2(48, Entry));
            for (var x = X0; x + Lattice < Grid.Size; x += Lattice)
                for (var j = 0; j < Rows; j++)
                {
                    var y = FirstRow + j * Lattice;
                    double dx = x + 2.5 - from.X, dy = y + 2.5 - from.Y, far = Math.Sqrt(dx * dx + dy * dy) + (near is not null || works == x < X0 + 3 * Lattice ? 0 : 1_000);
                    if (far < least && Free(x, y)) (best, least) = (new(x, y), far);
                }
            return best;
        }

        private long StreetsCost(Int2 b) => Around(b).Where(c => Lanes(c.X, c.Y) == 0).Sum(c => W.QuoteRoad(new(c.X, c.Y), new(c.X, c.Y), c.Lanes));
        private static IEnumerable<(int X, int Y, byte Lanes)> Around(Int2 b)
        {
            byte L(int at, int zero) => (at - zero) / Lattice % 2 == 0 ? (byte)4 : (byte)2;
            for (var d = 0; d <= Lattice; d++)
            {
                yield return (b.X + d, b.Y, L(b.Y, FirstRow));
                yield return (b.X + d, b.Y + Lattice, L(b.Y + Lattice, FirstRow));
                yield return (b.X, b.Y + d, L(b.X, X0));
                yield return (b.X + Lattice, b.Y + d, L(b.X + Lattice, X0));
            }
        }
        private void Streets(Int2 b) { foreach (var (x, y, lanes) in Around(b)) if (Lanes(x, y) == 0) W.PlaceRoad(new(x, y), new(x, y), lanes); }

        /// <summary>A block for one use, streets and all; false when there is no room or no money.</summary>
        private bool Zone(ZoneType zone, IndustryKind kind)
        {
            if ((ByStation(zone, kind) ?? AmongHomes(zone, kind) ?? Block(zone == ZoneType.Industrial)) is not { } b) return false;
            Int2 from = new(b.X + 1, b.Y + 1), to = new(b.X + 4, b.Y + 4);
            var land = zone == ZoneType.Industrial ? W.QuoteIndustry(from, to, kind) : 0;
            // the lots along a street are what gets built on; the middle of a block of homes is room for a park
            if (!Pay(StreetsCost(b) + land, () => { Streets(b); return true; })) return false;
            if (zone == ZoneType.Industrial) W.PaintIndustry(from, to, kind);
            else W.PaintZone(from, to, zone);
            if (zone == ZoneType.Residential)
            {
                W.PaintZone(to, to, ZoneType.Commercial, true);
                if (_style.Services) Put(new(b.X + 2, b.Y + 2), BuildingKind.LargePark);
            }
            Blocks++;
            Say($"block {b.X},{b.Y} {(kind == IndustryKind.None ? zone.ToString() : kind.ToString())}");
            return true;
        }

        // ---- the morning

        private void Morning()
        {
            CountIdle();
            if (_style.Transit) Fleet();
            if (_style.Highways) Upkeep();
            if (_style.Highways) Feed();
            JamsOfYesterday();
            Settle();
            SettlePair();
            Ring();
            Rest();
            Hold();
            if (_style.Services) Clear();
            Landmark();
            if (Blocks >= _style.Blocks) return;
            Stroll();
            var parks = 0;
            for (var done = 0; done < (Rich(Means.Spend) ? 2 * ADay : ADay); done++)
            {
                if (_style.Supplies && Supply() is var supply and not Did.Nothing) { if (supply == Did.Waits) return; continue; }
                if (_style.Services && Serve() is var serve and not Did.Nothing) { if (serve == Did.Waits) return; continue; }
                // a car park is a small thing, and takes no other's place in the morning
                var park = Did.Nothing;
                while (parks < CarParksADay && (park = Park()) == Did.Done) parks++;
                if (park == Did.Waits) return;
                if (park == Did.Rides) continue;
                if (_style.Roads && Relieve() is var relief and not Did.Nothing) { if (relief == Did.Waits) return; continue; }
                if (Strained) { Say($"no new block: net {Net}"); return; }
                if (SavesForMetro) { Say($"no new block: saving for the metro, net {Net}"); return; }
                if (_holding) return;
                if (!Grow() || Blocks >= _style.Blocks) return;
            }
        }

        private long Net => W.Budget.LastIncome - W.Budget.LastExpense;
        /// <summary>A grown town that earns this little a day gets no new block: every one makes all the others dearer to keep.</summary>
        private bool Strained => _style.Highways && W.Population > 10_000 && Net < 20_000;

        /// <summary>Nothing derelict comes down by itself: whoever looks after a town has it pulled down, and the land is his to zone again.</summary>
        private void Clear()
        {
            var down = 0;
            foreach (var b in W.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: true }).Select(b => b!).ToList())
                if (Pay(Specs.BulldozeCost, () => W.Bulldoze(b.Cell, b.Cell, new Scope(Zone: b.Zone)))) down++;
            _pulledDown += down;
            if (down > 0) Say($"{down} derelict pulled down");
        }

        /// <summary>What came of one look: there was nothing to do, it was done, or it is being saved up for. Of car parks only: buses or trains were seen to instead.</summary>
        private enum Did { Nothing, Done, Waits, Rides }

        private Did Supply()
        {
            var margin = Math.Max(40, W.Buildings.Count(b => b is { Kind: BuildingKind.Zoned }) / 5);
            var dumps = W.Buildings.Count(b => b is { Kind: BuildingKind.GarbageDump });
            BuildingKind? short_ = W.PowerSpare < margin ? BuildingKind.PowerPlant : W.WaterSpare < margin ? BuildingKind.WaterPump : W.SewerSpare < margin ? BuildingKind.SewagePlant
                : dumps == 0 || (W.Population + W.Jobs) / 9_000 >= dumps ? BuildingKind.GarbageDump : null;
            if (short_ is not { } k) return Did.Nothing;
            foreach (var x in new[] { 21, 18 })
                for (var y = 82; y <= 120; y += 2)
                {
                    if (Ways.Contains(y) || !W.CanPlace(new(x, y), k)) continue;
                    if (!Put(new(x, y), k)) return Did.Waits;
                    Say($"{k}");
                    return Did.Done;
                }
            return Did.Nothing;
        }

        /// <summary>The service most people are without, where they are.</summary>
        private Did Serve()
        {
            var call = new[] { BuildingKind.PoliceStation, BuildingKind.FireStation, BuildingKind.Clinic, BuildingKind.ElementarySchool }.Select(k => (Kind: k, Out: W.Unserved(k))).MaxBy(c => c.Out);
            if (call.Out > CivicSpecs.LeftOutTolerated) return Build(call.Kind, Without(call.Kind));
            // three days a class: another school once the queue would take the ones there are longer than that
            if (W.Population > 2_000 && W.SchoolCount(Schooling.Elementary) is var first && first.Waiting > first.Seats) return Build(BuildingKind.ElementarySchool, null);
            // the larger schools once there are people for them and nothing more pressing
            if (_style.Balanced && W.Population > 8_000 && W.SchoolCount(Schooling.HighSchool) is var high && high.OutOfReach + high.Waiting > Specs.HighSchoolSeats) return Build(BuildingKind.HighSchool, null);
            if (_style.Balanced && W.Population > 12_000 && W.SchoolSeats(Schooling.University) == 0) return Build(BuildingKind.University, null);
            return Did.Nothing;
        }

        private Int2? Without(BuildingKind k)
        {
            var left = W.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Occupants: > 0 } && (k switch
            {
                BuildingKind.PoliceStation => W.PoliceAt(b.Cell) <= 0,
                BuildingKind.FireStation => W.FireAt(b.Cell) <= 0,
                BuildingKind.Clinic => b.Zone == ZoneType.Residential && W.ClinicAt(b.Cell) <= 0,
                _ => b.Zone == ZoneType.Residential && !W.ElementaryNear(b.Cell),
            })).Select(b => b!).ToList();
            // not the middle of them all: that is where the town is, and served already
            return left.Count == 0 ? null : left.MaxBy(b => left.Where(o => Within(o.Cell, b.Cell, Reach(k))).Sum(o => o.Occupants))!.Cell;
        }

        private static bool Within(Int2 a, Int2 b, int cells) => Math.Abs(a.X - b.X) <= cells && Math.Abs(a.Y - b.Y) <= cells;
        /// <summary>Cells a service gets to either way, a little less than it does to be sure.</summary>
        private static int Reach(BuildingKind k) => (k == BuildingKind.ElementarySchool ? CivicSpecs.ElementaryRadius : CivicSpecs.ServiceRadius) - 2;

        private Did Build(BuildingKind k, Int2? near)
        {
            var at = near ?? new Int2(48, Entry);
            var size = Specs.Size(k);
            // a lot left in a block of services close by; else another such block
            var lot = _lots.Where(l => W.CanPlace(l, k)).OrderBy(l => l.ManhattanTo(at)).Cast<Int2?>().FirstOrDefault();
            var reach = near is null ? Grid.Size : Reach(k);
            if (lot is not { } spot || !Within(spot, at, reach))
            {
                // one that would not get to them is no use
                if (Block(false, at) is not { } b || !Within(new(b.X + 1, b.Y + 1), at, reach)) return Did.Nothing;
                if (!Pay(StreetsCost(b) + Specs.UtilityCost(k), () => { Streets(b); return true; })) return Did.Waits;
                if (size == 3) spot = new(b.X + 1, b.Y + 1);
                else
                {
                    Int2[] four = [new(b.X + 1, b.Y + 1), new(b.X + 3, b.Y + 1), new(b.X + 1, b.Y + 3), new(b.X + 3, b.Y + 3)];
                    _lots.AddRange(four);
                    spot = four[0];
                }
            }
            if (!W.CanPlace(spot, k)) return Did.Nothing;
            if (!Put(spot, k)) return Did.Waits;
            _lots.Remove(spot);
            Say($"{k} at {spot.X},{spot.Y}");
            return Did.Done;
        }

        /// <summary>People do not get to work: the main street wider first, then another way to the highway every few days.</summary>
        private Did Relieve()
        {
            if (W.Clock.Day < _roadDay + (Rich(Means.Haste) || _holding ? 1 : RoadDays)) return Did.Nothing;
            // a metro that is full gets more whether or not anybody is late yet
            if (_style.Transit && AheadOfTime())
            {
                _roadDay = W.Clock.Day;
                return Did.Done;
            }
            // who has no space to drive to is not kept by the roads
            if (Came + KeptByParking >= FewAtWork * 100 && Commute <= LongCommute)
            {
                // nothing is wrong with the roads, but no more people can be hired from outside without a better one
                if (!_style.Highways || !NoMoreFromOutside || Elevated() is var road && road == Did.Nothing) return Did.Nothing;
                if (road == Did.Done) _roadDay = W.Clock.Day;
                return road;
            }
            // what gets the buses through costs little, and comes before more of them
            if (_style.Transit && LanesForBuses() is var through and not Did.Nothing)
            {
                if (through == Did.Done) _roadDay = W.Clock.Day;
                return through;
            }
            if (_style.Transit && Ride() is var ride and not Did.Nothing)
            {
                if (ride == Did.Done) _roadDay = W.Clock.Day;
                return ride;
            }
            if (_style.Highways && Haulage() is var haul and not Did.Nothing)
            {
                if (haul == Did.Done) _roadDay = W.Clock.Day;
                return haul;
            }
            if (OneWays() == Did.Done)
            {
                _roadDay = W.Clock.Day;
                return Did.Done;
            }
            if (Junction() is var junction and not Did.Nothing) return junction;
            if (EdgeRoad() is var edge and not Did.Nothing) return edge;
            if (!_widened)
            {
                var end = 14;
                while (Lanes(end + 1, Entry) > 0) end++;
                Int2 a = new(14, Entry), b = new(end, Entry);
                if (W.WhyNoRoad(a, b, 6) == Obstacle.None)
                {
                    if (!Pay(W.QuoteRoad(a, b, 6), () => W.PlaceRoad(a, b, 6))) return Did.Waits;
                    (_widened, _roadDay) = (true, W.Clock.Day);
                    Say($"main street wider: {Came}% at work, {Commute} minutes");
                    return Did.Done;
                }
                _widened = true;
            }
            for (; _way < Ways.Length; _way++)
            {
                var y = Ways[_way];
                if (_style.Highways && KeptForDeck(y)) continue;
                Int2 a = new(11, y), b = new(X0, y), c = new(X0, Math.Min(y, Entry)), d = new(X0, Math.Max(y, Entry));
                if (W.WhyNoRoad(a, b, 4) != Obstacle.None || W.WhyNoRoad(c, d, 4) != Obstacle.None) continue;
                if (!Pay(W.QuoteRoad(a, b, 4) + W.QuoteRoad(c, d, 4), () => W.PlaceRoad(a, b, 4) && W.PlaceRoad(c, d, 4))) return Did.Waits;
                (_roadDay, _way) = (W.Clock.Day, _way + 1);
                Say($"another way to the highway at {y}: {Came}% at work, {Commute} minutes");
                return Did.Done;
            }
            return Another();
        }

        private int Waiting(ZoneType z)
        {
            var n = 0;
            for (var c = 0; c < Grid.CellCount; c++) if (W.Zones[c] == z && W.BuildingAt[c] < 0 && W.LandBlockAt(c) == IndustryBlock.None) n++;
            return n;
        }

        /// <summary>A block of what the city asks for most, unless there is land enough waiting for it already.</summary>
        private bool Grow()
        {
            bool Stands(IndustryKind k) => W.Buildings.Any(b => b is { Abandoned: false } && b.Industry == k) || Enumerable.Range(0, Grid.CellCount).Any(c => W.Industry[c] == k);
            // the first works are factories; those have nowhere to send their goods without a park
            var kind = !Stands(IndustryKind.Manufacturing) ? IndustryKind.Manufacturing : !Stands(IndustryKind.Logistics) ? IndustryKind.Logistics
                : FirmSpecs.All.Where(k => W.KindBlock(k) != IndustryBlock.Education && (k != IndustryKind.Logistics || !Has(Means.Measure) || NeedsPark())).MaxBy(W.IndustryDemand);
            (ZoneType Zone, float Want)[] wants = [(ZoneType.Residential, W.DemandR), (ZoneType.Commercial, W.DemandC), (ZoneType.Industrial, W.IndustryDemand(kind))];
            // every town begins the same: homes, a factory block, a park for its goods, shops; what comes after is the player's own way
            if (Blocks < Opening.Length) return Zone(Opening[Blocks].Zone, Opening[Blocks].Kind);
            if (_style.WorksOnly) wants = [wants[2]];
            // goods that nobody takes are lost
            else if (_style.Highways && !_resting && NeedsPark()) return Zone(ZoneType.Industrial, IndustryKind.Logistics);
            // who lives off people from outside builds no homes while more of them would come: whoever moves in takes the job of one of them
            else if (_style.Highways && !NoMoreFromOutside) wants = [wants[1], wants[2]];
            // homes first while many of those who work here have to come from outside
            else if (_style.Highways || _style.Balanced && W.ExternalWorkers > W.Jobs * OutsidersTolerated) wants = [wants[0], wants[1]];
            foreach (var (zone, want) in wants.OrderByDescending(x => x.Want))
            {
                if (_resting && zone == ZoneType.Industrial || zone == ZoneType.Commercial && Has(Means.Measure) && ShopsEnough) continue;
                if (want < Wanted || Waiting(zone) >= (Rich(Means.Spend) ? 2 * LotsWaiting : LotsWaiting)) continue;
                return Zone(zone, zone == ZoneType.Industrial ? kind : IndustryKind.None);
            }
            return false;
        }

        // ---- the day

        /// <returns>With every car driven: the share of streets slowed to under half of what they allow, hour by hour over the last day.</returns>
        public string Until(int day, bool estimate, ref int bankrupt, ref int peak)
        {
            const int Hour = SimClock.TicksPerDay / 24, LookAtRidersTicks = Hour / 20;
            var red = new List<int>();
            while (W.Clock.Tick < day * (long)SimClock.TicksPerDay)
            {
                if (W.Clock.Tick % SimClock.TicksPerDay == 0) { Look(); _busFirstYesterday = _busFirst.Count; _busFirst.Clear(); Morning(); }
                if (!estimate && W.Clock.Tick % Hour == 0) red.Add(Red());
                if (W.Clock.Tick % Hour == 0 && (Has(Means.MoreDecks) || Has(Means.OneWay))) CountJams();
                if (estimate && !W.Leaping) W.BeginLeap();
                W.Step();
                if (W.Clock.Tick % LookAtRidersTicks == 0) { LookAtRiders(); LookAtLoads(); }
                // the figures of the day, before midnight wipes them
                if (W.Clock.Tick % SimClock.TicksPerDay == 45_000)
                {
                    Look();
                    _cameByDay.Add(Came);
                    _byRoad.Add(Came + KeptByParking);
                    if (W.CityHappiness is { } happy) _happyByDay.Add(happy);
                    if (W.ProtestNow is not null) Protests++;
                    peak = Math.Max(peak, W.Population);
                    CountRides();
                    CountHaul();
                    CountSpots();
                    CountStrolls();
                    CountCauses();
                    Purses.Add(new(W.Budget.Money, W.Budget.LastIncome, W.Budget.LastExpense));
                    Log.AppendLine($"day {W.Clock.Day}: {W.Population} people, {W.Jobs} jobs, {W.ExternalWorkers} from outside, {W.Unemployed} without work, {Came}% at work in {Commute} min, ${W.Budget.Money}, net {W.Budget.LastIncome - W.Budget.LastExpense}, wants R{W.DemandR:F2} C{W.DemandC:F2} I{W.DemandI:F2}, without police {W.LeftOut(BuildingKind.PoliceStation):P0} fire {W.LeftOut(BuildingKind.FireStation):P0} doctor {W.LeftOut(BuildingKind.Clinic):P0} school {W.LeftOut(BuildingKind.ElementarySchool):P0}, derelict {W.Buildings.Count(b => b is { Abandoned: true })}, happy {W.CityHappiness:P0}{(W.ProtestNow is null ? "" : ", protest")}{RidesToday}{HaulToday}{SpotsToday}{TroubleToday}{CausesToday}");
                }
                if (!W.Budget.Bankrupt) continue;
                bankrupt = W.Clock.Day;
                break;
            }
            return red.Count == 0 ? "" : $"red streets from 06:00, last day: {string.Join(' ', red.TakeLast(24))}";
        }

        /// <summary>Takes down how many of those due today are at work, once there are any.</summary>
        private void Look()
        {
            var work = W.Buildings.Where(b => b is { Kind: BuildingKind.Zoned, Abandoned: false } && b.Zone != ZoneType.Residential && b.DueToday > 0).Select(b => b!).ToList();
            int due = work.Sum(b => b.DueToday), timed = work.Sum(b => b.CommuteCountToday);
            if (due == 0) return;
            _due = due;
            Came = work.Sum(b => b.ArrivalsToday) * 100 / due;
            if (timed > 0) Commute = (int)(work.Sum(b => b.CommuteSumToday) / timed);
        }

        private int Red()
        {
            int slow = 0, all = 0;
            for (var cell = 0; cell < Grid.CellCount; cell++)
                for (var d = 0; d < 4; d++)
                {
                    if (W.Roads.Highway[cell] || RoadNetwork.LinkId(cell, d) is var link && !W.Roads.LinkExists(link)) continue;
                    all++;
                    if (W.Traffic.Congestion(link) >= 0.5f) slow++;
                }
            return slow * 100 / Math.Max(1, all);
        }
    }
}
