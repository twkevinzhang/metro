namespace OpenCity.Sim.Tests.Transit;

/// <summary>Coach terminals: coaches between their door and the way out of the map.</summary>
public class CoachTests
{
    private const int Y = 10;
    private static readonly Int2 Gate = new(0, Y), West = new(12, Y), Mid = new(20, Y), East = new(38, Y), FarGate = new(45, Y);
    private static readonly int OffMap = RidePlan.OffMap;

    /// <summary>One street from edge to edge with no bus depot; the way out at its far end only on demand.</summary>
    private static Town Street(bool far = false)
    {
        var t = new Town().Street(Gate, FarGate, 4);
        t.Gates.Add(Grid.Index(Gate));
        if (far) t.Gates.Add(Grid.Index(FarGate));
        return t;
    }

    private static int Terminal(Town t, Int2 door, int coaches = BusNetwork.DefaultBuses) => t.Terminal(door + new Int2(0, 1), Grid.Index(door), coaches);
    private static int[] Cells(params Int2[] at) => [.. at.Select(Grid.Index)];
    private static void Board(Town t, int from, int to, RidePlan plan, int token) => t.Transit.Board(token, from, to, plan, t.Now);
    private static List<TransitEvent> Ends(Town t) => [.. t.Heard.Where(e => e is RideArrived or Stranded)];

    [Fact]
    public void CoachesSetOffByThemselves_ToTheQuickestWayOut_WithoutADepotOrALineOfTheCity()
    {
        var t = Street(far: true);
        var id = Terminal(t, East);
        var line = t.Buses.Network.CoachesOf(id)!;
        Assert.Equal(Cells(East, FarGate), line.Stops);
        Assert.Equal(BusNetwork.DefaultBuses, line.Buses);
        Assert.Empty(t.Buses.Network.Lines);
        Assert.Equal(CoachTrouble.None, t.Buses.TroubleOf(line));
        Assert.True(t.Buses.IsTerminalDoor(Grid.Index(East)));
        Assert.True(t.RunUntil(() => t.Heard.Exists(e => e is BusGo { Trip.FromOutside: true }), 20_000));
        Assert.True(t.Buses.SetBuses(line.Id, 20, t.Now));
        Assert.Equal(20, line.Buses);
        t.Buses.SetBuses(line.Id, 99, t.Now);
        Assert.Equal(BusNetwork.MaxBuses, line.Buses);
        // all twelve lines of the city are still to be had
        t.Build(BuildingKind.BusDepot, new(30, Y + 1), Grid.Index(30, Y));
        for (var i = 0; i < BusNetwork.MaxLines; i++) t.BusLine(false, West, Mid);
        Assert.Equal(BusNetwork.MaxLines, t.Buses.Network.Lines.Count);
    }

    [Fact]
    public void ALineOfTheCityStopsAtTheDoor_ButNeverOutside()
    {
        var t = Street();
        Terminal(t, West);
        t.Build(BuildingKind.BusDepot, new(30, Y + 1), Grid.Index(30, Y));
        t.BusLine(false, West, East);
        Assert.False(t.Buses.AddLine(Cells(Gate, East), false, t.Now));
    }

    [Fact]
    public void PeopleRideIn_AndHome_AndTheWayUpToTheGateIsNoPartOfIt()
    {
        var t = Street();
        var line = t.Buses.Network.CoachesOf(Terminal(t, East))!;
        var door = Grid.Index(39, Y);
        var quote = t.Transit.Quote(OffMap, door);
        Assert.Equal(RidePlan.ByBus(Grid.Index(Gate), Grid.Index(East)), quote.ByBus);
        bool Leaves(int since) => t.Heard.Skip(since).Any(e => e is BusGo { Trip.FromOutside: true });
        Assert.True(t.RunUntil(() => Leaves(0), 20_000));
        var from = t.Now;
        Board(t, OffMap, door, quote.ByBus, 1);
        t.Run(1);
        Assert.Equal((1, 0), t.Buses.WaitingFor(line));
        var gone = t.Heard.Count;
        Assert.True(t.RunUntil(() => Leaves(gone), 20_000));
        Assert.True(t.RunUntil(() => Ends(t).Count == 1, 20_000));
        var spent = t.Now - from - Shared.ApproachSeconds;
        Assert.InRange(Assert.IsType<RideArrived>(Ends(t)[0]).Seconds, spent - 1, spent + 1);

        var back = t.Transit.Quote(door, OffMap);
        Assert.Equal(RidePlan.ByBus(Grid.Index(East), Grid.Index(Gate)), back.ByBus);
        Board(t, door, OffMap, back.ByBus, 2);
        Assert.True(t.RunUntil(() => Ends(t).Count == 2, 20_000));
        Assert.IsType<RideArrived>(Ends(t)[1]);
        Assert.Equal(2 * BusNetwork.Fare, t.Buses.CloseDay().Income);
        Assert.Equal(2, line.RidersYesterday);
        Assert.Equal(2 * BusNetwork.Fare - line.Buses * BusNetwork.BusUpkeep, line.BalanceYesterday);
    }

    [Fact]
    public void FartherThanAWalk_TheyChangeToALineOfTheCity_OrDoNotRideAtAll()
    {
        var t = Street();
        Terminal(t, West);
        var work = Grid.Index(39, Y);
        Assert.Equal(float.PositiveInfinity, t.Transit.Quote(OffMap, work).Bus);
        t.Build(BuildingKind.BusDepot, new(30, Y + 1), Grid.Index(30, Y));
        t.BusLine(false, West, East);
        var quote = t.Transit.Quote(OffMap, work);
        Assert.True(float.IsFinite(quote.Bus));
        Board(t, OffMap, work, quote.ByBus, 1);
        Assert.True(t.RunUntil(() => Ends(t).Count == 1, 20_000));
        Assert.IsType<RideArrived>(Ends(t)[0]);
        Assert.Equal(2 * BusNetwork.Fare, t.Buses.CloseDay().Income);
    }

    [Fact]
    public void NobodyInTheCityRidesOutAndBackIn()
    {
        var t = Street();
        Terminal(t, West);
        Terminal(t, East);
        Assert.Equal(float.PositiveInfinity, t.Transit.Quote(Grid.Index(West), Grid.Index(East)).Bus);
        Assert.Equal(float.PositiveInfinity, t.Transit.Quote(Grid.Index(1, Y), Grid.Index(West)).Bus);
        Assert.True(float.IsFinite(t.Transit.Quote(OffMap, Grid.Index(West)).Bus));
    }

    [Fact]
    public void AWayOutThatStillWorksIsKept_AndOneThatGoesIsChanged()
    {
        var t = Street(far: true);
        t.Gates.Remove(Grid.Index(FarGate));
        var line = t.Buses.Network.CoachesOf(Terminal(t, East))!;
        Assert.Equal(Cells(East, Gate), line.Stops);
        t.Gates.Add(Grid.Index(FarGate));
        t.Buses.RoadsChanged(t.Now);
        Assert.Equal(Cells(East, Gate), line.Stops);
        Board(t, OffMap, Grid.Index(39, Y), RidePlan.ByBus(Grid.Index(Gate), Grid.Index(East)), 1);
        t.Run(1);
        t.Gates.Remove(Grid.Index(Gate));
        t.Roads.Set(Grid.Index(Gate), 0);
        t.Buses.RoadsChanged(t.Now);
        Assert.Equal(Cells(East, FarGate), line.Stops);
        Assert.Equal(OffMap, Assert.IsType<Stranded>(Assert.Single(Ends(t))).From);
        Assert.False(t.Buses.Network.IsOutside(Grid.Index(Gate)));
        t.Run(5_000);
        Assert.Single(Ends(t));
    }

    [Theory]
    [InlineData("gate")]
    [InlineData("cut")]
    [InlineData("demolish")]
    [InlineData("move")]
    public void WhateverHappensToIt_EverybodysTripEndsOnce(string what)
    {
        var t = Street();
        var id = Terminal(t, East, 1);
        for (var i = 0; i < 60; i++) Board(t, OffMap, Grid.Index(39, Y), RidePlan.ByBus(Grid.Index(Gate), Grid.Index(East)), i);
        for (var i = 60; i < 70; i++) Board(t, Grid.Index(39, Y), OffMap, RidePlan.ByBus(Grid.Index(East), Grid.Index(Gate)), i);
        Assert.True(t.RunUntil(() => t.Buses.MaxLoad == BusNetwork.Capacity, 20_000));
        var coach = ((BusGo)t.Heard.Last(e => e is BusGo { Trip.FromOutside: true })).Trip.Owner.Id;
        switch (what)
        {
            case "gate":
                t.Gates.Clear();
                t.Roads.Set(Grid.Index(Gate), 0);
                t.Buses.Arrived(coach, true, t.Now);
                t.Buses.RoadsChanged(t.Now);
                break;
            case "cut":
                t.Roads.Set(Grid.Index(Mid), 0);
                t.Buses.RoadsChanged(t.Now);
                break;
            case "demolish": t.Demolish(id); break;
            case "move": t.Move(id, West + new Int2(0, 1), Grid.Index(West)); break;
        }
        t.Run(20_000);
        Assert.Equal(Enumerable.Range(0, 70), Ends(t).Select(e => e is RideArrived a ? a.Token : ((Stranded)e).Token).Order());
        Assert.Equal(0, t.Buses.TripsInProgress);
        var line = t.Buses.Network.CoachesOf(id);
        if (what == "demolish")
        {
            Assert.Null(line);
            Assert.Empty(t.Buses.Network.Stops);
        }
        else if (what == "move") Assert.Equal(Cells(West, Gate), line!.Stops);
        else Assert.Equal((CoachTrouble.NoWayOut, 0), (t.Buses.TroubleOf(line!), t.Buses.BusesOut));
    }

    [Fact]
    public void ATerminalThatOpensWithoutADoor_WaitsForOne()
    {
        var t = Street();
        var id = t.Terminal(new(30, 30), -1);
        t.Run(Town.Minute * 3);
        Assert.Equal((CoachTrouble.NoDoor, 0), (t.Buses.TroubleOf(t.Buses.Network.CoachesOf(id)!), t.Buses.BusesOut));
    }

    [Fact]
    public void ACoachStuckInTraffic_IsNoTroubleOfTheTerminals()
    {
        var t = Street();
        t.RoadsBlocked = true;
        var line = t.Buses.Network.CoachesOf(Terminal(t, East))!;
        Assert.True(t.RunUntil(() => line.Broken, 20_000));
        Assert.Equal(CoachTrouble.None, t.Buses.TroubleOf(line));
    }

    [Fact]
    public void CoachesRunAgainOnceThereIsAWayOut()
    {
        var t = Street();
        t.Roads.Set(Grid.Index(Mid), 0);
        var line = t.Buses.Network.CoachesOf(Terminal(t, East))!;
        Assert.Equal(CoachTrouble.NoWayOut, t.Buses.TroubleOf(line));
        t.Roads.Set(Grid.Index(Mid), 4);
        t.Buses.RoadsChanged(t.Now);
        Assert.Equal(CoachTrouble.None, t.Buses.TroubleOf(line));
        Assert.True(t.RunUntil(() => t.Heard.Exists(e => e is BusGo { Trip.FromOutside: true }), 20_000));
    }

    [Fact]
    public void WhoeverWaitsTooLongOutside_DrivesInFromThere()
    {
        var t = Street();
        t.Standstill = true;
        Terminal(t, East);
        var from = t.Now;
        Board(t, OffMap, Grid.Index(39, Y), RidePlan.ByBus(Grid.Index(Gate), Grid.Index(East)), 1);
        Assert.True(t.RunUntil(() => Ends(t).Count == 1, 5_000));
        Assert.Equal(OffMap, Assert.IsType<Stranded>(Ends(t)[0]).From);
        Assert.InRange((t.Now - from) / SimClock.PhysicsPerTick / Town.Minute, 14, 17);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(10)]
    public void CoachesLeaveInTurn_SoThatMoreOfThemComeMoreOften(int coaches)
    {
        var t = Street();
        var line = t.Buses.Network.CoachesOf(Terminal(t, East, coaches))!;
        List<double> times = [];
        var seen = 0;
        for (var i = 0; i < Town.Day / 4; i++)
        {
            t.Step();
            for (; seen < t.Heard.Count; seen++)
                if (t.Heard[seen] is BusGo { Trip.FromOutside: true }) times.Add(t.Now);
        }
        var cycle = t.Buses.Network.CycleSeconds(line);
        // from the second time round on; their turns take up four fifths of a round, so once a round the gap is longer
        var late = times.Where(x => x > cycle * 2).ToList();
        Assert.All(late.Zip(late.Skip(1), (a, b) => b - a), gap => Assert.InRange(gap, 1, cycle * (0.2 + 1.0 / coaches) + 10));
        List<StandingBus> standing = [];
        t.Buses.Standing(standing);
        Assert.Empty(standing);
    }
}
