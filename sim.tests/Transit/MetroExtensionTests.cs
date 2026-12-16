using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Transit;

/// <summary>A line drawn on from one of its ends.</summary>
public class MetroExtensionTests
{
    private static readonly Int2 A = new(10, 10), B = new(20, 10), C = new(30, 10), D = new(30, 20), E = new(40, 20);

    private static (SimWorld w, MetroLine line) World(params Int2[] first)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 20_000_000;
        Int2[] all = [A, B, C, D, E];
        w.StreetBy(all);
        foreach (var s in all) Assert.True(w.PlaceStation(s));
        Assert.True(w.CreateMetroLine(first.Length > 0 ? first : [A, B], false));
        return (w, w.Metro.Lines[0]);
    }

    private static int[] Ids(SimWorld w, params Int2[] cells) => cells.Select(c => w.BuildingOn(c)!.Id).ToArray();

    [Fact]
    public void FromTheLastStation_PaysForTheNewTunnelOnly_AndKeepsTheLineAsItWas()
    {
        var (w, line) = World();
        w.SetMetroTrains(line.Id, 5);
        var (color, money) = (line.Color, w.Budget.Money);
        var quote = w.QuoteMetroExtension(line.Id, [B, C, D]);
        Assert.Equal(20L * MetroNetwork.LineCostPerCell, quote!.Cost);
        Assert.Equal(20L * MetroNetwork.TunnelUpkeepPerCell, quote.Daily);
        Assert.True(w.ExtendMetroLine(line.Id, [B, C, D]));
        Assert.Equal(money - quote.Cost, w.Budget.Money);
        Assert.Same(line, Assert.Single(w.Metro.Lines));
        Assert.Equal(Ids(w, A, B, C, D), line.Stations);
        Assert.Equal((color, 5, 5), (line.Color, line.Trains, w.TrainsOut));
        Assert.True(w.StationBonusAt(D) > 0);
    }

    [Fact]
    public void FromTheFirstStation_TheNewOnesGoInFront()
    {
        var (w, line) = World(B, C);
        Assert.True(w.ExtendMetroLine(line.Id, [B, A]));
        Assert.Equal(Ids(w, A, B, C), line.Stations);
    }

    [Fact]
    public void BackToItsOtherEnd_ClosesTheLoop()
    {
        var (w, line) = World(A, B);
        Assert.True(w.ExtendMetroLine(line.Id, [B, C, A]));
        Assert.True(line.Loop);
        Assert.Equal(Ids(w, A, B, C), line.Stations);
        // a loop has no end to go on from
        Assert.Empty(w.LinesEndingAt(A));
        Assert.Null(w.QuoteMetroExtension(line.Id, [A, D]));
    }

    [Fact]
    public void ToTheEdge_ItRunsOutside_AndGoesNoFurther()
    {
        var (w, line) = World();
        var edge = Enumerable.Range(0, Grid.Size).Select(y => new Int2(0, y)).First(w.CanPlacePortal);
        var quote = w.QuoteMetroExtension(line.Id, [A, edge])!;
        Assert.Equal(MetroNetwork.PortalCost + (long)A.ManhattanTo(edge) * MetroNetwork.LineCostPerCell, quote.Cost);
        Assert.True(w.ExtendMetroLine(line.Id, [A, edge]));
        Assert.Equal(BuildingKind.MetroPortal, w.BuildingOn(edge)!.Kind);
        Assert.Equal(1, w.OutsideLines);
        Assert.Empty(w.LinesEndingAt(edge));
        Assert.Equal([line.Id], w.LinesEndingAt(B));
    }

    [Fact]
    public void Refused_FromTheMiddle_ThroughItself_OrWithoutMoney()
    {
        var (w, line) = World(A, B, C);
        var before = line.Stations.ToArray();
        foreach (var way in new Int2[][] { [B, D], [C, B], [C, D, B], [C, D, C], [C], [D, E], [C, new(50, 50)] })
        {
            Assert.Null(w.QuoteMetroExtension(line.Id, way));
            Assert.False(w.ExtendMetroLine(line.Id, way));
        }
        Assert.Null(w.QuoteMetroExtension(99, [C, D]));
        w.Budget.Money = 100;
        Assert.False(w.ExtendMetroLine(line.Id, [C, D]));
        Assert.Equal(before, line.Stations);
    }

    [Fact]
    public void NobodyOnTheWay_IsLost()
    {
        var (w, line) = World(A, B, C);
        for (var i = 0; i < 30; i++)
            w.StartMetroTrip(w.People.Token(0), Grid.Index(A), Grid.Index(C), w.BuildingOn(A)!.Id, w.BuildingOn(C)!.Id, w.Clock.PhysicsSeconds);
        for (var i = 0; i < 5000 && w.MaxTrainLoad == 0; i++) w.Step();
        var trips = w.MetroTripsInProgress;
        Assert.True(trips > 0);
        Assert.True(w.ExtendMetroLine(line.Id, [C, D]));
        Assert.Equal(trips, w.MetroTripsInProgress);
        for (var i = 0; i < 20000 && w.MetroTripsInProgress > 0; i++) w.Step();
        Assert.Equal(0, w.MetroTripsInProgress);
        Assert.Equal(0, w.MetroRidersGaveUp);
    }
}
