namespace OpenCity.Sim.Tests;

/// <summary>How many customers a place can count on.</summary>
public class FootfallTests
{
    private static readonly int Here = ShopTown.Street(50);

    private static float Expected(ShopTown t, int door, float tax = 0, bool stands = false) => t.Malls.Expected(door, stands, tax);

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
        Assert.Equal((0f, 0), (Expected(t, Here), t.Malls.LevelFor(Here, false, 0)));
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
        Assert.Equal(301.5f, Expected(t, Here), 1);
        // those without a car cannot get there
        t.SetMinutes(0, 5, 0, carFree: float.PositiveInfinity);
        t.Settle((0, 1000));
        Assert.Equal(211.05f, Expected(t, Here), 1);
    }

    [Theory]
    [InlineData(331, 2)]    // a hair under a hundred customers
    [InlineData(332, 3)]
    [InlineData(16, 0)]
    [InlineData(17, 1)]
    public void Level_IsTheLargestWithEnoughCustomers(int people, int level)
    {
        var t = new ShopTown();
        t.SetMinutes(0, 5, 0);
        t.Settle((0, people));
        Assert.Equal(level, t.Malls.LevelFor(Here, false, 0));
    }

    [Fact]
    public void HalfwayFromNextDoorToTheLongestTrip_HalfAsManyCome()
    {
        var t = new ShopTown();
        t.SetMinutes(0, 5, 31.5f);
        t.Settle((0, 1000));
        Assert.Equal(150.75f, Expected(t, Here), 1);
    }

    /// <summary>The first few malls bring more people out; once everybody goes daily, they share them.</summary>
    [Fact]
    public void ManyMalls_ShareThoseWhoGoOnceADay()
    {
        var t = new ShopTown();
        t.SetMinutes(0, 5, 0);
        t.AddMall(50);
        t.Settle((0, 1000));
        Assert.Equal(301.5f, Expected(t, Here, stands: true), 1);
        Assert.Equal(301.5f, Expected(t, Here), 1);
        for (var x = 51; x < 55; x++) t.AddMall(x);
        for (var x = 45; x < 50; x++) t.AddMall(x);
        t.SetMinutes(0, 4, 0);
        t.Settle((0, 1000));
        Assert.Equal(100, Expected(t, Here, stands: true), 1);
        Assert.Equal(1000 / 11f, Expected(t, Here), 1);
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
    [InlineData(1, 15)]
    [InlineData(2, 75)]
    public void NewOrLargerMall_HasFullShelves(byte level, int stock)
    {
        var t = new ShopTown();
        var mall = t.Add(ZoneType.Commercial, 50, level);
        t.Malls.Grew(mall);
        Assert.Equal(stock, t[mall].Stock);
    }
}
