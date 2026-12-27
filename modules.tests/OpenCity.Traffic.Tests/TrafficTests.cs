using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

public class TrafficTests
{
    private static Streets Road() => new Streets().Lay(10, 10, 30, 10, 2);

    [Fact]
    public void ACarOnAStraightRoad_ArrivesOnce()
    {
        var s = Road();
        s.Go(At(10, 10), At(30, 10), 7);
        s.Run(400); // 80 s; 480 m at 11 m/s at most need about 45
        var r = Assert.Single(s.Results);
        Assert.Equal((Person(7), TripOutcome.Arrived, false), (r.Owner, r.Outcome, r.Failed));
        Assert.InRange(r.Seconds, 40, 60);
    }

    [Fact]
    public void ATripToWhereItStarts_IsOverAtOnce()
    {
        var s = Road();
        s.Go(At(10, 10), At(10, 10), 7);
        Assert.Equal(new TripResult(Person(7), TripOutcome.Arrived, 0, At(10, 10)), Assert.Single(s.Results));
    }

    [Theory]
    [InlineData(TripPurpose.Person)]
    [InlineData(TripPurpose.Garbage)]
    [InlineData(TripPurpose.Delivery)]
    [InlineData(TripPurpose.Freight)]
    [InlineData(TripPurpose.Party)]
    public void WhoSentTheVehicle_HearsOfIt(TripPurpose purpose)
    {
        var s = Road();
        var who = new TripOwner(purpose, 12);
        s.Traffic.Send(new TripRequest(who, VehicleKinds.Truck, At(10, 10), At(30, 10)), s.Now);
        s.RunUntil(() => s.Results.Count > 0);
        Assert.Equal(who, s.Results[0].Owner);
    }

    /// <summary>Word of an arrival goes out while the vehicles are being stepped. Whoever is sent in answer is not lost: he is on the road the next time lanes are entered.</summary>
    [Fact]
    public void AnAnswerToAnArrival_SetsOffTheNextTimeLanesAreEntered()
    {
        // trips of all lengths, from every moment
        for (var to = 13; to < 20; to++)
        for (var wait = 0; wait < 5; wait++)
        {
            var s = Road();
            s.Run(wait);
            s.Told = r =>
            {
                if (r.Owner.Id == 0) s.Go(At(10, 10), At(30, 10), 1);
            };
            s.Go(At(10, 10), At(to, 10), 0);
            s.RunUntil(() => s.Results.Count == 1);
            Assert.Equal(1, s.Traffic.Count + s.Traffic.PendingCount);
            s.Run(2);
            Assert.Equal(1, s.Traffic.Count);
        }
    }

    [Fact]
    public void ThoseInAQueue_KeepTheirDistance()
    {
        var s = Road();
        for (var i = 0; i < 5; i++) s.Go(At(10, 10), At(30, 10), i);
        for (var k = 0; k < 100; k++)
        {
            s.Run(1);
            var xs = s.Views().Select(v => v.X).Order().ToArray();
            for (var i = 1; i < xs.Length; i++) Assert.True(xs[i] - xs[i - 1] >= SolidTraffic.LengthOf(VehicleKinds.Car), $"gap {xs[i] - xs[i - 1]}");
        }
        s.Run(600);
        Assert.Equal(5, s.Results.Count(r => !r.Failed));
    }

    [Fact]
    public void ARedLight_HoldsThemBack()
    {
        var s = Road().Lay(20, 5, 20, 15, 2);
        var cross = At(20, 10);
        Assert.True(s.Roads.IsIntersection(cross));
        for (var i = 0; i < 4; i++)
        {
            s.Go(At(10, 10), At(30, 10), i);
            s.Go(At(20, 5), At(20, 15), 100 + i);
        }
        for (var k = 0; k < 1500; k++)
        {
            s.Run(1);
            foreach (var v in s.Views())
                Assert.False(v.Dir == (byte)Dir4.S && v.Z is > 10 * 24 + 4 and < 10 * 24 + 13 && Math.Abs(v.X - 20.5f * 24) < 8 && v.Speed > 0 && s.Traffic.IsGreen(cross, (int)Dir4.E), "crossed on red");
        }
        Assert.Equal(8, s.Results.Count(r => !r.Failed));
    }

    /// <summary>A direct road and a way round; once the direct one is jammed the way round is quicker.</summary>
    [Fact]
    public void AJam_IsDrivenRound()
    {
        var s = Road().Lay(10, 10, 10, 14, 2).Lay(10, 14, 30, 14, 2).Lay(30, 10, 30, 14, 2);
        int start = At(10, 10), dest = At(30, 10);
        Assert.Equal(RoadNetwork.LinkId(start, (int)Dir4.E), s.Traffic.Drives.NextLink(start, dest));
        var free = s.Traffic.Drives.TravelSeconds(start, dest);
        // a bus stands in the only lane, and everybody behind it
        s.Bus(At(20, 10), At(28, 10));
        s.RunUntil(() => s.Results.Count == 1);
        for (var i = 0; i < 60; i++) s.Go(At(12, 10), At(29, 10), i);
        s.Run(1500 - (int)s.Tick);
        Assert.True(s.Traffic.Congestion(RoadNetwork.LinkId(At(26, 10), (int)Dir4.E)) > 0.3f);
        Assert.True(s.Traffic.Drives.TravelSeconds(start, dest) > free);
        Assert.Equal(RoadNetwork.LinkId(start, (int)Dir4.S), s.Traffic.Drives.NextLink(start, dest));
    }

    [Fact]
    public void WhereNoRoadLeads_TheTripFailsAtOnce()
    {
        var s = new Streets().Lay(10, 10, 15, 10, 2).Lay(30, 10, 35, 10, 2);
        s.Go(At(10, 10), At(35, 10), 1);
        Assert.Equal((Person(1), TripOutcome.NoRoute), (Assert.Single(s.Results).Owner, s.Results[0].Outcome));
        Assert.Equal(0, s.Traffic.Count + s.Traffic.PendingCount);
    }

    [Fact]
    public void AgainstAOneWayStreet_NoRoadLeads()
    {
        var s = Road().OneWay(At(20, 10), Dir4.E);
        s.Go(At(30, 10), At(10, 10), 1);
        Assert.Equal(TripOutcome.NoRoute, Assert.Single(s.Results).Outcome);
        s.Go(At(10, 10), At(30, 10), 2);
        s.RunUntil(() => s.Results.Count == 2);
        Assert.Equal(TripOutcome.Arrived, s.Results[1].Outcome);
    }

    [Fact]
    public void PathsToAThousandPlaces_AreNotRebuiltWhileTrafficIsUnchanged()
    {
        var s = new Streets();
        for (var y = 20; y < 120; y += 5) s.Lay(40, y, 110, y, 2);
        s.Lay(40, 20, 40, 115, 2);
        var places = Enumerable.Range(0, Grid.CellCount).Where(c => s.Roads.Lanes[c] > 0).Take(1200).ToList();
        Assert.Equal(1200, places.Count);
        foreach (var d in places) s.Traffic.Drives.NextLink(places[0], d);
        var built = s.Traffic.Paths.TreesBuilt;
        foreach (var d in places) s.Traffic.Drives.NextLink(places[0], d);
        Assert.Equal(built, s.Traffic.Paths.TreesBuilt);
    }

    [Fact]
    public void ABend_IsDrivenAsAQuarterCircle()
    {
        // east along y=50, then south down x=60
        var s = new Streets().Lay(50, 50, 60, 50, 2).Lay(60, 50, 60, 60, 2);
        s.Go(At(50, 50), At(60, 60), 1);
        float cx = 60.5f * Grid.CellMeters, cz = 50.5f * Grid.CellMeters, lastHeading = 0;
        var turning = 0;
        s.RunUntil(() => s.Traffic.Count > 0);
        while (s.Results.Count == 0)
        {
            s.Run(1);
            if (s.Views() is not [var v]) break;
            Assert.True(Math.Abs(v.Heading - lastHeading) < 0.35f, "it steers through, it never snaps round");
            lastHeading = v.Heading;
            if (Math.Abs(v.X - cx) >= 12 || Math.Abs(v.Z - cz) >= 12) continue;
            // on the arc round the inner corner of the cell: a right turn runs inside the centre line
            var r = MathF.Sqrt((v.X - (cx - 12)) * (v.X - (cx - 12)) + (v.Z - (cz + 12)) * (v.Z - (cz + 12)));
            Assert.InRange(r, 12 - 1.75f - 1, 12 - 1.75f + 1);
            if (v.Heading is > 0.1f and < 1.47f) turning++;
        }
        Assert.True(turning > 3, $"samples mid-turn={turning}");
        Assert.InRange(lastHeading, MathF.PI / 2 - 0.05f, MathF.PI / 2 + 0.05f);
    }

    [Fact]
    public void WhoIsRecalled_IsGoneWithoutAWord_AndNobodyElse()
    {
        var s = Road();
        for (var i = 0; i < 10; i++) s.Go(At(10, 10), At(30, 10), i);
        s.Run(60);
        Assert.True(s.Traffic.Count > 1 && s.Traffic.PendingCount > 1);
        s.Traffic.Recall(new HashSet<TripOwner> { Person(0), Person(1), Person(8), Person(9) });
        Assert.Equal(6, s.Traffic.Count + s.Traffic.PendingCount);
        s.RunUntil(() => s.Results.Count == 6);
        s.Run(500);
        Assert.Equal(Enumerable.Range(2, 6).Select(Person), s.Results.Select(r => r.Owner).OrderBy(o => o.Id));
    }

    [Fact]
    public void WhoIsRedirected_GoesToTheQuickestDoorThere_AndNobodyElse()
    {
        var s = Road();
        s.Go(At(12, 10), At(30, 10), 1);
        s.Go(At(14, 10), At(28, 10), 2);
        s.Go(At(16, 10), At(30, 10), 3);
        s.Run(30);
        s.Traffic.Redirect(new Dictionary<TripOwner, Doorway[]> { [Person(1)] = [new(At(35, 10), 1, true), new(At(22, 10), 1, true)] });
        Assert.Equal([(1, At(22, 10)), (2, At(28, 10)), (3, At(30, 10))], s.Traffic.Cars.Select(c => (c.Owner, c.Dest)).Order());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADoorThatGoes_SendsThoseBoundForIt_AndThoseWaitingInIt_ToAnotherOfTheSameBuilding(bool leaping)
    {
        // a ring with a building inside its lower right corner
        const int Lot = 7;
        var s = new Streets().Lay(10, 10, 30, 10, 2).Lay(10, 20, 30, 20, 2).Lay(10, 10, 10, 20, 2).Lay(30, 10, 30, 20, 2).Building(At(29, 19), Lot);
        s.Traffic.FixedSignals = true;
        Doorway east = new(At(30, 19), (int)Dir4.W, true), south = new(At(29, 20), (int)Dir4.N, true);
        if (leaping) s.Traffic.BeginLeap(s.Now);
        for (var i = 0; i < 3; i++) s.Traffic.Send(new TripRequest(Person(i), VehicleKinds.Car, At(12, 10), east.Cell, ToSide: east.Side, ToLot: Lot), s.Now);
        for (var i = 3; i < 9; i++) s.Traffic.Send(new TripRequest(Person(i), VehicleKinds.Car, east.Cell, At(12, 10), FromSide: east.Side, FromLot: Lot), s.Now);
        s.Run(20);
        Assert.True(s.Traffic.WaitToLeave(east.Cell) > 0);
        s.Roads.Set(east.Cell, 0);
        s.Components.Recompute();
        s.Traffic.OnRoadsChanged(() => new Dictionary<Footing, Doorway[]> { [east.Foot] = [south] });
        s.RunUntil(() => s.Results.Count == 9);
        Assert.All(s.Results.Where(r => r.Owner.Id < 3), r => Assert.Equal((TripOutcome.Arrived, south.Cell), (r.Outcome, r.At)));
        // whoever stood on the road that was taken up is gone with it
        Assert.True(s.Results.Count(r => r.Owner.Id >= 3 && r.Outcome == TripOutcome.Arrived) >= 4);
    }

    [Fact]
    public void WhoIsCalledHomeBeforeSettingOut_IsBackAtOnce_AndHoldsNobodyUp()
    {
        var s = Road();
        for (var id = 0; id < 6; id++) s.Go(At(12, 10), At(30, 10), id);
        s.Go(At(12, 10), At(28, 10), 6);
        Assert.True(s.Traffic.PendingCount > 1);
        s.Traffic.Redirect(Enumerable.Range(0, 6).ToDictionary(Person, _ => Doors.Street(At(12, 10))));
        s.RunUntil(() => s.Results.Count == 7);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    [Theory]
    [InlineData((byte)4)]
    [InlineData((byte)6)]
    public void OutOfALotRightBeforeAJunction_OneStillTurnsLeft(byte lanes)
    {
        int lot = Streets.At(31, 29), from = Streets.At(31, 30), to = Streets.At(30, 34);
        // westwards, then left to the south; whoever misses the turn has to go round by x = 10
        var s = new Streets().Lay(10, 30, 50, 30, lanes).Lay(30, 30, 30, 45, 4).Lay(10, 45, 30, 45, 4).Lay(10, 30, 10, 45, 4).Building(lot);
        s.Traffic.FixedSignals = true;
        s.Go(from, to, 1, VehicleKinds.Truck);
        s.RunUntil(() => s.Results.Count == 1);
        Assert.Equal(TripOutcome.Arrived, s.Results[0].Outcome);
        Assert.InRange(s.Results[0].Seconds, 5, 45);
    }
}
