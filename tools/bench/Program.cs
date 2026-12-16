using System.Diagnostics;
using OpenCity.Sim;

// Headless balance/perf bench: builds a grid city and reports each game day.
// usage: [days] [size] [--scenario=demo|village|boom|boom-large|metro-good|metro-bad|outside-good|outside-idle|outside-bad|gate-road] [--save=FILE] [--load=FILE]
// The metro scenarios run the boom town for 20 days, then build their line; load a save of `20 --scenario=boom` to skip those.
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
Console.WriteLine($"roads={w.Roads.RoadCellCount} money={w.Budget.Money}");
var sw = new Stopwatch();
var peak = 0;
double worstSecondMs = 0, dayMs = 0;
var metroWaitingPeak = 0;
int crimeSamples = 0, crimesIn = 0, crimesOut = 0, crimesPeak = 0, visitorPeak = 0;
for (var d = 0; d < days && !w.Budget.Bankrupt; d++)
{
    if (scenario.StartsWith("metro-") && w.Clock.Day >= Scenarios.MetroAfterDays && w.Metro.Lines.Count == 0) Scenarios.BuildMetro(w, scenario == "metro-good");
    if (w.Clock.Day >= Scenarios.MetroAfterDays && w.Metro.Lines.Count == 0)
    {
        if (scenario is "outside-good" or "outside-bad") Scenarios.BuildOutsideMetro(w);
        // the one to compare with starts from the same purse
        if (scenario == "outside-idle" && w.Clock.Day == Scenarios.MetroAfterDays) w.Budget.Money = 60_000;
        if (scenario == "gate-road" && w.Clock.Day == Scenarios.MetroAfterDays) Scenarios.BuildGateRoad(w);
    }
    // the platforms are full by now: a player who follows the line adds trains
    if (scenario == "metro-good" && w.Clock.Day == Scenarios.MetroAfterDays + 5) w.SetMetroTrains(w.Metro.Lines[^1].Id, 6);
    for (var t = 0; t < 72000; t += 50)
    {
        sw.Restart();
        for (var i = 0; i < 50; i++)
        {
            w.Step();
            peak = Math.Max(peak, w.Traffic.Count);
        }
        if (t % 500 == 0)
        {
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
    var lv = w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).Select(b => b!.LandValue).DefaultIfEmpty(0).Average();
    Console.WriteLine($"day {w.Clock.Day}: trash={w.Buildings.Count(b => b is { TrashPile: true })} sewered={w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Sewered: true })} trucks={w.GarbageTrucksOut} bus={w.Buses.RidersYesterday}/{w.BusesOut} gaveup={w.BusRidersGaveUp} metro={w.Metro.RidersYesterday} pop={w.Population} jobs={w.Jobs} emp={w.Employed} unemp={w.Unemployed} ext={w.ExternalWorkers} bld={bld} aband={aband} L3={w.Buildings.Count(b => b is { Level: 3 })} " +
                      $"peakCars={peak} money={w.Budget.Money} in={w.Budget.LastIncome} out={w.Budget.LastExpense} R/C/I={w.DemandR:F2}/{w.DemandC:F2}/{w.DemandI:F2} lv={lv:F2} pspare={w.PowerSpare} trees={w.Traffic.Paths.TreesBuilt} worst1x-sec={worstSecondMs:F0}ms day-total={dayMs:F0}ms");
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
    peak = 0;
    Console.Out.Flush();
    metroWaitingPeak = 0;
    worstSecondMs = dayMs = 0;
    crimeSamples = crimesIn = crimesOut = crimesPeak = visitorPeak = 0;
}
if (Option("save") is { } save)
{
    using var f = File.Create(save);
    SaveGame.Save(w, f);
}
