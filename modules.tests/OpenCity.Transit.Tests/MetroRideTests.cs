namespace OpenCity.Sim.Tests.Transit;

/// <summary>Trains and the people who wait for them, board and get off.</summary>
public class MetroRideTests
{
    private static readonly Int2 A = new(10, 10), B = new(20, 10), C = new(30, 10), D = new(20, 20);

    [Fact]
    public void ATrain_CarriesARider_FromAToC_ThroughB()
    {
        var t = new Town();
        var (a, b, c) = t.Stations(A, B, C);
        var line = t.Line(false, a, b, c);
        var rider = t.Rider(a, c);
        t.Run(1);
        var net = t.Metro.Network;
        Assert.Equal((1, 1, 1, 1), (net.Waiting(a), net.Waiting(a, line.Id), line.Waiting, net.WaitingTotal));
        Assert.True(t.RunUntil(() => t.Metro.MaxLoad == 1, 2000));
        t.Run(2000);
        Assert.InRange(Assert.IsType<RideArrived>(t.End(rider)).Seconds, 20 * Grid.CellMeters / MetroNetwork.TrainSpeed, 2000 * SimClock.PhysicsPerTick);
        Assert.Equal((0, 1, 1), (line.Waiting, net.RidersToday, line.RidersToday));
        Assert.Equal((1, 0), (t.Boarded(a).BoardedToday, t.Boarded(b).BoardedToday));
        Assert.True(line.PeakLoadToday > 0 && line.AvgLoadToday > 0);
        t.EverybodyIsAccountedFor();
    }

    [Fact]
    public void AFullTrain_LeavesTheRestWaiting()
    {
        var t = new Town();
        var (a, b) = t.Stations(A, B);
        var line = t.Line(false, a, b);
        t.Metro.SetTrains(line.Id, 1, t.Now);
        t.Run(20);
        for (var i = 0; i < MetroNetwork.TrainCapacity + 20; i++) t.Rider(a, b);
        Assert.True(t.RunUntil(() => t.Metro.MaxLoad > 0, 5000));
        Assert.Equal(MetroNetwork.TrainCapacity, t.Metro.MaxLoad);
        Assert.Equal((20, 20), (t.Metro.Network.Waiting(a), line.Waiting));
        Assert.Equal(1f, line.PeakLoadToday);
        // the next time round takes the rest
        t.Run(1000);
        Assert.Equal(MetroNetwork.TrainCapacity + 20, t.Metro.Network.RidersToday);
        Assert.All(t.Ends, e => Assert.IsType<RideArrived>(e));
        t.EverybodyIsAccountedFor();
    }

    [Fact]
    public void WhereTwoLinesMeet_TheRiderChanges_AndPaysOnce_ToTheFirst()
    {
        var t = new Town();
        var (a, b, d) = t.Stations(A, B, D);
        MetroLine first = t.Line(false, a, b), second = t.Line(false, b, d);
        t.Rider(a, d);
        t.Run(3000);
        Assert.Equal((1, 1, 1), (t.Metro.Network.RidersToday, first.RidersToday, second.RidersToday));
        Assert.Equal((1, 1), (t.Boarded(a).BoardedToday, t.Boarded(b).BoardedToday));
        t.EverybodyIsAccountedFor();

        var day = t.Metro.CloseDay();
        Assert.Equal(MetroNetwork.Fare, day.Income);
        Assert.Equal(4 * MetroNetwork.TrainUpkeep + 20 * MetroNetwork.TunnelUpkeepPerCell, day.Expense);
        Assert.Equal((MetroNetwork.Fare, 0L), (first.IncomeYesterday, second.IncomeYesterday));
        Assert.Equal((1, 0), (t.Boarded(a).BoardedYesterday, t.Boarded(a).BoardedToday));
        Assert.Equal((1, 0, 1, 0), (first.RidersYesterday, first.RidersToday, t.Metro.Network.RidersYesterday, t.Metro.Network.RidersToday));
    }

    [Fact]
    public void SharedTunnelsAndStations_AreSplitBetweenTheirLines()
    {
        var t = new Town();
        var (a, b, c) = t.Stations(A, B, C);
        t.Line(false, a, b, c);
        var second = t.Line(false, a, b);
        Assert.Equal(20, t.Metro.Network.TunnelCells);
        Assert.Equal(20 * MetroNetwork.TunnelUpkeepPerCell + 4 * MetroNetwork.TrainUpkeep, t.Metro.CloseDay().Expense);
        var shared = (2 * MetroNetwork.StationUpkeep + 10 * MetroNetwork.TunnelUpkeepPerCell) / 2;
        Assert.Equal(2 * MetroNetwork.TrainUpkeep + shared, second.CostYesterday);
    }

    [Fact]
    public void WhoWaitsTooLong_IsStranded_AtTheDoorOfTheStation()
    {
        // one train on a very long line: it has just left and will not be back in time
        Int2 far = new(155, 10), door = new(10, 11);
        var t = new Town().Street(door, new(20, 11));
        int a = t.Station(A, Grid.Index(door)), z = t.Station(far);
        var line = t.Line(false, a, z);
        t.Metro.SetTrains(line.Id, 1, t.Now);
        Assert.True(t.Metro.Network.HeadwayMinutes(line) > MetroNetwork.MaxWaitMinutes);
        var trains = new List<MetroTrainView>();
        Assert.True(t.RunUntil(() => { t.Metro.Snapshot(trains, t.Now); return trains is [{ AtStation: false, Heading: > -0.01f and < 0.01f }]; }, 5000));
        var start = t.Now;
        var rider = t.Rider(a, z);
        t.Run((MetroNetwork.MaxWaitMinutes - 1) * Town.Minute);
        Assert.Equal((1, 0), (line.Waiting, t.Metro.RidersGaveUp));
        t.Run(3 * Town.Minute);
        Assert.Equal((0, 1, 0), (line.Waiting, t.Metro.RidersGaveUp, t.Metro.Network.RidersToday));
        Assert.Equal(new Stranded(rider, Grid.Index(door), Grid.Index(far), start), t.End(rider));
    }

    [Fact]
    public void WithoutARoadAtTheStation_TheStrandedGoFromWhereTheyBegan()
    {
        var t = new Town();
        int a = t.Station(A, access: Grid.Index(10, 11)), b = t.Station(B);
        var line = t.Line(false, a, b);
        var rider = t.Board(new(12, 10), B, RidePlan.ByMetro(a, b));
        t.Run(1);
        t.Metro.DeleteLine(line.Id, t.Now);
        t.Run(500);
        Assert.Equal(Grid.Index(12, 10), Assert.IsType<Stranded>(t.End(rider)).From);
    }

    [Fact]
    public void DemolishingAStation_ShortensOrDeletesItsLines()
    {
        var t = new Town();
        var (a, b, c, d) = t.Stations(A, B, C, D);
        t.Line(false, a, b, c);
        t.Line(true, a, b, c, d);
        t.Line(false, b, d);
        t.Rider(b, d);
        t.Rider(a, b);
        t.Run(1);
        t.Demolish(b);
        var lines = t.Metro.Network.Lines;
        Assert.Equal(2, lines.Count);
        Assert.Equal([a, c], lines[0].Stations);
        Assert.Equal([a, c, d], lines[1].Stations);
        Assert.True(lines[1].Loop);
        Assert.Equal(t.Metro.Network.TotalTrains, t.Metro.TrainsOut);
        Assert.Equal((0, 0), (t.Metro.Network.WaitingTotal, lines.Sum(l => l.Waiting)));
        t.Run(2000);
        t.EverybodyIsAccountedFor();

        t.Demolish(a);
        Assert.Equal([c, d], Assert.Single(lines).Stations);
        Assert.False(lines[0].Loop);
        t.Demolish(d);
        Assert.Empty(lines);
        Assert.Equal(0, t.Metro.TrainsOut);
        t.Run(500);
    }

    [Fact]
    public void ANewStationUnderAnOldNumber_StartsCountingAfresh()
    {
        var t = new Town();
        var (a, b) = t.Stations(A, B);
        t.Line(false, a, b);
        t.Rider(a, b);
        t.Run(1000);
        var old = t.Boarded(a);
        Assert.Equal(1, old.BoardedToday);
        t.Demolish(a);
        Assert.Equal(a, t.Station(C));
        t.Line(false, a, b);
        t.Rider(a, b);
        t.Run(1000);
        Assert.Equal((1, 1), (old.BoardedToday, t.Boarded(a).BoardedToday));
    }

    [Fact]
    public void Trains_FollowTheNumberAskedFor()
    {
        var t = new Town();
        var line = t.Line(false, t.Stations(A, B, C));
        var two = t.Metro.Network.HeadwayMinutes(line);
        t.Metro.SetTrains(line.Id, 4, t.Now);
        Assert.Equal((4, 2), (t.Metro.Network.TotalTrains, t.Metro.TrainsOut));
        t.Run(Town.Minute);
        Assert.Equal(3, t.Metro.TrainsOut);
        t.Run(2 * Town.Minute);
        Assert.Equal(4, t.Metro.TrainsOut);
        Assert.Equal(two / 2, t.Metro.Network.HeadwayMinutes(line), 3);
        t.Metro.SetTrains(line.Id, 99, t.Now);
        Assert.Equal(MetroNetwork.MaxTrains, line.Trains);
        t.Metro.SetTrains(line.Id, 0, t.Now);
        Assert.Equal(MetroNetwork.MinTrains, line.Trains);
        t.Run(1000);
        Assert.Equal(1, t.Metro.TrainsOut);
    }

    [Fact]
    public void Trains_RunBackAndForth_OrRoundTheLoop()
    {
        var t = new Town();
        var s = t.Stations(A, B, C);
        MetroLine straight = t.Line(false, s), loop = t.Line(true, s);
        t.Metro.SetTrains(straight.Id, 1, t.Now);
        t.Metro.SetTrains(loop.Id, 1, t.Now);
        // the trains taken off leave at their next station
        t.Run(200);
        var trains = new List<MetroTrainView>();
        float z = (A.Y + 0.5f) * Grid.CellMeters, x0 = (A.X + 0.5f) * Grid.CellMeters, x1 = (C.X + 0.5f) * Grid.CellMeters;
        bool east = false, west = false, loopWest = false, standing = false;
        for (var i = 0; i < 3000; i++)
        {
            t.Step();
            t.Metro.Snapshot(trains, t.Now);
            Assert.Equal(2, trains.Count);
            foreach (var v in trains)
            {
                standing |= v.AtStation;
                if (v.Line == straight.Id)
                {
                    Assert.Equal(z, v.Z, 2);
                    Assert.InRange(v.X, x0 - 0.01f, x1 + 0.01f);
                    if (v.AtStation) continue;
                    if (MathF.Abs(v.Heading) < 0.01f) east = true;
                    else west = true;
                }
                else if (!v.AtStation) loopWest |= MathF.Abs(v.Heading) > MathF.PI / 2;
            }
        }
        Assert.True(east && west && loopWest && standing);
    }

    /// <summary>Riders walking up, on the platform, on a train and walking off, when their line is changed under them.</summary>
    private static (Town t, MetroLine line, int[] s) Busy()
    {
        var t = new Town();
        var s = t.Stations(A, B, C, D);
        var line = t.Line(false, s[0], s[1], s[2]);
        for (var i = 0; i < 400; i++)
        {
            t.Board(A + new Int2(i % 8, 0), C, RidePlan.ByMetro(s[0], s[2]));
            t.Board(C, A, RidePlan.ByMetro(s[2], s[0]));
            t.Step();
        }
        Assert.True(t.Metro.MaxLoad > 0 && t.Metro.Network.WaitingTotal > 0);
        return (t, line, s);
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("demolish end")]
    [InlineData("demolish middle")]
    [InlineData("extend")]
    [InlineData("move")]
    [InlineData("fewer trains")]
    [InlineData("new station")]
    public void WhateverHappensToTheLine_EveryRiderHasOneEnd(string change)
    {
        var (t, line, s) = Busy();
        switch (change)
        {
            case "delete": t.Metro.DeleteLine(line.Id, t.Now); break;
            case "demolish end": t.Demolish(s[2]); break;
            case "demolish middle": t.Demolish(s[1]); break;
            case "extend": t.Metro.Extend(line.Id, t.Metro.PlanExtension(line.Id, [s[2], s[3]])!, t.Now); break;
            case "move": t.Move(s[0], new(12, 14)); break;
            case "fewer trains": t.Metro.SetTrains(line.Id, 1, t.Now); break;
            case "new station": t.Station(new(15, 10)); break;
        }
        Assert.True(t.RunUntil(() => t.Underway == 0, 20 * Town.Minute * 60));
        t.EverybodyIsAccountedFor();
        if (change is "extend" or "demolish middle" or "new station") Assert.All(t.Ends, e => Assert.IsType<RideArrived>(e));
        if (change is "delete" or "demolish end") Assert.Contains(t.Ends, e => e is Stranded);
    }
}
