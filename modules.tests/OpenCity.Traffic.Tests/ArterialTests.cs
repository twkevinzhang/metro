using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>The lights of streets with priority.</summary>
public class ArterialTests
{
    private const int Y = 40, EastWest = 0, NorthSouth = 1;
    private const double Cycle = 20;
    private static readonly int[] Crossings = [14, 19, 28, 32, 42, 49];

    /// <summary>A street from west to east with others across it.</summary>
    private static Streets Street(params int[] crossings)
    {
        var s = new Streets().Lay(8, Y, 56, Y, 4);
        foreach (var x in crossings) s.Lay(x, Y - 6, x, Y + 6, 2);
        s.Traffic.FixedSignals = true;
        s.Traffic.SignalCycle = Cycle;
        return s;
    }

    private static Streets Priority(Streets s, params int[] crossings)
    {
        foreach (var x in crossings) Assert.True(s.Roads.SetArterial(At(x, Y), EastWest, true));
        return s;
    }

    private static Arterials Lights(Streets s) => new(s.Roads);

    /// <summary>Seconds of a round that a street has green, looked at every tenth of a second.</summary>
    private static double Green(Arterials lights, int cell, int axis) =>
        Enumerable.Range(0, (int)(Cycle * 10)).Count(k => lights.GreenAxis(cell, k / 10.0 + 0.05, Cycle) == axis) / 10.0;

    /// <summary>Seconds a car waits at the lights from one end of these junctions to the other, on average over when it sets off.</summary>
    private static double Waits(Arterials lights, IEnumerable<int> crossings, int dir)
    {
        var way = (dir == 0 ? crossings : crossings.Reverse()).ToArray();
        double waits = 0;
        for (var k = 0; k < 200; k++)
        {
            double t = 1000 + k * Cycle / 200;
            for (var i = 0; i < way.Length; i++)
            {
                var go = lights.NextGreen(At(way[i], Y), dir, t, Cycle);
                waits += go - t;
                t = go;
                if (i + 1 < way.Length) t += Math.Abs(way[i + 1] - way[i]) * RoadNetwork.LinkLength / 14;
            }
        }
        return waits / 200;
    }

    [Fact]
    public void AnArterialHasGreenForThirteenSecondsOfTwenty()
    {
        var s = Priority(Street(Crossings), Crossings);
        var lights = Lights(s);
        foreach (var x in Crossings)
        {
            Assert.Equal(13, Green(lights, At(x, Y), EastWest), 0.11);
            Assert.Equal(7, Green(lights, At(x, Y), NorthSouth), 0.11);
        }
        while (s.Now < 60)
        {
            s.Run(1);
            foreach (var x in Crossings) Assert.NotEqual(s.Traffic.IsGreen(At(x, Y), 0), s.Traffic.IsGreen(At(x, Y), 1));
        }
    }

    [Fact]
    public void ACarMeetsLessRedBothWays_AndMoreAcross()
    {
        var plain = Lights(Street(Crossings));
        var with = Lights(Priority(Street(Crossings), Crossings));
        foreach (var dir in new[] { 0, 2 }) Assert.InRange(Waits(with, Crossings, dir), 0, Waits(plain, Crossings, dir) - 1);
        double Across(Arterials lights) => Crossings.Average(x => Enumerable.Range(0, 200).Average(k => lights.NextGreen(At(x, Y), 1, k / 10.0, Cycle) - k / 10.0));
        Assert.InRange(Across(with), Across(plain) + 1, Cycle);
    }

    [Fact]
    public void WhereTwoMeetEachHasHalf()
    {
        var s = Priority(Street(Crossings), Crossings);
        s.Roads.SetArterial(At(28, Y), NorthSouth, true);
        var lights = Lights(s);
        Assert.Equal(10, Green(lights, At(28, Y), EastWest), 0.11);
        Assert.Equal(13, Green(lights, At(19, Y), EastWest), 0.11);
    }

    [Fact]
    public void TheOrderTheyWereMadeInDoesNotMatter()
    {
        (int X, int Y, int Axis)[] made = [(20, 40, 0), (28, 40, 0), (37, 40, 0), (28, 33, 1), (28, 40, 1), (28, 48, 1), (20, 33, 0), (28, 33, 0), (37, 48, 0)];
        Arterials Made(IEnumerable<(int X, int Y, int Axis)> order)
        {
            var s = new Streets();
            foreach (var y in new[] { 33, 40, 48 }) s.Lay(12, y, 45, y, 2);
            foreach (var x in new[] { 20, 28, 37 }) s.Lay(x, 28, x, 54, 2);
            foreach (var m in order) Assert.True(s.Roads.SetArterial(At(m.X, m.Y), m.Axis, true));
            return Lights(s);
        }
        Arterials one = Made(made), other = Made(made.Reverse()), third = Made(made.OrderBy(m => m.X * 7 % 5));
        foreach (var x in new[] { 20, 28, 37 })
        foreach (var y in new[] { 33, 40, 48 })
            for (var t = 0.25; t < 400; t += 0.5)
            {
                var axis = one.GreenAxis(At(x, y), t, Cycle);
                Assert.Equal(axis, other.GreenAxis(At(x, y), t, Cycle));
                Assert.Equal(axis, third.GreenAxis(At(x, y), t, Cycle));
            }
    }

    [Fact]
    public void AJunctionThatIsNoneKeepsItsLight()
    {
        var lights = Lights(Priority(Street(Crossings), 14, 19, 32));
        for (var t = 0.25; t < 400; t += 0.5)
        {
            Assert.Equal(SignalTimetable.GreenAxis(At(28, Y), t, Cycle), lights.GreenAxis(At(28, Y), t, Cycle));
            Assert.Equal(SignalTimetable.NextGreen(At(28, Y), 1, t, Cycle), lights.NextGreen(At(28, Y), 1, t, Cycle));
        }
    }

    [Theory]
    [InlineData(false, new[] { 28 })]
    [InlineData(true, new[] { 14, 19, 28, 32 })]
    [InlineData(false, new[] { 14, 28, 49 })]
    public void OneJunction_AOneWayStreet_AndALightBetween_AreFine(bool oneWay, int[] priority)
    {
        var s = Street(Crossings);
        for (var x = 8; oneWay && x <= 56; x++)
            if (!s.Roads.IsIntersection(At(x, Y))) s.OneWay(At(x, Y), Dir4.E);
        var lights = Lights(Priority(s, priority));
        foreach (var x in Crossings)
            for (var dir = 0; dir < 4; dir++)
            for (var t = 0.005; t < 60; t += 0.37)
            {
                var next = lights.NextGreen(At(x, Y), dir, t, Cycle);
                Assert.InRange(next, t, t + Cycle);
                Assert.Equal(dir & 1, lights.GreenAxis(At(x, Y), next + 0.001, Cycle));
                if (next > t) Assert.NotEqual(dir & 1, lights.GreenAxis(At(x, Y), next - 0.001, Cycle));
            }
        if (oneWay) Assert.InRange(Waits(lights, priority, 0), 0, 2.5);
    }

    [Fact]
    public void AskingForFixedLightsAgainChangesNothing()
    {
        var s = Priority(Street(Crossings), Crossings);
        var version = s.Roads.Version;
        s.Traffic.FixedSignals = true;
        Assert.Equal(version, s.Roads.Version);
        s.Traffic.FixedSignals = false;
        Assert.False(s.Roads.ArterialsCount);
        Assert.NotEqual(version, s.Roads.Version);
        s.Traffic.FixedSignals = true;
        Assert.True(s.Roads.ArterialsCount);
        Assert.Equal(1, s.Roads.Arterial[At(28, Y)]);
        var (green, steps) = (0, 0);
        for (; s.Now < 60; steps++)
        {
            s.Run(1);
            if (s.Traffic.IsGreen(At(28, Y), 0)) green++;
        }
        Assert.InRange((double)green / steps, 0.62, 0.68);
    }

    [Fact]
    public void ATimeJumpGoesByTheLightsThatCarsSee()
    {
        var s = Priority(Street(Crossings), 14, 19, 28, 32);
        s.Roads.SetArterial(At(28, Y), NorthSouth, true);
        while (s.Now < 60)
        {
            s.Run(1);
            foreach (var x in Crossings)
                for (var dir = 0; dir < 4; dir++)
                    Assert.Equal(s.Traffic.IsGreen(At(x, Y), dir), s.Traffic.NextGreen(At(x, Y), dir, s.Now) - s.Now < 1e-6);
        }
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void WhereTwoMeetTheOneWithMoreJunctionsSetsTheTime_ElseTheOneFromEastToWest(int down, bool eastWestStands)
    {
        int[] along = [12, 18, 28, 35, 44];
        int[] below = [.. new[] { Y, 47, 53, 61, 66, 74 }.Take(down)];
        Arterials Made(bool other)
        {
            var s = new Streets().Lay(6, Y, 52, Y, 2).Lay(28, Y - 6, 28, 80, 2);
            foreach (var x in along) if (x != 28) s.Lay(x, Y - 4, x, Y + 4, 2);
            foreach (var y in below) if (y != Y) s.Lay(24, y, 32, y, 2);
            foreach (var x in along) Assert.True(s.Roads.SetArterial(At(x, Y), EastWest, true));
            Assert.True(s.Roads.SetArterial(At(28, Y), NorthSouth, true));
            foreach (var y in below) if (other && y != Y) Assert.True(s.Roads.SetArterial(At(28, y), NorthSouth, true));
            return Lights(s);
        }
        Arterials alone = Made(false), both = Made(true);
        var same = along.All(x => Enumerable.Range(0, 80).All(k => alone.GreenAxis(At(x, Y), k / 4.0 + 0.1, Cycle) == both.GreenAxis(At(x, Y), k / 4.0 + 0.1, Cycle)));
        Assert.Equal(eastWestStands, same);
    }

    [Fact]
    public void SettingItWhileCarsAreUnderWayLosesNobody()
    {
        var s = Street(Crossings);
        for (var i = 0; i < 80; i++) s.Go(At(i % 2 == 0 ? 10 : 54, Y), At(i % 2 == 0 ? 54 : 10, Y), i);
        for (var i = 0; i < 20_000 && s.Results.Count < 80; i++)
        {
            if (i % 50 == 0) foreach (var x in Crossings) s.Roads.SetArterial(At(x, Y), EastWest, i % 100 == 0);
            s.Run(1);
        }
        Assert.Equal(80, s.Results.Count);
        Assert.DoesNotContain(s.Results, r => r.Failed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoreGetOverALineWithPriority(bool leaping)
    {
        int Through(bool priority)
        {
            var s = Street(28);
            if (priority) Priority(s, 28);
            if (leaping) s.Traffic.BeginLeap(s.Now);
            for (var i = 0; i < 240; i++) s.Go(At(10, Y), At(54, Y), i);
            while (s.Now < 150) s.Run(1);
            return s.Results.Count;
        }
        Assert.True(Through(true) > Through(false), "no more got through in the same time");
    }
}
