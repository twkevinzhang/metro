using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Transit;

/// <summary>Stations and stops that go on a line as they are built.</summary>
public class LinkTests
{
    private const int NewTrains = MetroNetwork.DefaultTrains * MetroNetwork.TrainCost;
    private const int Y = 40;
    private static Int2 At(int x, int y = Y) => new(x, y);
    private static int Cell(Int2 c) => Grid.Index(c);

    // ---- metro ----

    private static SimWorld Metro(params Int2[] near)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 20_000_000;
        w.StreetBy(near);
        return w;
    }

    private static int[] Cells(SimWorld w, MetroLine line) => [.. line.Stations.Select(id => Cell(w.Buildings[id]!.Cell))];

    /// <summary>Links and checks that it became, and cost, what was quoted.</summary>
    private static LinkQuote Station(SimWorld w, Int2 cell, int line, Int2? from = null)
    {
        var quote = w.QuoteLinkStation(cell, line, from);
        var (money, net) = (w.Budget.Money, w.Metro.TunnelCells);
        Assert.Equal(Obstacle.None, quote.Why);
        Assert.True(w.LinkStation(cell, line, from));
        Assert.Equal(quote.Cost, money - w.Budget.Money);
        if (quote.Stops.Count > 1)
        {
            var made = line < 0 ? w.Metro.Lines[^1] : w.Metro.Line(line)!;
            Assert.Equal(quote.Stops, Cells(w, made));
            Assert.Equal(quote.Loop, made.Loop);
        }
        Assert.True(w.Metro.TunnelCells >= net || quote.Loop);
        return quote;
    }

    private static (SimWorld W, MetroLine Line) Three(params Int2[] more)
    {
        var w = Metro([At(20), At(30), At(40), .. more]);
        Station(w, At(20), -1);
        Station(w, At(30), -1, At(20));
        Station(w, At(40), w.Metro.Lines[0].Id);
        return (w, w.Metro.Lines[0]);
    }

    [Fact]
    public void Metro_TwoStations_RunBackAndForth_OnTwoBills()
    {
        var w = Metro(At(20), At(30));
        Assert.Equal(MetroNetwork.StationCost, Station(w, At(20), -1).Cost);
        Assert.Empty(w.Metro.Lines);
        Assert.Equal(82_000, Station(w, At(30), -1, At(20)).Cost);
        var line = Assert.Single(w.Metro.Lines);
        Assert.False(line.Loop);
        Assert.Equal(MetroNetwork.DefaultTrains, w.TrainsOut);
    }

    [Fact]
    public void Metro_TheThird_GoesOnFromTheNearerEnd_AndKeepsColourAndTrains()
    {
        var w = Metro(At(20), At(30), At(12));
        Station(w, At(20), -1);
        Station(w, At(30), -1, At(20));
        var line = w.Metro.Lines[0];
        w.SetMetroTrains(line.Id, 4);
        var color = line.Color;
        Assert.Equal(MetroNetwork.StationCost + 8 * MetroNetwork.LineCostPerCell, Station(w, At(12), line.Id).Cost);
        Assert.Equal([Cell(At(12)), Cell(At(20)), Cell(At(30))], Cells(w, line));
        Assert.Equal((color, 4), (line.Color, line.Trains));
    }

    [Fact]
    public void Metro_OnTheWay_GoesInBetween_WithoutDigging()
    {
        var (w, line) = Three(At(35));
        Assert.Equal(MetroNetwork.StationCost, Station(w, At(35), line.Id).Cost);
        Assert.Equal([Cell(At(20)), Cell(At(30)), Cell(At(35)), Cell(At(40))], Cells(w, line));
    }

    [Fact]
    public void Metro_ALoop_TakesItInWhereItIsLeastOutOfTheWay()
    {
        var (w, line) = Three(At(40, 50), At(20, 50), At(17, 45));
        Station(w, At(40, 50), line.Id);
        Station(w, At(20, 50), line.Id);
        Station(w, At(40, 50), line.Id);
        Assert.True(line.Loop);
        Station(w, At(17, 45), line.Id);
        Assert.True(line.Loop);
        Assert.Equal([Cell(At(20, 50)), Cell(At(17, 45)), Cell(At(20)), Cell(At(30)), Cell(At(40)), Cell(At(40, 50))], Cells(w, line));
    }

    [Fact]
    public void Metro_BothEndsOutside_TakesItInBetween()
    {
        var edge = Grid.Size - 1;
        var w = Metro(At(60), At(90, 44));
        Assert.True(w.LinkStation(At(60), -1));
        Assert.True(w.CreateMetroLine([At(0), At(60), At(edge)], false));
        var line = w.Metro.Lines[0];
        Station(w, At(90, 44), line.Id);
        Assert.Equal([Cell(At(0)), Cell(At(60)), Cell(At(90, 44)), Cell(At(edge))], Cells(w, line));
    }

    [Fact]
    public void Metro_AStationThatStands_BecomesAnInterchange()
    {
        var (w, line) = Three(At(40, 50), At(50, 50));
        Station(w, At(40, 50), -1);
        Station(w, At(50, 50), -1, At(40, 50));
        var before = w.Buildings.Count(b => b is { Kind: BuildingKind.MetroStation });
        Assert.Equal(10 * MetroNetwork.LineCostPerCell, Station(w, At(40, 50), line.Id).Cost);
        Assert.Equal(before, w.Buildings.Count(b => b is { Kind: BuildingKind.MetroStation }));
        Assert.All(w.Metro.Lines, l => Assert.Contains(Cell(At(40, 50)), Cells(w, l)));
    }

    [Fact]
    public void Metro_TheOtherEnd_ClosesTheLoop_AndOtherStopsAreRefused()
    {
        var (w, line) = Three();
        Assert.Equal(Obstacle.OnThisLine, w.QuoteLinkStation(At(30), line.Id, null).Why);
        Assert.False(w.LinkStation(At(30), line.Id));
        Station(w, At(20), line.Id);
        Assert.True(line.Loop);
        Assert.Equal(Obstacle.OnThisLine, w.QuoteLinkStation(At(20), line.Id, null).Why);
    }

    [Fact]
    public void Metro_OnAnotherLinesTrack_JoinsThatToo_AndUsesItsTunnel()
    {
        var (w, line) = Three(At(35));
        // a new line from B to a station under way to C: that stretch is dug
        Assert.Equal(MetroNetwork.StationCost + NewTrains, Station(w, At(35), -1, At(30)).Cost);
        Assert.Equal(2, w.Metro.Lines.Count);
        Assert.All(w.Metro.Lines, l => Assert.Contains(Cell(At(35)), Cells(w, l)));
        Assert.Equal(4, line.Stations.Count);
    }

    [Fact]
    public void Metro_ShortOfMoney_NothingIsBuilt()
    {
        var w = Metro(At(20), At(30));
        Station(w, At(20), -1);
        w.Budget.Money = 81_999;
        Assert.False(w.LinkStation(At(30), -1, At(20)));
        Assert.Null(w.BuildingOn(At(30)));
        Assert.Empty(w.Metro.Lines);
        Assert.Equal(81_999, w.Budget.Money);
    }

    [Fact]
    public void Metro_NoColourLeft_NoNewLine()
    {
        var w = Metro(At(20), At(30), At(40));
        Station(w, At(20), -1);
        Station(w, At(30), -1, At(20));
        while (w.Metro.Lines.Count < MetroNetwork.MaxLines) Assert.True(w.CreateMetroLine([At(20), At(30)], false));
        Assert.Equal(Obstacle.LinesFull, w.QuoteLinkStation(At(40), -1, null).Why);
        Assert.False(w.LinkStation(At(40), -1));
        Assert.Equal(Obstacle.None, w.QuoteLinkStation(At(40), w.Metro.Lines[0].Id, null).Why);
    }

    // ---- buses ----

    private static SimWorld Streets()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(At(10), At(60), 2));
        Assert.True(w.PlaceRoad(At(10), At(10, 60), 2));
        Assert.True(w.PlaceRoad(At(10, 60), At(60, 60), 2));
        Assert.True(w.PlaceRoad(At(60), At(60, 60), 2));
        Assert.True(w.PlaceRoad(At(80), At(90), 2)); // an island
        return w;
    }

    private static LinkQuote Stop(SimWorld w, Int2 cell, int line, Int2? from = null)
    {
        var quote = w.QuoteLinkStop(cell, line, from);
        var money = w.Budget.Money;
        Assert.Equal(Obstacle.None, quote.Why);
        Assert.True(w.LinkStop(cell, line, from));
        Assert.Equal(quote.Cost, money - w.Budget.Money);
        if (quote.Stops.Count > 1)
        {
            var made = line < 0 ? w.Buses.Lines[^1] : w.Buses.Line(line)!;
            Assert.Equal(quote.Stops, made.Stops);
            Assert.Equal(quote.Loop, made.Loop);
        }
        return quote;
    }

    private static (SimWorld W, BusLine Line) ThreeStops()
    {
        var w = Streets();
        Stop(w, At(20), -1);
        Stop(w, At(30), -1, At(20));
        Stop(w, At(40), w.Buses.Lines[0].Id);
        return (w, w.Buses.Lines[0]);
    }

    [Fact]
    public void Bus_TwoStops_MakeALine_ThatRunsWithADepot()
    {
        var w = Streets();
        Assert.True(w.PlaceUtility(At(25, Y + 1), BuildingKind.BusDepot));
        Assert.Equal((BusNetwork.StopCost, 0), (Stop(w, At(20), -1).Cost, w.Buses.Lines.Count));
        var second = Stop(w, At(30), -1, At(20));
        Assert.Equal((BusNetwork.StopCost, BusNetwork.DefaultBuses * BusNetwork.BusUpkeep), (second.Cost, second.Daily));
        Assert.False(Assert.Single(w.Buses.Lines).Loop);
        for (var i = 0; i < 600 && w.BusesOut == 0; i++) w.Step();
        Assert.True(w.BusesOut > 0);
    }

    [Fact]
    public void Bus_TheNext_GoesOnFromTheNearerEnd_AndKeepsColourAndBuses()
    {
        var (w, line) = ThreeStops();
        w.SetLineBuses(line.Id, 7);
        var color = line.Color;
        Assert.Equal(0, Stop(w, At(14), line.Id).Daily);
        Assert.Equal([Cell(At(14)), Cell(At(20)), Cell(At(30)), Cell(At(40))], line.Stops);
        Assert.Equal((color, 7), (line.Color, line.Buses));
    }

    [Fact]
    public void Bus_OnTheWay_GoesInBetween()
    {
        var (w, line) = ThreeStops();
        Stop(w, At(35), line.Id);
        Assert.Equal([Cell(At(20)), Cell(At(30)), Cell(At(35)), Cell(At(40))], line.Stops);
    }

    [Fact]
    public void Bus_ALoop_TakesItInWhereItIsLeastOutOfTheWay()
    {
        var w = Streets();
        Assert.True(w.PlaceRoad(At(4, 50), At(10, 50), 2));
        Stop(w, At(20), -1);
        Stop(w, At(50), -1, At(20));
        var line = w.Buses.Lines[0];
        Stop(w, At(50, 60), line.Id);
        Stop(w, At(20, 60), line.Id);
        Stop(w, At(50, 60), line.Id);
        Assert.True(line.Loop);
        Stop(w, At(6, 50), line.Id); // up a dead end, off its way
        Assert.True(line.Loop);
        Assert.Equal([Cell(At(20, 60)), Cell(At(6, 50)), Cell(At(20)), Cell(At(50)), Cell(At(50, 60))], line.Stops);
    }

    [Fact]
    public void Bus_AStopThatStands_IsJoined_NotRemoved()
    {
        var (w, line) = ThreeStops();
        Stop(w, At(60, 50), -1);
        Stop(w, At(50, 60), -1, At(60, 50));
        Assert.Equal(0, Stop(w, At(60, 50), line.Id).Cost);
        Assert.All(w.Buses.Lines, l => Assert.Contains(Cell(At(60, 50)), l.Stops));
    }

    [Fact]
    public void Bus_TheOtherEnd_ClosesTheLoop_AndOtherStopsAreRefused()
    {
        var (w, line) = ThreeStops();
        Assert.Equal(Obstacle.OnThisLine, w.QuoteLinkStop(At(30), line.Id, null).Why);
        Assert.False(w.LinkStop(At(30), line.Id));
        Assert.True(w.Buses.Stops.ContainsKey(Cell(At(30))));
        Stop(w, At(40), line.Id);
        Assert.True(line.Loop);
    }

    [Fact]
    public void TheSameClickTwice_DoesNotCloseTheLoop()
    {
        var (w, line) = ThreeStops();
        for (var i = 0; i < 2; i++) new LinkStop(At(50), line.Id).Apply(w);
        Assert.Equal((4, false), (line.Stops.Count, line.Loop));
        new LinkStop(At(50), line.Id, Closes: true).Apply(w);
        Assert.True(line.Loop);

        var (m, metro) = Three();
        new LinkStation(At(40), metro.Id).Apply(m);
        Assert.False(metro.Loop);
        new LinkStation(At(40), metro.Id, Closes: true).Apply(m);
        Assert.True(metro.Loop);
    }

    [Fact]
    public void Bus_NoWayThere_NothingIsBuilt()
    {
        var (w, line) = ThreeStops();
        foreach (var (to, from) in new[] { (line.Id, (Int2?)null), (-1, At(20)) })
        {
            Assert.Equal(Obstacle.NoWay, w.QuoteLinkStop(At(85), to, from).Why);
            var money = w.Budget.Money;
            Assert.False(w.LinkStop(At(85), to, from));
            Assert.Equal((money, false), (w.Budget.Money, w.Buses.Stops.ContainsKey(Cell(At(85)))));
        }
    }

    [Fact]
    public void Bus_ShortOfMoney_NothingIsBuilt()
    {
        var (w, line) = ThreeStops();
        w.Budget.Money = 299;
        Assert.False(w.LinkStop(At(50), line.Id));
        Assert.Equal((299, 3, false), (w.Budget.Money, line.Stops.Count, w.Buses.Stops.ContainsKey(Cell(At(50)))));
    }

    [Fact]
    public void Bus_NoColourLeft_NoNewLine()
    {
        var (w, _) = ThreeStops();
        while (w.Buses.Lines.Count < BusNetwork.MaxLines) Assert.True(w.CreateBusLine([At(20), At(30)], false));
        Assert.Equal(Obstacle.LinesFull, w.QuoteLinkStop(At(50), -1, null).Why);
        Assert.False(w.LinkStop(At(50), -1));
    }
}
