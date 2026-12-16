using OpenCity.Sim;
using Xunit.Abstractions;

namespace OpenCity.Sim.Tests.TrafficTests;

/// <summary>Vehicles are solid: the bodies that are drawn must not run through each other.</summary>
public class OverlapTests(ITestOutputHelper log)
{
    private static readonly List<VehicleView> Views = [];

    /// <summary>How deep two bodies reach into each other along the axis that separates them best; 0 when they are apart.</summary>
    private static float Depth(VehicleView a, VehicleView b)
    {
        var depth = float.PositiveInfinity;
        foreach (var h in new[] { a.Heading, b.Heading })
            foreach (var side in new[] { 0f, MathF.PI / 2 })
            {
                float ax = MathF.Cos(h + side), az = MathF.Sin(h + side);
                float Reach(VehicleView v)
                {
                    float c = MathF.Abs(MathF.Cos(v.Heading) * ax + MathF.Sin(v.Heading) * az), s = MathF.Abs(-MathF.Sin(v.Heading) * ax + MathF.Cos(v.Heading) * az);
                    return Traffic.LengthOf(v.Kind) / 2 * c + Traffic.WidthOf(v.Kind) / 2 * s;
                }
                var apart = MathF.Abs((a.X - b.X) * ax + (a.Z - b.Z) * az);
                depth = MathF.Min(depth, Reach(a) + Reach(b) - apart);
            }
        return MathF.Max(0, depth);
    }

    private static IEnumerable<(VehicleView a, VehicleView b, float depth)> Crashes(List<VehicleView> views)
    {
        var byX = views.OrderBy(v => v.X).ToArray();
        for (var i = 0; i < byX.Length; i++)
            for (var j = i + 1; j < byX.Length && byX[j].X - byX[i].X < 13; j++)
                if (MathF.Abs(byX[j].Z - byX[i].Z) < 13 && Depth(byX[i], byX[j]) is > 0.15f and var d) yield return (byX[i], byX[j], d);
    }

    private static bool Alike(VehicleView a, VehicleView b) => MathF.Cos(a.Heading - b.Heading) > 0.9f;

    [Fact]
    public void Jam_OfTrucksAndBuses_StandsBumperToBumperWithoutTouching()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Traffic.OnArrive = (_, _, _) => { };
        w.PlaceRoad(new(10, 10), new(30, 10), 4);
        w.PlaceRoad(new(30, 5), new(30, 15), 2);
        double now = 0;
        for (var i = 0; i < 160; i++)
            w.Traffic.Spawn(Grid.Index(10 + i % 12, 10), Grid.Index(30, i % 2 == 0 ? 5 : 15), i, (byte)(i % 5 == 0 ? SimWorld.KindBus : i % 2 == 0 ? SimWorld.KindTruck : SimWorld.KindCar), now);
        for (var k = 0; k < 900; k++)
        {
            now += SimClock.PhysicsPerTick;
            w.Traffic.Step(now, (float)SimClock.PhysicsPerTick);
            if (k % 10 != 0) continue;
            w.Traffic.Snapshot(Views);
            foreach (var (a, b, d) in Crashes(Views))
                if (Alike(a, b)) Assert.Fail($"step {k}: kinds {a.Kind}/{b.Kind} run {d:0.0} m into each other at ({a.X:0},{a.Z:0}) ({b.X:0},{b.Z:0})");
        }
    }

    [Fact]
    public void RushHour_InTheSampleCity_HardlyAnyVehicleTouchesAnother()
    {
        var w = DemoCity.Create(3);
        int cars = 0, alike = 0, crossing = 0;
        var kinds = new Dictionary<string, int>();
        for (var t = 0; t < 72000 + 12000; t++)
        {
            w.Step();
            if (t < 72000 || t % 600 != 0) continue;
            w.SnapshotVehicles(Views);
            cars += Views.Count;
            foreach (var (a, b, _) in Crashes(Views))
            {
                if (Alike(a, b)) alike++; else crossing++;
                var key = (Alike(a, b) ? "same " : MathF.Cos(a.Heading - b.Heading) < -0.9f ? "facing " : "cross ") + (a.Speed < 0.3f || b.Speed < 0.3f ? "stuck " : "") + Math.Min(a.Kind, b.Kind) + "/" + Math.Max(a.Kind, b.Kind);
                kinds[key] = kinds.GetValueOrDefault(key) + 1;
            }
        }
        log.WriteLine($"OVERLAP vehicles={cars} same={alike} crossing={crossing} {string.Join(' ', kinds.OrderByDescending(k => k.Value).Take(12).Select(k => $"[{k.Key}]={k.Value}"))}");
        Assert.True(alike < cars * 0.004, $"{alike} of {cars} vehicles run into one going the same way");
        Assert.True(crossing < cars * 0.01, $"{crossing} of {cars} vehicles run into one crossing their way");
    }
}
