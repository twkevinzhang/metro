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
        return s.Changed();
    }

    private static void AllArrive(Streets s, int sent, int most = 20_000)
    {
        s.RunUntil(() => s.Results.Count == sent, most);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryWayThroughIsOpen(bool signals)
    {
        var s = Round(signals: signals);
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
}
