using System.Diagnostics;
using OpenCity.Sim;

// Headless balance/perf bench: builds a grid city and reports each game day.
var days = args.Length > 0 ? int.Parse(args[0]) : 6;
var size = args.Length > 1 ? int.Parse(args[1]) : 40;
var w = DemoCity.Create(42, size);
Console.WriteLine($"roads={w.Roads.RoadCellCount} money={w.Budget.Money}");
var sw = new Stopwatch();
var peak = 0;
double worstSecondMs = 0;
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
        worstSecondMs = Math.Max(worstSecondMs, sw.Elapsed.TotalMilliseconds);
    }
    var bld = w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned });
    var aband = w.Buildings.Count(b => b is { Abandoned: true });
    var lv = w.Buildings.Where(b => b is { Zone: ZoneType.Residential }).Select(b => b!.LandValue).DefaultIfEmpty(0).Average();
    Console.WriteLine($"day {w.Clock.Day}: trash={w.Buildings.Count(b => b is { TrashPile: true })} sewered={w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Sewered: true })} trucks={w.GarbageTrucksOut} bus={w.Buses.RidersYesterday}/{w.BusesOut} gaveup={w.BusRidersGaveUp} metro={w.Metro.RidersYesterday} pop={w.Population} jobs={w.Jobs} emp={w.Employed} unemp={w.Unemployed} ext={w.ExternalWorkers} bld={bld} aband={aband} L3={w.Buildings.Count(b => b is { Level: 3 })} " +
                      $"peakCars={peak} money={w.Budget.Money} in={w.Budget.LastIncome} out={w.Budget.LastExpense} R/C/I={w.DemandR:F2}/{w.DemandC:F2}/{w.DemandI:F2} lv={lv:F2} pspare={w.PowerSpare} trees={w.Traffic.Paths.TreesBuilt} worst1x-sec={worstSecondMs:F0}ms");
    peak = 0;
    worstSecondMs = 0;
}
