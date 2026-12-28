namespace OpenCity.Sim.Tests;

public class FreightDeskTests
{
    private static readonly int Gate = Firms.Street(0);

    /// <summary>City steps in a day.</summary>
    private const int StepsPerDay = 240;

    /// <summary>One city step: everybody packs, then every lorry that has something to carry sets out.</summary>
    private static void Step(Firms f, params int[] senders)
    {
        f.Clock.Tick += SimClock.TicksPerDay / StepsPerDay;
        for (var id = 0; id < f.Count; id++) f.Desk.Pack(id);
        foreach (var id in senders)
            while (f.Desk.IsDue(id)) f.Desk.Send(id, Gate);
    }

    [Theory]
    [InlineData(IndustryKind.Manufacturing, 1, 14)]
    [InlineData(IndustryKind.Manufacturing, 3, 43)]
    [InlineData(IndustryKind.Electronics, 2, 9)]
    [InlineData(IndustryKind.Headquarters, 3, 0)]
    public void Factory_ShipsALoadWheneverOneIsPacked(IndustryKind kind, byte level, int inTenDays)
    {
        var f = new Firms();
        var firm = f.Add(kind, 40, level);
        f.OnTrip = trip => f.Desk.Arrived(trip.Owner.Id, failed: false, 60);
        for (var i = 0; i < StepsPerDay * 10; i++) Step(f, firm);
        Assert.InRange(f.Trips.Count, inTenDays, inTenDays + 1);
    }

    [Fact]
    public void Factories_DoNotAllShipAtOnce()
    {
        var f = new Firms();
        var ids = Enumerable.Range(0, 20).Select(i => f.Add(IndustryKind.Manufacturing, 40 + i, seed: 1000 + i * 37)).ToArray();
        var busiest = 0;
        for (var i = 0; i < StepsPerDay; i++)
        {
            var before = f.Trips.Count;
            Step(f, ids);
            busiest = Math.Max(busiest, f.Trips.Count - before);
        }
        Assert.True(f.Trips.Count >= 20);
        Assert.InRange(busiest, 1, 4);
    }

    [Fact]
    public void Factory_PacksOneMoreLoadWhileItsLorryIsOut_AndNoMore()
    {
        var f = new Firms();
        var firm = f.Add(IndustryKind.Manufacturing, 40, level: 3);
        for (var i = 0; i < StepsPerDay * 5; i++) Step(f, firm);
        Assert.Single(f.Trips);
        Assert.InRange(f.All[firm]!.State.Packed, 1f, 1.02f);
        f.Desk.Arrived(0, failed: false, 60);
        for (var i = 0; i < 5; i++) Step(f, firm);
        Assert.Equal(2, f.Trips.Count);
    }

    [Fact]
    public void OnlyWorkingFirmsPackOrShip()
    {
        var f = new Firms();
        var gone = f.Add(IndustryKind.Manufacturing, 40);
        f.All[gone] = null;
        var closed = f.Add(IndustryKind.Manufacturing, 41);
        f.All[closed]!.Abandoned = true;
        foreach (var id in new[] { gone, closed, f.Add(IndustryKind.Manufacturing, 42, staff: 0), f.Add(IndustryKind.Manufacturing, 43, access: -1), f.Add(IndustryKind.None, 44, zone: ZoneType.Commercial) })
        {
            if (f.All[id] is { } firm) firm.State.Packed = 0.5f;
            f.Desk.Pack(id);
            if (f.All[id] is { } still)
            {
                Assert.Equal(0.5f, still.State.Packed);
                still.State.Packed = 1;
            }
            Assert.False(f.Desk.IsDue(id));
        }
        // a firm in the dark still ships
        var dark = f.Add(IndustryKind.Manufacturing, 45);
        f.All[dark]!.Dark = true;
        f.All[dark]!.State.Packed = 1;
        Assert.True(f.Desk.IsDue(dark));
    }

    [Fact]
    public void ParkWithNothingToCarry_StaysIn_HoweverManyLorries()
    {
        var f = new Firms();
        var park = f.Add(IndustryKind.Logistics, 40, level: 3);
        f.Fleet.LogisticsLorries = [20, 20, 20];
        for (var i = 0; i < StepsPerDay; i++) Step(f, park);
        Assert.Empty(f.Trips);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 6)]
    [InlineData(3, 9)]
    public void Fleet_GrowsWithALogisticsPark(byte level, int lorries)
    {
        var f = new Firms();
        var park = f.Add(IndustryKind.Logistics, 40, level);
        f.All[park]!.State.Waiting = 10;
        while (f.Desk.IsDue(park)) f.Desk.Send(park, Gate);
        Assert.Equal((lorries, 10 - lorries, lorries), (f.Desk.LorriesOut(park), f.All[park]!.State.Waiting, f.All[park]!.State.Leaving));
    }

    /// <summary>Loads a park gets rid of in a day, when every trip takes 240 s (24 game minutes) and this many come in each step.</summary>
    private static int SentInADay(int lorries, int waiting, int loading = 30, float travel = 240)
    {
        var f = new Firms();
        var park = f.Add(IndustryKind.Logistics, 40, level: 3);
        f.Fleet.LogisticsLorries = [lorries, lorries, lorries];
        f.Fleet.LoadMinutes = loading;
        f.All[park]!.State.Waiting = waiting;
        var due = new Queue<(double At, int Id)>();
        f.OnTrip = trip => due.Enqueue((f.Clock.PhysicsSeconds + travel, trip.Owner.Id));
        for (var i = 0; i < StepsPerDay; i++)
        {
            while (due.TryPeek(out var next) && next.At <= f.Clock.PhysicsSeconds) f.Desk.Arrived(due.Dequeue().Id, failed: false, travel);
            Step(f, park);
        }
        return f.Trips.Count;
    }

    [Fact]
    public void MoreLorries_CarryMore_AsLongAsThereIsMoreToCarry()
    {
        var one = SentInADay(lorries: 1, waiting: 1000);
        Assert.InRange(one, 16, 20); // 24 min there, 24 back, 30 to load
        Assert.InRange(SentInADay(lorries: 2, waiting: 1000), one * 2 - 1, one * 2 + 1);
        Assert.Equal(10, SentInADay(lorries: 2, waiting: 10));
        Assert.Equal(10, SentInADay(lorries: 8, waiting: 10));
    }

    [Fact]
    public void SlowRoadsOrLoading_CarryLess()
    {
        var usual = SentInADay(lorries: 1, waiting: 1000);
        Assert.True(SentInADay(lorries: 1, waiting: 1000, loading: 90) < usual);
        Assert.True(SentInADay(lorries: 1, waiting: 1000, travel: 480) < usual);
        Assert.True(SentInADay(lorries: 1, waiting: 1000, loading: 0) > usual);
    }

    [Fact]
    public void ParksLorry_HasToDriveBackAndLoad_BeforeTheNextTrip()
    {
        var f = new Firms();
        f.Fleet.LogisticsLorries = [1, 1, 1];
        var park = f.Add(IndustryKind.Logistics, 40);
        f.All[park]!.State.Waiting = 5;
        f.Desk.Send(park, Gate);
        f.Desk.Arrived(0, failed: false, 90);
        Assert.Equal((0, 0), (f.Desk.LorriesOut(park), f.Desk.FreeLorries(park)));
        f.Clock.Tick = (long)((90 + 300) / SimClock.PhysicsPerTick) - 1; // as long back as there, and 30 game minutes to load
        Assert.False(f.Desk.IsDue(park));
        f.Clock.Tick++;
        Assert.True(f.Desk.IsDue(park));
    }

    [Fact]
    public void GoodsReachThePark_AndWaitThere()
    {
        var f = new Firms();
        var (factory, park) = (f.Add(IndustryKind.Manufacturing, 40), f.Add(IndustryKind.Logistics, 50));
        var state = f.All[park]!.State;
        f.All[factory]!.State.Packed = 1;
        f.Desk.Send(factory, Firms.Street(50), park);
        Assert.Equal((0, 1), (state.Waiting, state.Arriving));
        f.Desk.Arrived(0, failed: false, 90);
        Assert.Equal((1, 0), (state.Waiting, state.Arriving));

        // one that never gets there gives its place back
        f.Desk.Send(factory, Firms.Street(50), park);
        f.Desk.Arrived(1, failed: true, 90);
        Assert.Equal((1, 0), (state.Waiting, state.Arriving));

        // the factory may be pulled down meanwhile: its goods are on the lorry all the same
        f.Desk.Send(factory, Firms.Street(50), park);
        f.All[factory] = null;
        f.Desk.Arrived(2, failed: false, 90);
        Assert.Equal((2, 0), (state.Waiting, state.Arriving));
    }

    [Fact]
    public void GoodsForAParkThatIsGone_AreNobodys()
    {
        var f = new Firms();
        var (factory, park) = (f.Add(IndustryKind.Manufacturing, 40), f.Add(IndustryKind.Logistics, 50));
        f.Desk.Send(factory, Firms.Street(50), park);
        f.Rebuild(park, IndustryKind.Logistics, 50);
        f.Desk.Arrived(0, failed: false, 90);
        Assert.Equal((0, 0), (f.All[park]!.State.Waiting, f.All[park]!.State.Arriving));
    }

    [Fact]
    public void LoadThatNeverLeftTown_IsBackInThePark()
    {
        var f = new Firms();
        var park = f.Add(IndustryKind.Logistics, 40);
        var state = f.All[park]!.State;
        state.Waiting = 3;
        f.Desk.Send(park, Gate);
        Assert.Equal((2, 1), (state.Waiting, state.Leaving));
        f.Desk.Arrived(0, failed: true, 90);
        Assert.Equal((3, 0), (state.Waiting, state.Leaving));
        f.Clock.Tick = SimClock.TicksPerDay;
        f.Desk.Send(park, Gate);
        f.Desk.Arrived(1, failed: false, 90);
        Assert.Equal((2, 0), (state.Waiting, state.Leaving));
    }

    [Fact]
    public void NoLoadIsLostOrMadeUp()
    {
        var f = new Firms();
        for (var i = 0; i < 12; i++) f.Add(IndustryKind.Manufacturing, 30 + i, level: 3, seed: i * 91);
        var park = f.Add(IndustryKind.Logistics, 60, level: 2);
        for (var i = 0; i < 12; i++) f.Drives[(Firms.Street(30 + i), Firms.Street(60))] = 50;
        var state = f.All[park]!.State;
        var road = new Queue<(double At, TripRequest Trip)>();
        f.OnTrip = trip => road.Enqueue((f.Clock.PhysicsSeconds + 200, trip));
        var (brought, gone, ended) = (0, 0, 0);
        for (var step = 0; step < StepsPerDay * 3; step++)
        {
            f.Clock.Tick += SimClock.TicksPerDay / StepsPerDay;
            while (road.TryPeek(out var next) && next.At <= f.Clock.PhysicsSeconds)
            {
                var trip = road.Dequeue().Trip;
                var failed = ++ended % 7 == 0;
                if (!failed && trip.To == Firms.Street(60)) brought++;
                if (!failed && trip.From == Firms.Street(60)) gone++;
                f.Desk.Arrived(trip.Owner.Id, failed, 200);
            }
            for (var id = 0; id < f.Count; id++)
            {
                f.Desk.Pack(id);
                while (f.Desk.IsDue(id))
                {
                    var to = f.Desk.ParkFor(id);
                    f.Desk.Send(id, to >= 0 ? Firms.Street(60) : Gate, to);
                }
            }
            Assert.Equal(brought, gone + state.Waiting + state.Leaving);
            Assert.InRange(state.Waiting + state.Arriving, 0, 16 + 1); // a load that comes back may find its place taken
        }
        Assert.True(gone > 20 && brought > gone);
    }

    [Fact]
    public void FullPark_SendsFactoriesToTheNextOne()
    {
        var f = new Firms();
        var (factory, near, far) = (f.Add(IndustryKind.Manufacturing, 40), f.Add(IndustryKind.Logistics, 50), f.Add(IndustryKind.Logistics, 60, level: 2));
        f.Drives[(Firms.Street(40), Firms.Street(50))] = 70;
        f.Drives[(Firms.Street(40), Firms.Street(60))] = 90;
        (f.All[near]!.State.Waiting, f.All[near]!.State.Arriving) = (5, 2);
        Assert.Equal(near, f.Desk.ParkFor(factory));
        f.All[near]!.State.Arriving = 3; // eight for each level, those on their way included
        Assert.Equal(far, f.Desk.ParkFor(factory));
        f.All[far]!.State.Waiting = 16;
        Assert.Equal(-1, f.Desk.ParkFor(factory));
    }

    [Fact]
    public void LoadForMall_ComesBack_WhenItNeverGotThere()
    {
        var f = new Firms();
        var park = f.Add(IndustryKind.Logistics, 40, level: 3);
        Assert.False(f.Desk.CanServe(park)); // nothing in the yard, nothing for a mall
        f.All[park]!.State.Waiting = 1;
        Assert.True(f.Desk.CanServe(park));
        f.Desk.Lend(park, trip: 3);
        Assert.False(f.Desk.CanServe(park));
        f.Desk.Returned(3, back: 0, delivered: false);
        Assert.Equal((1, 0), (f.All[park]!.State.Waiting, f.All[park]!.State.Leaving));
    }

    [Fact]
    public void Park_KeepsLoadsBackForMalls()
    {
        var f = new Firms();
        var park = f.Add(IndustryKind.Logistics, 40, level: 3);
        f.All[park]!.State.Waiting = 1;
        Assert.True(f.Desk.IsDue(park));
        Assert.False(f.Desk.IsDue(park, keep: 1));
        f.All[park]!.State.Waiting = 2;
        Assert.True(f.Desk.IsDue(park, keep: 1));
    }

    [Fact]
    public void LorriesLentToMalls_AreTheSameOnes()
    {
        var f = new Firms();
        f.Fleet.LogisticsLorries = [1, 1, 2];
        var park = f.Add(IndustryKind.Logistics, 40, level: 3);
        f.All[park]!.State.Waiting = 5;
        f.Desk.Lend(park, trip: 7);
        Assert.Equal((1, 1), (f.Desk.LorriesOut(park), f.Desk.FreeLorries(park)));
        Assert.Equal(4, f.All[park]!.State.Waiting); // the mall's load comes out of the same yard
        f.Desk.Send(park, Gate);
        Assert.False(f.Desk.IsDue(park));

        f.Desk.Returned(7, back: 60, delivered: true);
        Assert.Equal(3, f.All[park]!.State.Waiting);
        Assert.Equal((1, 0), (f.Desk.LorriesOut(park), f.Desk.FreeLorries(park)));
        f.Clock.Tick = (long)((60 + 300) / SimClock.PhysicsPerTick);
        Assert.Equal(1, f.Desk.FreeLorries(park));
        f.Desk.Returned(7, back: 60, delivered: true); // nobody waits for it any more
        Assert.Equal(3, f.All[park]!.State.Waiting);
        Assert.Equal(1, f.Desk.LorriesOut(park));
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

        Assert.Equal(near, f.Desk.ParkFor(factory));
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
                new TripRequest(new(TripPurpose.Freight, 0), VehicleKinds.Truck, Firms.Street(40), Gate, FromLot: a),
                new TripRequest(new(TripPurpose.Freight, 1), VehicleKinds.Truck, Firms.Street(41), Firms.Street(50), FromLot: b),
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

        // the average follows slowly, and a lorry that never got through took three times as long as it should have
        f.Desk.Send(firm, Firms.Street(40));
        f.Desk.Arrived(1, failed: true, 5);
        var free = 1 * 24f / 11f + 12f; // at least one cell
        Assert.Equal(60f + (free - 60f) * 0.05f, state.FreightMean);
        Assert.Equal(90f + free * 3f, state.FreightActualToday);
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
        f.All[id]!.State.Packed = 1;
        Assert.False(f.Desk.IsDue(id)); // the new firm has to wait for it

        f.Desk.Arrived(0, failed: false, 90);
        Assert.Equal(0, f.Desk.LorriesOut(id));
        Assert.True(f.Desk.IsDue(id));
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
        f.Clock.Tick = 900; // 180 s: not yet more than three times that
        f.Desk.CountStuck();
        Assert.Equal(0, state.FreightTripsToday);
        f.Clock.Tick = 901;
        f.Desk.CountStuck();
        f.Desk.CountStuck();
        Assert.Equal((2, 360f, 1), (state.FreightTripsToday, state.FreightActualToday, f.Desk.LorriesOut(firm)));
        // each night it is still out goes on record
        var stuck = new HaulEnded(firm, HaulEnded.Outside, Firms.Street(40), Firms.Street(62), 60, 180, Failed: true);
        Assert.Equal([stuck, stuck], f.Ended);
        f.Desk.Arrived(0, failed: false, 200);
        Assert.Equal(stuck with { Took = 200, Failed = false }, f.Ended[^1]);
    }

    [Fact]
    public void DeliveriesToMalls_CountTowardsTheParksScoreToo()
    {
        var park = new FirmState();
        FreightDesk.NoteSent(park, 100);
        Assert.Equal((100f, 0), (park.FreightMean, park.FreightTripsToday));
        FreightDesk.NoteDone(park, failed: false, 150);
        FreightDesk.NoteDone(park, failed: true, 1);
        Assert.Equal((100f, 450f, 2), (park.FreightMean, park.FreightActualToday, park.FreightTripsToday));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void ALoadThatLeavesTown_IsAnExport_OneThatTurnsBackIsNot(bool failed, int exports)
    {
        var f = new Firms();
        var park = f.Add(IndustryKind.Logistics, 40);
        f.All[park]!.State.Waiting = 1;
        f.Desk.Send(park, Gate);
        Assert.Equal(0, f.Desk.ExportsToday);
        f.Desk.Arrived(f.Trips[0].Owner.Id, failed, 60);
        Assert.Equal((exports, exports), (f.Desk.ExportsToday, f.All[park]!.State.ExportsToday));
    }

    [Fact]
    public void WhatGoesToAParkOrAMall_IsNoExport()
    {
        var f = new Firms();
        int factory = f.Add(IndustryKind.Manufacturing, 30), park = f.Add(IndustryKind.Logistics, 40);
        f.All[factory]!.State.Packed = 1;
        f.Desk.Send(factory, Firms.Street(40), park);
        f.Desk.Arrived(f.Trips[0].Owner.Id, failed: false, 60);
        f.Desk.Lend(park, trip: 3);
        f.Desk.Returned(3, back: 60, delivered: true);
        Assert.Equal(0, f.Desk.ExportsToday);
    }

    [Fact]
    public void AParkPulledDownMeanwhile_StillExportedItsLoad_AndTheDayEndsForAll()
    {
        var f = new Firms();
        int gone = f.Add(IndustryKind.Logistics, 40), stays = f.Add(IndustryKind.Logistics, 50);
        foreach (var id in new[] { gone, stays })
        {
            f.All[id]!.State.Waiting = 1;
            f.Desk.Send(id, Gate);
        }
        f.All[gone] = null;
        foreach (var trip in f.Trips.ToArray()) f.Desk.Arrived(trip.Owner.Id, failed: false, 60);
        Assert.Equal(2, f.Desk.CloseExports());
        Assert.Equal((0, 0, 1), (f.Desk.ExportsToday, f.All[stays]!.State.ExportsToday, f.All[stays]!.State.ExportsYesterday));
        Assert.Equal(0, f.Desk.CloseExports());
    }
}
