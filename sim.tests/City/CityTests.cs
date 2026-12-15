using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class CityTests
{
    private static void Ticks(SimWorld w, int n)
    {
        for (var i = 0; i < n; i++) w.Step();
    }

    /// <summary>Highway + a street with power and water at the end.</summary>
    private static SimWorld Town()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.Money = 1_000_000;
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(60, y), 4);
        w.PlaceUtility(new(58, y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(56, y + 1), BuildingKind.WaterPump);
        return w;
    }

    [Fact]
    public void EmptyZone_WithoutRoad_DoesNotGrow()
    {
        var w = Town();
        w.PaintZone(new(40, 40), new(45, 45), ZoneType.Residential);
        Ticks(w, SimWorld.CityStepTicks * 20);
        Assert.Equal(-1, w.BuildingAt[Grid.Index(42, 42)]);
    }

    [Fact]
    public void Zone_WithRoadAndUtilities_GrowsWhenDemandPositive()
    {
        var w = Town();
        var y = Grid.Size / 2;
        w.PaintZone(new(30, y - 1), new(50, y - 1), ZoneType.Residential);
        Ticks(w, SimWorld.CityStepTicks * 30);
        Assert.True(w.Buildings.Count(b => b is { Zone: ZoneType.Residential }) > 5);
        Assert.True(w.Population > 0);
    }

    [Fact]
    public void NoPower_NoGrowth()
    {
        var w = SimWorld.CreateNew(3);
        var y = Grid.Size / 2;
        w.PlaceRoad(new(SimWorld.StreetEndX, y), new(60, y), 4);
        w.PlaceUtility(new(56, y + 1), BuildingKind.WaterPump);
        w.PaintZone(new(30, y - 1), new(50, y - 1), ZoneType.Residential);
        Ticks(w, SimWorld.CityStepTicks * 30);
        Assert.Equal(0, w.Buildings.Count(b => b is { Kind: BuildingKind.Zoned }));
    }

    [Fact]
    public void ResidentialDemand_RisesWhenJobsExceedWorkers()
    {
        var w = Town();
        var y = Grid.Size / 2;
        w.PaintZone(new(30, y + 1), new(50, y + 1), ZoneType.Industrial);
        Ticks(w, SimWorld.CityStepTicks * 30);
        Assert.True(w.Jobs > 0);
        Assert.True(w.DemandR > 0.3f, $"R={w.DemandR}");
    }

    [Fact]
    public void Commuters_DriveToWork_AndCityEarns()
    {
        var w = Town();
        var y = Grid.Size / 2;
        w.PaintZone(new(30, y - 1), new(54, y - 1), ZoneType.Residential);
        w.PaintZone(new(30, y + 1), new(50, y + 1), ZoneType.Industrial);
        w.PaintZone(new(30, y - 2), new(54, y - 2), ZoneType.Commercial);
        var startMoney = w.Budget.Money;
        var sawCars = 0;
        for (var i = 0; i < 72000 * 3; i++)
        {
            w.Step();
            sawCars = Math.Max(sawCars, w.Traffic.Count);
        }
        Assert.True(w.Employed > 0, "nobody employed");
        Assert.True(sawCars > 10, $"peak cars {sawCars}");
        Assert.True(w.Budget.DailyHistory.Count == 3);
        Assert.True(w.Budget.LastIncome > 0);
    }

    [Fact]
    public void Bulldozed_Building_RemovesResidents()
    {
        var w = Town();
        var y = Grid.Size / 2;
        w.PaintZone(new(30, y - 1), new(50, y - 1), ZoneType.Residential);
        Ticks(w, SimWorld.CityStepTicks * 30);
        var before = w.People.AliveCount;
        Assert.True(before > 0);
        w.Bulldoze(new(30, y - 1), new(50, y - 1));
        Assert.Equal(0, w.People.AliveCount);
    }
}
