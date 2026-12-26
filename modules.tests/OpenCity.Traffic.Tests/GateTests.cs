using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>Roads that reach the edge of the map lead outside.</summary>
public class GateTests
{
    private const int Y = 80, East = Grid.Size - 1, Minute = SimClock.TicksPerGameMinute, Highway = 10, Approach = (int)(Traffic.ApproachSeconds / SimClock.PhysicsPerTick) + 1;

    /// <summary>The highway down the west side, and a street off it.</summary>
    private static Streets WithHighway()
    {
        var s = new Streets();
        (s.Traffic.HighwayEnd, s.Traffic.HighwayEnd2) = (At(Highway, 0), At(Highway, East));
        for (var y = 0; y < Grid.Size; y++)
        {
            s.Roads.Set(At(Highway, y), 6);
            s.Roads.Highway[At(Highway, y)] = true;
        }
        return s.Lay(Highway + 1, Y, Highway + 3, Y, 4);
    }

    [Fact]
    public void ARoadToTheEdge_IsAGate()
    {
        var s = WithHighway();
        Assert.Equal([At(Highway, 0), At(Highway, East)], s.Traffic.Gates);
        s.Lay(Highway + 1, Y, East, Y, 4);
        Assert.Equal([At(Highway, 0), At(Highway, East), At(East, Y)], s.Traffic.Gates);
        Assert.True(s.Traffic.IsGate(At(East, Y)));
        s.Lay(East, Y, East, Y, 0);
        Assert.False(s.Traffic.IsGate(At(East, Y)));
        Assert.False(s.Traffic.IsGate(-1));
    }

    [Fact]
    public void OneWayRoads_AndRoadsAlongTheEdge_AreNotGates()
    {
        var s = new Streets().Lay(140, 20, East, 20, 2);
        Assert.Single(s.Traffic.Gates);
        for (var x = 140; x <= East; x++) s.Roads.SetOneWay(At(x, 20), (sbyte)Dir4.E);
        s.Changed();
        Assert.Empty(s.Traffic.Gates);
        s.Lay(East, 40, East, 60, 2).Lay(0, 0, 30, 0, 2);
        Assert.Empty(s.Traffic.Gates);
        // two streets side by side along the edge are one way out, not twenty
        s.Lay(East - 1, 40, East - 1, 60, 2);
        Assert.Single(s.Traffic.Gates);
    }

    [Fact]
    public void OnlyRoadsJoinedToAGate_LeadOutside()
    {
        var s = new Streets().Lay(140, 20, East, 20, 2).Lay(50, 20, 60, 20, 2);
        Assert.True(s.Traffic.LeadsOutside(s.Components.Of(At(141, 20))));
        Assert.False(s.Traffic.LeadsOutside(s.Components.Of(At(55, 20))));
        Assert.False(s.Traffic.LeadsOutside(-1));
    }

    [Fact]
    public void TheQuickerGateWins_AndNearTiesTakeTurns()
    {
        var s = new Streets().Lay(0, Y, East, Y, 4);
        int west = At(0, Y), east = At(East, Y);
        for (var who = 0; who < 4; who++)
        {
            Assert.Equal(east, s.Traffic.GateFor(At(130, Y), who, inbound: true));
            Assert.Equal(west, s.Traffic.GateFor(At(30, Y), who, inbound: false));
        }
        Assert.Equal(2, Enumerable.Range(0, 4).Select(who => s.Traffic.GateFor(At(80, Y), who, inbound: true)).Distinct().Count());
        s.Lay(50, 20, 60, 20, 2);
        Assert.Equal(-1, s.Traffic.GateFor(At(55, 20), 0, inbound: true));
        Assert.Equal(-1, s.Traffic.GateFor(-1, 0, inbound: true));
    }

    /// <summary>Two cars per lane coming in, each minute.</summary>
    [Theory]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    public void SoManyCarsAMinuteGetIn_AndTheWaitCounts(byte lanes, int aMinute)
    {
        var s = new Streets().Lay(100, Y, East, Y, lanes);
        var gate = At(East, Y);
        for (var i = 0; i < 60; i++) s.Enter(gate, At(140, Y), i);
        Assert.Equal(60f / aMinute * 10, s.Traffic.GateWait(gate));
        Assert.Equal(0, s.Traffic.QueuedOutside(s.Now)); // still driving up
        s.Run(Approach);
        var before = s.Traffic.QueuedOutside(s.Now);
        Assert.InRange(before, 60 - lanes, 60);
        for (var minute = 1; minute <= 5; minute++)
        {
            s.Run(Minute);
            Assert.Equal(before - minute * aMinute, s.Traffic.QueuedOutside(s.Now));
        }
        s.Run(60 * Minute);
        Assert.Equal(60, s.Results.Count);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        // the last one stood outside for the sixty ahead of it; the drive up to the edge is nobody's commute
        var wait = 60f / aMinute * 10;
        Assert.InRange(s.Results[^1].Seconds - s.Results[0].Seconds, wait * 0.8f, wait * 1.2f);
        Assert.True(s.Results[0].Seconds < 60, $"first {s.Results[0].Seconds}");
    }

    [Fact]
    public void TheHighwayHasNoLimit()
    {
        var s = WithHighway();
        for (var i = 0; i < 60; i++) s.Enter(At(Highway, 0), At(Highway + 3, Y), i);
        Assert.Equal(0, s.Traffic.GateWait(At(Highway, 0)));
        s.Run(Approach);
        Assert.Equal(0, s.Traffic.QueuedOutside(s.Now));
        Assert.Equal(60, s.Traffic.Count + s.Traffic.PendingCount);
    }

    [Fact]
    public void ClosingAGate_SendsTheQueueAndTheCarsToAnother_OrEndsTheTrip()
    {
        var s = new Streets().Lay(0, Y, East, Y, 4);
        for (var i = 0; i < 20; i++) s.Enter(At(East, Y), At(80, Y), i);
        for (var i = 0; i < 3; i++) s.Go(At(90, Y), At(East, Y), i);
        s.Run(50);
        s.Lay(East, Y, East, Y, 0);
        s.Run(72000 / 2);
        Assert.Equal(23, s.Results.Count);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        Assert.Equal(23, s.Results.Select(r => r.Owner).Distinct().Count());

        s.Results.Clear();
        for (var i = 0; i < 20; i++) s.Enter(At(0, Y), At(80, Y), i);
        s.Lay(0, Y, 0, Y, 0);
        Assert.Equal(Enumerable.Range(0, 20).Select(i => new TripResult(new(TripPurpose.Party, i), TripOutcome.GateClosed, 0)), s.Results);
        Assert.Equal(0, s.Traffic.QueuedOutside(s.Now + 1000));
    }

    /// <summary>A lorry nobody waits for any more leaves town by the quickest gate from where it is.</summary>
    [Fact]
    public void TheNearestGate_IsSoughtFromWhereTheVehicleIs()
    {
        var s = new Streets().Lay(0, Y, East, Y, 4);
        s.Go(At(20, Y), At(80, Y), 1);
        s.Go(At(140, Y), At(80, Y), 2);
        s.Run(20);
        s.Traffic.Redirect([At(80, Y)], new Dictionary<TripOwner, int> { [Person(1)] = Traffic.NearestGate, [Person(2)] = Traffic.NearestGate });
        Assert.Equal([(1, At(0, Y)), (2, At(East, Y))], s.Traffic.Cars.Select(c => (c.Owner, c.Dest)).Order());
    }

    [Fact]
    public void CarsAreSeen_OnTheRoadBeyondTheEdge_BothWays()
    {
        var s = new Streets().Lay(100, Y, East, Y, 2);
        var views = new List<VehicleView>();
        void Look()
        {
            s.Traffic.Snapshot(views);
            s.Traffic.SnapshotOutside(views, s.Now);
        }
        s.Enter(At(East, Y), At(110, Y), 1);
        s.Run(20);
        Look();
        var car = Assert.Single(views);
        Assert.True(car.X > (Grid.Size + 5) * Grid.CellMeters && Math.Abs(car.Heading) > 3, $"x={car.X} heading={car.Heading}");
        s.RunUntil(() => s.Results.Count == 1);
        s.Go(At(150, Y), At(East, Y), 2);
        var far = 0f;
        for (var i = 0; i < 1000; i++)
        {
            s.Run(1);
            Look();
            if (views.Count > 0) far = Math.Max(far, views[0].X);
        }
        Assert.True(far > (Grid.Size + 30) * Grid.CellMeters, $"far={far}");
        Assert.Empty(views);
    }

    /// <summary>Busiest in the rush hours, thin at night; and nobody it belongs to.</summary>
    [Fact]
    public void ThroughTraffic_KeepsToTheHighway_AndIsCountedByTheDay()
    {
        var s = WithHighway();
        int Sent(int hour)
        {
            s.Traffic.StartDay();
            for (var m = 0; m < 60; m++) s.Traffic.PassThrough(hour * 60 + m, s.Now);
            return s.Traffic.ThroughToday;
        }
        Assert.Equal((360, 240), (Sent(7), Sent(12)));
        Assert.InRange(Sent(3), 30, 90);
        var all = 600 + s.Traffic.ThroughToday;
        s.RunUntil(() => s.Results.Count == all, 50_000);
        Assert.All(s.Results, r => Assert.Equal((TripPurpose.Passing, TripOutcome.Arrived), (r.Owner.Purpose, r.Outcome)));
    }

    [Fact]
    public void WithoutAHighway_NobodyPassesThrough()
    {
        var s = new Streets().Lay(0, Y, East, Y, 4);
        s.Traffic.PassThrough(8 * 60, s.Now);
        Assert.Equal(0, s.Traffic.ThroughToday);
    }

    /// <summary>From its terminal south of the street off the map by a gate of the player's own, back in behind the cars that wait there, and into the terminal.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACoachDrivesOffTheMap_QueuesToComeBack_AndGoesInside(bool leaping)
    {
        int gate = At(East, Y), door = At(East - 20, Y);
        var s = new Streets().Lay(East - 30, Y, East, Y, 2);
        s.Traffic.SetLot(At(East - 20, Y + 1), LotKind.BusDepot);
        if (leaping) s.Traffic.BeginLeap(s.Now);
        var coach = new TripOwner(TripPurpose.Bus, 0);
        s.Traffic.Send(new TripRequest(coach, VehicleKinds.Bus, door, gate, DepotCell: door, ToOutside: true), s.Now);
        s.RunUntil(() => s.Results.Count == 1);
        Assert.Equal((0, false), (s.Traffic.Count, s.Traffic.Stands(coach.Number)));

        for (var i = 1; i <= 6; i++) s.Enter(gate, At(East - 28, Y), i);
        s.Traffic.Send(new TripRequest(coach, VehicleKinds.Bus, gate, door, FromOutside: true, DepotCell: door), s.Now);
        s.Run(Approach);
        Assert.True(s.Traffic.QueuedOutside(s.Now) >= 5);
        s.RunUntil(() => s.Traffic.QueuedOutside(s.Now) == 1);
        Assert.DoesNotContain(s.Results.Skip(1), r => r.Owner == coach);
        s.RunUntil(() => s.Results.Count == 8);
        Assert.Equal((0, false), (s.Traffic.Count, s.Traffic.Stands(coach.Number)));
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }
}
