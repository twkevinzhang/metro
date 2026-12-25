using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class RobustnessTests
{
    [Fact]
    public void AbandonedBuildings_StandUntilThePlayerPullsThemDown()
    {
        // utilities removed: every building goes bad and is given up on the fourth night; nothing comes down by itself
        var w = SimWorld.CreateNew(11);
        w.Budget.Money = 1_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(60, y), 4);
        w.PlaceUtility(new(58, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(56, y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(30, y - 1), new(50, y - 1), ZoneType.Residential);
        for (var i = 0; i < SimWorld.CityStepTicks * 40; i++) w.Step();
        Assert.True(w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned }) > 0);
        w.Bulldoze(new(56, y + 1), new(59, y + 2));
        for (var i = 0; i < 72000 * 3; i++) w.Step();
        Assert.Equal(0, w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Abandoned: true }));
        for (var i = 0; i < 72000 * 6; i++) w.Step();
        var derelict = w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned, Abandoned: true });
        Assert.True(derelict > 0);
        Assert.Equal(derelict, w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned }));
        w.Bulldoze(new(30, y - 1), new(50, y - 1));
        Assert.Equal(0, w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned }));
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

    [Fact]
    public void DemoCity_HasTwoIndustryKinds_AndStaysSolvent()
    {
        var w = DemoCity.Create(42, 20);
        Assert.Contains(IndustryKind.Manufacturing, w.Industry);
        Assert.Contains(IndustryKind.Logistics, w.Industry);
        for (var i = 0; i < 72000 * 4; i++) w.Step();
        Assert.Contains(w.Buildings, b => b is { Industry: IndustryKind.Logistics, Occupants: > 0 });
        Assert.False(w.Budget.Bankrupt);
        Assert.True(w.Budget.LastIncome > w.Budget.LastExpense);
    }
}
