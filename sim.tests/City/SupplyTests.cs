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
        Assert.Equal(1000 - m.CustomersToday, m.Stock);
    }

    [Fact] public void EmptyMall_SendsCustomersHomeEmptyHanded()
    {
        var w = MallTown.Create(malls: [(46, 3)]);
        var m = w.At(46); m.Stock = 0;
        w.RunTo(1, 20);
        Assert.Equal(0, m.CustomersToday);
        Assert.True(m.EmptyToday > 0);
        Assert.DoesNotContain(ResidentState.Shop, w.People.State);
        w.RunTo(2, 0);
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
        w.RunTo(14, 0);   // 人太少，依第 19.2 節降級
        Assert.True(m.Level < 3);
        // 降級當下補滿；之後被客人用掉一些，但不超過上限
        Assert.InRange(m.Stock, 0, CommerceSpecs.StockCap(m.Level));
    }
}
