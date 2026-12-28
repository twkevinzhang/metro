using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>While time leaps every journey is estimated instead of driven.</summary>
public class LeapTests
{
    /// <summary>Seconds each of these trips along a road takes, sent off one after the other; a failed one counts as endless.</summary>
    private static List<float> Drive(bool leap, int cars, double every)
    {
        var s = new Streets().Lay(20, 10, 60, 10, 4);
        for (var x = 24; x < 60; x += 6) s.Lay(x, 5, x, 15, 2);
        if (leap) s.Traffic.BeginLeap(s.Now);
        var sent = 0;
        s.RunUntil(() =>
        {
            for (; sent < cars && sent * every <= s.Now; sent++) s.Go(At(30, 10), At(50, 10), sent);
            Assert.Equal(leap ? 0 : s.Traffic.Count, s.Traffic.Count);
            return s.Results.Count == cars;
        });
        return s.Results.Select(r => r.Failed ? float.PositiveInfinity : r.Seconds).ToList();
    }

    [Fact]
    public void OnAnEmptyRoad_AnEstimatedDriveTakesAsLongAsARealOne() =>
        Assert.InRange(Drive(true, 1, 1)[0] / Drive(false, 1, 1)[0], 0.75f, 1.35f);

    /// <summary>More cars than the road takes: they queue, and none is left standing for ever.</summary>
    [Fact]
    public void ARush_JamsTheEstimatedRoadToo()
    {
        var rush = Drive(true, 400, 0.2).Where(float.IsFinite).ToList();
        Assert.True(rush.Count > 200);
        Assert.True(rush.Average() > Drive(true, 1, 1)[0] * 1.5f);
    }

    /// <summary>Cars that get over a crossing of two four-lane streets in ten minutes, with more waiting on every side than it takes; a third each go straight on, right and left if they turn at all.</summary>
    private static int Crossed(bool leap, bool turning)
    {
        var s = new Streets().Lay(30, 50, 70, 50, 4).Lay(50, 30, 50, 70, 4);
        int[] ends = [At(30, 50), At(50, 30), At(70, 50), At(50, 70)];
        foreach (var e in ends) s.Traffic.Exits[e] = true;
        var rng = new Random(5);
        var under = new int[4];
        int sent = 0, over = 0;
        s.Told = r =>
        {
            under[r.Owner.Id % 4]--;
            if (!r.Failed && s.Now > 300) over++;
        };
        if (leap) s.Traffic.BeginLeap(0);
        while (s.Now < 900)
        {
            for (var a = 0; a < 4; a++)
                for (; under[a] < 120; under[a]++) s.Go(ends[a], ends[(a + (turning ? 1 + rng.Next(3) : 2)) % 4], sent++ * 4 + a);
            s.Run(1);
        }
        return over;
    }

    /// <summary>Turning cars leave by one lane and hold up the other side: a crossing takes far fewer of them, estimated or not.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void AFullCrossing_LetsAboutAsManyOverAsARealOne(bool turning)
    {
        int estimated = Crossed(leap: true, turning), real = Crossed(leap: false, turning);
        Assert.True(estimated / (float)real is > 0.6f and < 1.6f, $"estimated {estimated}, real {real}");
    }

    /// <summary>Cars that get over the same crossing from a street that is never empty, of whom one in three turns, while on either side of the other street somebody comes every so many seconds.</summary>
    private static int CrossedNowAndThen(bool leap, int every)
    {
        var s = new Streets().Lay(30, 50, 70, 50, 4).Lay(50, 30, 50, 70, 4);
        int[] ends = [At(30, 50), At(50, 30), At(70, 50), At(50, 70)];
        foreach (var e in ends) s.Traffic.Exits[e] = true;
        var rng = new Random(5);
        var under = new int[4];
        int sent = 0, over = 0;
        s.Told = r =>
        {
            under[r.Owner.Id % 4]--;
            if (!r.Failed && s.Now > 300) over++;
        };
        if (leap) s.Traffic.BeginLeap(0);
        for (var second = 0; second < 900; second++)
        {
            for (var a = 0; a < 4; a++)
                for (var n = a % 2 == 0 ? 60 - under[a] : second % every == 0 ? 1 : 0; n > 0; n--, under[a]++)
                    s.Go(ends[a], ends[(a + (rng.Next(3) > 0 ? 2 : rng.Next(2) == 0 ? 1 : 3)) % 4], sent++ * 4 + a);
            s.Run(5);
        }
        return over;
    }

    /// <summary>The light gives green to whoever comes: a few who cross a busy street now and then do not cost it most of its green.</summary>
    [Theory]
    [InlineData(10), InlineData(30)]
    public void ABusyStreet_CrossedNowAndThen_LetsAboutAsManyOverAsARealOne(int every)
    {
        int estimated = CrossedNowAndThen(true, every), real = CrossedNowAndThen(false, every);
        Assert.True(estimated / (float)real is > 0.8f and < 1.35f, $"estimated {estimated}, real {real}");
    }

    /// <summary>Whoever cannot pull out yet waits in the lot, however long it takes, as those who are driven do.</summary>
    [Fact]
    public void NobodyGivesUp_BeforePullingOut() => Assert.All(Drive(true, 800, 0.1), t => Assert.True(float.IsFinite(t)));

    /// <summary>Mean seconds of trips over a crossing, one every 7.3 s.</summary>
    private static double OverACrossing(bool leap, bool fixedSignals)
    {
        var s = new Streets().Lay(10, 10, 30, 10, 2).Lay(20, 5, 20, 15, 2);
        (s.Traffic.FixedSignals, s.Traffic.SignalCycle) = (fixedSignals, 40);
        if (leap) s.Traffic.BeginLeap(0);
        var sent = 0;
        s.RunUntil(() =>
        {
            if (sent < 20 && sent * 7.3 <= s.Now) s.Go(At(10, 10), At(30, 10), sent++);
            return s.Results.Count == 20;
        });
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        return s.Results.Average(r => r.Seconds);
    }

    /// <summary>Under fixed lights an estimated trip waits out its red as a driven one does, where the actuated light lets it straight through.</summary>
    [Fact]
    public void FixedLights_EstimatedTripsWaitAtRedsToo()
    {
        double real = OverACrossing(false, true), estimated = OverACrossing(true, true), actuated = OverACrossing(true, false);
        Assert.InRange(estimated / real, 0.8, 1.25);
        Assert.True(estimated > actuated + 3, $"fixed {estimated:F1} s, actuated {actuated:F1} s, driven {real:F1} s");
    }

    /// <summary>
    /// Cars that get over a crossing in ten minutes under fixed lights, with more waiting on every side than it takes: this share
    /// of them turns left, as many right.
    /// </summary>
    private static int CrossedAtFixedLights(bool leap, byte lanes, byte across, double turning)
    {
        var s = new Streets().Lay(30, 50, 70, 50, lanes).Lay(50, 30, 50, 49, across).Lay(50, 51, 50, 70, across);
        int[] ends = [At(30, 50), At(50, 30), At(70, 50), At(50, 70)];
        foreach (var e in ends) s.Traffic.Exits[e] = true;
        s.Traffic.FixedSignals = true;
        var rng = new Random(5);
        var under = new int[4];
        int sent = 0, over = 0;
        s.Told = r =>
        {
            under[r.Owner.Id % 4]--;
            if (!r.Failed && s.Now > 300) over++;
        };
        if (leap) s.Traffic.BeginLeap(0);
        while (s.Now < 900)
        {
            for (var a = 0; a < 4; a++)
                for (; under[a] < 120; under[a]++)
                {
                    var way = rng.NextDouble();
                    s.Go(ends[a], ends[(a + (way < turning ? 3 : way < 2 * turning ? 1 : 2)) % 4], sent++ * 4 + a);
                }
            s.Run(1);
        }
        return over;
    }

    /// <summary>Under fixed lights those who turn hold up everybody else, and at a street of six lanes for longer, estimated or not.</summary>
    [Theory]
    [InlineData(4, 4, 0.2), InlineData(6, 4, 0), InlineData(6, 4, 0.2), InlineData(6, 2, 0), InlineData(6, 2, 0.2)]
    public void FixedLights_LetAboutAsManyOverAsRealOnes(byte lanes, byte across, double turning)
    {
        int estimated = CrossedAtFixedLights(true, lanes, across, turning), real = CrossedAtFixedLights(false, lanes, across, turning);
        Assert.True(estimated / (float)real is > 0.8f and < 1.2f, $"estimated {estimated}, real {real}");
    }

    /// <summary>Whoever is under way when the leap begins, or when it ends, arrives once, with the time already lost counted.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void JourneysUnderWay_AreFinished_NotForgotten(bool backOnTheRoad)
    {
        var s = new Streets().Lay(10, 10, 60, 10, 4);
        for (var i = 0; i < 40; i++) s.Go(At(10, 10), At(60, 10), i);
        s.Run(100);
        Assert.True(s.Traffic.Count > 3 && s.Traffic.PendingCount > 3);
        s.Traffic.BeginLeap(s.Now);
        Assert.Equal(0, s.Traffic.Count);
        s.Run(100);
        if (backOnTheRoad) s.Traffic.EndLeap();
        s.RunUntil(() => s.Results.Count == 40);
        s.Run(500);
        Assert.Equal(Enumerable.Range(0, 40), s.Results.Select(r => r.Owner.Id).Order());
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        Assert.All(s.Results, r => Assert.True(r.Seconds > 40));
    }
}
