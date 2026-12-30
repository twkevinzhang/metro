namespace OpenCity.Sim.Tests;

public class BustleTests
{
    [Theory]
    [InlineData(8, 0, true)]
    [InlineData(-3, 5, true)]
    [InlineData(9, 0, false)]
    [InlineData(4, -5, false)]
    public void PeopleCount_AsFarAsTheyWalkToAStation(int dx, int dy, bool near)
    {
        var bustle = new Bustle();
        bustle.Add(new(50, 50), 300);
        Assert.Equal(near ? 300 : 0, bustle.Around(Grid.Index(50 + dx, 50 + dy)));
    }

    [Fact]
    public void Places_AddUp_ThemselvesIncluded_AlsoAtTheEdgeOfTheMap()
    {
        var bustle = new Bustle();
        bustle.Add(new(0, 0), 300);
        bustle.Add(new(3, 0), 200);
        bustle.Add(new(Grid.Size - 1, Grid.Size - 1), 70);
        Assert.Equal(500, bustle.Around(0));
        Assert.Equal(70, bustle.Around(Grid.CellCount - 1));
        bustle.Clear();
        Assert.Equal(0, bustle.Around(0));
    }

    [Theory]
    [InlineData(1, 0, UpgradeNeed.None)]
    [InlineData(2, 499, UpgradeNeed.Bustle)]
    [InlineData(2, 500, UpgradeNeed.None)]
    [InlineData(3, 0, UpgradeNeed.None)]
    public void OnlyTheThirdLevel_AsksForPeopleAround(int level, int around, UpgradeNeed need) =>
        Assert.Equal(need, UpgradeRules.Lacks(level, around, LandSpecs.BustleNeeded));
}
