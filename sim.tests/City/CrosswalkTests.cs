namespace OpenCity.Sim.Tests.City;

/// <summary>Crosswalks the player lays and takes away, and what they do to those who walk and those who drive.</summary>
public class CrosswalkTests
{
    private const int Y = 40;

    private static SimWorld Street(byte lanes = 2)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        w.PlaceRoad(new(20, Y), new(60, Y), lanes);
        return w;
    }

    private static int[] Midway(SimWorld w) => [.. Enumerable.Range(0, Grid.CellCount).Where(w.Crossings.Midway)];

    [Fact]
    public void LaidTakenAwaySavedAndLoaded()
    {
        var w = Street();
        var auto = Midway(w);
        var gone = Grid.FromIndex(auto[1]);
        var laid = Grid.FromIndex(auto[3]) + new Int2(1, 0);
        var money = w.Budget.Money;
        Assert.True(w.ToggleCrosswalk(laid));
        Assert.Equal(money - SimWorld.CrosswalkCost, w.Budget.Money);
        Assert.True(w.ToggleCrosswalk(gone));
        Assert.Equal(money - SimWorld.CrosswalkCost, w.Budget.Money);
        using var s = new MemoryStream();
        SaveGame.Save(w, s);
        s.Position = 0;
        var loaded = SaveGame.Load(s);
        Assert.Contains(Grid.Index(laid), Midway(loaded));
        Assert.DoesNotContain(Grid.Index(gone), Midway(loaded));
        Assert.Equal(Midway(w), Midway(loaded));
    }

    [Fact]
    public void WhereNoneCanBe_ItSaysWhy()
    {
        var w = Street();
        w.PlaceRoad(new(40, Y - 5), new(40, Y + 5), 2);
        Assert.True(w.ToggleBusStop(new(30, Y)));
        Assert.Equal(Obstacle.NoRoad, w.WhyNoCrosswalk(new(30, Y + 1)));
        Assert.Equal(Obstacle.Junction, w.WhyNoCrosswalk(new(40, Y)));
        Assert.Equal(Obstacle.BusStop, w.WhyNoCrosswalk(new(30, Y)));
        Assert.Equal(Obstacle.Corner, w.WhyNoCrosswalk(new(20, Y)));
        Assert.False(w.ToggleCrosswalk(new(30, Y)));
    }

    [Fact]
    public void TheBulldozer_TakesTheCrosswalkFirst_ThenTheStreet()
    {
        var w = Street();
        var at = Grid.FromIndex(Midway(w)[2]);
        w.Bulldoze(at, at, new Scope(Roads: true), byHand: true);
        Assert.True(w.Roads.IsRoad(at));
        Assert.False(w.Crossings.Midway(Grid.Index(at)));
        w.Bulldoze(at, at, new Scope(Roads: true), byHand: true);
        Assert.False(w.Roads.IsRoad(at));
    }

    [Theory]
    [InlineData((byte)2)]
    [InlineData((byte)6)]
    public void ACarStopsForSomebodyOnFoot_ThenDrivesOn(byte lanes)
    {
        var w = Street(lanes);
        var at = Grid.FromIndex(Midway(w)[3]);
        var middle = (at.X + 0.5f) * Grid.CellMeters;
        w.Traffic.Spawn(Grid.Index(20, Y), Grid.Index(60, Y), 1, 0, 0);
        var views = new List<VehicleView>();
        double now = 0, across = 0;
        var (stood, front) = (0, 0f);
        for (var i = 0; i < 2000; i++)
        {
            now += SimClock.PhysicsPerTick;
            w.Traffic.Step(now, (float)SimClock.PhysicsPerTick);
            w.Traffic.Snapshot(views);
            if (views.Count == 0 && i > 50) break;
            if (views.Count == 0) continue;
            var x = views[0].X;
            if (across == 0 && x > middle - 45) w.Traffic.LetAcross(Grid.Index(at), now, across = now + 12);
            if (across == 0 || now >= across) continue;
            front = Math.Max(front, x);
            if (views[0].Speed < 0.1f) stood++;
        }
        Assert.InRange(front, middle - 10, middle - 2.5f);
        Assert.True(stood > 10, $"stood {stood}");
        Assert.Equal(0, w.Traffic.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACrowdWithoutEnd_HoldsTheCarsBack_ButLetsThemThrough(bool leap)
    {
        int Arrived(bool crowd)
        {
            var w = Street();
            // beyond a junction, where the leap reckons how many get through
            w.PlaceRoad(new(50, Y - 5), new(50, Y + 5), 2);
            var there = 0;
            w.Traffic.OnArrive = (_, failed, _) => there += failed ? 0 : 1;
            var cell = Midway(w).First(c => Grid.FromIndex(c) is { Y: Y, X: > 40 and < 50 });
            if (leap) w.Traffic.BeginLeap(0);
            for (var i = 1; i <= 1500; i++)
            {
                var now = i * SimClock.PhysicsPerTick;
                if (i % 5 == 0 && i < 2000) w.Traffic.Spawn(Grid.Index(20 + i % 20, Y), Grid.Index(60, Y), i, 0, now);
                if (crowd && i % 10 == 0) w.Traffic.LetAcross(cell, now, now + 9);
                w.Traffic.Step(now, (float)SimClock.PhysicsPerTick);
            }
            return there;
        }
        var (free, held) = (Arrived(false), Arrived(true));
        Assert.True(held < free * 0.9, $"{held} of {free}");
        Assert.True(held > free * 0.15, $"{held} of {free}");
    }
}
