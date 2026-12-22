namespace OpenCity.Sim.Tests;

public class FreightDeskTests
{
    private static readonly int Gate = Firms.Street(0);

    [Theory]
    [InlineData(IndustryKind.Manufacturing, 1, 0.0059, true)]
    [InlineData(IndustryKind.Manufacturing, 1, 0.0061, false)]
    [InlineData(IndustryKind.Manufacturing, 3, 0.0179, true)]
    [InlineData(IndustryKind.Logistics, 1, 0.0179, true)]
    [InlineData(IndustryKind.Electronics, 1, 0.0021, false)]
    [InlineData(IndustryKind.Headquarters, 3, 0.0001, false)]
    public void Lorry_IsDueByChance_MoreOftenAtBiggerFirms(IndustryKind kind, byte level, double roll, bool due)
    {
        var f = new Firms();
        Assert.Equal(due, f.Desk.IsDue(f.Add(kind, 40, level), new Dice(roll)));
    }

    [Fact]
    public void OnlyWorkingFirmsThrowTheDice()
    {
        var f = new Firms();
        var gone = f.Add(IndustryKind.Manufacturing, 40);
        f.All[gone] = null;
        var closed = f.Add(IndustryKind.Manufacturing, 41);
        f.All[closed]!.Abandoned = true;
        var dice = new Dice(0);
        foreach (var id in new[] { gone, closed, f.Add(IndustryKind.Manufacturing, 42, staff: 0), f.Add(IndustryKind.Manufacturing, 43, access: -1), f.Add(IndustryKind.None, 44, zone: ZoneType.Commercial) })
            Assert.False(f.Desk.IsDue(id, dice));
        Assert.Equal(0, dice.Thrown);

        // a firm in the dark still ships, and one whose lorry is out throws all the same: the dice are the whole city's
        var dark = f.Add(IndustryKind.Manufacturing, 45);
        f.All[dark]!.Dark = true;
        Assert.True(f.Desk.IsDue(dark, dice));
        f.Desk.Send(dark, Gate);
        Assert.False(f.Desk.IsDue(dark, dice));
        Assert.Equal(2, dice.Thrown);
    }

    [Theory]
    [InlineData(IndustryKind.Manufacturing, 3, 1)]
    [InlineData(IndustryKind.Logistics, 1, 1)]
    [InlineData(IndustryKind.Logistics, 2, 1)]
    [InlineData(IndustryKind.Logistics, 3, 2)]
    public void Fleet_GrowsWithALogisticsParkOnly(IndustryKind kind, byte level, int lorries)
    {
        var f = new Firms();
        var firm = f.Add(kind, 40, level);
        var dice = new Dice(0);
        while (f.Desk.IsDue(firm, dice)) f.Desk.Send(firm, Gate);
        Assert.Equal(lorries, f.Desk.LorriesOut(firm));
    }

    [Fact]
    public void Fleet_CanBeRetunedWhileTheCityRuns()
    {
        var f = new Firms();
        var park = f.Add(IndustryKind.Logistics, 40, level: 3);
        f.Fleet.LogisticsPace = 0.5;
        Assert.False(f.Desk.IsDue(park, new Dice(0.03))); // 0.018 × 3 levels, half as often
        f.Fleet.LogisticsPace = 2;
        Assert.True(f.Desk.IsDue(park, new Dice(0.1)));
        f.Fleet.LogisticsLorries = [5, 5, 0];
        Assert.False(f.Desk.IsDue(park, new Dice(0)));
        // factories go by neither
        Assert.False(f.Desk.IsDue(f.Add(IndustryKind.Manufacturing, 41), new Dice(0.0061)));
    }

    [Fact]
    public void Factory_ShipsToTheParkItReachesSoonest()
    {
        var f = new Firms();
        var factory = f.Add(IndustryKind.Manufacturing, 40);
        var (far, near, tie) = (f.Add(IndustryKind.Logistics, 60), f.Add(IndustryKind.Logistics, 50), f.Add(IndustryKind.Logistics, 30));
        var (closed, dark, empty, cutOff) = (f.Add(IndustryKind.Logistics, 41), f.Add(IndustryKind.Logistics, 42), f.Add(IndustryKind.Logistics, 43, staff: 0), f.Add(IndustryKind.Logistics, 44, access: -1));
        f.All[closed]!.Abandoned = true;
        f.All[dark]!.Dark = true;
        f.Drives[(Firms.Street(40), Firms.Street(60))] = 90;
        f.Drives[(Firms.Street(40), Firms.Street(50))] = 70;
        f.Drives[(Firms.Street(40), Firms.Street(30))] = 70; // as near, but with a higher number
        foreach (var x in new[] { 41, 42, 43 }) f.Drives[(Firms.Street(40), Firms.Street(x))] = 1;

        Assert.Equal(Firms.Street(50), f.Desk.ParkFor(factory));
        // one question for each open park, in the order of their numbers, and none for the rest
        Assert.Equal([far, near, tie], f.Asked.Select(a => f.All.FindIndex(b => b!.Lot.AccessCell == a.To)));
        Assert.All(f.Asked, a => Assert.Equal(Firms.Street(40), a.From));
        Assert.True(empty < cutOff);
    }

    [Fact]
    public void NoPark_ForTheParksThemselves_OrOutOfReach()
    {
        var f = new Firms();
        var factory = f.Add(IndustryKind.Electronics, 40);
        var park = f.Add(IndustryKind.Logistics, 50);
        Assert.Equal(-1, f.Desk.ParkFor(factory));
        f.Asked.Clear();
        Assert.Equal(-1, f.Desk.ParkFor(park));
        Assert.Empty(f.Asked);
    }

    [Fact]
    public void Lorry_IsATruckOfItsOwnNumber()
    {
        var f = new Firms();
        var a = f.Add(IndustryKind.Manufacturing, 40);
        var b = f.Add(IndustryKind.Manufacturing, 41);
        f.Desk.Send(a, Gate);
        f.Desk.Send(b, Firms.Street(50));
        Assert.Equal(
            [
                new TripRequest(new(TripPurpose.Freight, 0), VehicleKinds.Truck, Firms.Street(40), Gate),
                new TripRequest(new(TripPurpose.Freight, 1), VehicleKinds.Truck, Firms.Street(41), Firms.Street(50)),
            ], f.Trips);
    }

    [Fact]
    public void Arrival_IsScoredAgainstEmptyStreets()
    {
        var f = new Firms();
        var firm = f.Add(IndustryKind.Manufacturing, 40);
        var state = f.All[firm]!.State;
        f.Desk.Send(firm, Firms.Street(62));
        f.Desk.Arrived(0, failed: false, 90);
        // 22 cells of 24 m at 11 m/s, and 12 s to pull out and in
        Assert.Equal((60f, 90f, 1, 0), (state.FreightMean, state.FreightActualToday, state.FreightTripsToday, f.Desk.LorriesOut(firm)));

        // the average follows slowly, and a lorry that never got through took four times as long as it should have
        f.Desk.Send(firm, Firms.Street(40));
        f.Desk.Arrived(1, failed: true, 5);
        var free = 1 * 24f / 11f + 12f; // at least one cell
        Assert.Equal(60f + (free - 60f) * 0.05f, state.FreightMean);
        Assert.Equal(90f + free * 4f, state.FreightActualToday);
        Assert.Equal(2, state.FreightTripsToday);
        // nobody waits for it any more
        f.Desk.Arrived(1, failed: false, 5);
        Assert.Equal(2, state.FreightTripsToday);
    }

    [Fact]
    public void LorryThatEndsWhereItStarts_IsBackBeforeSendReturns()
    {
        var f = new Firms();
        var firm = f.Add(IndustryKind.Manufacturing, 40);
        f.OnTrip = trip =>
        {
            Assert.Equal(1, f.Desk.LorriesOut(firm));
            f.Desk.Arrived(trip.Owner.Id, failed: false, 0);
        };
        f.Desk.Send(firm, Firms.Street(40));
        Assert.Equal(0, f.Desk.LorriesOut(firm));
        Assert.Equal(1, f.All[firm]!.State.FreightTripsToday);
    }

    [Fact]
    public void NumberUsedAgain_StillHasTheOldFirmsLorryOut()
    {
        var f = new Firms();
        var id = f.Add(IndustryKind.Manufacturing, 40);
        var old = f.All[id]!.State;
        f.Desk.Send(id, Gate);
        f.Rebuild(id, IndustryKind.Manufacturing, 40);
        Assert.Equal(1, f.Desk.LorriesOut(id));
        Assert.False(f.Desk.IsDue(id, new Dice(0))); // the new firm has to wait for it

        f.Desk.Arrived(0, failed: false, 90);
        Assert.Equal(0, f.Desk.LorriesOut(id));
        Assert.True(f.Desk.IsDue(id, new Dice(0)));
        Assert.Equal((0, 0), (old.FreightTripsToday, f.All[id]!.State.FreightTripsToday)); // nobody is scored
    }

    [Fact]
    public void FirmGoneOrClosed_GetsItsLorryBack_ButNoScore()
    {
        var f = new Firms();
        var (gone, closed) = (f.Add(IndustryKind.Manufacturing, 40), f.Add(IndustryKind.Manufacturing, 41));
        f.Desk.Send(gone, Gate);
        f.Desk.Send(closed, Gate);
        var states = f.All.Select(b => b!.State).ToList();
        f.All[gone] = null;
        f.All[closed]!.Abandoned = true;
        f.Desk.Arrived(0, failed: false, 90);
        f.Desk.Arrived(1, failed: true, 90);
        Assert.All(states, s => Assert.Equal((0, 0f), (s.FreightTripsToday, s.FreightMean)));
        Assert.Equal((0, 0), (f.Desk.LorriesOut(gone), f.Desk.LorriesOut(closed)));
    }

    [Fact]
    public void LorryStuckForLong_CountsAgainstItsFirmEveryDay()
    {
        var f = new Firms();
        var firm = f.Add(IndustryKind.Manufacturing, 40);
        var state = f.All[firm]!.State;
        f.Desk.Send(firm, Firms.Street(62)); // 60 s on empty streets
        f.Clock.Tick = 1200; // 240 s: not yet more than four times that
        f.Desk.CountStuck();
        Assert.Equal(0, state.FreightTripsToday);
        f.Clock.Tick = 1201;
        f.Desk.CountStuck();
        f.Desk.CountStuck();
        Assert.Equal((2, 480f, 1), (state.FreightTripsToday, state.FreightActualToday, f.Desk.LorriesOut(firm)));
    }

    [Fact]
    public void DeliveriesToMalls_CountTowardsTheParksScoreToo()
    {
        var park = new FirmState();
        FreightDesk.NoteSent(park, 100);
        Assert.Equal((100f, 0), (park.FreightMean, park.FreightTripsToday));
        FreightDesk.NoteDone(park, failed: false, 150);
        FreightDesk.NoteDone(park, failed: true, 1);
        Assert.Equal((100f, 550f, 2), (park.FreightMean, park.FreightActualToday, park.FreightTripsToday));
    }
}
