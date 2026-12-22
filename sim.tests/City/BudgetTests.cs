using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class BudgetTests
{
    [Fact]
    public void HigherTax_LowersDemand()
    {
        var w = SimWorld.CreateNew(1);
        w.Budget.Money = 1_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(40, y), 4);
        for (var i = 0; i < SimWorld.CityStepTicks; i++) w.Step();
        var r0 = w.DemandR;
        w.Budget.SetTax(ZoneType.Residential, 20);
        for (var i = 0; i < SimWorld.CityStepTicks; i++) w.Step();
        Assert.True(w.DemandR < r0);
    }
}
