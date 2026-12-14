using System.Diagnostics;
using OpenCity.Sim;

// Headless balance/perf bench: builds a grid city and reports each game day.
var days = args.Length > 0 ? int.Parse(args[0]) : 6;
var size = args.Length > 1 ? int.Parse(args[1]) : 40;
var w = SimWorld.CreateNew(42);
w.Budget.Money = 10_000_000;
var y0 = Grid.Size / 2 - size / 2;
var x0 = 28;
// arterials every 10 cells (4 lanes), local streets every 5 (2 lanes)
for (var k = 0; k <= size; k += 5)
{
    byte lanes = k % 10 == 0 ? (byte)4 : (byte)2;
    w.PlaceRoad(new(x0, y0 + k), new(x0 + size, y0 + k), lanes);
    w.PlaceRoad(new(x0 + k, y0), new(x0 + k, y0 + size), lanes);
}
w.PlaceRoad(new(27, Grid.Size / 2), new(x0, Grid.Size / 2), 4);
for (var by = 0; by < size; by += 5)
for (var bx = 0; bx < size; bx += 5)
{
    var zone = ((bx + by) / 5 % 3) switch { 0 => ZoneType.Residential, 1 => ZoneType.Commercial, _ => ZoneType.Industrial };
    if ((bx / 5 + by / 5) % 3 == 0) zone = ZoneType.Residential;
    w.PaintZone(new(x0 + bx + 1, y0 + by + 1), new(x0 + bx + 4, y0 + by + 4), zone);
}
// utilities: one plant + pump per 10x10 block corner
var n = 0;
for (var k = 0; k < size; k += 10)
{
    w.PlaceUtility(new(x0 + k + 1, y0 + 1), BuildingKind.PowerPlant);
    w.PlaceUtility(new(x0 + k + 3, y0 + 1), BuildingKind.WaterPump);
    n++;
}
w.Budget.Money = 100_000;
Console.WriteLine($"roads={w.Roads.RoadCellCount} utilities={n * 2} money={w.Budget.Money}");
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
    Console.WriteLine($"day {w.Clock.Day}: pop={w.Population} jobs={w.Jobs} emp={w.Employed} unemp={w.Unemployed} ext={w.ExternalWorkers} bld={bld} aband={aband} L3={w.Buildings.Count(b => b is { Level: 3 })} " +
                      $"peakCars={peak} money={w.Budget.Money} in={w.Budget.LastIncome} out={w.Budget.LastExpense} R/C/I={w.DemandR:F2}/{w.DemandC:F2}/{w.DemandI:F2} lv={lv:F2} pspare={w.PowerSpare} trees={w.Traffic.Paths.TreesBuilt} worst1x-sec={worstSecondMs:F0}ms");
    peak = 0;
    worstSecondMs = 0;
}
