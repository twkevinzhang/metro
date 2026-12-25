namespace OpenCity.Sim.Tests;

public class RestockingTests
{
    private const int Gate = 80 * Grid.Size;
    private static readonly Offer NoGate = Offer.FromOutside(-1, float.PositiveInfinity);

    private static Offer Park(int id, float seconds, int x = 100) => new(id, 77, ShopTown.Street(x), seconds);

    private static (ShopTown Town, int Mall) Town(byte level = 3, int stock = 0)
    {
        var t = new ShopTown();
        return (t, t.AddMall(50, level, stock));
    }

    [Theory]
    [InlineData(3, 149, 0, true)]
    [InlineData(3, 150, 0, false)]
    [InlineData(3, 0, 149, true)]
    [InlineData(3, 75, 75, false)]
    [InlineData(1, 7, 0, true)]     // half of fifteen
    [InlineData(1, 8, 0, false)]
    public void Mall_OrdersBelowHalfItsCap(byte level, int stock, int onTheWay, bool due)
    {
        var (t, mall) = Town(level, stock);
        t[mall].OnTheWay = onTheWay;
        Assert.Equal(due, t.Restocking.IsDue(mall));
    }

    [Fact]
    public void ClosedMall_OrdersNothing()
    {
        var (t, mall) = Town();
        t.All[mall]!.People = 0;
        Assert.False(t.Restocking.IsDue(mall));
    }

    [Theory]
    [InlineData(10, 20, 30, -1)]
    [InlineData(30, 20, 25, 7)]
    [InlineData(30, 25, 20, 8)]
    [InlineData(20, 20, 25, 7)]     // a park goes before a gate that is no quicker
    [InlineData(30, 20, 20, 7)]     // and the first park before the second
    public void Order_TakesTheQuickestSource(float gate, float first, float second, int park)
    {
        var (t, mall) = Town();
        var load = t.Restocking.Order(mall, Offer.FromOutside(Gate, gate), [Park(7, first, 100), Park(8, second, 110)])!.Value;
        Assert.Equal(park, load.Park);
        Assert.Equal((park < 0, VehicleKinds.Truck, ShopTown.Street(50)), (load.Trip.FromOutside, load.Trip.Kind, load.Trip.To));
        Assert.Equal(park switch { 7 => ShopTown.Street(100), 8 => ShopTown.Street(110), _ => Gate }, load.Trip.From);
        Assert.Equal((TripPurpose.Delivery, 75), (load.Trip.Owner.Purpose, t[mall].OnTheWay));
        Assert.Equal([load.Trip.Owner.Id], t.Restocking.Out);
    }

    [Fact]
    public void NoWayToTheMall_NothingIsOrdered()
    {
        var (t, mall) = Town();
        Assert.Null(t.Restocking.Order(mall, NoGate, []));
        Assert.Null(t.Restocking.Order(mall, Offer.FromOutside(Gate, float.PositiveInfinity), [Park(7, float.PositiveInfinity)]));
        Assert.Equal(0, t[mall].OnTheWay);
        Assert.Empty(t.Restocking.Out);
    }

    [Fact]
    public void Free_IsTheTripOnAnEmptyRoad()
    {
        var (t, mall) = Town();
        Assert.Equal(50 * Grid.CellMeters / Shared.FreeFlowSpeed, t.Restocking.Order(mall, NoGate, [Park(7, 99, x: 100)])!.Value.Free);
        Assert.Equal(Grid.CellMeters / Shared.FreeFlowSpeed, t.Restocking.Order(mall, NoGate, [Park(7, 99, x: 50)])!.Value.Free);
    }

    /// <summary>A lorry that starts where it is bound for arrives while it is being sent: by then it has to be on the books.</summary>
    [Fact]
    public void ParkAtTheMallsDoor_DeliversTheMomentItIsSent()
    {
        var (t, mall) = Town();
        var load = t.Restocking.Order(mall, NoGate, [Park(7, 0, x: 50)])!.Value;
        Assert.Equal(load.Trip.From, load.Trip.To);
        var trip = t.Restocking.Finish(load.Trip.Owner.Id, false, 0)!.Value;
        Assert.Equal(new ParkTrip(7, 77, mall, false, load.Free, 1f), trip);
        Assert.Equal((75, 0, 1), (t[mall].Stock, t[mall].OnTheWay, t[mall].ParkLoadsToday));
        Assert.Empty(t.Restocking.Out);
    }

    [Fact]
    public void LoadsAreCountedBySource_AndShelvesOverflowNothing()
    {
        var (t, mall) = Town(stock: 280);
        var outside = t.Restocking.Order(mall, Offer.FromOutside(Gate, 10), [])!.Value;
        var park = t.Restocking.Order(mall, NoGate, [Park(7, 10)])!.Value;
        Assert.Equal(150, t[mall].OnTheWay);
        Assert.Null(t.Restocking.Finish(outside.Trip.Owner.Id, false, 60));
        Assert.Equal((300, 75, 1, 0), (t[mall].Stock, t[mall].OnTheWay, t[mall].OutsideLoadsToday, t[mall].ParkLoadsToday));
        var trip = t.Restocking.Finish(park.Trip.Owner.Id, false, park.Free * 2)!.Value;
        Assert.Equal((park.Free * 2, 2f), (trip.Seconds, trip.Ratio));
        Assert.Equal((300, 0, 1, 1), (t[mall].Stock, t[mall].OnTheWay, t[mall].OutsideLoadsToday, t[mall].ParkLoadsToday));
    }

    [Fact]
    public void FailedDelivery_BringsNothing_AndCountsAsTheWorstTrip()
    {
        var (t, mall) = Town();
        var load = t.Restocking.Order(mall, NoGate, [Park(7, 10)])!.Value;
        Assert.Equal(new ParkTrip(7, 77, mall, true, load.Free, 3f), t.Restocking.Finish(load.Trip.Owner.Id, true, 0));
        Assert.Equal((0, 0, 0), (t[mall].Stock, t[mall].OnTheWay, t[mall].ParkLoadsToday));
        // it is over: nothing more can come of it
        Assert.Null(t.Restocking.Finish(load.Trip.Owner.Id, false, 10));
        Assert.Equal(0, t[mall].Stock);
    }

    [Fact]
    public void SlowGate_LosesToAParkUntilALorryGetsThroughAgain()
    {
        var (t, mall) = Town();
        var outside = Offer.FromOutside(Gate, 10);
        var first = t.Restocking.Order(mall, outside, [])!.Value;
        t.Restocking.Finish(first.Trip.Owner.Id, true, 0);
        Assert.Equal([3f], t.Restocking.GateRatios);
        Assert.Equal(7, t.Restocking.Order(mall, outside, [Park(7, 29)])!.Value.Park);
        var second = t.Restocking.Order(mall, outside, [Park(7, 31)])!.Value;
        Assert.Equal(-1, second.Park);
        t.Restocking.Finish(second.Trip.Owner.Id, false, second.Free * 1.5f);
        Assert.Equal(1.5f, Assert.Single(t.Restocking.GateRatios), 3);
    }

    [Fact]
    public void Cancel_ReturnsTheMallsLoadsOnce_AndTheNextUnderItsNumberGetsNone()
    {
        var (t, mall) = Town();
        var other = t.AddMall(60, level: 3, stock: 0);
        var a = t.Restocking.Order(mall, Offer.FromOutside(Gate, 10), [])!.Value;
        t.Restocking.Order(other, Offer.FromOutside(Gate, 10), []);
        var b = t.Restocking.Order(mall, NoGate, [Park(7, 10)])!.Value;
        Assert.Equal([new(a.Trip.Owner, ShopTown.Street(50), -1), new(b.Trip.Owner, ShopTown.Street(50), 7)], t.Restocking.Cancel(mall));
        Assert.Equal((0, 75), (t[mall].OnTheWay, t[other].OnTheWay));
        Assert.Empty(t.Restocking.Cancel(mall));

        t.Rebuild(mall, ZoneType.Commercial, 50, level: 3);
        Assert.Null(t.Restocking.Finish(a.Trip.Owner.Id, false, 10));
        Assert.Null(t.Restocking.Finish(b.Trip.Owner.Id, false, 10));
        Assert.Equal((0, 0, 0, 0), (t[mall].Stock, t[mall].OnTheWay, t[mall].OutsideLoadsToday, t[mall].ParkLoadsToday));
        Assert.Empty(t.Restocking.GateRatios);
        Assert.Single(t.Restocking.Out);
    }
}
