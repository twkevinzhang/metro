namespace OpenCity.Sim.Tests.City;

/// <summary>The third level is for places where many people come, whatever they come by.</summary>
public class BustleTests
{
    private const int Hour = 60 * SimClock.TicksPerGameMinute;
    private static readonly int Y = MallTown.Y;

    /// <summary>A home with a workplace eight cells away and one more a cell further, and nobody going anywhere.</summary>
    private static (SimWorld W, Building Home, Building Near, Building Far) Street()
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 5_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(70, Y), 4);
        var home = MallTown.Grow(w, new(40, Y - 1), ZoneType.Residential, 2);
        var near = MallTown.Grow(w, new(48, Y - 1), ZoneType.Industrial, 2);
        var far = MallTown.Grow(w, new(49, Y - 1), ZoneType.Industrial, 2);
        w.LowDensity[Grid.Index(home.Cell)] = false; // this one may grow
        return (w, home, near, far);
    }

    private static void HourPasses(SimWorld w)
    {
        do w.Step(); while (w.Clock.Tick % Hour != 0);
    }

    [Fact]
    public void AnyWayToGetThere_CountsTheSame()
    {
        for (var way = 0; way < ShopModes.ToWork; way++)
        {
            var (w, home, near, far) = Street();
            HourPasses(w);
            var before = w.BustleAt(home.Cell);
            near.CameBy[way] += 499;
            far.CameBy[way] += 5000;
            HourPasses(w);
            Assert.Equal(before + 499, w.BustleAt(home.Cell));
            Assert.True(w.UpgradeNeeds(home).HasFlag(UpgradeNeed.Bustle));
            near.CameBy[way]++;
            HourPasses(w);
            Assert.False(w.UpgradeNeeds(home).HasFlag(UpgradeNeed.Bustle));
        }
    }

    [Fact]
    public void Customers_CountToo_ThoseFromOutsideIncluded()
    {
        var (w, home, _, _) = Street();
        var mall = MallTown.Grow(w, new(44, Y - 1), ZoneType.Commercial, 2);
        HourPasses(w);
        var before = w.BustleAt(home.Cell);
        mall.ArrivedBy[(int)ShopMode.Walk] += 30;
        mall.MallState.OutsideBy[(int)ShopMode.Car] += 12;
        HourPasses(w);
        Assert.Equal(before + 42, w.BustleAt(home.Cell));
    }

    [Fact]
    public void AStationAndACarParkNobodyUses_BringNobody()
    {
        var (w, home, _, _) = Street();
        HourPasses(w);
        var before = w.BustleAt(home.Cell);
        Assert.True(w.PlaceStation(new(42, Y - 1)));
        Assert.True(w.PlaceUtility(new(44, Y + 1), BuildingKind.CarPark));
        HourPasses(w);
        Assert.Equal(before, w.BustleAt(home.Cell));
    }

    /// <summary>A home that has all the rest: tonight it goes up to the third level, but not where too few people come or there is no shop. The second asks for neither.</summary>
    [Theory]
    [InlineData(2, 499, true, 2)]
    [InlineData(2, 500, false, 2)]
    [InlineData(2, 500, true, 3)]
    [InlineData(1, 0, false, 2)]
    public void AtMidnight_ThePeopleOfTheDayDecide(int before, int came, bool shop, int level)
    {
        var (w, home, near, _) = Street();
        // being happy would do as well, see SignatureTests
        w.Tuning.HappyEnough = 2;
        foreach (var (x, kind) in new[] { (60, BuildingKind.PowerPlant), (62, BuildingKind.WaterPump), (64, BuildingKind.SewagePlant) })
            Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        var store = shop ? MallTown.Grow(w, new(38, Y - 1), ZoneType.Commercial, 1, low: true) : null;
        home.Level = (byte)before;
        while (w.Clock.HourOfDay < 23.9) w.Step();
        near.CameBy[0] = came - (w.BustleAt(home.Cell) - near.LastDay.Came);
        while (w.Clock.Day == 0)
        {
            w.LightUp();
            (home.GoodDays, home.Occupants, home.Sewered, home.TrashPile) = (5, home.Capacity, true, false);
            if (store is not null) store.Occupants = store.Capacity;
            w.Step();
        }
        Assert.Equal(shop, w.ShopNear(home.Cell));
        Assert.Equal(level, home.Level);
    }

    [Fact]
    public void WhenOnlyPeopleAreMissing_TheSecretarySaysSo()
    {
        var (w, home, near, _) = Street();
        foreach (var (x, kind) in new[] { (60, BuildingKind.PowerPlant), (62, BuildingKind.WaterPump), (64, BuildingKind.SewagePlant) })
            Assert.True(w.PlaceUtility(new(x, Y + 1), kind));
        var shop = MallTown.Grow(w, new(38, Y - 1), ZoneType.Commercial, 1, low: true);
        shop.Occupants = shop.Capacity;
        void AllElse() => (home.Occupants, home.Sewered, home.TrashPile) = (home.Capacity, true, false);
        HourPasses(w);
        w.LightUp();
        AllElse();
        Assert.Equal(UpgradeNeed.Bustle, w.UpgradeNeeds(home));
        Assert.Equal(WantTip.Bustle, w.TipFrom(Adviser.Homes).Tip);
        near.CameBy[0] += 500;
        HourPasses(w);
        w.LightUp();
        AllElse();
        Assert.Equal(WantTip.Zone, w.TipFrom(Adviser.Homes).Tip);
    }

    [Fact]
    public void ALoadedCity_KnowsItAtOnce_AndKeepsItsTowers()
    {
        var (w, home, near, _) = Street();
        near.CameBy[0] += 300;
        HourPasses(w);
        home.Level = 3;
        var l = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(w.BustleAt(home.Cell), l.BustleAt(home.Cell));
        for (var i = 0; i < SimClock.TicksPerDay; i++) l.Step();
        Assert.True(l.BustleAt(home.Cell) < LandSpecs.BustleNeeded);
        Assert.Equal(3, l.Buildings[home.Id]!.Level);
    }
}
