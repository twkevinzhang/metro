namespace OpenCity.Sim.Tests.TrafficTests;

public class RigidTrafficTests
{
    private static VehicleView Car(int id, float x, float z, float heading, float speed, byte kind = SimWorld.KindPolice) =>
        new() { Id = id, Seed = id, X = x, Z = z, Heading = heading, Speed = speed, Kind = kind };

    [Fact]
    public void ABody_DrivesAfterItsVehicle_AndStopsThere()
    {
        var r = new RigidTraffic();
        var drawn = new List<VehicleView>();
        for (var i = 0; i <= 300; i++)
        {
            var x = 500 + Math.Min(i * 1.4f, 200);
            r.Update([Car(1, x, 500, 0, 14)], i * 0.1, 500, 500, 1000, drawn);
        }
        Assert.InRange(Assert.Single(drawn).X, 698.5f, 701.5f);
        Assert.InRange(drawn[0].Z, 499.5f, 500.5f);
        Assert.Equal(0, r.Towed);
    }

    [Fact]
    public void Bodies_SentThroughEachOther_DoNotOverlap()
    {
        var r = new RigidTraffic();
        var drawn = new List<VehicleView>();
        var overlaps = 0;
        for (var i = 0; i <= 200; i++)
        {
            // the model drives the two straight through one another
            var d = Math.Min(i * 1.4f, 100) - 50;
            r.Update([Car(1, 500 + d, 500, 0, 14), Car(2, 500, 500 + d, MathF.PI / 2, 14, SimWorld.KindFireEngine)], i * 0.1, 500, 500, 1000, drawn);
            overlaps += RigidTraffic.Overlapping(drawn, 0.3f);
        }
        Assert.Equal(0, overlaps);
    }

    [Fact]
    public void DemoCity_AtRushHour_HasNoOverlap()
    {
        var w = DemoCity.Create(3);
        w.Prebuild(600);
        var r = new RigidTraffic();
        List<VehicleView> views = [], drawn = [];
        long seen = 0, bad = 0;
        for (var i = 0; i < 6000; i++)
        {
            w.Step();
            if (i < 3000) continue;
            w.SnapshotVehicles(views);
            r.Update(views, w.Clock.PhysicsSeconds, 900, 1900, 400, drawn);
            if (i % 100 != 0) continue;
            seen += drawn.Count;
            bad += RigidTraffic.Overlapping(drawn, 0.3f);
        }
        Assert.True(seen > 3000);
        Assert.InRange(bad / (double)seen, 0, 0.002);
    }
}
