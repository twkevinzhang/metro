using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>Two streets that meet at a roundabout: nobody waits for a light, only for those already in it.</summary>
public class RoundaboutTests
{
    private const int X = 40, Y = 40, Reach = 10;
    private static readonly Int2 Centre = new(X, Y);
    private const float Cx = (X + 0.5f) * Grid.CellMeters, Cy = (Y + 0.5f) * Grid.CellMeters;

    private static int End(Dir4 arm) => At(X + Dirs.Offsets[(int)arm].X * Reach, Y + Dirs.Offsets[(int)arm].Y * Reach);
    private static readonly int[] Ends = [End(Dir4.E), End(Dir4.S), End(Dir4.W), End(Dir4.N)];

    private static Streets Round(RoundaboutSize size = RoundaboutSize.Small, bool signals = false, byte lanes = 2)
    {
        var s = new Streets().Lay(X - Reach, Y, X + Reach, Y, lanes).Lay(X, Y - Reach, X, Y + Reach, lanes);
        s.Roads.AddRoundabout(new(Centre, size));
        s.Traffic.FixedSignals = signals;
        // some are fed more than they can take: everybody is to wait until he gets in
        s.Traffic.GivesUpAfter = 0;
        return s.Changed();
    }

    private static void AllArrive(Streets s, int sent, int most = 20_000)
    {
        s.RunUntil(() => s.Results.Count == sent, most);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    [Theory]
    [InlineData(RoundaboutSize.Small, 2, false, false)]
    [InlineData(RoundaboutSize.Small, 2, true, false)]
    [InlineData(RoundaboutSize.Small, 2, false, true)]
    [InlineData(RoundaboutSize.Small, 2, true, true)]
    [InlineData(RoundaboutSize.Large, 2, false, false)]
    [InlineData(RoundaboutSize.Large, 4, true, false)]
    [InlineData(RoundaboutSize.Large, 6, false, false)]
    [InlineData(RoundaboutSize.Large, 2, false, true)]
    [InlineData(RoundaboutSize.Large, 4, true, true)]
    [InlineData(RoundaboutSize.Large, 6, false, true)]
    public void EveryWayThroughIsOpen(RoundaboutSize size, byte lanes, bool signals, bool leap)
    {
        var s = Round(size, signals, lanes);
        if (leap) s.Traffic.BeginLeap(s.Now);
        var id = 0;
        foreach (var from in Ends)
        foreach (var to in Ends)
            if (from != to) s.Go(from, to, id++);
        AllArrive(s, id, 2_000);
    }

    [Theory]
    [InlineData(VehicleKinds.Car)]
    [InlineData(VehicleKinds.Bus)]
    [InlineData(VehicleKinds.Truck)]
    [InlineData(VehicleKinds.FireEngine)]
    public void NobodyDrivesOverTheIsland(byte kind)
    {
        foreach (var to in new[] { Dir4.S, Dir4.E, Dir4.N })
        {
            var s = Round();
            s.Go(End(Dir4.W), End(to), 0, kind);
            var seen = 0;
            s.RunUntil(() =>
            {
                foreach (var c in s.Traffic.Cars)
                {
                    float dx = c.X - Cx, dy = c.Y - Cy;
                    if (Math.Abs(dx) > 12 || Math.Abs(dy) > 12) continue;
                    seen++;
                    float along = dx * c.C + dy * c.S, right = -dx * c.S + dy * c.C;
                    var nearest = MathF.Sqrt(MathF.Pow(Math.Max(0, Math.Abs(along) - c.HalfL), 2) + MathF.Pow(Math.Max(0, Math.Abs(right) - c.HalfW), 2));
                    Assert.True(nearest >= Roundabout.IslandRadius, $"{kind} to {to}: {nearest:0.0} m from the middle at {dx:0.0},{dy:0.0}");
                    // and no corner of it leaves the pavement: the circle within the cell, and the streets that lead there
                    foreach (var (l, w) in new[] { (c.HalfL, c.HalfW), (c.HalfL, -c.HalfW), (-c.HalfL, c.HalfW), (-c.HalfL, -c.HalfW) })
                    {
                        float ex = dx + l * c.C - w * c.S, ey = dy + l * c.S + w * c.C;
                        Assert.True(MathF.Sqrt(ex * ex + ey * ey) <= 12 || Math.Min(Math.Abs(ex), Math.Abs(ey)) <= RoadNetwork.LaneWidth + 0.5f, $"{kind} to {to}: a corner at {ex:0.0},{ey:0.0}");
                    }
                }
                return s.Results.Count == 1;
            }, 2_000);
            Assert.True(seen > 5);
        }
    }

    [Fact]
    public void WhoeverComesInWaitsForThoseInside()
    {
        // who comes from the north passes before the west; the other is just behind
        var s = Round();
        s.Go(At(X, Y - Reach + 1), End(Dir4.S), 0);
        s.Go(End(Dir4.W), End(Dir4.E), 1);
        s.RunUntil(() => s.Traffic.Cars.Any(c => c.Crossing), 1_000);
        var inside = s.Traffic.Cars.Single(c => c.Crossing);
        Assert.Equal(Person(0).Number, inside.Owner);
        var (waited, slowest) = (false, float.PositiveInfinity);
        s.RunUntil(() =>
        {
            if (inside.Crossing) slowest = Math.Min(slowest, inside.Forward);
            if (s.Traffic.Cars.FirstOrDefault(c => c.Owner != inside.Owner) is { } late && inside.Crossing && inside.X < Cx && inside.Y < Cy + 2)
            {
                waited = true;
                Assert.False(late.Granted);
            }
            return !inside.Crossing;
        }, 200);
        Assert.True(waited);
        Assert.True(slowest >= 4, $"{slowest:0.0} m/s");
        AllArrive(s, 2, 2_000);
    }

    [Fact]
    public void TwoSideBySide_LetABusThrough()
    {
        // each has a side street of its own, on either side
        var s = new Streets().Lay(X - Reach, Y, X + Reach, Y, 2).Lay(X, Y, X, Y + Reach, 2).Lay(X + 1, Y - Reach, X + 1, Y, 2);
        s.Roads.AddRoundabout(new(Centre, RoundaboutSize.Small));
        s.Roads.AddRoundabout(new(new(X + 1, Y), RoundaboutSize.Small));
        s.Changed();
        Assert.True(s.Roads.IsIntersection(At(X, Y)) && s.Roads.IsIntersection(At(X + 1, Y)));
        s.Go(End(Dir4.W), At(X + Reach - 2, Y), 0, VehicleKinds.Truck);
        s.Bus(End(Dir4.W), End(Dir4.E), 1000);
        s.Bus(End(Dir4.E), End(Dir4.W), 1001);
        // a bus stays where it has arrived: nobody else has to get past it there
        for (var i = 1; i < 21; i++) s.Go(i % 2 == 0 ? End(Dir4.W) : End(Dir4.E), i % 2 == 0 ? At(X + Reach - 2, Y) : At(X - Reach + 2, Y), i);
        AllArrive(s, 23, 4_000);
    }

    [Fact]
    public void OneMayTurnBack()
    {
        var s = Round();
        s.Go(End(Dir4.W), End(Dir4.E), 0);
        s.RunUntil(() => s.Traffic.Cars is [{ } c] && c.X > (X - 3) * Grid.CellMeters, 1_000);
        s.Traffic.Cars[0].Dest = At(X - Reach + 2, Y);
        s.Roads.Touch();
        s.Changed();
        s.RunUntil(() => s.Traffic.Cars is [{ Crossing: true }], 1_000);
        AllArrive(s, 1, 1_000);
    }

    /// <summary>Whoever goes round goes on round when a street changes somewhere else.</summary>
    [Fact]
    public void AStreetElsewhereChanges_WhoeverIsInsideGoesOnRound()
    {
        var s = Round();
        s.Go(End(Dir4.W), End(Dir4.N), 0);
        s.RunUntil(() => s.Traffic.Cars is [{ Crossing: true, X: > Cx }], 1_000);
        s.Lay(5, 5, 9, 5, 2);
        Assert.True(s.Traffic.Cars[0].Crossing);
        AllArrive(s, 1, 1_000);
    }

    /// <summary>As many as the ring takes, from everywhere to everywhere, and out of the map at the ends of the streets.</summary>
    private static Streets Fed(RoundaboutSize size, byte lanes, int every, int ticks, Action<Streets, int>? look = null, bool leap = false)
    {
        var s = Round(size, lanes: lanes);
        foreach (var e in Ends) s.Traffic.Exits[e] = true;
        if (leap) s.Traffic.BeginLeap(0);
        var sent = 0;
        for (var i = 0; i < ticks; i++)
        {
            if (i % every == 0)
                for (var side = 0; side < 4; side++, sent++) s.Go(Ends[side], Ends[(side + 1 + sent / 4 % 3) % 4], sent);
            s.Run(1);
            look?.Invoke(s, i);
        }
        AllArrive(s, sent, 60_000);
        return s;
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public void TheRingDoesNotStopForThoseWhoComeIn(byte lanes)
    {
        float inside = 0, outside = 0;
        Fed(RoundaboutSize.Large, lanes, 8, 1_500, (s, _) =>
        {
            foreach (var c in s.Traffic.Cars)
            {
                var link = SolidTraffic.LinkOf(c);
                if (s.Roads.IsRing(RoadNetwork.LinkFrom(link))) inside = Math.Max(inside, c.Stuck);
                else if (s.Roads.IsRingJoint(s.Roads.LinkTo(link))) outside = Math.Max(outside, c.Stuck);
            }
        });
        // no longer than it takes somebody who was let in before it came to get going
        Assert.True(inside <= 4, $"{inside:0.0} s in the ring, {outside:0.0} s before it");
        Assert.True(outside > 1, $"{outside:0.0} s before the ring");
    }

    [Theory]
    [InlineData(RoundaboutSize.Small, 2, false)]
    [InlineData(RoundaboutSize.Large, 2, false)]
    [InlineData(RoundaboutSize.Large, 6, false)]
    [InlineData(RoundaboutSize.Large, 4, true)]
    public void FedFromAllSides_ItKeepsMoving(RoundaboutSize size, byte lanes, bool leap)
    {
        var before = 0;
        Fed(size, lanes, 10, 3_000, (s, i) =>
        {
            // the first of them are still on their way for a minute
            if (i % 300 != 299 || i < 600) return;
            Assert.True(s.Results.Count > before, $"nobody arrived in the minute before {s.Now:0} s");
            before = s.Results.Count;
        }, leap);
    }

    [Theory]
    [InlineData(RoundaboutSize.Small)]
    [InlineData(RoundaboutSize.Large)]
    public void ABlockedExitClearsAgain(RoundaboutSize size)
    {
        var s = Round(size);
        var stop = At(X + 3, Y);
        s.Bus(End(Dir4.W), stop, 1000);
        s.RunUntil(() => s.Results.Count == 1, 1_000);
        for (var i = 0; i < 60; i++) s.Go(Ends[1 + i % 3], i % 2 == 0 ? End(Dir4.E) : Ends[1 + (i + 1) % 3], i);
        s.Run(300);
        // the bus is gone
        s.Traffic.Recall(new HashSet<TripOwner> { new(TripPurpose.Bus, 1000) });
        AllArrive(s, 61);
    }

    [Theory]
    [InlineData(RoundaboutSize.Small)]
    [InlineData(RoundaboutSize.Large)]
    public void BuiltAndTakenAwayUnderTraffic(RoundaboutSize size)
    {
        for (var when = 0; when < 8; when++)
        {
            var s = new Streets().Lay(X - Reach, Y, X + Reach, Y, 2).Lay(X, Y - Reach, X, Y + Reach, 2);
            foreach (var e in Ends) s.Traffic.Exits[e] = true;
            for (var i = 0; i < 48; i++) s.Go(Ends[i % 4], Ends[(i + 1 + i / 4 % 3) % 4], i);
            var gone = new HashSet<int>();
            s.Run(200 + when * 7);
            Change(() => s.Roads.AddRoundabout(new(Centre, size)));
            s.Run(150 + when * 3);
            Change(() => s.Roads.RemoveRoundabout(At(X, Y)));
            s.RunUntil(() => s.Results.Count == 48, 10_000);
            Assert.All(s.Results, r => Assert.Equal(gone.Contains(r.Owner.Number) ? TripOutcome.RoadGone : TripOutcome.Arrived, r.Outcome));
            if (size == RoundaboutSize.Small) Assert.Empty(gone);

            // only what is on a stretch of road that is gone goes with it
            void Change(Action act)
            {
                var on = s.Traffic.Cars.Select(c => (c.Owner, Link: SolidTraffic.LinkOf(c))).ToArray();
                act();
                gone.UnionWith(on.Where(c => !s.Roads.LinkExists(c.Link)).Select(c => c.Owner));
                s.Changed();
            }
        }
    }

    [Theory]
    [InlineData(RoundaboutSize.Small, 2, 20)]
    [InlineData(RoundaboutSize.Small, 2, 8)]
    [InlineData(RoundaboutSize.Large, 2, 8)]
    [InlineData(RoundaboutSize.Large, 4, 8)]
    [InlineData(RoundaboutSize.Large, 4, 4)]
    [InlineData(RoundaboutSize.Large, 6, 4)]
    [InlineData(RoundaboutSize.Large, 2, 6)]
    [InlineData(RoundaboutSize.Large, 4, 6)]
    [InlineData(RoundaboutSize.Small, 2, 6)]
    public void ALeapReckonsAboutAsLongAsDriving(RoundaboutSize size, byte lanes, int every)
    {
        double Mean(bool leap)
        {
            var s = Round(size, lanes: lanes);
            foreach (var e in Ends) s.Traffic.Exits[e] = true;
            if (leap) s.Traffic.BeginLeap(0);
            var rng = new Random(7);
            for (var i = 0; i < 200; i++)
            {
                var from = rng.Next(4);
                s.Go(Ends[from], Ends[(from + 1 + rng.Next(3)) % 4], i);
                s.Run(every);
            }
            AllArrive(s, 200);
            return s.Results.Average(r => r.Seconds);
        }

        double real = Mean(false), estimated = Mean(true);
        Assert.True(estimated / real is > 0.7 and < 1.3, $"estimated {estimated:0.0} s, driven {real:0.0} s");
    }

    /// <summary>What it costs to wait for a gap is reckoned with where one comes in, and nowhere on the ring.</summary>
    [Fact]
    public void ComingInCostsAWait()
    {
        var small = Round().Traffic.Paths;
        var large = Round(RoundaboutSize.Large).Traffic.Paths;
        static int L(int x, int y, Dir4 d) => RoadNetwork.LinkId(At(x, y), (int)d);
        const float link = RoadNetwork.LinkLength / 11;
        Assert.Equal(link + Pathfinder.RoundaboutWaitSeconds, small.LinkCost(L(X - 1, Y, Dir4.E)), 0.01f);
        Assert.Equal(link, small.LinkCost(L(X, Y, Dir4.E)), 0.01f);
        Assert.Equal(link + Pathfinder.RoundaboutWaitSeconds, large.LinkCost(L(X - 2, Y, Dir4.E)), 0.01f);
        Assert.Equal(link, large.LinkCost(L(X - 1, Y - 1, Dir4.S)), 0.01f);
        Assert.Equal(link, large.LinkCost(L(X + 1, Y, Dir4.E)), 0.01f);
    }
}
