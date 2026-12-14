using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class RobustnessTests
{
    [Fact]
    public void AbandonedBuildings_AreDemolished_WithoutCrashing()
    {
        // utilities removed: every building goes bad, gets abandoned, then demolished
        var w = SimWorld.CreateNew(11);
        w.Budget.Money = 1_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(27, y), new(60, y), 4);
        w.PlaceUtility(new(58, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(56, y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(30, y - 1), new(50, y - 1), ZoneType.Residential);
        for (var i = 0; i < SimWorld.CityStepTicks * 40; i++) w.Step();
        Assert.True(w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned }) > 0);
        w.Bulldoze(new(56, y + 1), new(59, y + 2));
        for (var i = 0; i < 72000 * 9; i++) w.Step();
        Assert.Equal(0, w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Abandoned: true }));
    }

    [Fact]
    public void ReusedResidentSlot_IgnoresPreviousOwnersArrival()
    {
        var p = new Residents();
        var r = p.Add(0, -1, 400, 1000);
        var oldToken = p.Token(r);
        p.Remove(r);
        var r2 = p.Add(1, -1, 400, 1000);
        Assert.Equal(r, r2);
        Assert.False(p.TryResolve(oldToken, out _));
        Assert.True(p.TryResolve(p.Token(r2), out var back));
        Assert.Equal(r2, back);
    }

    private sealed class Boom : ISimCommand
    {
        public void Apply(SimWorld w) => throw new InvalidOperationException("boom");
    }

    [Fact]
    public void Host_SurvivesFailingCommand()
    {
        var h = new SimHost(SimWorld.CreateEmpty(1));
        h.Enqueue(new Boom());
        Assert.Equal(10, h.Pump(0.2));
        Assert.NotNull(h.LastError);
    }
}
