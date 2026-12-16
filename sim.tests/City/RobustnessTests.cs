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
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(60, y), 4);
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

    [Fact]
    public void AllIndustryTaxesAtTwenty_CityShrinksWithoutBreaking()
    {
        var w = DemoCity.Create(42, 20);
        for (var i = 0; i < 72000 * 2; i++) w.Step();
        var peak = w.Population; // those already on their way still arrive after the taxes went up
        int Firms() => w.Buildings.Count(b => b is { Abandoned: false } && b.Industry != IndustryKind.None);
        var firms = Firms();
        foreach (var k in IndustrySpecs.All) w.Budget.SetIndustryTax(k, 20);
        var settled = 0;
        for (var i = 0; i < 72000 * 20; i++)
        {
            w.Step();
            peak = Math.Max(peak, w.Population);
            if (i == 72000 * 15) settled = w.Population; // the jobless have moved away by now
        }
        Assert.True(firms > 20);
        Assert.Equal(0, Firms());
        Assert.InRange(settled, 0, peak * 95 / 100);
        Assert.True(w.Population <= settled, $"{settled} grew to {w.Population}: shops alone must not draw people in");
        Assert.True(w.Unemployed >= 0);
        Assert.All(w.Buildings, b => Assert.True(b is null || b.Occupants >= 0));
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
