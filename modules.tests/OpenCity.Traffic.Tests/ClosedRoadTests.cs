using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>A stretch of road that people stand on: nobody drives on to it but the ambulance and the fire engine.</summary>
public class ClosedRoadTests
{
    private const int Y = 20, Way = 30;

    /// <summary>A straight road along Y and a long way round it to the south, joined at 30 and 50.</summary>
    private static Streets Town() => new Streets().Lay(20, Y, 60, Y, 2).Lay(30, Y, 30, Way, 2).Lay(30, Way, 50, Way, 2).Lay(50, Y, 50, Way, 2);

    /// <summary>The road between the two junctions.</summary>
    private static readonly int[] Middle = [.. Enumerable.Range(31, 19).Select(x => At(x, Y))];

    private static Streets Closed()
    {
        var s = Town();
        s.Traffic.SetClosed(Middle);
        return s;
    }

    /// <summary>Whether anybody comes over a cell before the trip is done.</summary>
    private static bool Crosses(Streets s, byte kind, int from, int to, Func<VehicleView, bool> at)
    {
        s.Go(from, to, 0, kind);
        var seen = false;
        s.RunUntil(() =>
        {
            seen |= s.Views().Exists(v => at(v));
            return s.Results.Count > 0;
        });
        Assert.Equal(TripOutcome.Arrived, s.Results[0].Outcome);
        return seen;
    }

    private static bool InMiddle(VehicleView v) => (int)(v.Z / Grid.CellMeters) == Y && (int)(v.X / Grid.CellMeters) is > 32 and < 48;

    [Fact]
    public void Cars_GoRound()
    {
        Assert.True(Crosses(Town(), VehicleKinds.Car, At(22, Y), At(58, Y), InMiddle));
        Assert.False(Crosses(Closed(), VehicleKinds.Car, At(22, Y), At(58, Y), InMiddle));
    }

    [Fact]
    public void Cars_GoRound_WhileTimeLeaps()
    {
        float Takes(Streets s)
        {
            s.Traffic.BeginLeap(s.Now);
            s.Go(At(22, Y), At(58, Y), 0);
            s.RunUntil(() => s.Results.Count > 0);
            Assert.Equal(TripOutcome.Arrived, s.Results[0].Outcome);
            return s.Results[0].Seconds;
        }
        Assert.True(Takes(Closed()) > Takes(Town()) + 20 * Grid.CellMeters / 14);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cars_CannotReachALotOnIt(bool leaps)
    {
        var s = Closed();
        if (leaps) s.Traffic.BeginLeap(s.Now);
        s.Go(At(22, Y), At(40, Y), 0);
        s.RunUntil(() => s.Results.Count > 0);
        Assert.Equal(TripOutcome.NoRoute, s.Results[0].Outcome);
    }

    [Theory]
    [InlineData(VehicleKinds.Ambulance, false)]
    [InlineData(VehicleKinds.FireEngine, false)]
    [InlineData(VehicleKinds.Ambulance, true)]
    [InlineData(VehicleKinds.FireEngine, true)]
    public void HelpGetsThrough(byte kind, bool leaps)
    {
        var s = Closed();
        if (leaps) s.Traffic.BeginLeap(s.Now);
        s.Go(At(22, Y), At(40, Y), 0, kind);
        s.RunUntil(() => s.Results.Count > 0);
        Assert.Equal(TripOutcome.Arrived, s.Results[0].Outcome);
        Assert.False(float.IsInfinity(s.Traffic.EmergencyPaths.TravelSeconds(At(22, Y), At(40, Y))));
    }

    [Fact]
    public void APoliceCar_DoesNot()
    {
        var s = Closed();
        s.Go(At(22, Y), At(40, Y), 0, VehicleKinds.Police);
        s.RunUntil(() => s.Results.Count > 0);
        Assert.Equal(TripOutcome.NoRoute, s.Results[0].Outcome);
    }

    [Fact]
    public void WhoIsOnIt_DrivesOut()
    {
        var s = Town();
        s.Go(At(22, Y), At(58, Y), 0);
        s.RunUntil(() => s.Views().Exists(InMiddle));
        s.Traffic.SetClosed(Middle);
        Assert.Empty(s.Results);
        s.RunUntil(() => s.Results.Count > 0);
        Assert.Equal(TripOutcome.Arrived, s.Results[0].Outcome);
    }

    [Fact]
    public void WhoLivesOnIt_CanLeave()
    {
        var s = Closed();
        s.Go(At(40, Y), At(58, Y), 0);
        s.RunUntil(() => s.Results.Count > 0);
        Assert.Equal(TripOutcome.Arrived, s.Results[0].Outcome);
    }

    [Fact]
    public void WhoIsBoundForIt_TurnsBack()
    {
        var s = Town();
        s.Go(At(22, Y), At(40, Y), 0);
        s.RunUntil(() => s.Traffic.Cars is [var c] && c.X > 25 * Grid.CellMeters);
        s.Traffic.SetClosed(Middle);
        s.RunUntil(() => s.Results.Count > 0);
        Assert.Equal(TripOutcome.TurnedBack, s.Results[0].Outcome);
    }

    [Fact]
    public void OpenAgain_TheShortWayIsTaken()
    {
        var s = Closed();
        s.Traffic.SetClosed([]);
        Assert.True(Crosses(s, VehicleKinds.Car, At(22, Y), At(58, Y), InMiddle));
    }

    [Fact]
    public void AfterALeap_ItIsStillClosed()
    {
        var s = Closed();
        s.Traffic.BeginLeap(s.Now);
        s.Run(100);
        s.Traffic.EndLeap();
        Assert.False(Crosses(s, VehicleKinds.Car, At(22, Y), At(58, Y), InMiddle));
    }

    [Fact]
    public void BuildingElsewhere_LeavesItClosed()
    {
        var s = Closed().Lay(22, Y + 1, 22, Y + 5, 2);
        Assert.False(Crosses(s, VehicleKinds.Car, At(22, Y), At(58, Y), InMiddle));
    }
}
