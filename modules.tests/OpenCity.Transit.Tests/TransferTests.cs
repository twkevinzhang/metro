namespace OpenCity.Sim.Tests.Transit;

/// <summary>Trips that use a bus and the metro.</summary>
public class TransferTests
{
    private const int Y = 80;
    private static readonly Int2 A = new(56, Y - 1), B = new(116, Y - 1), FarStop = new(38, Y), NearStop = new(57, Y), Home = new(37, Y), Job = new(118, Y);
    private static readonly int Far = Grid.Index(FarStop), Near = Grid.Index(NearStop);

    /// <summary>One long street: home in the west, out of walking reach of station A; the job beside station B in the east. A bus joins the home to A.</summary>
    private static (Town t, int a, int b) Create()
    {
        var t = new Town().Street(new(30, Y), new(125, Y));
        t.Build(BuildingKind.BusDepot, new(51, Y + 1), Grid.Index(51, Y));
        int a = t.Station(A, Grid.Index(56, Y)), b = t.Station(B, Grid.Index(116, Y));
        t.Line(false, a, b);
        t.BusLine(false, FarStop, NearStop);
        return (t, a, b);
    }

    private static int Send(Town t, bool back)
    {
        var (from, to) = back ? (Job, Home) : (Home, Job);
        return t.Board(from, to, t.Transit.Quote(Grid.Index(from), Grid.Index(to)).ByBoth);
    }

    [Fact]
    public void TheQuote_JoinsBoth_AndGoesWithEither()
    {
        var (t, a, b) = Create();
        var there = t.Transit.Quote(Grid.Index(Home), Grid.Index(Job));
        Assert.Equal(new RidePlan(Far, Near, a, b, -1, -1), there.ByBoth);
        Assert.True(float.IsFinite(there.Both));
        Assert.Equal((MetroNetwork.Fare, BusNetwork.Fare + MetroNetwork.Fare), (there.MetroFares, there.BothFares));
        Assert.Equal((float.PositiveInfinity, float.PositiveInfinity), (there.Metro, there.Bus));
        Assert.Equal(new RidePlan(-1, -1, b, a, Near, Far), t.Transit.Quote(Grid.Index(Job), Grid.Index(Home)).ByBoth);
        Assert.True(t.Transit.IsInterchange(NearStop));
        Assert.False(t.Transit.IsInterchange(FarStop));

        t.Buses.RemoveStop(Near, t.Now);
        Assert.Equal(float.PositiveInfinity, t.Transit.Quote(Grid.Index(Home), Grid.Index(Job)).Both);
        (t, a, _) = Create();
        t.Demolish(a);
        Assert.Equal(float.PositiveInfinity, t.Transit.Quote(Grid.Index(Home), Grid.Index(Job)).Both);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnePassenger_RidesBoth_PaysBoth_AndArrives(bool back)
    {
        var (t, _, _) = Create();
        var rider = Send(t, back);
        t.Run(Town.Day / 8);
        Assert.IsType<RideArrived>(t.End(rider));
        t.EverybodyIsAccountedFor();
        Assert.Equal((1, 1, 1), (t.Buses.Network.RidersToday, t.Metro.Network.RidersToday, t.Buses.TransfersToday));
        Assert.Equal(BusNetwork.Fare + MetroNetwork.Fare, t.Buses.CloseDay().Income + t.Metro.CloseDay().Income);
        Assert.Equal(0, t.Buses.TransfersToday);
    }

    [Fact]
    public void StationGoneBeforeTheBusGetsThere_StrandedAtTheStop()
    {
        var (t, a, _) = Create();
        var rider = Send(t, false);
        t.Run(200);
        Assert.Equal(1, t.Buses.TripsInProgress);
        t.Demolish(a);
        t.Run(Town.Day / 8);
        Assert.Equal(new Stranded(rider, Near, Grid.Index(Job), 0), t.End(rider));
        Assert.Equal((0, 0), (t.Metro.Network.RidersToday, t.Buses.TransfersToday));
    }

    [Fact]
    public void StopGoneBeforeTheTrainGetsThere_StrandedAtTheStation()
    {
        var (t, _, _) = Create();
        var rider = Send(t, true);
        t.Run(200);
        Assert.Equal(1, t.Metro.TripsInProgress);
        t.Buses.RemoveStop(Near, t.Now);
        t.Run(Town.Day / 8);
        Assert.Equal(new Stranded(rider, Grid.Index(56, Y), Grid.Index(Home), 0), t.End(rider));
        Assert.Equal((0, 0), (t.Buses.Network.RidersToday, t.Buses.TransfersToday));
    }

    [Theory]
    [InlineData("bus")]
    [InlineData("platform")]
    [InlineData("train")]
    public void MetroLineDeletedUnderway_ThePassengerHasOneEnd(string where)
    {
        var (t, _, _) = Create();
        var rider = Send(t, false);
        Assert.True(t.RunUntil(() => where switch { "bus" => t.Buses.TripsInProgress == 1, "platform" => t.Metro.Network.WaitingTotal == 1, _ => t.Metro.MaxLoad == 1 }, Town.Day / 8));
        t.Metro.DeleteLine(t.Metro.Network.Lines[0].Id, t.Now);
        t.Run(Town.Day / 8);
        Assert.IsType<Stranded>(t.End(rider));
        t.EverybodyIsAccountedFor();
    }
}
