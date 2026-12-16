using OpenCity.Sim;

namespace OpenCity.Sim.Tests.Transit;

/// <summary>A stop built where a line already passes is served by that line.</summary>
public class StopOnTheWayTests
{
    private static readonly Int2 A = new(10, 10), B = new(30, 10), C = new(30, 30), Between = new(20, 10);

    private static SimWorld World(params Int2[] more)
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 20_000_000;
        w.StreetBy([A, B, C, .. more]);
        foreach (var s in new[] { A, B, C }) Assert.True(w.PlaceStation(s));
        return w;
    }

    private static int[] Ids(SimWorld w, params Int2[] cells) => cells.Select(c => w.BuildingOn(c)!.Id).ToArray();

    [Fact]
    public void Station_JoinsEveryLineWhoseTrackPassesUnderIt_ForItsOwnPriceOnly()
    {
        var w = World(Between);
        Assert.True(w.CreateMetroLine([A, B], false));
        Assert.True(w.CreateMetroLine([B, A], false));
        Assert.True(w.CreateMetroLine([B, C], false));
        w.SetMetroTrains(w.Metro.Lines[0].Id, 5);
        var (there, back, other) = (w.Metro.Lines[0], w.Metro.Lines[1], w.Metro.Lines[2]);
        Assert.Equal([there.Id, back.Id], w.MetroLinesUnder(Between));
        var money = w.Budget.Money;
        Assert.True(w.PlaceStation(Between));
        Assert.Equal(money - MetroNetwork.StationCost, w.Budget.Money);
        Assert.Equal(Ids(w, A, Between, B), there.Stations);
        Assert.Equal(Ids(w, B, Between, A), back.Stations);
        Assert.Equal(Ids(w, B, C), other.Stations);
        Assert.Equal(5, there.Trains);
        Assert.Equal(there.Trains + back.Trains + other.Trains, w.TrainsOut);
        Assert.True(w.StationBonusAt(Between) > 0);
    }

    [Fact]
    public void Station_BesideTheTrack_StaysOnItsOwn()
    {
        var beside = Between + new Int2(0, 4);
        var w = World(beside);
        Assert.True(w.CreateMetroLine([A, B], false));
        Assert.Empty(w.MetroLinesUnder(beside));
        Assert.True(w.PlaceStation(beside));
        Assert.Equal(Ids(w, A, B), w.Metro.Lines[0].Stations);
    }

    [Fact]
    public void Station_OnTheHopThatClosesALoop_GoesLast()
    {
        var w = World();
        Assert.True(w.CreateMetroLine([A, B, C], true));
        var line = w.Metro.Lines[0];
        var mid = line.Track[2].At(0.5f);
        var cell = new Int2((int)(mid.X / Grid.CellMeters), (int)(mid.Y / Grid.CellMeters));
        w.StreetBy(cell);
        Assert.True(w.PlaceStation(cell));
        Assert.Equal(Ids(w, A, B, C, cell), line.Stations);
        Assert.True(line.Loop);
    }

    [Fact]
    public void MovedStation_JoinsTheLineItIsPutOn()
    {
        var w = World(Between);
        Assert.True(w.CreateMetroLine([A, B], false));
        var id = w.BuildingOn(C)!.Id;
        Assert.True(w.MoveBuilding(id, Between));
        Assert.Equal([w.BuildingOn(A)!.Id, id, w.BuildingOn(B)!.Id], w.Metro.Lines[0].Stations);
    }

    private static SimWorld Street()
    {
        var w = SimWorld.CreateEmpty(1);
        w.Budget.Money = 1_000_000;
        Assert.True(w.PlaceRoad(new(10, 10), new(40, 10), 4));
        Assert.True(w.PlaceRoad(new(25, 11), new(25, 20), 2));
        Assert.True(w.PlaceUtility(new(30, 11), BuildingKind.BusDepot));
        Assert.True(w.ToggleBusStop(new(12, 10)));
        Assert.True(w.ToggleBusStop(new(38, 10)));
        return w;
    }

    [Fact]
    public void BusStop_JoinsTheLinesThatDrivePastIt()
    {
        var w = Street();
        Assert.True(w.CreateBusLine([new(12, 10), new(38, 10)], false));
        var line = w.Buses.Lines[0];
        Assert.Equal([line.Id], w.BusLinesThrough(new(20, 10)));
        Assert.True(w.ToggleBusStop(new(20, 10)));
        Assert.Equal([Grid.Index(12, 10), Grid.Index(20, 10), Grid.Index(38, 10)], line.Stops);
        Assert.Equal(4, line.Route.Length);
        // the buses of the old route drive to their next stop and go
        for (var i = 0; i < 10_000; i++) w.Step();
        Assert.Equal(line.Buses, w.BusesOut);
    }

    [Fact]
    public void BusStop_OffTheRoute_StaysOnItsOwn()
    {
        var w = Street();
        Assert.True(w.CreateBusLine([new(12, 10), new(38, 10)], false));
        Assert.True(w.ToggleBusStop(new(25, 15)));
        Assert.Equal(2, w.Buses.Lines[0].Stops.Count);
    }
}
