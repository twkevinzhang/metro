namespace OpenCity.Sim.Tests;

/// <summary>How many customers a place can count on.</summary>
public class FootfallTests
{
    private static readonly int Here = ShopTown.Street(50);

    private static float Expected(ShopTown t, int door, int level, int instead = -1, float tax = 0) => t.Malls.Expected(door, level, instead, tax);

    [Fact]
    public void Demand_IsForShoppersWithoutAMall()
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
        Assert.Equal((0f, 0), (Expected(t, Here, 1), t.Malls.LevelFor(Here, -1, 0)));
        t.Settle((0, 1000));
        Assert.Equal(0, Expected(t, -1, 1));
        t.SetMinutes(0, 5, 46);
        t.Settle((0, 1000));
        Assert.Equal(0, Expected(t, Here, 1));
    }

    [Fact]
    public void AloneInTown_ThreeInTenCome()
    {
        var t = new ShopTown();
        t.Settle((0, 1000));
        Assert.Equal(300, Expected(t, Here, 1), 3);
        // those without a car cannot get there
        t.SetMinutes(0, 5, 5, carFree: float.PositiveInfinity);
        t.Settle((0, 1000));
        Assert.Equal(210, Expected(t, Here, 1), 3);
    }

    [Theory]
    [InlineData(333, 2)]    // a hair under a hundred customers
    [InlineData(334, 3)]
    [InlineData(16, 0)]
    [InlineData(17, 1)]
    public void Level_IsTheLargestWithEnoughCustomers(int people, int level)
    {
        var t = new ShopTown();
        t.Settle((0, people));
        Assert.Equal(level, t.Malls.LevelFor(Here, -1, 0));
    }

    [Fact]
    public void RivalsShareTheCustomers_UnlessItTakesTheirPlace()
    {
        var t = new ShopTown();
        var rival = t.AddMall(50, level: 2);
        t.Settle((0, 1000));
        Assert.Equal(150, Expected(t, Here, 2), 2);
        Assert.Equal(300, Expected(t, Here, 2, instead: rival), 2);
        Assert.Equal(240, Expected(t, Here, 3), 2);     // eighty jobs against twenty
    }

    [Fact]
    public void Tax_TakesItsShare_ButNeverMoreThanAll()
    {
        var t = new ShopTown();
        t.Settle((0, 1000));
        var usual = Expected(t, Here, 1);
        Assert.Equal(usual * 0.8f, Expected(t, Here, 1, tax: 0.2f), 2);
        Assert.Equal(0, Expected(t, Here, 1, tax: 1.5f));
    }

    [Fact]
    public void NewMall_CountsAtOnce()
    {
        var t = new ShopTown();
        t.Settle((0, 1000));
        Assert.Equal(300, Expected(t, Here, 1), 2);
        var first = t.Add(ZoneType.Commercial, 50);
        t.Malls.Grew(first);
        Assert.Equal(5, t[first].Stock);
        Assert.Equal(150, Expected(t, Here, 1), 2);
        // it grows: only the jobs it did not have yet come on top
        t.All[first]!.Level = 2;
        t.Malls.Grew(first);
        Assert.Equal(25, t[first].Stock);
        Assert.Equal(300 * 4 / 24f, Expected(t, Here, 1), 2);
        t.All[first]!.Level = 1;
        t.Malls.Shrunk(first);
        Assert.Equal(150, Expected(t, Here, 1), 2);
    }

    [Fact]
    public void ThoseTurnedAwayYesterday_WaitForOneNewcomerOnly()
    {
        var t = new ShopTown();
        var full = t.AddMall(60, level: 3);
        t.Settle((0, 100));
        t[full].CustomersBound = 150;
        for (var i = 0; i < 10; i++) Assert.Equal(-1, t.Malls.Pick(ShopTown.Street(5), false, new Dice(0)));
        var share = 30 * 4 / 84f;
        Assert.Equal(share, Expected(t, Here, 1), 3);
        t.Malls.StartDay();
        t.Settle((0, 100));
        // twenty-one of the thirty shoppers drive, and ten of them come whatever the big one offers
        Assert.Equal(20 * 4 / 84f + 10, Expected(t, Here, 1), 3);

        var newcomer = t.AddMall(50);
        t.Malls.Grew(newcomer);     // room for five
        Assert.Equal(25 * 4 / 88f + 5, Expected(t, Here, 1), 3);
        t.Malls.Grew(t.AddMall(51));
        Assert.Equal(30 * 4 / 92f, Expected(t, Here, 1), 3);
    }

    [Fact]
    public void TurnedAwayTheDayBefore_AreForgotten()
    {
        var t = new ShopTown();
        t[t.AddMall(60)].CustomersBound = 8;
        t.Malls.Pick(ShopTown.Street(5), false, new Dice(0));
        Assert.Equal(1, t.Malls.TurnedAway(0, false));
        t.Malls.StartDay();
        t.Settle((0, 100));
        var after = Expected(t, Here, 1);
        t.Malls.StartDay();
        t.Settle((0, 100));
        Assert.True(Expected(t, Here, 1) < after);
    }
}
