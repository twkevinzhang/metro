using System.Diagnostics;
using OpenCity.Sim;

// Headless balance/perf bench: builds a grid city and reports each game day.
// usage: [days] [size] [--scenario=demo|village|boom|boom-large]
var numbers = args.Where(a => !a.StartsWith("--")).ToArray();
var days = numbers.Length > 0 ? int.Parse(numbers[0]) : 6;
var size = numbers.Length > 1 ? int.Parse(numbers[1]) : 40;
var scenario = args.FirstOrDefault(a => a.StartsWith("--scenario="))?["--scenario=".Length..] ?? "demo";
var w = Scenarios.Create(scenario, size);
Console.WriteLine($"roads={w.Roads.RoadCellCount} money={w.Budget.Money}");
var sw = new Stopwatch();
var peak = 0;
double worstSecondMs = 0;
var metroWaitingPeak = 0;
int crimeSamples = 0, crimesIn = 0, crimesOut = 0, crimesPeak = 0, visitorPeak = 0;
for (var d = 0; d < days; d++)
{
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
    }
    var bld = w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned });
    var aband = w.Buildings.Count(b => b is { Abandoned: true });
    var lv = w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).Select(b => b!.LandValue).DefaultIfEmpty(0).Average();
    Console.WriteLine($"day {w.Clock.Day}: trash={w.Buildings.Count(b => b is { TrashPile: true })} sewered={w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Sewered: true })} trucks={w.GarbageTrucksOut} bus={w.Buses.RidersYesterday}/{w.BusesOut} gaveup={w.BusRidersGaveUp} metro={w.Metro.RidersYesterday} pop={w.Population} jobs={w.Jobs} emp={w.Employed} unemp={w.Unemployed} ext={w.ExternalWorkers} bld={bld} aband={aband} L3={w.Buildings.Count(b => b is { Level: 3 })} " +
                      $"peakCars={peak} money={w.Budget.Money} in={w.Budget.LastIncome} out={w.Budget.LastExpense} R/C/I={w.DemandR:F2}/{w.DemandC:F2}/{w.DemandI:F2} lv={lv:F2} pspare={w.PowerSpare} trees={w.Traffic.Paths.TreesBuilt} worst1x-sec={worstSecondMs:F0}ms");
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
    peak = 0;
    Console.Out.Flush();
    metroWaitingPeak = 0;
    worstSecondMs = 0;
    crimeSamples = crimesIn = crimesOut = crimesPeak = visitorPeak = 0;
}
