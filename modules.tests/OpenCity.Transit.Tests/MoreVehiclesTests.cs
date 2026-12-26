namespace OpenCity.Sim.Tests.Transit;

/// <summary>Vehicles added to a line that is running: one a minute, each to where the gap is widest.</summary>
public class MoreVehiclesTests
{
    private const int Y = 10;
    private static readonly Int2[] Stops = [.. Enumerable.Range(0, 10).Select(i => new Int2(12 + 12 * i, Y))];

    /// <summary>A long street with ten stops and a depot in the middle, and a line up and down it.</summary>
    private static (Town, BusLine) LongLine()
    {
        var t = new Town().Street(new(10, Y), new(130, Y), 4);
        t.Build(BuildingKind.BusDepot, new(66, Y + 1), Grid.Index(66, Y));
        return (t, t.BusLine(false, Stops));
    }

    private static List<TripRequest> SentOut(Town t) => [.. t.Heard.OfType<BusGo>().Select(g => g.Trip).Where(g => g.DepotCell >= 0 && g.From == g.DepotCell)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoreBuses_ComeOneAMinute_AllAlongTheLine(bool dragged)
    {
        var (t, line) = LongLine();
        t.Run(20 * Town.Minute);
        t.Heard.Clear();
        for (var n = dragged ? 4 : 12; n <= 12; n++) t.Buses.SetBuses(line.Id, n, t.Now);
        Assert.Empty(SentOut(t));
        for (var minute = 1; minute <= 9; minute++)
        {
            t.Run(Town.Minute);
            Assert.Equal(minute, SentOut(t).Count);
        }
        t.Run(10 * Town.Minute);
        var sent = SentOut(t);
        Assert.Equal((9, 12), (sent.Count, t.Buses.BusesOut));
        // to stops at both ends and in the middle, and hardly two to the same one
        var to = sent.ConvertAll(s => Grid.FromIndex(s.To).X);
        Assert.Contains(to, x => x < 50);
        Assert.Contains(to, x => x > 90);
        Assert.True(to.Distinct().Count() >= 6, string.Join(' ', to));
    }

    [Fact]
    public void FewerAskedForMeanwhile_NoMoreComeThanThat()
    {
        var (t, line) = LongLine();
        t.Run(5 * Town.Minute);
        t.Buses.SetBuses(line.Id, 12, t.Now);
        t.Run(2 * Town.Minute);
        Assert.Equal(5, t.Buses.BusesOut);
        t.Heard.Clear();
        t.Buses.SetBuses(line.Id, 6, t.Now);
        t.Run(20 * Town.Minute);
        Assert.Equal((1, 6), (SentOut(t).Count, t.Buses.BusesOut));
    }

    [Fact]
    public void MoreTrains_TakeOnWhoWaits_WhereTheyJoin()
    {
        var t = new Town();
        var s = t.Stations(new(10, 40), new(60, 40), new(110, 40), new(150, 40));
        var line = t.Line(false, s);
        t.Metro.SetTrains(line.Id, 1, t.Now);
        t.Run(1000);
        t.Metro.SetTrains(line.Id, 4, t.Now);
        for (var trains = 2; trains <= 4; trains++)
        {
            t.Run(Town.Minute);
            Assert.Equal(trains, t.Metro.TrainsOut);
        }
        var at = new List<MetroTrainView>();
        t.Metro.Snapshot(at, t.Now);
        Assert.True(at.Select(v => (v.X, v.Z)).Distinct().Count() >= 3);
        t.Rider(s[0], s[3]);
        Assert.True(t.RunUntil(() => t.Underway == 0, 5000));
        t.EverybodyIsAccountedFor();
    }

    // ---- where to join ----

    private static readonly double[] Round = [0, 100, 200, 300];

    [Fact]
    public void TheWidestGapIsFilled_AcrossTheEndOfTheRoundToo()
    {
        Assert.Equal(2, WidestGap.Find(Round, [0, 0, 0, 0], [0, 100, 300], 400));
        Assert.Equal(0, WidestGap.Find(Round, [0, 0, 0, 0], [100, 200, 300], 400));
    }

    [Fact]
    public void BetweenGapsAsGoodAsEqual_TheLongerQueueDecides_ButNotOverAWiderOne()
    {
        // 90 seconds from the nearest at the second stop, 100 at the last
        List<double> running = [10, 200];
        Assert.Equal(3, WidestGap.Find(Round, [0, 0, 0, 0], running, 400));
        Assert.Equal(1, WidestGap.Find(Round, [0, 5, 0, 1], running, 400));
        Assert.Equal(3, WidestGap.Find(Round, [50, 0, 50, 0], running, 400));
    }

    [Fact]
    public void WhereItCannotGetTo_ItDoesNotJoin()
    {
        Assert.Equal(1, WidestGap.Find([double.NaN, 100, double.NaN, double.NaN], [9, 0, 9, 9], [100], 400));
        Assert.Equal(-1, WidestGap.Find([double.NaN], [0], [], 400));
    }
}
