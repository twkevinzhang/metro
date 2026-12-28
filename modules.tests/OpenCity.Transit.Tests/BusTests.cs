namespace OpenCity.Sim.Tests.Transit;

public class BusTests
{
    private const int Y = 10;
    private static readonly Int2 West = new(12, Y), Mid = new(20, Y), East = new(38, Y);

    /// <summary>One street from 10 to 40 with a side street, and a depot in the middle.</summary>
    private static Town Street(bool depot = true)
    {
        var t = new Town().Street(new(10, Y), new(40, Y), 4).Street(new(25, Y + 1), new(25, Y + 10));
        if (depot) t.Build(BuildingKind.BusDepot, new(30, Y + 1), Grid.Index(30, Y));
        return t;
    }

    private static int Ride(Town t, Int2 from, Int2 to) => t.Board(from, to, RidePlan.ByBus(Grid.Index(from), Grid.Index(to)));

    [Fact]
    public void ABus_CarriesARider_FromDoorToDoor()
    {
        var t = Street();
        var line = t.BusLine(false, West, East);
        var quote = t.Transit.Quote(Grid.Index(11, Y), Grid.Index(39, Y));
        Assert.Equal(RidePlan.ByBus(Grid.Index(West), Grid.Index(East)), quote.ByBus);
        var rider = t.Board(new(11, Y), new(39, Y), quote.ByBus);
        Assert.True(t.RunUntil(() => t.Underway == 0, 10_000));
        Assert.True(Assert.IsType<RideArrived>(t.End(rider)).Seconds > 2 * Grid.CellMeters / MetroNetwork.WalkSpeed);
        Assert.Equal((1, 1), (line.RidersToday, t.Buses.Network.RidersToday));
        Assert.Equal(new TransitDay(BusNetwork.Fare, line.Buses * BusNetwork.BusUpkeep), t.Buses.CloseDay());
        Assert.Equal((1, 0), (line.RidersYesterday, line.RidersToday));
    }

    [Fact]
    public void WhoChangesBuses_PaysTwice()
    {
        var t = Street();
        t.BusLine(false, West, Mid);
        t.BusLine(false, Mid, East);
        Assert.Equal(2 * BusNetwork.Fare, t.Transit.Quote(Grid.Index(West), Grid.Index(East)).BusFares);
        t.BusLine(false, West, East);
        Assert.Equal(BusNetwork.Fare, t.Transit.Quote(Grid.Index(West), Grid.Index(East)).BusFares);
    }

    [Fact]
    public void StopsWithoutALine_TakeNobody()
    {
        var t = Street();
        t.Buses.AddStop(Grid.Index(West), t.Now);
        t.Buses.AddStop(Grid.Index(East), t.Now);
        t.Run(1000);
        Assert.Equal(float.PositiveInfinity, t.Transit.Quote(Grid.Index(West), Grid.Index(East)).Bus);
        Assert.Equal((0, 0), (t.Buses.BusesOut, t.Heard.Count));
    }

    [Fact]
    public void ALine_NeedsTwoStops_ThatStand_AndAColour()
    {
        var t = Street();
        t.Buses.AddStop(Grid.Index(West), t.Now);
        Assert.False(t.Buses.AddLine([Grid.Index(West)], false, t.Now));
        Assert.False(t.Buses.AddLine([Grid.Index(West), Grid.Index(East)], false, t.Now));
        Assert.Empty(t.Buses.Network.Lines);
        for (var i = 0; i < BusNetwork.MaxLines; i++) Assert.Equal(i, t.BusLine(false, West, East).Color);
        Assert.False(t.Buses.AddLine([Grid.Index(West), Grid.Index(East)], false, t.Now));
    }

    [Fact]
    public void WhoWaitsTooLong_IsStranded_AtTheStop()
    {
        var t = Street();
        t.Standstill = true;
        t.BusLine(false, West, East);
        t.Run(100);
        var start = t.Now;
        var rider = Ride(t, West, East);
        t.Run(14 * Town.Minute);
        Assert.Equal((1, 0), (t.Buses.RidersWaiting, t.Buses.RidersGaveUp));
        t.Run(3 * Town.Minute);
        Assert.Equal((0, 1), (t.Buses.RidersWaiting, t.Buses.RidersGaveUp));
        Assert.Equal(new Stranded(rider, Grid.Index(West), Grid.Index(East), start), t.End(rider));
    }

    [Fact]
    public void AFailedDrive_BreaksTheLeg_UntilABusGetsThrough()
    {
        var t = Street();
        var line = t.BusLine(false, West, East);
        t.Buses.SetBuses(line.Id, 1, t.Now);
        Assert.True(t.RunUntil(() => line.SegSeconds.All(s => s > 0), 5000));
        t.RoadsBlocked = true;
        Assert.True(t.RunUntil(() => line.Broken, 5000));
        // it stands as if it were there, and tries again after a while
        var broke = t.Now;
        var going = t.Heard.Count(e => e is BusGo);
        Assert.True(t.RunUntil(() => t.Heard.Count(e => e is BusGo) > going, 5000));
        Assert.InRange(t.Now - broke, BusNetwork.RetrySeconds - 0.5, BusNetwork.MaxHoldSeconds + 0.5);
        t.RoadsBlocked = false;
        Assert.True(t.RunUntil(() => !line.Broken, 5000));
    }

    [Fact]
    public void WithoutADepot_TheLineDoesNotRun_AndWithOneItDoes()
    {
        var t = Street(depot: false);
        var line = t.BusLine(false, West, East);
        t.Run(5 * Town.Minute);
        Assert.True(line.Broken);
        Assert.Equal(0, t.Buses.BusesOut);
        t.Build(BuildingKind.BusDepot, new(30, Y + 1), Grid.Index(30, Y));
        t.Run(Town.Minute);
        // the leg stays broken until the buses that come out clear it
        Assert.Equal(line.Buses, t.Buses.BusesOut);
        Assert.False(line.Broken);
    }

    [Fact]
    public void ADepotAtTheStop_BusesAreThereBeforeTheyAreMissed()
    {
        // stop and depot share a road cell: the trip ends within the very call that begins it
        var t = Street(depot: false);
        t.Build(BuildingKind.BusDepot, new(12, Y + 1), Grid.Index(West));
        t.Buses.AddStop(Grid.Index(West), t.Now);
        t.Buses.AddStop(Grid.Index(East), t.Now);
        Assert.True(t.Buses.AddLine([Grid.Index(West), Grid.Index(East)], false, t.Now));
        var standing = new List<StandingBus>();
        t.Buses.Standing(standing);
        Assert.NotEmpty(standing);
        Assert.Equal(BusNetwork.DefaultBuses, t.Buses.BusesOut);
        // and the same on the way home
        t.Buses.DeleteLine(t.Buses.Network.Lines[0].Id);
        Assert.True(t.RunUntil(() => t.Buses.BusesOut == 0, 5000));
        t.Run(5000);
        Assert.Equal(BusNetwork.DefaultBuses, t.Heard.Count(e => e is BusRecall));
    }

    [Fact]
    public void ABus_NamesItsDepot_OnTheWayOutAndHome_ButNotOnItsLine()
    {
        var t = Street();
        var depot = Grid.Index(30, Y);
        var line = t.BusLine(false, West, East);
        t.Buses.SetBuses(line.Id, 1, t.Now);
        Assert.True(t.RunUntil(() => line.SegSeconds.All(s => s > 0), 5000));
        t.Buses.DeleteLine(line.Id);
        t.Run(5000);
        foreach (var trips in t.Heard.OfType<BusGo>().Select(g => g.Trip).GroupBy(g => g.Owner.Id))
        {
            Assert.Equal((depot, (int)Dir4.S), (trips.First().From, trips.First().FromSide));
            if (trips.Count() > 1) Assert.Equal((depot, (int)Dir4.S), (trips.Last().To, trips.Last().ToSide));
            Assert.All(trips.Skip(1).SkipLast(1), trip => Assert.Equal((-1, -1), (trip.FromSide, trip.ToSide)));
        }
        Assert.Equal(0, t.Buses.ColorOf(0));
    }

    [Fact]
    public void ANewStop_JoinsTheLinesThatDrivePastIt()
    {
        var t = Street();
        var line = t.BusLine(false, West, East);
        Assert.Equal([line.Id], t.Buses.LinesThrough(Grid.Index(Mid)));
        t.Buses.AddStop(Grid.Index(Mid), t.Now);
        Assert.Equal([Grid.Index(West), Grid.Index(Mid), Grid.Index(East)], line.Stops);
        Assert.Equal(4, line.Route.Length);
        // the buses of the old route drive to their next stop and go
        t.Run(10_000);
        Assert.Equal(line.Buses, t.Buses.BusesOut);

        t.Buses.AddStop(Grid.Index(25, Y + 5), t.Now);
        Assert.Equal(3, line.Stops.Count);
    }

    private static void Close(Town t, params int[] cells)
    {
        Array.Clear(t.Roads.Closed);
        foreach (var c in cells) t.Roads.Closed[c] = true;
        t.Buses.RoadsClosed(t.Now);
    }

    /// <summary>The street with a way round its middle, and stops at both ends and in the middle.</summary>
    private static (Town, BusLine) RoundTheMiddle()
    {
        var t = Street().Street(new(16, Y), new(16, Y + 4)).Street(new(16, Y + 4), new(24, Y + 4)).Street(new(24, Y), new(24, Y + 4));
        return (t, t.BusLine(false, West, Mid, East));
    }

    private static readonly int[] Middle = [.. Enumerable.Range(17, 7).Select(x => Grid.Index(x, Y))];

    [Fact]
    public void ClosedStop_IsPassedBy_AndComesBack()
    {
        var (t, line) = RoundTheMiddle();
        t.Run(5_000);
        Close(t, Middle);
        Assert.Equal([Grid.Index(West), Grid.Index(East)], line.Route);
        Assert.Equal(3, line.Stops.Count);
        var way = new List<int>();
        t.Buses.RoutePath(line, way);
        Assert.Empty(way.Intersect(Middle));
        Assert.Contains(Grid.Index(20, Y + 4), way);
        Ride(t, West, East);
        Assert.True(t.RunUntil(() => t.Underway == 0, 20_000));
        Assert.Contains(t.Heard, e => e is RideArrived);
        Assert.False(line.Broken);

        Close(t);
        Assert.Equal(4, line.Route.Length);
        t.Heard.Clear();
        Ride(t, West, Mid);
        Assert.True(t.RunUntil(() => t.Underway == 0, 20_000));
        Assert.Contains(t.Heard, e => e is RideArrived);
    }

    [Fact]
    public void WhoWaitsAtAStopThatCloses_IsStrandedThere()
    {
        var (t, _) = RoundTheMiddle();
        t.Standstill = true;
        Ride(t, Mid, East);
        t.Run(50);
        Assert.Equal(1, t.Buses.RidersWaiting);
        Close(t, Middle);
        Assert.Contains(t.Heard, e => e is Stranded);
        Assert.Equal(0, t.Buses.RidersWaiting);
    }

    [Fact]
    public void ALineWithOneStopOpen_StandsStill_AndRunsAgain()
    {
        var t = Street();
        var line = t.BusLine(false, West, Mid);
        t.Run(5_000);
        Close(t, Middle);
        t.Run(20_000);
        Assert.Equal((0, true), (t.Buses.BusesOut, line.Broken));
        Assert.Equal(float.PositiveInfinity, t.Transit.Quote(Grid.Index(West), Grid.Index(Mid)).Bus);
        Close(t);
        t.Run(5_000);
        Assert.Equal((line.Buses, false), (t.Buses.BusesOut, line.Broken));
    }

    [Fact]
    public void AStopBuiltWhileOneIsClosed_StillGoesWhereItBelongs()
    {
        var (t, line) = RoundTheMiddle();
        Close(t, Middle);
        var next = Grid.Index(30, Y);
        t.Buses.AddStop(next, t.Now);
        Assert.Equal([Grid.Index(West), Grid.Index(Mid), next, Grid.Index(East)], line.Stops);
        Close(t);
        Assert.Equal(6, line.Route.Length);
    }

    [Fact]
    public void ABusLane_ShortensTheWayBusesTake()
    {
        var t = Street();
        var line = t.BusLine(false, West, East);
        var before = t.Buses.HeadwayMinutes(line);
        for (var x = 10; x <= 40; x++) t.Roads.BusLane[Grid.Index(x, Y)] = true;
        t.Roads.Touch();
        t.Buses.BusLanesChanged();
        Assert.True(t.Buses.HeadwayMinutes(line) < before);
    }

    [Fact]
    public void SavedLines_ComeBackAsTheyWere_AndWhatHasNoRoadIsLeftOut()
    {
        var t = Street();
        t.Buses.SetBuses(t.BusLine(false, West, Mid, East).Id, 7, t.Now);
        t.Buses.DeleteLine(t.BusLine(false, West, East).Id);
        t.BusLine(true, East, Mid, West);
        var (stops, saved) = (t.Buses.Network.Stops.Keys.ToArray(), t.Buses.Capture());

        var again = Street();
        again.Buses.Restore([.. stops, 5, -1], [.. saved, new SavedLine([stops[0], 5], false, 3, 9)], again.Now);
        Assert.Equal(stops, again.Buses.Network.Stops.Keys);
        Assert.Equal(saved.Select(l => (string.Join(' ', l.Stops), l.Loop, l.Vehicles, l.Color)), again.Buses.Capture().Select(l => (string.Join(' ', l.Stops), l.Loop, l.Vehicles, l.Color)));
        Assert.Equal(10, again.Buses.BusesOut);
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("remove end")]
    [InlineData("remove middle")]
    [InlineData("road gone")]
    [InlineData("depot gone and line deleted")]
    [InlineData("blocked")]
    [InlineData("fewer buses")]
    public void WhateverHappensToTheLine_EveryRiderHasOneEnd(string change)
    {
        var t = Street();
        var line = t.BusLine(false, West, Mid, East);
        for (var i = 0; i < 1200; i++)
        {
            if (i % 5 == 0) Ride(t, West, East);
            if (i % 7 == 0) t.Board(new(36, Y), Mid, RidePlan.ByBus(Grid.Index(East), Grid.Index(Mid)));
            t.Step();
        }
        Assert.True(t.Buses.MaxLoad > 0 && t.Buses.RidersWaiting > 0);
        switch (change)
        {
            case "delete": t.Buses.DeleteLine(line.Id); break;
            case "remove end": t.Buses.RemoveStop(Grid.Index(East), t.Now); break;
            case "remove middle": t.Buses.RemoveStop(Grid.Index(Mid), t.Now); break;
            case "road gone":
                t.Roads.Set(Grid.Index(East), 0);
                t.Buses.RoadsChanged(t.Now);
                break;
            case "depot gone and line deleted":
                t.Demolish(0);
                t.Buses.DeleteLine(line.Id);
                break;
            case "blocked": t.RoadsBlocked = true; break;
            case "fewer buses": t.Buses.SetBuses(line.Id, 1, t.Now); break;
        }
        Assert.True(t.RunUntil(() => t.Underway == 0, 120 * Town.Minute));
        t.EverybodyIsAccountedFor();
        if (change is "delete" or "remove end" or "road gone") Assert.Contains(t.Ends, e => e is Stranded);
        if (change.EndsWith("deleted")) Assert.Equal(0, t.Buses.BusesOut);
    }
}
