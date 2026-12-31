using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>Highways lead outside where they reach the edge of the map, and no other road does.</summary>
public class GateTests
{
    private const int Y = 80, East = Grid.Size - 1, Highway = 10, Approach = (int)(Traffic.ApproachSeconds / SimClock.PhysicsPerTick) + 1;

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

    /// <summary>Streets of which up to two lead outside at the edge.</summary>
    private static Streets Open(int gate, int other = -1)
    {
        var s = new Streets();
        (s.Traffic.OwnHighwayEnd, s.Traffic.HighwayEnd) = (gate, other);
        return s;
    }

    [Fact]
    public void OnlyTheEndsOfHighways_AreGates()
    {
        var s = WithHighway();
        Assert.Equal([At(Highway, 0), At(Highway, East)], s.Traffic.Gates);
        s.Lay(Highway + 1, Y, East, Y, 4);
        Assert.Equal([At(Highway, 0), At(Highway, East)], s.Traffic.Gates);
        Assert.False(s.Traffic.IsGate(At(East, Y)));
        s.Traffic.OwnHighwayEnd = At(East, Y);
        s.Changed();
        Assert.Equal([At(Highway, 0), At(Highway, East), At(East, Y)], s.Traffic.Gates);
        Assert.True(s.Traffic.IsGate(At(East, Y)));
        Assert.False(s.Traffic.IsGate(-1));
    }

    [Fact]
    public void OnlyRoadsJoinedToAGate_LeadOutside()
    {
        var s = Open(At(East, 20)).Lay(140, 20, East, 20, 2).Lay(50, 20, 60, 20, 2);
        Assert.True(s.Traffic.LeadsOutside(s.Components.Of(At(141, 20))));
        Assert.False(s.Traffic.LeadsOutside(s.Components.Of(At(55, 20))));
        Assert.False(s.Traffic.LeadsOutside(-1));
    }

    [Fact]
    public void TheQuickerGateWins_AndNearTiesTakeTurns()
    {
        var s = Open(At(0, Y), At(East, Y)).Lay(0, Y, East, Y, 4);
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

    [Fact]
    public void EverybodyGetsInAtOnce()
    {
        var s = WithHighway();
        for (var i = 0; i < 60; i++) s.Enter(At(Highway, 0), At(Highway + 3, Y), i);
        s.Run(Approach);
        Assert.Equal(60, s.Traffic.Count + s.Traffic.PendingCount);
    }

    /// <summary>A lorry nobody waits for any more leaves town by the quickest gate from where it is.</summary>
    [Fact]
    public void TheNearestGate_IsSoughtFromWhereTheVehicleIs()
    {
        var s = Open(At(0, Y), At(East, Y)).Lay(0, Y, East, Y, 4);
        s.Go(At(20, Y), At(80, Y), 1);
        s.Go(At(140, Y), At(80, Y), 2);
        s.Run(20);
        s.Traffic.Redirect(new Dictionary<TripOwner, Doorway[]> { [Person(1)] = [], [Person(2)] = [] });
        Assert.Equal([(1, At(0, Y)), (2, At(East, Y))], s.Traffic.Cars.Select(c => (c.Owner, c.Dest)).Order());
    }

    [Fact]
    public void CarsAreSeen_OnTheRoadBeyondTheEdge_BothWays()
    {
        var s = Open(At(East, Y)).Lay(100, Y, East, Y, 2);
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

    /// <summary>From its terminal south of the street off the map, back in with the other cars, and into the terminal.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACoachDrivesOffTheMap_ComesBack_AndGoesInside(bool leaping)
    {
        int gate = At(East, Y), door = At(East - 20, Y);
        var s = Open(gate).Lay(East - 30, Y, East, Y, 2);
        s.Building(At(East - 20, Y + 1));
        if (leaping) s.Traffic.BeginLeap(s.Now);
        var coach = new TripOwner(TripPurpose.Bus, 0);
        s.Traffic.Send(new TripRequest(coach, VehicleKinds.Bus, door, gate, ToOutside: true, FromSide: s.Door(door)), s.Now);
        s.RunUntil(() => s.Results.Count == 1);
        Assert.Equal((0, false), (s.Traffic.Count, s.Traffic.Stands(coach.Number)));

        for (var i = 1; i <= 6; i++) s.Enter(gate, At(East - 28, Y), i);
        s.Traffic.Send(new TripRequest(coach, VehicleKinds.Bus, gate, door, FromOutside: true, ToSide: s.Door(door)), s.Now);
        s.RunUntil(() => s.Results.Count == 8);
        Assert.Equal((0, false), (s.Traffic.Count, s.Traffic.Stands(coach.Number)));
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }
}
