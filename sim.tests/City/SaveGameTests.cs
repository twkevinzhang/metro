using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class SaveGameTests
{
    [Fact]
    public void SaveLoad_RoundTripsCity()
    {
        var w = DemoCity.Create(5, size: 20);
        for (var i = 0; i < 72000 + 30000; i++) w.Step(); // into day 2, mid-commute
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        Assert.Equal(w.Clock.Tick, l.Clock.Tick);
        Assert.Equal(w.Budget.Money, l.Budget.Money);
        Assert.Equal(w.People.AliveCount, l.People.AliveCount);
        Assert.Equal(w.Roads.RoadCellCount, l.Roads.RoadCellCount);
        Assert.Equal(w.Buildings.Count(b => b is not null), l.Buildings.Count(b => b is not null));
        for (var k = 0; k < l.Buildings.Count; k++)
            if (l.Buildings[k] is { } b) Assert.Equal(w.Buildings[k]!.Occupants, b.Occupants);
        // the loaded city keeps running and people keep commuting
        for (var i = 0; i < 72000; i++) l.Step();
        Assert.True(l.Population > 0);
        Assert.True(l.Budget.DailyHistory.Count > w.Budget.DailyHistory.Count);
    }

    [Fact]
    public void Load_RejectsGarbage()
    {
        Assert.ThrowsAny<Exception>(() => SaveGame.Load(new MemoryStream("{\"Version\":99}"u8.ToArray())));
    }

    [Fact]
    public void OldSave_WithoutIndustry_LoadsAsManufacturing()
    {
        var w = SimWorld.CreateNew(3);
        w.PaintZone(new(40, 40), new(41, 40), ZoneType.Industrial);
        var d = SaveGame.Capture(w); d.Industry = null;
        var r = SimWorld.Restore(d);
        Assert.Equal(IndustryKind.Manufacturing, r.Industry[Grid.Index(40, 40)]);
    }

    [Fact]
    public void Industry_RoundTrips()
    {
        var w = SimWorld.CreateNew(3); w.Budget.Money = 1_000_000;
        w.PaintIndustry(new(40, 40), new(41, 40), IndustryKind.Headquarters);
        var r = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(IndustryKind.Headquarters, r.Industry[Grid.Index(41, 40)]);
    }

    [Fact]
    public void OldSave_WithAFirmLeavingOverTaxes_LoadsWithNothingDrivingItOut()
    {
        var w = MallTown.Create(homes: 8, factories: 4);
        var d = SaveGame.Capture(w);
        var firm = d.Buildings.First(b => b.Zone == (byte)ZoneType.Industrial);
        (firm.Exit, firm.BadDays) = ((byte)ExitReason.Tax, 2);
        var loaded = SimWorld.Restore(d).Buildings[firm.Id]!;
        Assert.Equal((ExitReason.None, 2), (loaded.Exit, loaded.BadDays));
    }

    [Fact]
    public void OldSave_WithItsOwnTaxRates_LoadsAtTheUsualRate_AndNobodyCanSetThem()
    {
        var d = SaveGame.Capture(SimWorld.CreateNew(3));
        // what a game from before taxes were fixed still reads
        Assert.Equal([9, 9, 9], d.Taxes);
        Assert.Equal([9, 9, 9, 9, 9], d.IndustryTaxes!);
        (d.Taxes, d.IndustryTaxes) = ([3, 20, 13], [0, 5, 20, 12, 11]);
        var b = SimWorld.Restore(d).Budget;
        Assert.Equal((9, 9), (b.TaxR, b.TaxC));
        foreach (var k in IndustrySpecs.All) Assert.Equal(9, b.Tax(k));
        Assert.DoesNotContain(typeof(ISimCommand).Assembly.GetTypes(), t => t.Name is "SetTax" or "SetIndustryTax");
    }

    [Fact]
    public void Bonds_RoundTrip_AndTheirLimitDoesNotVanishOnLoad()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.LastIncome = 100_000;
        Assert.True(w.Budget.IssueBond(600_000));
        var r = SimWorld.Restore(SaveGame.Capture(w)).Budget;
        Assert.Equal((w.Budget.BondDaily, w.Budget.BondOutstanding, w.Budget.BondRoom), (r.BondDaily, r.BondOutstanding, r.BondRoom));
        var d = SaveGame.Capture(w);
        d.Bonds = null;
        Assert.Empty(SimWorld.Restore(d).Budget.Bonds);
    }

    [Fact]
    public void Congestion_SurvivesSaveAndLoad()
    {
        var w = DemoCity.Create(5, 20);
        for (var i = 0; i < 72000 * 2 + 3000 * 6; i++) w.Step(); // noon of the third day: everyone is at work
        var r = SimWorld.Restore(SaveGame.Capture(w));
        foreach (var k in IndustrySpecs.All)
            Assert.Equal((w.CommuteMinutes(k), w.FreightRatio(k)), (r.CommuteMinutes(k), r.FreightRatio(k)));
        Assert.True(w.CommuteMinutes(IndustryKind.Manufacturing) > 0);
        Assert.NotEqual(1f, w.FreightRatio(IndustryKind.Manufacturing));
        foreach (var b in w.Buildings.Where(b => b is { Kind: BuildingKind.Zoned }))
        {
            var c = r.Buildings[b!.Id]!;
            Assert.Equal((b.Attendance, b.FreightRatio, b.Exit, b.CommuteYesterday), (c.Attendance, c.FreightRatio, c.Exit, c.CommuteYesterday));
            Assert.Equal((b.FreightMean, b.FreightActualToday, b.FreightTripsToday), (c.FreightMean, c.FreightActualToday, c.FreightTripsToday));
            Assert.Equal((b.ArrivalsToday, b.CommuteSumToday, b.CommuteCountToday), (c.ArrivalsToday, c.CommuteSumToday, c.CommuteCountToday));
            Assert.Equal(b.CameBy, c.CameBy);
            Assert.Equal(b.CameByYesterday, c.CameByYesterday);
            // everybody who made it in came by something, and only workplaces count them
            Assert.InRange(b.CameBy.Sum(), b.Zone == ZoneType.Residential ? 0 : b.ArrivalsToday, b.Zone == ZoneType.Residential ? 0 : b.CommuteCountToday);
        }
        Assert.Contains(r.Buildings, b => b is { ArrivalsToday: > 0 });
        Assert.Contains(r.Buildings, b => b is not null && b.CameByYesterday.Sum() > 0);
        for (var i = 0; i < 72000 / 2 + 3000; i++) { w.Step(); r.Step(); }
        // the next day's figures come from the whole day, not from the part after loading. Cars on the road
        // start their trip over on loading, so the two cities drift apart a little
        var whole = w.CommuteMinutes(IndustryKind.Manufacturing);
        Assert.InRange(r.CommuteMinutes(IndustryKind.Manufacturing), whole - 1, whole + 1);
    }

    [Fact]
    public void PeopleOnTheirWayWhenSaved_AreNotCountedAsAbsent()
    {
        var w = DemoCity.Create(5, 20);
        for (var i = 0; i < 72000 + 3000 * 2; i++) w.Step(); // 08:00
        Assert.Contains(Enumerable.Range(0, w.People.Capacity), i => w.People.Alive[i] && w.People.State[i] == ResidentState.ToWork);
        var r = SimWorld.Restore(SaveGame.Capture(w));
        foreach (var b in r.Buildings.Where(b => b is { Kind: BuildingKind.Zoned } && b.Zone != ZoneType.Residential))
            Assert.InRange(b!.DueToday, 0, w.Buildings[b.Id]!.DueToday);
        Assert.True(r.Buildings.Sum(b => b?.DueToday ?? 0) < w.Buildings.Sum(b => b?.DueToday ?? 0));
        Assert.True(r.Buildings.Sum(b => b?.DueToday ?? 0) > 0);
    }

    [Fact]
    public void Malls_RoundTrip_AndOldSavesStartEvenWithGrace()
    {
        var w = MallTown.Create(homes: 2, factories: 2, malls: [(46, 2)]);
        var mall = w.At(46);
        (mall.Grace, mall.WeakDays, mall.OpenAllDay) = (2, 3, true);
        (mall.CustomersToday, mall.ArrivedBy, mall.ArrivedByYesterday, mall.RecentCustomers) = (6, [1, 2, 3], [4, 5, 6], [15, 10, 5]);
        var l = SimWorld.Restore(SaveGame.Capture(w)).Buildings[mall.Id]!;
        Assert.Equal((2, 3, true, 6), (l.Grace, l.WeakDays, l.OpenAllDay, l.CustomersToday));
        Assert.Equal([1, 2, 3, 0], l.ArrivedBy);
        Assert.Equal([4, 5, 6, 0], l.ArrivedByYesterday);
        Assert.Equal([15, 10, 5], l.RecentCustomers);
        Assert.Equal(0.4f, SimWorld.CustomerRate(l), 3);

        var d = SaveGame.Capture(w);
        foreach (var b in d.Buildings) b.Mall = null;
        // nor does a save from before the staff's way to work was counted know how they came
        Assert.All(d.Buildings, b => Assert.Null(b.CameByYesterday));
        var old = SimWorld.Restore(d).Buildings[mall.Id]!;
        Assert.Equal([0, 0, 0, 0, 0], old.CameByYesterday);
        // or that some of them walk
        foreach (var b in d.Buildings) b.CameByYesterday = [3, 2, 1];
        Assert.Equal([3, 2, 1, 0, 0], SimWorld.Restore(d).Buildings[mall.Id]!.CameByYesterday);
        Assert.Equal((1f, CommerceSpecs.GraceDays, 0), (SimWorld.CustomerRate(old), old.Grace, old.WeakDays));
    }

    [Fact]
    public void Supply_SurvivesSaveAndLoad()
    {
        var w = MallTown.Create(homes: 2, factories: 2, malls: [(46, 2)]);
        var park = MallTown.GrowIndustry(w, new(60, MallTown.Y + 1), IndustryKind.Logistics, 2);
        var mall = w.At(46);
        (mall.Stock, mall.OnTheWay, mall.EmptyToday, mall.EmptyYesterday) = (7, 5, 3, 4);
        (mall.OutsideLoadsToday, mall.ParkLoadsToday, mall.RecentOutsideLoads, mall.RecentParkLoads) = (2, 1, [6, 5, 4], [3, 2, 1]);
        (park.DeliveriesToday, park.LastDeliveryRatio) = (4, 1.5f);
        (park.LoadsWaiting, park.FirmState.Leaving) = (5, 2);
        var factory = w.Buildings.First(b => b is { Industry: IndustryKind.Manufacturing })!;
        factory.Packed = 0.25f;
        var r = SimWorld.Restore(SaveGame.Capture(w));
        var l = r.Buildings[mall.Id]!;
        Assert.Equal((7, 3, 4), (l.Stock, l.EmptyToday, l.EmptyYesterday));
        Assert.Equal((2, 1), (l.OutsideLoadsToday, l.ParkLoadsToday));
        Assert.Equal([6, 5, 4], l.RecentOutsideLoads);
        Assert.Equal([3, 2, 1], l.RecentParkLoads);
        Assert.Equal(0, l.OnTheWay);
        var lp = r.Buildings[park.Id]!;
        Assert.Equal((4, 1.5f), (lp.DeliveriesToday, lp.LastDeliveryRatio));
        Assert.Equal((7, 0, 0.25f), (lp.LoadsWaiting, lp.FirmState.Leaving, r.Buildings[factory.Id]!.Packed)); // what is on the road is back in the yard
        Assert.Equal(0, r.FleetOf(lp).Busy);
        // saves from before goods were counted have neither
        var d = SaveGame.Capture(w);
        foreach (var b in d.Buildings) (b.Packed, b.Waiting) = (null, 0);
        var old = SimWorld.Restore(d);
        Assert.Equal((0, -1f), (old.Buildings[park.Id]!.LoadsWaiting, old.Buildings[factory.Id]!.Packed));
        l.Stock = 0;
        r.RunUntil(() => l.OnTheWay > 0, MallTown.Day);
        Assert.True(l.OnTheWay > 0, "a loaded mall orders again");
    }

    [Fact]
    public void OldSave_MallsStartFull()
    {
        var w = MallTown.Create(homes: 2, factories: 2, malls: [(46, 2)]);
        var mall = w.At(46);
        mall.Stock = 1;
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        var json = System.Text.Encoding.UTF8.GetString(ms.ToArray());
        Assert.Contains("\"Stock\":1,", json);
        var l = SaveGame.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json.Replace("\"Stock\":1,", "")))).Buildings[mall.Id]!;
        Assert.Equal(CommerceSpecs.StockCap(l.Level), l.Stock);
    }

    private static SimWorld Reload(SimWorld w)
    {
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        return SaveGame.Load(ms);
    }

    /// <summary>Everybody who lives in the city, in the order of their numbers: a save keeps that order.</summary>
    private static (Schooling, byte, bool)[] Pupils(SimWorld x) =>
        [.. Enumerable.Range(0, x.People.Capacity).Where(r => x.People.Alive[r] && x.People.Home[r] >= 0).Select(r => (x.People.Schooled[r], x.People.StudyDays[r], x.People.Enrolled[r]))];

    [Fact]
    public void Schooling_SurvivesASave_AndGoesOnAsIfNothingHappened()
    {
        var w = SchoolingTests.TownWithoutSchools();
        Assert.True(w.PlaceUtility(CivicTests.FreeLot(w, 2), BuildingKind.ElementarySchool));
        SchoolingTests.Midnights(w, 2);
        var copy = Reload(w);
        Assert.Equal(Pupils(w), Pupils(copy));
        Assert.Equal(w.SchoolCount(Schooling.Elementary), copy.SchoolCount(Schooling.Elementary));
        Assert.Contains(Pupils(w), p => p.Item3);
        // the same days at school for both, without the traffic in between that a reload may reshuffle
        for (var day = w.Clock.Day + 1; day <= w.Clock.Day + 4; day++)
        {
            w.Life.SchoolDay(day, w.SchoolsNow);
            copy.Life.SchoolDay(day, copy.SchoolsNow);
        }
        Assert.Equal(Pupils(w), Pupils(copy));
        Assert.Contains(Pupils(w), p => p.Item1 == Schooling.Elementary);
    }
}
