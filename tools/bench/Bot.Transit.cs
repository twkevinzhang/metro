using OpenCity.Sim;

/// <summary>Buses and trains: how a player who believes in them lays them out, and how full they run in everybody's city.</summary>
internal static partial class Bots
{
    /// <summary>One day of getting about, or the average of several. Loads are percentages, and -1 without a line: over all departures, where so many run all day that a few in a hundred is a busy line, and the fullest there was.</summary>
    /// <param name="BusNet">What the fares leave of the cost of buses and depots; <paramref name="MetroNet"/> likewise for trains, tunnels and stations.</param>
    /// <param name="ByBus">Of a hundred who got to work, how many came that way.</param>
    /// <param name="BusFirst">Of a hundred who got to work, how many took a bus to the train. They are among <paramref name="ByMetro"/>, and <paramref name="ByBus"/> are those who took nothing but buses.</param>
    /// <param name="GaveUp">People who waited too long and drove.</param>
    /// <param name="EmptyMalls">Malls with nothing on the shelves.</param>
    /// <param name="Stuck">Factories whose goods nobody takes.</param>
    private sealed record Rides(int BusLoad, int BusPeak, int MetroLoad, int MetroPeak, long BusNet, long MetroNet, int ByBus, int ByMetro, int BusFirst, int GaveUp, int EmptyMalls, int Stuck);

    private static void TellRides(Style[] styles, Outcome[] outcomes)
    {
        Console.WriteLine("getting about, average of the last seven days; load is how full they are over the whole day, peak is the fullest of the day");
        Console.WriteLine($"{"style",-10} {"bus load %",12} {"bus peak %",12} {"metro load %",13} {"metro peak %",13} {"bus net",16} {"metro net",18} {"by bus %",10} {"by metro %",11} {"bus to metro %",15} {"gave up",12} {"empty malls",12} {"goods stuck",12}");
        foreach (var s in styles)
        {
            var o = outcomes.Where(x => x.Style == s.Name).Select(x => x.Rides).ToList();
            Console.WriteLine($"{s.Name,-10} {Load(x => x.BusLoad),12} {Load(x => x.BusPeak),12} {Load(x => x.MetroLoad),13} {Load(x => x.MetroPeak),13} {Both(x => x.BusNet),16} {Both(x => x.MetroNet),18} {Both(x => x.ByBus),10} {Both(x => x.ByMetro),11} {Both(x => x.BusFirst),15} {Both(x => x.GaveUp, true),12} {Both(x => x.EmptyMalls, true),12} {Both(x => x.Stuck, true),12}");
            string Both(Func<Rides, long> of, bool high = false) => $"{Median(o.Select(of))} ({(high ? o.Max(of) : o.Min(of))})";
            // only cities that have a line at all say anything about how full it is
            string Load(Func<Rides, int> of) => o.Select(of).Where(x => x >= 0).ToList() is { Count: > 0 } run ? $"{Median(run.Select(x => (long)x))} ({run.Min()})" : "-";
        }
    }

    private sealed partial class Bot
    {
        /// <summary>As full as this at the fullest is full.</summary>
        private const float Full = 0.95f;
        /// <summary>Stations a metro line gets before its fares have to carry it.</summary>
        private const int FirstStations = 5;
        /// <summary>Cells from one bus stop to the next, and the least from one end of a line to the other.</summary>
        private const int StopEvery = 5, ShortestLine = 12;
        /// <summary>People, living or working, that a place has to have within a walk to be worth a stop of its own.</summary>
        private const int WorthAStop = 300;
        /// <summary>Days in a row at a loss after which a bus line is cut, the buses it keeps before it is closed for good, and the days before another line goes where one was closed.
        /// Starting points: none of them has been measured.</summary>
        private const int LossDays = 3, FewestBuses = 2, ClosedDays = 14;

        // ---- how full they run

        private readonly List<Rides> _rides = [];
        private string _staffCame = "";
        private int _gaveUp;
        /// <summary>Those who took a bus to a train to get to work today, and how many did yesterday.</summary>
        private readonly HashSet<int> _busFirst = [];
        private int _busFirstYesterday;
        private readonly List<RiderAt> _riders = [];

        /// <summary>Who takes a bus and then a train is counted with the trains, so it is looked up on the way: bound for work by train, but at a bus stop or on a bus.</summary>
        private void LookAtRiders()
        {
            if (W.Buses.Lines.Count == 0 || W.Metro.Lines.Count == 0) return;
            W.Transit.Riders(_riders);
            foreach (var at in _riders)
                if (at is { Mode: ShopMode.Bus, Token: >= 0 } && W.People.TryResolve(at.Token, out var r) && W.People.State[r] == ResidentState.ToWork && W.People.Ride[r] == ShopMode.Metro)
                    _busFirst.Add(r);
        }

        private void CountRides()
        {
            var (buses, metro) = (W.Buses, W.Metro);
            var came = new long[ShopModes.ToWork];
            foreach (var b in W.Buildings)
                if (b is { Kind: BuildingKind.Zoned }) for (var i = 0; i < came.Length; i++) came[i] += b.CameByYesterday[i];
            var all = Math.Max(1, came.Sum());
            _staffCame = $", staff who came by bus {came[(int)ShopMode.Bus]}, by metro {came[(int)ShopMode.Metro]} ({_busFirstYesterday} by bus first), of {all}";
            var gaveUp = W.BusRidersGaveUp + W.MetroRidersGaveUp;
            _rides.Add(new(
                buses.Lines.Count == 0 ? -1 : (int)Math.Round(buses.Lines.Average(l => l.AvgLoadYesterday) * 100),
                buses.Lines.Count == 0 ? -1 : (int)Math.Round(buses.Lines.Average(l => l.PeakLoadYesterday) * 100),
                metro.Lines.Count == 0 ? -1 : (int)Math.Round(metro.Lines.Average(l => l.AvgLoadYesterday) * 100),
                metro.Lines.Count == 0 ? -1 : (int)Math.Round(metro.Lines.Average(l => l.PeakLoadYesterday) * 100),
                (long)buses.RidersYesterday * BusNetwork.Fare - buses.Upkeep - W.Buildings.Count(b => b is { Kind: BuildingKind.BusDepot }) * (long)Specs.BusDepotUpkeep,
                metro.Lines.Sum(l => l.IncomeYesterday - l.CostYesterday),
                (int)(came[(int)ShopMode.Bus] * 100 / all), (int)(came[(int)ShopMode.Metro] * 100 / all), (int)(_busFirstYesterday * 100 / all), gaveUp - _gaveUp,
                W.Buildings.Count(b => b is { IsMall: true, Abandoned: false, Stock: 0 }), W.Buildings.Count(b => b is { Abandoned: false, FirmState.Stranded: true })));
            _gaveUp = gaveUp;
        }

        public Rides RidesLately
        {
            get
            {
                var last = _rides.TakeLast(7).ToList();
                if (last.Count == 0) return new(-1, -1, -1, -1, 0, 0, 0, 0, 0, 0, 0, 0);
                int Mean(Func<Rides, long> of) => (int)Math.Round(last.Average(of));
                int Load(Func<Rides, int> of) => last.Select(of).Where(x => x >= 0).ToList() is { Count: > 0 } run ? (int)Math.Round(run.Average()) : -1;
                return new(Load(x => x.BusLoad), Load(x => x.BusPeak), Load(x => x.MetroLoad), Load(x => x.MetroPeak), Mean(x => x.BusNet), Mean(x => x.MetroNet), Mean(x => x.ByBus), Mean(x => x.ByMetro), Mean(x => x.BusFirst), Mean(x => x.GaveUp), Mean(x => x.EmptyMalls), Mean(x => x.Stuck));
            }
        }

        private string RidesToday => W.Buses.Lines.Count + W.Metro.Lines.Count == 0 || _rides.Count == 0 ? ""
            : $", yesterday bus {_rides[^1].BusLoad}% (peak {_rides[^1].BusPeak}%) full {_rides[^1].ByBus}% of staff net {_rides[^1].BusNet}, metro {_rides[^1].MetroLoad}% (peak {_rides[^1].MetroPeak}%) full {_rides[^1].ByMetro}% of staff net {_rides[^1].MetroNet}" + _staffCame;

        // ---- what a player does about it

        /// <summary>Whether enough people ride for the fares to carry it: there is no more of what does not.</summary>
        private static bool Pays(BusLine l) => l.RidersYesterday * BusNetwork.Fare >= l.Upkeep;
        private static bool Pays(MetroLine l) => l.IncomeYesterday >= l.CostYesterday;
        /// <summary>Too short to tell yet whether anybody would ride: two stations take hardly anyone from home to work.</summary>
        private static bool Unfinished(MetroLine l) => l.Stations.Count < FirstStations;

        /// <summary>Bus lines that lost money yesterday and for how many days in a row, and the stops of those that were closed, by the day that happened.</summary>
        private readonly Dictionary<int, int> _losing = [];
        private readonly List<(int Day, Int2[] Stops)> _closed = [];

        /// <summary>Half the buses of a line that keeps losing money, and an end to it when that does not help.</summary>
        private void CutLosses()
        {
            foreach (var l in W.Buses.Lines.ToList())
            {
                if (Pays(l)) { _losing.Remove(l.Id); continue; }
                if ((_losing[l.Id] = _losing.GetValueOrDefault(l.Id) + 1) < LossDays) continue;
                _losing.Remove(l.Id);
                if (l.Buses > FewestBuses)
                {
                    // the rush-hour buses do not go down by themselves
                    W.SetLineBuses(l.Id, l.Buses / 2);
                    W.SetLineRushBuses(l.Id, l.Buses);
                    Say($"bus line {l.Id} loses money: {l.Buses} buses");
                    continue;
                }
                var stops = l.Stops.ToArray();
                W.DeleteBusLine(l.Id);
                foreach (var s in stops) if (W.Buses.Stops.ContainsKey(s) && !W.Buses.Lines.Any(o => o.Stops.Contains(s))) W.ToggleBusStop(Grid.FromIndex(s));
                _closed.Add((W.Clock.Day, [.. stops.Select(Grid.FromIndex)]));
                Say($"bus line {l.Id} closed: {l.RidersYesterday} riders");
            }
        }

        /// <summary>
        /// The metro is his to take and not paid for yet: no new blocks until it is. It does not wait for days of expenses on top, which
        /// a city that has just earned it goes on earning; its price comes back as works.
        /// </summary>
        private bool SavesForMetro => _style.Transit && !W.MetroOpen && W.MayChooseLast && Net > 0;

        /// <summary>Of a hundred due, how many have to get to work for a town to go on growing, and for one that had stopped to begin again.</summary>
        private const int HoldBelow = 81, HoldUntil = 84;
        private const int HoldFrom = 5_000;
        private bool _holding;

        /// <summary>Whether to see to the traffic first and lay out nothing new: every block sends more people into the same jam.</summary>
        private void Hold()
        {
            if (!Has(Means.Hold)) return;
            var came = _cameByDay.Count == 0 ? 100 : (int)Math.Round(_cameByDay.TakeLast(LookBack).Average());
            var holding = W.Population > HoldFrom && came < (_holding ? HoldUntil : HoldBelow);
            if (holding != _holding) Say(holding ? $"no new blocks for now: {came}% at work" : $"new blocks again: {came}% at work");
            _holding = holding;
        }

        /// <summary>For works on the metro: what the price of it covers takes nothing out of the treasury, and needs nothing left in it.</summary>
        private bool PayMetro(long cost, Func<bool> act) => W.MetroBill(cost) == 0 ? act() : Pay(W.MetroBill(cost), act);

        /// <summary>More buses and trains where yesterday's were full.</summary>
        private void Fleet()
        {
            CutLosses();
            // it is the metro or a highway, and he never wanted the other
            if (SavesForMetro && W.Budget.Money >= SimWorld.LastStageCost + W.Budget.LastExpense / 4 && W.ChooseMetro()) Say("chose the metro");
            LookAtLines();
            foreach (var l in W.Buses.Lines.Where(l => l.PeakLoadYesterday >= Full && Pays(l) && l.Buses < BusNetwork.MaxBuses).ToList())
                if (W.Budget.Money >= Reserve && W.SetLineBuses(l.Id, l.Buses + 2)) Say($"bus line {l.Id}: {l.Buses} buses");
            foreach (var l in W.Metro.Lines.Where(l => l.PeakLoadYesterday >= Full && Pays(l) && l.Trains < MetroNetwork.MaxTrains).ToList())
                if (PayMetro(MetroNetwork.TrainCost, () => { W.SetMetroTrains(l.Id, l.Trains + 1); return true; })) Say($"metro line {l.Id}: {l.Trains} trains");
        }

        /// <summary>People do not get to work: a bus line first, trains once the buses are full, and another bus line for those without. One that loses money is no reason not to: see <see cref="CutLosses"/>.</summary>
        private Did Ride()
        {
            if (W.Buses.Lines.Count + W.Metro.Lines.Count == 0) return BusLine();
            // before a bus line takes its turn
            if (AheadOfTime()) return Did.Done;
            if ((W.Buses.Lines.Count == 0 || W.Buses.Lines.Any(l => l.PeakLoadYesterday >= Full) || W.Metro.Lines.Any(Unfinished) || LineWanted) && Metro()) return Did.Done;
            return W.Buses.Lines.Count < BusNetwork.MaxLines ? BusLine() : Did.Nothing;
        }

        /// <summary>How many live, or work, within a walk of every cell; those who have a stop already are left out.</summary>
        private Func<Int2, int> Near(bool homes, int walk, IReadOnlyCollection<Int2> served)
        {
            var sums = new int[Grid.CellCount];
            foreach (var b in W.Buildings)
            {
                if (b is not { Kind: BuildingKind.Zoned, Abandoned: false, Occupants: > 0 } || b.Zone == ZoneType.Residential != homes) continue;
                if (served.Any(s => s.ManhattanTo(b.Cell) <= walk)) continue;
                for (var dx = -walk; dx <= walk; dx++)
                    for (var dy = Math.Abs(dx) - walk; dy <= walk - Math.Abs(dx); dy++)
                        if (new Int2(b.Cell.X + dx, b.Cell.Y + dy) is var c && Grid.InBounds(c)) sums[Grid.Index(c)] += b.Occupants;
            }
            return c => sums[Grid.Index(c)];
        }

        private static Int2? Best(IEnumerable<Int2> cells, Func<Int2, int> of) =>
            cells.Select(c => (Cell: c, Worth: of(c))).Where(x => x.Worth >= WorthAStop).OrderByDescending(x => x.Worth).ThenBy(x => Grid.Index(x.Cell)).Select(x => (Int2?)x.Cell).FirstOrDefault();

        private static IEnumerable<Int2> Cells => Enumerable.Range(0, Grid.CellCount).Select(Grid.FromIndex);

        /// <summary>From most of the homes without a stop to most of the jobs, with stops along the way the buses take.</summary>
        private Did BusLine()
        {
            _closed.RemoveAll(c => W.Clock.Day >= c.Day + ClosedDays);
            var stops = W.Buses.Stops.Keys.Select(Grid.FromIndex).Concat(_closed.SelectMany(c => c.Stops)).ToList();
            var streets = Cells.Where(c => W.Roads.IsRoad(c) && W.WhyNoBusStop(c) == Obstacle.None).ToList();
            if (Best(streets, Near(true, BusNetwork.WalkRadiusCells, stops)) is not { } home) return Did.Nothing;
            if (Best(streets.Where(c => c.ManhattanTo(home) >= ShortestLine), Near(false, BusNetwork.WalkRadiusCells, [])) is not { } work) return Did.Nothing;
            if (!W.Buildings.Any(b => b is { Kind: BuildingKind.BusDepot }) && Build(BuildingKind.BusDepot, null) is var depot and not Did.Done) return depot;
            foreach (var end in new[] { home, work })
                if (!W.Buses.Stops.ContainsKey(Grid.Index(end)) && !Pay(BusNetwork.StopCost, () => W.ToggleBusStop(end))) return Did.Waits;
            if (!W.CreateBusLine([home, work], false)) return Did.Nothing;
            var line = W.Buses.Lines[^1];
            StopsAlong(line, home, work);
            Say($"bus line {line.Id} from {home.X},{home.Y} to {work.X},{work.Y}, {line.Stops.Count} stops: {Came}% at work, {Commute} minutes");
            return Did.Done;
        }

        /// <summary>Stops along the way a line drives from its first to its last.</summary>
        private void StopsAlong(BusLine line, Int2 home, Int2 work)
        {
            var way = new List<int>();
            W.BusRoutePath(line, way);
            var last = home;
            foreach (var c in way.Select(Grid.FromIndex).ToList())
            {
                if (line.Stops.Contains(Grid.Index(c))) { last = c; if (c == work) break; continue; }
                if (c.ManhattanTo(last) < StopEvery || c.ManhattanTo(work) < StopEvery || W.WhyNoBusStop(c) != Obstacle.None) continue;
                if (Pay(BusNetwork.StopCost, () => W.LinkStop(c, line.Id))) last = c;
            }
        }

        /// <summary>A line between the same two places as the fullest buses, or the one there is on to where most people are without. False when there is no money for it: it is not waited for.</summary>
        private bool Metro()
        {
            if (!W.MetroOpen) return false;
            const int Walk = MetroNetwork.WalkRadiusCells;
            var stations = W.Buildings.Where(b => b is { Kind: BuildingKind.MetroStation }).Select(b => b!.Cell).ToList();
            Func<Int2, int> homes = Near(true, Walk, stations), works = Near(false, Walk, stations);
            int People(Int2 c) => homes(c) + works(c);
            if (W.Metro.Lines.Count > 0)
            {
                if (LineWanted) return OpenLine(People);
                if (ToExtend() is not { } line) return false;
                if (Best(Cells.Where(W.CanPlaceStation), People) is not { } next || W.QuoteLinkStation(next, line.Id, null) is not { Why: Obstacle.None } on) return false;
                if (!PayMetro(on.Cost, () => W.LinkStation(next, line.Id))) return false;
                Say($"metro line {line.Id} on to {next.X},{next.Y}: {Came}% at work, {Commute} minutes");
                return true;
            }
            var bus = W.Buses.Lines.MaxBy(l => l.RidersYesterday)!;
            Int2? By(int stop) => Best(Cells.Where(c => c.ManhattanTo(Grid.FromIndex(stop)) <= Walk / 2 && W.CanPlaceStation(c)), People);
            if (By(bus.Stops[0]) is not { } a || By(bus.Stops[^1]) is not { } b || a == b) return false;
            // the first station and all that comes with the second, or neither
            var cost = 2L * MetroNetwork.StationCost + (long)a.ManhattanTo(b) * MetroNetwork.LineCostPerCell + MetroNetwork.DefaultTrains * MetroNetwork.TrainCost;
            if (!PayMetro(cost, () => W.PlaceStation(a) && W.LinkStation(b, -1, a))) return false;
            Say($"metro from {a.X},{a.Y} to {b.X},{b.Y}: {Came}% at work, {Commute} minutes");
            return true;
        }
    }
}
