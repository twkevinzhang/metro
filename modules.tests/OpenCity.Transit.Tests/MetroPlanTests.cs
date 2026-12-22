namespace OpenCity.Sim.Tests.Transit;

/// <summary>What makes a line, what it costs, and how one is drawn on from its end.</summary>
public class MetroPlanTests
{
    private const int NewTrains = MetroNetwork.DefaultTrains * MetroNetwork.TrainCost;
    private static readonly Int2 A = new(10, 10), B = new(20, 10), C = new(30, 10), D = new(20, 20);

    [Fact]
    public void ALine_CostsItsCells_AndSharedTunnelsOnlyOnce()
    {
        var t = new Town();
        var (a, b, c, d) = t.Stations(A, B, C, D);
        Assert.Equal(20 * MetroNetwork.LineCostPerCell + NewTrains, t.Metro.Plan([a, b, c], false)!.Works.Cost);
        var first = t.Line(false, a, b, c);
        Assert.Equal(([a, b, c], false, MetroNetwork.DefaultTrains), (first.Stations, first.Loop, first.Trains), (x, y) => x.Item1.SequenceEqual(y.Item1) && x.Item2 == y.Item2 && x.Item3 == y.Item3);
        Assert.Equal(MetroNetwork.DefaultTrains, t.Metro.TrainsOut);

        // B–C is already dug: only C–D is new; closing the loop adds D–B
        Assert.Equal(20 * MetroNetwork.LineCostPerCell + NewTrains, t.Metro.Plan([b, c, d], false)!.Works.Cost);
        Assert.Equal(30 * MetroNetwork.LineCostPerCell + NewTrains, t.Metro.Plan([b, c, d], true)!.Works.Cost);
        Assert.Equal(NewTrains, t.Metro.Plan([c, b, a], false)!.Works.Cost);
        var round = t.Metro.Plan([b, c, d, b], false)!;
        Assert.True(round.Loop);
        Assert.Equal([b, c, d], round.Stops);
        Assert.NotEqual(first.Color, t.Line(false, b, c, d, b).Color);
    }

    [Fact]
    public void TooFewStops_AreNoLine()
    {
        var t = new Town();
        var a = t.Station(A);
        Assert.Null(t.Metro.Plan([a], false));
        Assert.Null(t.Metro.Plan([a, a], true));
        Assert.Null(t.Metro.Plan([], false));
    }

    [Fact]
    public void BreakEven_CountsIdleStations_AndMatchesTheLineOnceItRuns()
    {
        var t = new Town();
        var (a, b, c) = t.Stations(A, B, C);
        var works = t.Metro.Plan([a, b, c], false)!.Works;
        Assert.Equal(20 * MetroNetwork.TunnelUpkeepPerCell + 2 * MetroNetwork.TrainUpkeep, works.Daily);
        Assert.Equal((int)Math.Ceiling((works.Daily + 3 * MetroNetwork.StationUpkeep) / (double)MetroNetwork.Fare), works.BreakEven);
        var line = t.Line(false, a, b, c);
        t.Metro.CloseDay();
        Assert.Equal(works.BreakEven, line.BreakEvenRiders);
        // stations that already serve a line are not counted again
        var again = t.Metro.Plan([a, b], false)!.Works;
        Assert.Equal((int)Math.Ceiling(again.Daily / (double)MetroNetwork.Fare), again.BreakEven);
    }

    [Fact]
    public void Worth_IsTheTrainsAndTheTunnelsNoOtherLineUses()
    {
        var t = new Town();
        var s = t.Stations(A, B, C);
        var line = t.Line(false, s);
        Assert.Equal(20 * MetroNetwork.LineCostPerCell + 2 * MetroNetwork.TrainCost, t.Metro.Network.Worth(line));
        t.Line(false, s[0], s[1]);
        Assert.Equal(10 * MetroNetwork.LineCostPerCell + 2 * MetroNetwork.TrainCost, t.Metro.Network.Worth(line));
    }

    // ---- to the outside ----

    private const int East = Grid.Size - 1;
    private static readonly Int2 Edge = new(East, 31), Near = new(130, 31), Far = new(112, 31);
    private static readonly int Portal = MetroNetwork.PlannedPortal(Edge);

    [Fact]
    public void APortal_IsPaidForOnce_AndSharedByTheNextLine()
    {
        var t = new Town();
        var (far, near) = t.Stations(Far, Near);
        var plan = t.Metro.Plan([far, near, Portal], false)!;
        var tunnel = Far.ManhattanTo(Near) + Near.ManhattanTo(Edge);
        Assert.Equal(MetroNetwork.PortalCost + tunnel * MetroNetwork.LineCostPerCell + NewTrains, plan.Works.Cost);
        Assert.Equal(MetroNetwork.StationUpkeep + tunnel * MetroNetwork.TunnelUpkeepPerCell + MetroNetwork.DefaultTrains * MetroNetwork.TrainUpkeep, plan.Works.Daily);
        var line = t.Line(false, far, near, Portal);
        var portal = line.Stations[^1];
        Assert.Equal((1, portal), (t.Metro.OutsideLines, t.Metro.PortalOf(line)));
        Assert.Equal([Far, Near], t.Metro.ReachedFrom(portal).OrderBy(c => c.X));
        Int2 other = new(140, 60);
        Assert.Equal(Near.ManhattanTo(other) * MetroNetwork.LineCostPerCell + NewTrains, t.Metro.Plan([portal, near, t.Station(other)], false)!.Works.Cost);
    }

    [Fact]
    public void Portals_StandOnlyAtTheEndOfALineThatServesTheCity()
    {
        var t = new Town();
        var (a, b) = t.Stations(Near, Far);
        int second = MetroNetwork.PlannedPortal(new(East, 60)), west = MetroNetwork.PlannedPortal(new(0, 60));
        foreach (var stops in new int[][] { [a, Portal, b], [Portal, second], [Portal, west], [Portal, a, b, Portal] }) Assert.Null(t.Metro.Plan(stops, false));
        Assert.Null(t.Metro.Plan([Portal, a, b], true));
        Assert.NotNull(t.Metro.Plan([Portal, a, b, west], false));
    }

    [Fact]
    public void LosingTheCityStation_TakesTheLineToo()
    {
        var t = new Town();
        var a = t.Station(Near);
        t.Line(false, MetroNetwork.PlannedPortal(new(0, 60)), a, Portal);
        t.Demolish(a);
        Assert.Empty(t.Metro.Network.Lines);
        Assert.Equal((0, 0), (t.Metro.OutsideLines, t.Metro.TrainsOut));
    }

    [Fact]
    public void Trains_LeaveTheMap_AndComeBack()
    {
        var t = new Town();
        var line = t.Line(false, t.Station(Near), Portal);
        var views = new List<MetroTrainView>();
        var far = 0f;
        for (var i = 0; i < 120 * Town.Minute; i++)
        {
            t.Step();
            t.Metro.Snapshot(views, t.Now);
            Assert.Equal(MetroNetwork.DefaultTrains, views.Count);
            far = Math.Max(far, views.Max(v => v.X));
        }
        Assert.InRange(far / Grid.CellMeters, East + 8, East + 12);
        var ride = Near.ManhattanTo(Edge) * Grid.CellMeters / MetroNetwork.TrainSpeed;
        Assert.Equal(2 * (ride + MetroNetwork.DwellSeconds) + MetroNetwork.OffMapCells * Grid.CellMeters / MetroNetwork.TrainSpeed, line.CycleSeconds, 1);
    }

    [Fact]
    public void FromOutside_EveryPortalIsOnFoot_ButFromTheCityNone()
    {
        var t = new Town();
        var a = t.Station(Near);
        var line = t.Line(false, a, Portal);
        var quote = t.Transit.Quote(RidePlan.OffMap, Grid.Index(Near));
        Assert.True(float.IsFinite(quote.Metro));
        Assert.Equal(RidePlan.ByMetro(line.Stations[1], a), quote.ByMetro);
        Assert.False(float.IsFinite(t.Transit.Quote(Grid.Index(Edge), Grid.Index(Near)).Metro));
    }

    // ---- drawn on from an end ----

    private static readonly Int2 E = new(30, 20), F = new(40, 20);

    [Fact]
    public void Extension_PaysForTheNewTunnelOnly_AndKeepsTheLineAsItWas()
    {
        var t = new Town();
        var (a, b, c, e) = t.Stations(A, B, C, E);
        var line = t.Line(false, a, b);
        t.Metro.SetTrains(line.Id, 5, t.Now);
        var color = line.Color;
        var plan = t.Metro.PlanExtension(line.Id, [b, c, e])!;
        Assert.Equal((20L * MetroNetwork.LineCostPerCell, 20L * MetroNetwork.TunnelUpkeepPerCell), (plan.Works.Cost, plan.Works.Daily));
        t.Metro.Extend(line.Id, plan, t.Now);
        Assert.Same(line, Assert.Single(t.Metro.Network.Lines));
        Assert.Equal([a, b, c, e], line.Stations);
        Assert.Equal((color, 5, 5), (line.Color, line.Trains, t.Metro.TrainsOut));
        Assert.True(t.Metro.StationLift[Grid.Index(E)] > 0);
    }

    [Fact]
    public void Extension_FromTheFirstStation_GoesInFront()
    {
        var t = new Town();
        var (a, b, c) = t.Stations(A, B, C);
        var line = t.Line(false, b, c);
        Assert.Equal([a, b, c], t.Metro.PlanExtension(line.Id, [b, a])!.Stops);
    }

    [Fact]
    public void Extension_BackToTheOtherEnd_ClosesTheLoop()
    {
        var t = new Town();
        var (a, b, c, e) = t.Stations(A, B, C, E);
        var line = t.Line(false, a, b);
        t.Metro.Extend(line.Id, t.Metro.PlanExtension(line.Id, [b, c, a])!, t.Now);
        Assert.True(line.Loop);
        Assert.Equal([a, b, c], line.Stations);
        // a loop has no end to go on from
        Assert.Empty(t.Metro.LinesEndingAt(a));
        Assert.Null(t.Metro.PlanExtension(line.Id, [a, e]));
    }

    [Fact]
    public void Extension_ToTheEdge_RunsOutside_AndGoesNoFurther()
    {
        var t = new Town();
        var (a, b) = t.Stations(A, B);
        var line = t.Line(false, a, b);
        Int2 edge = new(0, 10);
        var plan = t.Metro.PlanExtension(line.Id, [a, MetroNetwork.PlannedPortal(edge)])!;
        Assert.Equal(MetroNetwork.PortalCost + (long)A.ManhattanTo(edge) * MetroNetwork.LineCostPerCell, plan.Works.Cost);
        t.PutPortals(plan);
        t.Metro.Extend(line.Id, plan, t.Now);
        Assert.Equal(1, t.Metro.OutsideLines);
        Assert.Empty(t.Metro.LinesEndingAt(line.Stations[0]));
        Assert.Equal([line.Id], t.Metro.LinesEndingAt(b));
    }

    [Fact]
    public void Extension_Refused_FromTheMiddle_OrThroughItself()
    {
        var t = new Town();
        var (a, b, c, d, e) = t.Stations(A, B, C, E, F);
        var line = t.Line(false, a, b, c);
        foreach (var way in new int[][] { [b, d], [c, b], [c, d, b], [c, d, c], [c], [d, e] }) Assert.Null(t.Metro.PlanExtension(line.Id, way));
        Assert.Null(t.Metro.PlanExtension(99, [c, d]));
    }

    // ---- stations on the way ----

    [Fact]
    public void AStation_JoinsEveryLineWhoseTrackPassesUnderIt()
    {
        var t = new Town();
        var (a, c, e) = t.Stations(A, C, E);
        MetroLine there = t.Line(false, a, c), back = t.Line(false, c, a), other = t.Line(false, c, e);
        t.Metro.SetTrains(there.Id, 5, t.Now);
        Assert.Equal([there.Id, back.Id], t.Metro.LinesUnder(B));
        var b = t.Station(B);
        Assert.Equal([a, b, c], there.Stations);
        Assert.Equal([c, b, a], back.Stations);
        Assert.Equal([c, e], other.Stations);
        Assert.Equal(5 + back.Trains + other.Trains, t.Metro.TrainsOut);
        Assert.True(t.Metro.StationLift[Grid.Index(B)] > 0);

        var beside = t.Station(B + new Int2(0, 4));
        Assert.DoesNotContain(t.Metro.Network.Lines, l => l.Stations.Contains(beside));
    }

    [Fact]
    public void AStation_OnTheHopThatClosesALoop_GoesLast()
    {
        var t = new Town();
        var (a, b, c) = t.Stations(new(10, 10), new(30, 10), new(30, 30));
        var line = t.Line(true, a, b, c);
        var mid = line.Track[2].At(0.5f);
        var on = t.Station(new((int)(mid.X / Grid.CellMeters), (int)(mid.Y / Grid.CellMeters)));
        Assert.Equal([a, b, c, on], line.Stations);
        Assert.True(line.Loop);
    }

    [Fact]
    public void AMovedStation_JoinsTheLineItIsPutOn()
    {
        var t = new Town();
        var (a, c, moved) = t.Stations(A, C, E);
        var line = t.Line(false, a, c);
        t.Move(moved, B);
        Assert.Equal([a, moved, c], line.Stations);
    }

    [Fact]
    public void Lift_CoversWalkingDistance_AndIsToldBeforeAnyoneIsPutOut()
    {
        var t = new Town();
        var (a, b) = t.Stations(new(40, 50), new(60, 50));
        Assert.Equal(0f, t.Metro.StationLift[Grid.Index(41, 50)]);
        var line = t.Line(false, a, b);
        Assert.Equal(MetroNetwork.StationLandBonus, t.Metro.StationLift[Grid.Index(40 + MetroNetwork.WalkRadiusCells, 50)]);
        Assert.Equal(0f, t.Metro.StationLift[Grid.Index(41 + MetroNetwork.WalkRadiusCells, 50)]);
        t.Rider(a, b);
        t.Run(1);
        t.Heard.Clear();
        t.Metro.DeleteLine(line.Id, t.Now);
        Assert.Collection(t.Heard, e => Assert.IsType<StationLiftChanged>(e), e => Assert.IsType<Stranded>(e));
        Assert.Equal(0f, t.Metro.StationLift[Grid.Index(41, 50)]);
    }

    // ---- saves ----

    [Fact]
    public void SavedLines_ComeBackAsTheyWere()
    {
        var t = new Town();
        var (a, b, c, d) = t.Stations(A, B, C, D);
        t.Line(false, a, b, c);
        t.Metro.DeleteLine(t.Line(false, a, b).Id, t.Now);
        t.Line(true, b, c, d);
        t.Metro.SetTrains(t.Metro.Network.Lines[1].Id, 4, t.Now);
        var saved = t.Metro.Capture();

        var again = new Town();
        again.Stations(A, B, C, D);
        again.Metro.Restore(saved, pairs: false, again.Now);
        Assert.Equal(saved.Select(l => (string.Join(' ', l.Stops), l.Loop, l.Vehicles, l.Color)), again.Metro.Capture().Select(l => (string.Join(' ', l.Stops), l.Loop, l.Vehicles, l.Color)));
        Assert.Equal(6, again.Metro.TrainsOut);
        Assert.Equal(t.Metro.StationLift, again.Metro.StationLift);
    }

    [Fact]
    public void OldStationPairs_AllStay_EvenMoreThanThereAreColours()
    {
        var t = new Town();
        var s = t.Stations(A, B);
        var pairs = Enumerable.Repeat(new SavedLine(s, false, MetroNetwork.DefaultTrains, -1), MetroNetwork.MaxLines + 2).Append(new SavedLine([s[0], 99], false, 2, -1)).ToArray();
        t.Metro.Restore(pairs, pairs: true, t.Now);
        Assert.Equal(MetroNetwork.MaxLines + 2, t.Metro.Network.Lines.Count);
        var limited = new Town();
        limited.Stations(A, B);
        limited.Metro.Restore(pairs, pairs: false, limited.Now);
        Assert.Equal(MetroNetwork.MaxLines, limited.Metro.Network.Lines.Count);
    }
}
