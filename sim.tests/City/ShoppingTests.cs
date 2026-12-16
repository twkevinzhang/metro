namespace OpenCity.Sim.Tests.City;

/// <summary>People pick a mall by how big and how near it is, and go there for real.</summary>
public class ShoppingTests
{
    private static int Y => MallTown.Y;

    [Fact]
    public void CustomersNeeded_PerLevel() =>
        Assert.Equal((5, 25, 100), (CommerceSpecs.CustomersNeeded(1), CommerceSpecs.CustomersNeeded(2), CommerceSpecs.CustomersNeeded(3)));

    [Fact]
    public void AboutThreeInTenShop_MostOfThemByDay()
    {
        var w = MallTown.Create(malls: [(46, 3), (47, 3), (48, 3), (49, 3)]);
        w.RunTo(3, 16);
        var byFour = w.Malls().Sum(b => b.CustomersToday);
        w.RunTo(4, 0);
        var all = w.Malls().Sum(b => b.RecentCustomers[0]);
        Assert.InRange(all / (float)w.Population, 0.25f, 0.35f);
        Assert.True(byFour * 2 > all, $"{byFour} of {all} before four");
    }

    [Fact]
    public void NobodyShopsInCornerShops()
    {
        var w = MallTown.Create();
        MallTown.Grow(w, new(46, Y - 1), ZoneType.Commercial, 3, low: true);
        for (var i = 0; i < MallTown.Day * 2; i++)
        {
            w.Step();
            if (i % 250 == 0) Assert.DoesNotContain(ResidentState.ToShop, w.People.State);
        }
    }

    [Fact]
    public void NearerMallGetsMore()
    {
        var w = MallTown.Create(homes: 12, factories: 12, malls: [(46, 3), (115, 3)]);
        w.RunTo(3, 0);
        Assert.True(w.At(46).RecentCustomers[0] > w.At(115).RecentCustomers[0] * 1.2, $"{w.At(46).RecentCustomers[0]} near, {w.At(115).RecentCustomers[0]} far");
        Assert.True(w.At(115).RecentCustomers[0] > 0);
    }

    [Fact]
    public void BiggerMallGetsMore()
    {
        var w = MallTown.Create(homes: 6, factories: 6, malls: [(46, 2), (47, 3)]);
        w.RunTo(3, 0);
        Assert.True(w.At(47).RecentCustomers[0] > w.At(46).RecentCustomers[0] * 1.5, $"{w.At(46).RecentCustomers[0]} small, {w.At(47).RecentCustomers[0]} big");
    }

    [Fact]
    public void FullMall_TakesNoMore()
    {
        var w = MallTown.Create(malls: [(46, 1)]);
        w.RunTo(3, 0);
        Assert.InRange(w.At(46).RecentCustomers[0], 5, 8);
    }

    [Fact]
    public void TooFar_NobodyGoes()
    {
        var w = MallTown.Create();
        // the only way to the mall runs to the east edge of town, all the way back, and east again
        w.PlaceRoad(new(120, Y), new(120, Y + 12), 2);
        w.PlaceRoad(new(28, Y + 12), new(120, Y + 12), 2);
        w.PlaceRoad(new(28, Y + 12), new(28, Y + 24), 2);
        w.PlaceRoad(new(28, Y + 24), new(60, Y + 24), 2);
        var mall = MallTown.Grow(w, new(60, Y + 23), ZoneType.Commercial, 3);
        w.Prebuild(40);
        Assert.True(mall.Occupants > 0);
        w.RunTo(3, 0);
        Assert.Equal(0, mall.CustomersToday + mall.RecentCustomers.Sum());
    }

    [Fact]
    public void ArrivalsAreCountedByTheWayTheyCame()
    {
        var w = MallTown.Create(metro: true, malls: [(84, 3), (85, 3)]);
        w.RunTo(3, 18);
        Assert.All(w.Malls(), b => Assert.Equal(b.CustomersToday, b.ArrivedBy.Sum()));
        w.RunTo(4, 0);
        Assert.All(w.Malls(), b => Assert.Equal(b.RecentCustomers[0], b.ArrivedByYesterday.Sum()));
        Assert.True(w.Malls().Sum(b => b.ArrivedByYesterday[(int)ShopMode.Metro]) > 0);
        Assert.True(w.Malls().Sum(b => b.ArrivedByYesterday[(int)ShopMode.Car]) > 0);
    }

    [Fact]
    public void SavedAtNoon_TheAfternoonStillShops()
    {
        var w = MallTown.Create(malls: [(46, 3), (47, 3), (48, 3), (49, 3)]);
        w.RunTo(2, 12);
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var loaded = SaveGame.Load(ms);
        w.RunTo(3, 0);
        loaded.RunTo(3, 0);
        int left = w.Malls().Sum(b => b.RecentCustomers[0]), reloaded = loaded.Malls().Sum(b => b.RecentCustomers[0]);
        Assert.InRange(reloaded, left * 0.8, left * 1.2);
    }

    [Fact]
    public void MallOpenedToday_HasNoFullDayYet()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        w.RunTo(1, 1);
        Assert.Empty(w.At(46).RecentCustomers);
        w.RunTo(5, 1);
        Assert.Equal(3, w.At(46).RecentCustomers.Length);
    }

    [Fact]
    public void MallGoneOnTheWay_ShopperGoesHome_AndNobodyElseIsCredited()
    {
        var w = MallTown.Create(malls: [(115, 3)]);
        w.RunTo(2, 11);
        var p = w.People;
        while (!p.State.Contains(ResidentState.ToShop)) w.Step();
        var id = w.At(115).Id;
        w.PaintZone(new(115, Y - 1), new(115, Y - 1), ZoneType.Residential);
        Assert.Null(w.Buildings[id]);
        Assert.Equal(id, w.Build(new(115, Y - 1)).Id);
        w.RunTo(2, 15);
        Assert.Equal(0, w.Buildings[id]!.CustomersToday);
        Assert.DoesNotContain(Enumerable.Range(0, p.Capacity), r => p.Alive[r] && p.State[r] is ResidentState.ToShop or ResidentState.Shop or ResidentState.FromShop);
    }
}
