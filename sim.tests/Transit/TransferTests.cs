using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Transit;

public class TransferTests
{
    private const int Day = 1440 * SimClock.TicksPerGameMinute;
    private static readonly int Y = Grid.Size / 2;
    private static readonly Int2 A = new(56, Y - 1), B = new(116, Y - 1), FarStop = new(38, Y), NearStop = new(57, Y);

    /// <summary>
    /// One long street: homes in the west, out of walking reach of station A; jobs around station B in the east.
    /// A bus line joins the homes to station A.
    /// </summary>
    private static SimWorld TransferTown(bool busLine = true)
    {
        var w = SimWorld.CreateNew(7);
        w.Budget.Money = 50_000_000;
        w.PlaceRoad(new(SimWorld.StreetEndX, Y), new(125, Y), 2);
        w.PlaceUtility(new(45, Y + 1), BuildingKind.PowerPlant);
        w.PlaceUtility(new(48, Y + 1), BuildingKind.WaterPump);
        w.PlaceUtility(new(51, Y + 1), BuildingKind.BusDepot);
        w.PaintZone(new(30, Y + 1), new(42, Y + 1), ZoneType.Residential);
        w.PaintZone(new(30, Y - 1), new(42, Y - 1), ZoneType.Residential);
        w.PaintZone(new(110, Y + 1), new(122, Y + 1), ZoneType.Industrial);
        Assert.True(w.PlaceStation(A));
        Assert.True(w.PlaceStation(B));
        Assert.True(w.CreateMetroLine([A, B], false));
        Assert.True(w.ToggleBusStop(FarStop));
        Assert.True(w.ToggleBusStop(NearStop));
        if (busLine) Assert.True(w.CreateBusLine([FarStop, NearStop], false));
        return w;
    }

    private static void Run(SimWorld w, int ticks)
    {
        for (var i = 0; i < ticks; i++) w.Step();
    }

    /// <summary>Runs whole days; returns the passengers handed from one kind of transit to the other.</summary>
    private static int Transfers(SimWorld w, int ticks)
    {
        int total = 0, last = w.TransfersToday;
        for (var i = 0; i < ticks; i++)
        {
            w.Step();
            if (w.TransfersToday > last) total += w.TransfersToday - last;
            last = w.TransfersToday;
        }
        return total;
    }

    [Fact]
    public void BusFeedsTheMetro_AndWithoutItThoseCommutersStayAway()
    {
        var with = TransferTown();
        Assert.True(Transfers(with, Day * 5) > 0, "nobody changed from bus to metro");
        Assert.True(with.Buses.RidersYesterday > 0);
        Assert.True(with.Metro.RidersYesterday > 0);

        var without = TransferTown(busLine: false);
        Assert.Equal(0, Transfers(without, Day * 5));
        Assert.True(without.Metro.RidersYesterday < with.Metro.RidersYesterday, $"{without.Metro.RidersYesterday} vs {with.Metro.RidersYesterday}");
    }

    [Fact]
    public void MetroLineDeletedMidTrip_RidersStillArrive()
    {
        var w = TransferTown();
        Run(w, Day * 3);
        for (var i = 0; i < Day && (w.MetroTripsInProgress == 0 || w.BusTripsInProgress == 0); i++) w.Step();
        Assert.True(w.MetroTripsInProgress > 0 && w.BusTripsInProgress > 0);
        var employed = w.Employed;
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        Run(w, Day / 4);
        Assert.Equal(0, w.MetroTripsInProgress);
        Run(w, Day * 3 / 4);
        Assert.True(w.Employed >= employed * 0.9, $"{w.Employed} of {employed}");
    }

    // ---- one passenger followed through ----

    private static SimWorld.TransitPlan Plan(SimWorld w, bool back = false)
    {
        int a = w.BuildingOn(A)!.Id, b = w.BuildingOn(B)!.Id, far = Grid.Index(FarStop), near = Grid.Index(NearStop);
        return back ? new(-1, -1, b, a, near, far) : new(far, near, a, b, -1, -1);
    }

    private static readonly int HomeCell = Grid.Index(37, Y), JobCell = Grid.Index(118, Y);

    private static void Send(SimWorld w, bool back) =>
        w.StartTransitTrip(w.People.Token(0), back ? JobCell : HomeCell, back ? HomeCell : JobCell, Plan(w, back), w.Clock.PhysicsSeconds);

    /// <summary>The town before anyone moves in.</summary>
    private static SimWorld EmptyTown()
    {
        var w = TransferTown();
        w.PaintZone(new(30, Y + 1), new(122, Y + 1), ZoneType.None);
        w.PaintZone(new(30, Y - 1), new(42, Y - 1), ZoneType.None);
        return w;
    }

    private static int Cars(SimWorld w)
    {
        var seen = new List<VehicleView>();
        w.SnapshotVehicles(seen);
        return seen.Count(v => v.Kind == SimWorld.KindCar && v.X > 30 * Grid.CellMeters); // not those passing by on the highway
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnePassenger_RidesBoth_PaysBoth_AndArrives(bool back)
    {
        var w = EmptyTown();
        Send(w, back);
        Run(w, Day / 8);
        Assert.Equal((0, 0), (w.BusTripsInProgress, w.MetroTripsInProgress));
        Assert.Equal((1, 1, 1), (w.Buses.RidersToday, w.Metro.RidersToday, w.TransfersToday));
        Assert.Equal((0, 0), (w.BusRidersGaveUp, w.MetroRidersGaveUp));
        Run(w, Day - Day / 8);
        Assert.Equal(0, w.TransfersToday);
        Assert.Equal(BusNetwork.Fare + MetroNetwork.Fare, w.Budget.LastIncome);
    }

    [Fact]
    public void StationGoneBeforeTheBusGetsThere_PassengerDrivesOn()
    {
        var w = EmptyTown();
        Send(w, false);
        Run(w, 200);
        Assert.Equal(1, w.BusTripsInProgress);
        w.Bulldoze(A, A);
        var drove = false;
        for (var i = 0; i < Day / 8; i++)
        {
            w.Step();
            drove |= w.BusTripsInProgress == 0 && w.MetroTripsInProgress == 0 && Cars(w) > 0;
        }
        Assert.Equal((0, 0), (w.BusTripsInProgress, w.MetroTripsInProgress));
        Assert.Equal(0, w.Metro.RidersToday);
        Assert.True(drove, "the passenger vanished");
    }

    [Theory]
    [InlineData("bus")]
    [InlineData("platform")]
    [InlineData("train")]
    public void LineDeletedUnderway_PassengerDrivesOn(string where)
    {
        var w = EmptyTown();
        Send(w, false);
        bool There() => where switch { "bus" => w.BusTripsInProgress == 1, "platform" => w.Metro.WaitingTotal == 1, _ => w.MaxTrainLoad == 1 };
        for (var i = 0; i < Day / 8 && !There(); i++) w.Step();
        Assert.True(There());
        w.DeleteMetroLine(w.Metro.Lines[0].Id);
        var drove = false;
        for (var i = 0; i < Day / 8; i++)
        {
            w.Step();
            drove |= w.BusTripsInProgress == 0 && w.MetroTripsInProgress == 0 && Cars(w) > 0;
        }
        Assert.Equal((0, 0), (w.BusTripsInProgress, w.MetroTripsInProgress));
        Assert.True(drove, "the passenger vanished");
    }

    [Fact]
    public void StopGoneBeforeTheTrainGetsThere_PassengerDrivesOn()
    {
        var w = EmptyTown();
        Send(w, true);
        Run(w, 200);
        Assert.Equal(1, w.MetroTripsInProgress);
        w.ToggleBusStop(NearStop);
        var drove = false;
        for (var i = 0; i < Day / 8; i++)
        {
            w.Step();
            drove |= w.BusTripsInProgress == 0 && w.MetroTripsInProgress == 0 && Cars(w) > 0;
        }
        Assert.Equal((0, 0), (w.BusTripsInProgress, w.MetroTripsInProgress));
        Assert.Equal(0, w.Buses.RidersToday);
        Assert.True(drove, "the passenger vanished");
    }
}
