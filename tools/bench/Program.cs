using System.Diagnostics;
using OpenCity.Sim;

// Headless balance/perf bench: builds a grid city and reports each game day.
// usage: [days] [size] [--scenario=demo|village|boom|boom-half|boom-large|metro-good|metro-bad|outside-good|outside-idle|outside-bad|own-highway|mall-station|mall-none|mall-rival|no-commerce|supply-small|supply-jam|supply-cut] [--save=FILE] [--load=FILE] [--leap-from=DAY --leap-days=N] [--signals] [--no-parks|--keep-parks] [--park-day=N] [--no-build]
// `sweep` compares values of the traffic figures instead, see Sweep.cs.
// The supply scenarios print one `supply:` line a day: lorries, empty-handed customers, malls out of stock. supply-jam picks its target mall and builds the park on day 15 (--park-day=N moves both; --no-build picks the same target on the same day but builds nothing, for a control); --leap-from jumps instead of stepping.
// The metro scenarios run the boom town for 20 days, then build their line; load a save of `20 --scenario=boom` to skip those.
// `play small|large FILE` plays a demo city from an empty map, see Play.cs.
// `overbuild` builds too much of one kind of industry in a city and drives it for some days, see Overbuild.cs.
// `bots` has players of several habits build cities from nothing, looking every morning at what is wanted, see Bot.cs.
// `check` tells whether a change left the simulation as it was, see Check.cs.
// the scenarios of the metro are older than the choice at the last stage; whoever plays a city goes by it, unless told `--metro-from-the-start`
SimWorld.MetroFromTheStart = args.FirstOrDefault() is not ("play" or "bots") || args.Contains("--metro-from-the-start");
if (args.FirstOrDefault() == "sweep") return Sweep.Run(args[1..]);
if (args.FirstOrDefault() == "check") return Check.Run(args[1..]);
if (args.FirstOrDefault() == "play") return Play.Run(args[1..]);
if (args.FirstOrDefault() == "overbuild") return Overbuild.Run(args[1..]);
if (args.FirstOrDefault() == "bots") return Bots.Run(args[1..]);
var numbers = args.Where(a => !a.StartsWith("--")).ToArray();
var days = numbers.Length > 0 ? int.Parse(numbers[0]) : 6;
var size = numbers.Length > 1 ? int.Parse(numbers[1]) : 40;
var scenario = args.FirstOrDefault(a => a.StartsWith("--scenario="))?["--scenario=".Length..] ?? "demo";
string? Option(string name) => args.FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];
SimWorld w;
if (Option("load") is { } load)
{
    using var f = File.OpenRead(load);
    w = SaveGame.Load(f);
}
else w = Scenarios.Create(scenario, size);
if (scenario is "supply-cut" || args.Contains("--no-parks") || (scenario == "supply-jam" && !args.Contains("--keep-parks"))) Scenarios.WithoutParks(w);
w.Traffic.FixedSignals = args.Contains("--signals");
var parkDay = int.Parse(Option("park-day") ?? "15");
var buildPark = !args.Contains("--no-build");
var leapFrom = int.Parse(Option("leap-from") ?? "-1");
var leapDays = int.Parse(Option("leap-days") ?? "3");
long leapTo = 0;
var emptyTotal = new Dictionary<int, int>();
var levelDrops = 0;
var lastLevel = new Dictionary<int, int>();
var mostClosedAtOnce = 0;
// empty-handed customers per mall per day, to see what a park does for the malls around it
var emptyByDay = new Dictionary<int, Dictionary<int, int>>();
var targetMallId = -1;
var mallsNearTarget = new HashSet<int>();
Console.WriteLine($"roads={w.Roads.RoadCellCount} money={w.Budget.Money}");
var sw = new Stopwatch();
var peak = 0;
double worstSecondMs = 0, dayMs = 0;
var metroWaitingPeak = 0;
// malls that closed for want of customers, and the metro's passengers between ten and four
var closed = new HashSet<(int, Int2)>();
int metroFrom = 0, metroDay = 0;
int crimeSamples = 0, crimesIn = 0, crimesOut = 0, crimesPeak = 0, visitorPeak = 0;
for (var d = 0; d < days && !w.Budget.Bankrupt; d++)
{
    if (scenario == "supply-cut" && w.Clock.Day == 5)
    {
        Scenarios.CutGates(w);
        Console.WriteLine($"       cut: gates reachable from malls = {w.Buildings.Count(b => b is { IsMall: true, Abandoned: false } && w.GateFor(b.AccessCell, b.Id, true) >= 0)}/{w.Buildings.Count(b => b is { IsMall: true, Abandoned: false })}");
    }
    if (scenario == "supply-jam" && w.Clock.Day == parkDay)
    {
        var worst = w.Buildings.Where(b => b is { IsMall: true, Abandoned: false }).OrderByDescending(b => emptyTotal.GetValueOrDefault(b!.Id)).First()!;
        targetMallId = worst.Id;
        foreach (var m in w.Buildings.Where(b => b is { IsMall: true, Abandoned: false })) if (m!.Cell.ManhattanTo(worst.Cell) <= 15) mallsNearTarget.Add(m.Id);
        var ok = buildPark && Scenarios.BuildParkNear(w, worst, 2);
        Console.WriteLine($"       park: next to mall {worst.Id} at {worst.Cell} (level {worst.Level}, {emptyTotal.GetValueOrDefault(worst.Id)} empty so far) built={ok}");
    }
    if (leapFrom >= 0 && w.Clock.Day == leapFrom) leapTo = w.Clock.Tick + leapDays * 72000L;
    if (scenario.StartsWith("metro-") && w.Clock.Day >= Scenarios.MetroAfterDays && w.Metro.Lines.Count == 0) Scenarios.BuildMetro(w, scenario == "metro-good");
    if (scenario is "mall-station" or "mall-none" && w.Clock.Day == Scenarios.MetroAfterDays)
    {
        Scenarios.BuildMetro(w, true);
        if (scenario == "mall-station")
        {
            Scenarios.BuildStationMalls(w);
            Scenarios.BuildEdgeMalls(w);
        }
    }
    if (scenario == "mall-rival")
    {
        if (w.Clock.Day == 5)
        {
            Scenarios.BuildMetro(w, true);
            w.Budget.Money = 300_000;
        }
        if (w.Clock.Day == 15) Scenarios.BuildStationMalls(w);
        if (w.Clock.Day == 25) Scenarios.LoseHomes(w);
    }
    if (w.Clock.Day >= Scenarios.MetroAfterDays && w.Metro.Lines.Count == 0)
    {
        if (scenario is "outside-good" or "outside-bad") Scenarios.BuildOutsideMetro(w);
        // the one to compare with starts from the same purse
        if (scenario == "outside-idle" && w.Clock.Day == Scenarios.MetroAfterDays) w.Budget.Money = 60_000;
        if (scenario == "own-highway" && w.Clock.Day == Scenarios.MetroAfterDays) Scenarios.BuildOwnHighway(w);
    }
    // the platforms are full by now: a player who follows the line adds trains
    if (scenario == "metro-good" && w.Clock.Day == Scenarios.MetroAfterDays + 5) w.SetMetroTrains(w.Metro.Lines[^1].Id, 6);
    for (var t = 0; t < 72000; t += 50)
    {
        sw.Restart();
        for (var i = 0; i < 50; i++)
        {
            if (leapTo > 0)
            {
                if (w.Clock.Tick >= leapTo) leapTo = 0;
                if (leapTo > 0 && w.Clock.Tick >= leapTo - SimHost.ArrivalTicks) w.EndLeap();
                else if (leapTo > 0) w.BeginLeap();
            }
            w.Step();
            peak = Math.Max(peak, w.Traffic.Count);
        }
        if (w.Clock.MinuteOfDay == 600) metroFrom = w.Metro.RidersToday;
        if (w.Clock.MinuteOfDay == 960) metroDay = w.Metro.RidersToday - metroFrom;
        if (t % 500 == 0)
        {
            foreach (var b in w.Buildings)
                if (b is { Abandoned: true, Exit: ExitReason.Customers }) closed.Add((b.Id, b.Cell));
            crimeSamples++;
            foreach (var e in w.Crimes)
                if (w.PoliceAt(e.Cell) > 0) crimesIn++; else crimesOut++;
            crimesPeak = Math.Max(crimesPeak, w.Crimes.Count);
            visitorPeak = Math.Max(visitorPeak, w.VisitorCarsOut);
            metroWaitingPeak = Math.Max(metroWaitingPeak, w.Metro.WaitingTotal);
        }
        worstSecondMs = Math.Max(worstSecondMs, sw.Elapsed.TotalMilliseconds);
        dayMs += sw.Elapsed.TotalMilliseconds;
    }
    var bld = w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned });
    var aband = w.Buildings.Count(b => b is { Abandoned: true });
    Console.WriteLine($"day {w.Clock.Day}: trash={w.Buildings.Count(b => b is { TrashPile: true })} sewered={w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Sewered: true })} trucks={w.GarbageTrucksOut} bus={w.Buses.RidersYesterday}/{w.BusesOut} gaveup={w.BusRidersGaveUp} metro={w.Metro.RidersYesterday} pop={w.Population} jobs={w.Jobs} emp={w.Employed} unemp={w.Unemployed} ext={w.ExternalWorkers} bld={bld} aband={aband} L3={w.Buildings.Count(b => b is { Level: 3 })} " +
                      $"peakCars={peak} money={w.Budget.Money} in={w.Budget.LastIncome} out={w.Budget.LastExpense} R/C/I={w.DemandR:F2}/{w.DemandC:F2}/{w.DemandI:F2} pspare={w.PowerSpare} trees={w.Traffic.Paths.TreesBuilt} worst1x-sec={worstSecondMs:F0}ms day-total={dayMs:F0}ms");
    var parks = string.Join(" ", w.Buildings.Where(b => b is not null && Specs.IsPark(b.Kind)).Select(b => $"{b!.Kind}={b.VisitorsYesterday}"));
    var patrolled = Enumerable.Range(0, Grid.CellCount).Count(i => w.Roads.Lanes[i] > 0 && w.PatrolAt(Grid.FromIndex(i)) > 0);
    Console.WriteLine($"       crime={w.CrimeRate:F2} crimes={w.CrimesYesterday} caught={w.CaughtYesterday} inProgress(avg in/out of police reach)={crimesIn / (float)crimeSamples:F1}/{crimesOut / (float)crimeSamples:F1} peak={crimesPeak} " +
                      $"patrols={w.PatrolCarsOut} patrolledRoadCells={patrolled} visitorCarsPeak={visitorPeak} tickets={w.Budget.LastTickets} {parks}");
    var risk = w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }).Select(b => b!.FireRisk).DefaultIfEmpty(0).Average();
    Console.WriteLine($"       fires={w.FiresYesterday} out={w.FiresOutYesterday} burned={w.BurnedYesterday} fireResp={w.FireResponseYesterday:F1}min risk={risk:F2} engines={w.FireEnginesOut} " +
                      $"calls={w.CallsYesterday} treated={w.TreatedYesterday} missed={w.MissedYesterday} ambResp={w.AmbulanceResponseYesterday:F1}min health={w.HealthRate:F2} ambulances={w.AmbulancesOut}");
    Console.WriteLine($"       metro: lines={w.Metro.Lines.Count} trains={w.TrainsOut} riders={w.Metro.RidersYesterday} waiting={w.Metro.WaitingTotal} waitingPeak={metroWaitingPeak} " +
                      $"peakLoad={w.Metro.Lines.Select(l => l.PeakLoadYesterday).DefaultIfEmpty(0).Max():P0} avgLoad={w.Metro.Lines.Select(l => l.AvgLoadYesterday).DefaultIfEmpty(0).Max():P0} gaveup={w.MetroRidersGaveUp} " +
                      $"boarded=[{string.Join(" ", w.Metro.Lines.SelectMany(l => l.Stations).Distinct().Select(s => w.Buildings[s]!.BoardedYesterday))}] headway={w.Metro.Lines.Select(l => w.Metro.HeadwayMinutes(l)).DefaultIfEmpty(0).Min():F1}min");
    Console.WriteLine("       industry: " + string.Join(" | ", IndustrySpecs.All.Select(k =>
    {
        var firms = w.Buildings.Where(b => b is { Abandoned: false } && b.Industry == k).ToList();
        int cap = firms.Sum(b => b!.Capacity), occ = firms.Sum(b => b!.Occupants);
        return $"{k.ToString()[0]} d={w.IndustryDemand(k):F2} mkt={w.Market(k):F2} jobs={cap} vac={(cap > 0 ? 100 * (cap - occ) / cap : 0)}% commute={w.CommuteMinutes(k):F0} freight={w.FreightRatio(k):F1}";
    })) + $" edu={w.Education:F2} leaving={w.Buildings.Count(b => b is { Exit: not ExitReason.None })}");
    var lines = w.Metro.Lines;
    Console.WriteLine($"       budget: cash={w.Budget.Money} in={w.Budget.LastIncome} out={w.Budget.LastExpense} bond={w.Budget.BondDaily}/day left={w.Budget.BondOutstanding} negDays={w.Budget.NegativeDays}{(w.Budget.Bankrupt ? " BANKRUPT" : "")} | " +
                      $"metro: riders={w.Metro.RidersYesterday} income={lines.Sum(l => l.IncomeYesterday)} cost={lines.Sum(l => l.CostYesterday)} breakEven={lines.Sum(l => l.BreakEvenRiders)}");
    var malls = w.Buildings.Where(b => b is { IsMall: true, Abandoned: false }).ToList();
    string Plot((Int2 From, Int2 To) p)
    {
        var there = malls.Where(b => b!.Cell.X >= p.From.X && b.Cell.X <= p.To.X && b.Cell.Y >= p.From.Y && b.Cell.Y <= p.To.Y).ToList();
        return $"{Levels(there)} tax/cell={there.Sum(b => b!.TaxPaid) / 16f:F0}";
    }
    static string Levels(List<Building?> of) => string.Join('/', Enumerable.Range(1, 3).Select(l => of.Count(b => b!.Level == l)));
    Console.WriteLine($"       shops: malls={Levels(malls)} jobs={malls.Sum(b => b!.Capacity)} customers={malls.Sum(b => b!.RecentCustomers.FirstOrDefault())}/{malls.Sum(b => CommerceSpecs.CustomersNeeded(b!.Level))} closed={closed.Count} corner={w.Buildings.Count(b => b is { IsCornerShop: true, Abandoned: false })} " +
                      $"uncovered={w.Buildings.Count(b => b is { Zone: ZoneType.Residential, Abandoned: false } && !w.ShopNear(b.Cell))} metroDay={metroDay} tax={malls.Sum(b => b!.TaxPaid)}{(scenario == "mall-station" ? $" | station {Plot(Scenarios.StationPlot)} | edge {Plot(Scenarios.EdgePlot)}" : "")}");
    if (scenario.StartsWith("supply-"))
    {
        var live = w.Buildings.Where(b => b is { IsMall: true }).Select(b => b!).ToList();
        var open = live.Where(b => !b.Abandoned).ToList();
        foreach (var b in open)
        {
            emptyTotal[b.Id] = emptyTotal.GetValueOrDefault(b.Id) + b.EmptyYesterday;
            if (!emptyByDay.TryGetValue(b.Id, out var series)) emptyByDay[b.Id] = series = [];
            series[w.Clock.Day] = b.EmptyYesterday;
            if (lastLevel.TryGetValue(b.Id, out var was) && b.Level < was) levelDrops++;
            lastLevel[b.Id] = b.Level;
        }
        var parksNow = w.Buildings.Where(b => b is { Industry: IndustryKind.Logistics, Abandoned: false }).Select(b => b!).ToList();
        var ratios = w.GateRatios.ToList();
        var outLoads = open.Sum(b => b.RecentOutsideLoads.FirstOrDefault());
        var parkLoads = open.Sum(b => b.RecentParkLoads.FirstOrDefault());
        var closedNow = live.Count(b => b.Abandoned);
        mostClosedAtOnce = Math.Max(mostClosedAtOnce, closedNow);
        Console.WriteLine($"       supply: day={w.Clock.Day} empty={open.Sum(b => b.EmptyYesterday)} customers={open.Sum(b => b.RecentCustomers.FirstOrDefault())} noStock={open.Count(b => b.Stock <= 0)}/{open.Count} lowStock={open.Count(b => b.Stock < w.StockCapOf(b) / 2)} " +
                          $"outLoads={outLoads} parkLoads={parkLoads} lorriesOut={w.DeliveriesOut} outRatio={(ratios.Count > 0 ? ratios.Average() : 0):F2}(max {(ratios.Count > 0 ? ratios.Max() : 0):F2}) " +
                          $"parks={parksNow.Count} lvl={parksNow.Sum(b => b.Level)} waiting={parksNow.Sum(b => b.LoadsWaiting)}/{parksNow.Sum(b => b.Level * IndustrySpecs.LoadsPerLevel)} lorriesBusy={parksNow.Sum(b => w.FleetOf(b).Busy)}/{parksNow.Sum(b => w.FleetOf(b).All)} parkRatio={(parksNow.Count > 0 ? parksNow.Average(b => b.LastDeliveryRatio) : 0):F2} " +
                          $"levels={Levels(open.Cast<Building?>().ToList())} closedNow={closedNow} closedPeak={mostClosedAtOnce} levelDrops={levelDrops} gateless={open.Count(b => w.GateFor(b.AccessCell, b.Id, true) < 0)} gates={w.Gates.Count} logiDemand={w.IndustryDemand(IndustryKind.Logistics):F2} logiCells={Enumerable.Range(0, Grid.CellCount).Count(i => w.Industry[i] == IndustryKind.Logistics)} logiLvls={string.Join('/', parksNow.Select(b => b.Level))}");
        if (targetMallId >= 0 && w.Buildings.ElementAtOrDefault(targetMallId) is { } target)
            Console.WriteLine($"       target mall {targetMallId}: level={target.Level} abandoned={target.Abandoned} exit={target.Exit} stock={target.Stock} empty={target.EmptyYesterday} isMall={target.IsMall}");
    }
    peak = 0;
    Console.Out.Flush();
    metroWaitingPeak = 0;
    worstSecondMs = dayMs = 0;
    crimeSamples = crimesIn = crimesOut = crimesPeak = visitorPeak = 0;
}
if (targetMallId >= 0)
{
    // a mall with no entry for a day was not open that day (closed, or not built yet): shown as n/a, never as 0
    string[] Days(IEnumerable<int> ids)
    {
        var list = ids.ToList();
        return Enumerable.Range(1, w.Clock.Day).Select(day =>
        {
            var present = list.Where(id => emptyByDay.TryGetValue(id, out var sr) && sr.ContainsKey(day)).ToList();
            if (list.Count == 1) return present.Count == 0 ? "n/a" : emptyByDay[present[0]][day].ToString();
            return $"{present.Sum(id => emptyByDay[id][day])}({present.Count}/{list.Count})";
        }).ToArray();
    }
    Console.WriteLine($"target mall {targetMallId}: empty per day (day 1..{w.Clock.Day}, n/a = not open) = {string.Join(' ', Days([targetMallId]))}");
    Console.WriteLine($"malls within 15 cells ({mallsNearTarget.Count}), sum(open/all): {string.Join(' ', Days(mallsNearTarget))}");
    Console.WriteLine($"all malls, sum(open/all): {string.Join(' ', Days(emptyByDay.Keys))}");
}
if (Option("save") is { } save)
{
    using var f = File.Create(save);
    SaveGame.Save(w, f);
}
return 0;
