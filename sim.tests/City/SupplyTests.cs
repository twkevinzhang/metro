namespace OpenCity.Sim.Tests.City;

public class SupplyTests
{
    [Fact] public void OpenedMall_StartsFull()
    {   // MallTown.Grow 不會呼叫 MallGrew；用 w.Build 之後的真實開幕：劃地、跑到它自己長出來
        var w = MallTown.Create();
        w.PaintZone(new(46, MallTown.Y - 1), new(46, MallTown.Y - 1), ZoneType.Commercial, false);
        Building? m = null;
        for (var i = 0; i < 4 * MallTown.Day && m is not { IsMall: true }; i++)
        {   // 還沒有貨車，庫存會見底，所以要在它剛開幕時就檢查
            w.Step();
            m = w.BuildingOn(new(46, MallTown.Y - 1));
        }
        Assert.True(m is { IsMall: true }, "mall grew");
        // 開幕或升級時補滿；之後只被今天的客人用掉
        Assert.True(m.Stock + m.CustomersToday >= CommerceSpecs.StockCap(m.Level), $"{m.Stock} + {m.CustomersToday}");
    }

    [Fact] public void EachCustomer_TakesOne()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var m = w.At(46); m.Stock = 1000;
        w.RunTo(1, 20);
        Assert.True(m.MallState.OutsideBy.Sum() > 0);
        Assert.Equal(1000 - m.CustomersToday - m.MallState.OutsideBy.Sum(), m.Stock);
    }

    [Fact] public void EmptyMall_SendsCustomersHomeEmptyHanded()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var m = w.At(46); m.Stock = 0;
        var gap = new Int2(SimWorld.StreetEndX + 1, MallTown.Y);
        w.Bulldoze(gap, gap);   // no lorry can come from outside, and the factories have nothing to bring
        w.RunToWithIdleFactories(1, 20);
        Assert.Equal(0, m.CustomersToday);
        Assert.True(m.EmptyToday > 0);
        Assert.DoesNotContain(ResidentState.Shop, w.People.State);
        w.RunToWithIdleFactories(2, 0);
        Assert.Equal(0, m.RecentCustomers[0]);
        Assert.True(m.EmptyYesterday > 0);
    }

    [Fact] public void LoadedMall_WithoutMallData_StartsFull()
    {
        var w = MallTown.Create(homes: 2, factories: 2, malls: [(46, 2)]);
        var d = SaveGame.Capture(w);
        foreach (var b in d.Buildings) b.Mall = null;
        var old = SimWorld.Restore(d).Buildings[w.At(46).Id]!;
        Assert.Equal(CommerceSpecs.StockCap(old.Level), old.Stock);
    }

    [Fact] public void ShrunkMall_IsRestocked()
    {
        var w = MallTown.Create(homes: 2, factories: 2, malls: [(46, 3)]);
        var m = w.At(46);
        var gap = new Int2(SimWorld.StreetEndX + 1, MallTown.Y);
        w.Bulldoze(gap, gap);   // 不然外地客人就夠它撐住（第 62.4 節）
        w.RunTo(14, 0);   // 人太少，依第 19.2 節降級
        Assert.True(m.Level < 3);
        // 降級當下補滿；之後被客人用掉一些，但不超過上限
        Assert.InRange(m.Stock, 0, CommerceSpecs.StockCap(m.Level));
    }

    [Fact] public void ANewMallThatSellsOut_IsNotSaidToBeCutOff()
    {
        var w = MallTown.Create(malls: [(46, 1)]);
        var m = w.At(46); m.Stock = 0;
        m.OpenedDay = w.Clock.Day;
        Assert.True(w.RunUntil(() => m.OnTheWay > 0, MallTown.Day));
        Assert.Equal(StockTrouble.SellsFast, w.StockTroubleOf(m));
        Assert.True(w.RunUntil(() => m.OutsideLoadsToday + m.ParkLoadsToday > 0, MallTown.Day));
        Assert.Equal(StockTrouble.SellsFast, w.StockTroubleOf(m));
        m.MallState.LastLoadRatio = Shared.FreightAwful;
        Assert.Equal(StockTrouble.Jammed, w.StockTroubleOf(m));
    }

    [Fact] public void AMallNoLorryGetsTo_IsSaidToBeCutOffAtOnce()
    {
        var w = MallTown.Create(malls: [(46, 1)]);
        var m = w.At(46); m.Stock = 0;
        m.OpenedDay = w.Clock.Day;
        var gap = new Int2(SimWorld.StreetEndX + 1, MallTown.Y);
        w.Bulldoze(gap, gap);
        w.RunToWithIdleFactories(w.Clock.Day, 12);
        Assert.Equal(StockTrouble.CutOff, w.StockTroubleOf(m));
    }

    [Fact] public void ABuildingKnowsWhenItHasADayBehindIt_AlsoAfterLoading()
    {
        var w = MallTown.Create(homes: 0, factories: 0);
        var b = MallTown.Grow(w, new(46, MallTown.Y - 1), ZoneType.Commercial, 1);
        var day = w.Clock.Day;
        b = SimWorld.Restore(SaveGame.Capture(w)).Buildings[b.Id]!;
        Assert.Equal((false, true), (b.HasYesterday(day), b.HasYesterday(day + 1)));
        Assert.Equal((false, true), (b.HasFullDay(day + 1), b.HasFullDay(day + 2)));
        // a save that does not say
        var d = SaveGame.Capture(w);
        foreach (var x in d.Buildings) x.OpenedDay = null;
        Assert.True(SimWorld.Restore(d).Buildings[b.Id]!.HasFullDay(day));
    }

    [Fact] public void SmallTown_IsSuppliedFromOutside()
    {
        var w = MallTown.Create(malls: [(46, 3), (48, 2)]);
        foreach (var m in w.Malls()) m.Stock = 0;
        w.RunTo(6, 0);
        Assert.All(w.Malls(), m => Assert.True(m.Stock > 0 && m.EmptyYesterday * 10 < m.RecentCustomers[0], $"stock {m.Stock} empty {m.EmptyYesterday} customers {m.RecentCustomers[0]}"));
    }

    [Fact] public void CutOff_NoTrucks_StockOnlyFalls()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var m = w.At(46); m.Stock = 30;
        var gap = new Int2(SimWorld.StreetEndX + 1, MallTown.Y);
        w.Bulldoze(gap, gap);
        w.RunToWithIdleFactories(2, 0);
        Assert.Equal(0, w.DeliveriesOut);
        Assert.True(m.Stock < 30);
    }

    [Fact] public void CutOff_FactoriesKeepTheMallStocked()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var m = w.At(46); m.Stock = 0;
        var gap = new Int2(SimWorld.StreetEndX + 1, MallTown.Y);
        w.Bulldoze(gap, gap);
        w.RunTo(2, 0);
        Assert.Equal(0, w.DeliveriesOut);
        Assert.True(m.Stock > 0 && m.ParkLoadsYesterday() > 0, $"stock {m.Stock}, loads {m.ParkLoadsYesterday()}");
    }

    [Fact] public void DemolishedMall_GetsNoGoods_AndNewMallInheritsNothing()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var m = w.At(46); m.Stock = 0;
        Assert.True(w.RunUntil(() => w.DeliveriesOut > 0, MallTown.Day));
        var id = w.BuildingOn(m.Cell)!.Id;
        w.Bulldoze(m.Cell, m.Cell);
        var b = MallTown.Grow(w, m.Cell, ZoneType.Commercial, 3);   // takes the freed number: a stale load would find a mall to land in
        Assert.Equal(id, b.Id);
        b.Stock = CommerceSpecs.StockCap(b.Level);   // full, so it orders nothing itself
        w.RunUntil(() => w.DeliveriesOut == 0, MallTown.Day);
        Assert.Equal((0, 0, 0), (b.OnTheWay, b.OutsideLoadsToday, b.ParkLoadsToday));
    }

    [Fact] public void MallRezonedToShop_IsTornDown_AndItsLoadsOnTheWayAreVoided()
    {
        var w = MallTown.Create(malls: [(46, 1)]);
        var m = w.At(46); m.Stock = 0;
        Assert.True(w.RunUntil(() => w.DeliveriesOut > 0 && m.OnTheWay > 0, MallTown.Day));
        w.PaintZone(m.Cell, m.Cell, ZoneType.Commercial, low: true);
        Assert.Null(w.BuildingOn(m.Cell));
        Assert.True(w.RunUntil(() => w.DeliveriesOut == 0, MallTown.Day));
    }

    [Fact] public void ShopRezonedToMall_IsTornDown()
    {
        var w = MallTown.Create();
        var shop = MallTown.Grow(w, new(46, MallTown.Y - 1), ZoneType.Commercial, 1, low: true);
        w.PaintZone(shop.Cell, shop.Cell, ZoneType.Commercial, low: false);
        Assert.Null(w.BuildingOn(shop.Cell));
        Assert.False(w.LowDensity[Grid.Index(shop.Cell)]);
    }

    [Fact] public void NearParkWithLorriesToSpare_SuppliesMoreThanOutside()
    {
        var w = MallTown.Create(malls: [(110, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 2);
        w.Tuning.LogisticsLorries = [20, 20, 20];   // more than the factories keep busy
        var m = w.At(110); m.Stock = 0;
        var sent = 0;
        w.RunUntil(() => { sent = Math.Max(sent, park.DeliveriesToday); return w.Clock.Day >= 3; }, 4 * MallTown.Day);   // both counters reset at midnight
        Assert.True(sent > 0);
        Assert.True(m.ParkLoadsYesterday() > m.OutsideLoadsYesterday());
    }

    [Fact] public void LoadsAreCountedBySource()
    {
        var w = MallTown.Create(homes: 0, factories: 0, malls: [(46, 3)]);   // no factory either: what one brings counts as from inside
        var m = w.At(46); m.Stock = 0;
        for (var k = 0; k < m.Capacity; k++) w.NewResident(Residents.Outside, m.Id);
        w.RunTo(3, 0);
        Assert.Equal(0, m.RecentParkLoads.Sum() + m.ParkLoadsToday);
        Assert.True(m.RecentOutsideLoads.Sum() + m.OutsideLoadsToday > 0);
    }

    [Fact] public void ServedMalls_ListsMallsTheParkSuppliedToday_AndClearsAtMidnight()
    {
        var w = MallTown.Create(malls: [(110, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 2);
        w.Tuning.LogisticsLorries = [20, 20, 20];   // some to spare from carrying the factories' goods out of town
        var m = w.At(110); m.Stock = 0;
        var seen = false;
        w.RunUntil(() => { seen |= park.ServedMalls.Contains(m.Id); return seen || w.Clock.Day >= 3; }, 4 * MallTown.Day);
        Assert.True(seen);
        w.RunUntil(() => park.ServedMalls.Count == 0, MallTown.Day);
        Assert.Empty(park.ServedMalls);
    }

    [Fact] public void FailedDelivery_DoesNotCountAsServed()
    {
        var w = MallTown.Create(malls: [(110, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 2);
        var m = w.At(110); m.Stock = 0;
        park.LoadsWaiting = 4;
        Assert.True(w.RunUntil(() => m.OnTheWay > 0 && park.DeliveriesToday > 0 && park.ServedMalls.Count == 0, MallTown.Day));
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var id = w.DeliveryIds.First();
        var had = park.LoadsWaiting;
        typeof(SimWorld).GetMethod("OnDeliveryArrive", flags)!.Invoke(w, [id, true, 0f, m.AccessCell]);   // the lorry timed out
        Assert.Equal(had + 1, park.LoadsWaiting);   // its load is back in the yard
        Assert.Empty(park.ServedMalls);
        Assert.Equal(0, m.ParkLoadsToday + m.OutsideLoadsToday);
    }

    [Fact] public void ParkWithAllLorriesBusy_RestGoesOutside()
    {
        var w = MallTown.Create(malls: [(108, 3), (109, 3), (110, 3), (111, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 1);
        w.Tuning.LoadMinutes = 600;
        park.LoadsWaiting = 8;
        // staffed from the start: with the city growing at its pace, the outsiders' quota may be spent before the park's turn
        for (var k = 0; k < park.Capacity; k++) w.NewResident(Residents.Outside, park.Id);
        foreach (var m in w.Malls()) m.Stock = 0;
        var most = 0;
        w.RunUntil(() => { most = Math.Max(most, park.DeliveriesToday); return w.Clock.Day >= 2; }, 3 * MallTown.Day);
        Assert.InRange(most, 1, 3);   // one lorry, ten hours to load it
        Assert.True(w.Malls().Sum(m => m.OutsideLoadsToday + m.RecentOutsideLoads.Sum()) > 0, "the overflow went outside");
        Assert.All(w.Malls(), m => Assert.True(m.Stock > 0));
    }

    [Fact] public void ParkWithNothingToCarry_SendsNoLorry()
    {
        var w = MallTown.Create(homes: 0, factories: 0);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 3);
        for (var k = 0; k < park.Capacity; k++) w.NewResident(Residents.Outside, park.Id);
        w.Tuning.LogisticsLorries = [8, 8, 8];
        var most = 0;
        w.RunUntil(() => { most = Math.Max(most, w.LorriesOut(park.Id)); return false; }, MallTown.Day);
        Assert.Equal((0, 0), (most, park.LoadsWaiting));
    }

    [Fact] public void EmptyPark_LeavesTheMallToOutside()
    {
        var w = MallTown.Create(homes: 0, factories: 0, malls: [(106, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 3);
        foreach (var b in new[] { park, w.At(106) })
            for (var k = 0; k < b.Capacity; k++) w.NewResident(Residents.Outside, b.Id);
        var m = w.At(106); m.Stock = 0;
        Assert.True(w.RunUntil(() => m.OutsideLoadsToday > 0, MallTown.Day));
        Assert.Equal((0, 0), (m.ParkLoadsToday, park.DeliveriesToday));
    }

    [Fact] public void Factories_NeverDriveOutOfTown_AndAreStuckWithoutParkOrMall()
    {
        var w = MallTown.Create(malls: []);
        var seen = new List<int>();
        // the first day they are still packing their first load for a while; the second there is nowhere to send it all day
        w.RunUntil(() => { seen.AddRange(w.FreightDestinations); return w.Clock.Day >= 2; }, 3 * MallTown.Day);
        Assert.Empty(seen);
        var working = w.Buildings.Where(b => b is { Zone: ZoneType.Industrial, Abandoned: false, Occupants: > 0 }).ToList();
        Assert.NotEmpty(working);
        Assert.All(working, b => Assert.Equal((true, Shared.FreightAwful), (b!.FirmState.Stranded, b.FreightRatio)));
    }

    [Fact] public void Factories_BringGoodsToShortMall_WhenNoParkTakesThem()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var m = w.At(46);
        for (var k = 0; k < m.Capacity; k++) w.NewResident(Residents.Outside, m.Id);
        m.Stock = 0;
        var seen = new List<int>();
        w.RunUntil(() => { seen.AddRange(w.FreightDestinations); return m.ParkLoadsToday > 0; }, MallTown.Day);
        Assert.True(m.ParkLoadsToday > 0, "a factory's lorry reached the mall");
        Assert.All(seen, d => Assert.Equal(m.AccessCell, d));
        Assert.True(m.Stock > 0);
    }

    [Fact] public void CalledOffDelivery_GivesTheParkItsLorryBack()
    {
        var w = MallTown.Create(homes: 0, factories: 0, malls: [(106, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 1);
        foreach (var b in new[] { park, w.At(106) })
            for (var k = 0; k < b.Capacity; k++) w.NewResident(Residents.Outside, b.Id);
        var m = w.At(106); m.Stock = 0;
        park.LoadsWaiting = 1;
        Assert.True(w.RunUntil(() => w.LorriesOut(park.Id) == 1, MallTown.Day));
        w.Bulldoze(m.Cell, m.Cell);
        Assert.True(w.RunUntil(() => w.LorriesOut(park.Id) == 0 && w.FleetOf(park).Busy == 0, MallTown.Day));
    }

    [Fact] public void ParkSharingMallAccessCell_StillDelivers_AndMallOrdersAgain()
    {
        var w = MallTown.Create(malls: [(110, 3)]);
        var m = w.At(110);
        var park = MallTown.GrowIndustry(w, new(m.Cell.X, MallTown.Y + 1), IndustryKind.Logistics, 2);
        Assert.Equal(m.AccessCell, park.AccessCell);
        w.Tuning.LogisticsLorries = [8, 8, 8];   // enough for what the factories bring as well
        m.Stock = 0;
        var landed = 0;
        var last = 0;
        w.RunUntil(() =>
        {
            if (m.ParkLoadsToday + m.ParkLoadsYesterday() > last) { last = m.ParkLoadsToday + m.ParkLoadsYesterday(); landed++; }
            return landed >= 2 || w.Clock.Day >= 4;
        }, 5 * MallTown.Day);
        Assert.True(landed >= 2, $"the park served the mall {landed} times");   // the factories bring some themselves when it is short
        Assert.True(w.DeliveriesOut <= 3, "nothing stays on the way for ever");
        Assert.True(m.OnTheWay <= CommerceSpecs.LoadSize(m.Level) * 2);
        Assert.True(m.Stock > 0);
        Assert.NotEqual(0f, park.LastDeliveryRatio);
    }

    [Fact] public void Factories_ShipToPark_NotToShops()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 1);
        var seen = new List<int>();
        for (var i = 0; i < MallTown.Day / 2; i++)
        {
            w.Step();
            seen.AddRange(w.FreightDestinations);
        }
        Assert.DoesNotContain(w.At(46).AccessCell, seen);
        Assert.Contains(park.AccessCell, seen);
    }

    [Fact] public void LogisticsPark_DrivesToGate_WhenOnlyCornerShopsStand()
    {
        var w = MallTown.Create(malls: []);
        var shop = MallTown.Grow(w, new(46, MallTown.Y - 1), ZoneType.Commercial, 1, low: true);
        Assert.True(shop.IsCornerShop);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 2);
        var seen = new List<int>();
        for (var i = 0; i < MallTown.Day / 2; i++)
        {
            w.Step();
            seen.AddRange(w.FreightDestinations);
        }
        // factories only ever go to the park, so any other destination is the park's own lorry heading for a gate
        Assert.Contains(seen, d => d != park.AccessCell && d != shop.AccessCell);
        Assert.DoesNotContain(shop.AccessCell, seen);
    }

    [Fact] public void LogisticsPark_DrivesToGate_EvenWithMallsToServe()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 3);
        var seen = new List<int>();
        var most = 0;
        for (var i = 0; i < MallTown.Day / 2; i++)
        {
            w.Step();
            seen.AddRange(w.FreightDestinations);
            most = Math.Max(most, w.LorriesOut(park.Id));
        }
        Assert.Contains(seen, d => d != park.AccessCell && d != w.At(46).AccessCell);
        Assert.True(most > 1, $"a big park runs a fleet, saw {most} out at once");
        Assert.True(most <= w.Tuning.Lorries(IndustryKind.Logistics, 3));
    }

    [Fact] public void ParkDemolishedMidTrip_StillDelivers_ButIsNotScored()
    {
        var w = MallTown.Create(malls: [(110, 3)]);
        var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 2);
        var m = w.At(110);
        Assert.True(w.RunUntil(() => park.Occupants > 0, MallTown.Day), "the park is staffed");
        var gap = new Int2(SimWorld.StreetEndX + 1, MallTown.Y);
        w.Bulldoze(gap, gap);   // no outside lorry can come: only the park's lorry can restock
        m.Stock = 0;
        Assert.True(w.RunUntil(() => m.OnTheWay > 0 && park.DeliveriesToday > 0, MallTown.Day));
        var oldId = park.Id;
        var onTheWay = m.OnTheWay;
        Assert.Equal(0, m.ParkLoadsToday);
        w.Bulldoze(park.Cell, park.Cell);
        var again = MallTown.GrowIndustry(w, park.Cell, IndustryKind.Logistics, 1);
        Assert.Equal(oldId, again.Id);   // the number is reused, only the seed tells them apart
        Assert.Equal((0, 0, 1f), (again.DeliveriesToday, again.FreightTripsToday, again.LastDeliveryRatio));
        Assert.True(w.RunUntil(() => m.ParkLoadsToday + m.RecentParkLoads.Sum() > 0, MallTown.Day), "the lorry arrived");
        Assert.True(m.Stock > 0);
        Assert.True(m.OnTheWay < onTheWay);
        Assert.Equal(0, m.OutsideLoadsToday + m.RecentOutsideLoads.Sum());
        Assert.Equal((0, 0, 0f, 1f), (again.DeliveriesToday, again.FreightTripsToday, again.FreightActualToday, again.LastDeliveryRatio));
    }
}
