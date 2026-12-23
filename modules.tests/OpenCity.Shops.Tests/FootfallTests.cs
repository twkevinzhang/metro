namespace OpenCity.Sim.Tests;

/// <summary>How many customers a place can count on.</summary>
public class FootfallTests
{
    private static readonly int Here = ShopTown.Street(50);

    private static float Expected(ShopTown t, int door, float tax = 0) => t.Malls.Expected(door, tax);

    [Fact]
    public void Demand_IsForStaffThePeopleCanStillProvide()
    {
        Assert.Equal(0, Malls.Demand(0, 0, 0));
        Assert.Equal((1000 * 0.30f - 200) / (30 + 1000 * 0.1f), Malls.Demand(1000, 200, 0));
        Assert.Equal(1 - 0.2f, Malls.Demand(10_000, 0, 0.2f));
        Assert.Equal(-1, Malls.Demand(0, 100, 0));
    }

    [Fact]
    public void NobodyAround_OrNoStreet_NobodyIsExpected()
    {
        var t = new ShopTown();
        t.Settle();
        Assert.Equal((0f, 0), (Expected(t, Here), t.Malls.LevelFor(Here, 0)));
        t.Settle((0, 1000));
        Assert.Equal(0, Expected(t, -1));
        t.SetMinutes(0, 5, 45);
        t.Settle((0, 1000));
        Assert.Equal(0, Expected(t, Here));
    }

    [Fact]
    public void NextDoor_ThreeInTenCome()
    {
        var t = new ShopTown();
        t.SetMinutes(0, 5, 0);
        t.Settle((0, 1000));
        Assert.Equal(300, Expected(t, Here), 3);
        // those without a car cannot get there
        t.SetMinutes(0, 5, 0, carFree: float.PositiveInfinity);
        t.Settle((0, 1000));
        Assert.Equal(210, Expected(t, Here), 3);
    }

    [Theory]
    [InlineData(333, 2)]    // a hair under a hundred customers
    [InlineData(334, 3)]
    [InlineData(16, 0)]
    [InlineData(17, 1)]
    public void Level_IsTheLargestWithEnoughCustomers(int people, int level)
    {
        var t = new ShopTown();
        t.SetMinutes(0, 5, 0);
        t.Settle((0, people));
        Assert.Equal(level, t.Malls.LevelFor(Here, 0));
    }

    [Fact]
    public void HalfwayFromNextDoorToTheLongestTrip_HalfAsManyCome()
    {
        var t = new ShopTown();
        t.SetMinutes(0, 5, 31.5f);
        t.Settle((0, 1000));
        Assert.Equal(150, Expected(t, Here), 2);
    }

    [Fact]
    public void OtherMalls_TakeNobodyAway()
    {
        var t = new ShopTown();
        t.Settle((0, 1000));
        var alone = Expected(t, Here);
        t.Malls.Grew(t.AddMall(50, level: 3));
        t.Settle((0, 1000));
        Assert.Equal(alone, Expected(t, Here));
    }

    [Fact]
    public void Tax_TakesItsShare_ButNeverMoreThanAll()
    {
        var t = new ShopTown();
        t.Settle((0, 1000));
        var usual = Expected(t, Here);
        Assert.Equal(usual * 0.8f, Expected(t, Here, tax: 0.2f), 2);
        Assert.Equal(0, Expected(t, Here, tax: 1.5f));
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 25)]
    public void NewOrLargerMall_HasFullShelves(byte level, int stock)
    {
        var t = new ShopTown();
        var mall = t.Add(ZoneType.Commercial, 50, level);
        t.Malls.Grew(mall);
        Assert.Equal(stock, t[mall].Stock);
    }
}
