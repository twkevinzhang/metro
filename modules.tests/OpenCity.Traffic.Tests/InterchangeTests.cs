using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>A highway down column 20 and a street along row 40 that crosses it at an interchange.</summary>
public class InterchangeTests
{
    private const int X = 20, Y = 40, End = 2 * Y, West = 5, East = 40;
    private static readonly int Centre = At(X, Y), North = At(X, 0), South = At(X, End), Left = At(West, Y), Right = At(East, Y);

    private static Streets Crossing(bool signals = false, InterchangeKind kind = InterchangeKind.Diamond, bool through = true, byte lanes = 4)
    {
        var s = new Streets();
        for (var y = 0; y <= End; y++)
        {
            s.Roads.Set(At(X, y), 6);
            s.Roads.Highway[At(X, y)] = true;
        }
        for (var x = West; x <= East; x++)
            if (x != X && (through || x >= X + Reach(kind))) s.Roads.Set(At(x, Y), lanes);
        s.Roads.AddInterchange(new(new(X, Y), kind));
        s.Traffic.FixedSignals = signals;
        return s.Changed();
    }

    /// <summary>Where the street ends west of the highway if it leads to the east only.</summary>
    private static int Reach(InterchangeKind kind) => new Interchange(new(X, Y), kind).Street.West;

    private static int[] Ends(bool through) => through ? [North, South, Left, Right] : [North, South, Right];

    /// <summary>Physics seconds from one end of the highway to the other for each of a few cars.</summary>
    private static List<float> DownTheHighway(bool crossed)
    {
        var s = Crossing();
        var id = 100;
        for (var i = 0; i < 1500; i++)
        {
            if (i % 300 == 0) s.Go(North, South, i / 300);
            if (crossed && i % 15 == 0)
            {
                s.Go(Left, Right, id++);
                s.Go(Right, Left, id++);
            }
            s.Run(1);
        }
        s.RunUntil(() => s.Results.Count(r => r.Owner.Id < 100) == 5);
        return s.Results.Where(r => r.Owner.Id < 100).Select(r => r.Seconds).ToList();
    }

    [Fact]
    public void WhatPassesBelow_DoesNotHoldUpTheHighway()
    {
        var alone = DownTheHighway(crossed: false);
        Assert.All(alone, t => Assert.InRange(t, 0, End * Grid.CellMeters / RoadNetwork.HighwaySpeed + 8));
        var crossed = DownTheHighway(crossed: true);
        for (var i = 0; i < alone.Count; i++) Assert.Equal(alone[i], crossed[i], 0.5f);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void EveryWayThroughIsOpen(bool signals, bool leap)
    {
        var s = Crossing(signals);
        if (leap) s.Traffic.BeginLeap(s.Now);
        int[] ends = [North, South, Left, Right];
        var id = 0;
        foreach (var from in ends)
        foreach (var to in ends)
            if (from != to) s.Go(from, to, id++);
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    [Fact]
    public void AJourneyBegunInALeap_GoesOnFromWhereverItIs()
    {
        var s = Crossing();
        int[] ends = [North, South, Left, Right];
        var id = 0;
        for (var round = 0; round < 8; round++)
        {
            foreach (var from in ends)
            foreach (var to in ends)
                if (from != to) s.Go(from, to, id++);
            s.Run(60);
            s.Traffic.BeginLeap(s.Now);
            s.Run(60);
            s.Traffic.EndLeap();
        }
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    /// <summary>As many as the ramp and the highway bring: each waits for a gap instead of driving into somebody's side.</summary>
    [Fact]
    public void WhereRampsJoin_TheyMergeWithoutTouching()
    {
        var s = Crossing();
        int id = 0, bumps = 0;
        for (var i = 0; i < 3000; i++)
        {
            if (i % 8 == 0) s.Go(South, North, id++, id % 3 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            if (i % 12 == 0) s.Go(Right, North, id++, id % 4 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            if (i % 12 == 6) s.Go(South, Right, id++);
            s.Run(1);
            bumps += s.Traffic.Overlaps(0.1f);
        }
        Assert.Equal(0, bumps);
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    /// <summary>Nearly all who leave the highway turn towards the town, so one lane for them would leave the other empty.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThoseLeavingTheHighway_TurnOffTheRampByBothLanes(bool left)
    {
        var s = Crossing(signals: true);
        const int cars = 50;
        int[] by = [0, 0];
        for (var i = 0; i < cars; i++) s.Go(left ? North : South, Right, i);
        s.RunUntil(() =>
        {
            foreach (var v in s.Views())
            {
                int x = (int)(v.X / Grid.CellMeters), y = (int)(v.Z / Grid.CellMeters);
                // the last cell before the lights
                if (x != (left ? X - 2 : X + 2) || y != (left ? Y - 1 : Y + 1)) continue;
                var right = (v.X - (x + 0.5f) * Grid.CellMeters) * (left ? -1 : 1) > 0;
                by[right ? 1 : 0]++;
            }
            return s.Results.Count == cars;
        });
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        Assert.True(by.Min() * 2 > by.Max(), $"{by[0]} on the left, {by[1]} on the right, {s.Now:0} s");
    }

    [Fact]
    public void TheHighwayAlwaysHasGreen()
    {
        var s = Crossing(signals: true);
        for (var i = 0; i < 900; i++)
        {
            s.Run(1);
            foreach (var y in new[] { Y - Interchange.Half, Y + Interchange.Half })
                Assert.True(s.Traffic.IsGreen(At(X, y), (int)Dir4.N) && s.Traffic.IsGreen(At(X, y), (int)Dir4.S));
        }
    }

    [Fact]
    public void VehiclesClimbTheDeck_AndStayOnTheGroundBelow()
    {
        var s = Crossing();
        s.Go(North, South, 1);
        s.Go(Left, Right, 2);
        float highest = 0, steepest = 0;
        s.RunUntil(() =>
        {
            foreach (var v in s.Views())
                if (v.Dir == (byte)Dir4.S)
                {
                    highest = Math.Max(highest, v.Y);
                    if (v.Z < Y * Grid.CellMeters) steepest = Math.Max(steepest, v.Pitch);
                }
                else Assert.Equal(0, v.Y);
            return s.Results.Count == 2;
        });
        Assert.Equal(Interchange.DeckHeight, highest, 0.01f);
        Assert.InRange(steepest, 0.03f, 0.1f);
    }

    [Fact]
    public void TakenAwayInFullTraffic_OnlyThoseOnTheRampsAreLost()
    {
        var s = Crossing();
        int[] ends = [North, South, Left, Right];
        var id = 0;
        for (var i = 0; i < 1500; i++)
        {
            if (i % 20 == 0) s.Go(ends[id % 4], ends[(id + 1 + id / 4 % 3) % 4], id++);
            s.Run(1);
        }
        s.Results.Clear();
        var ramps = s.Roads.Interchanges[0].Ramps().Select(r => r.Cell).ToHashSet();
        var onRamps = s.Views().Count(v => ramps.Contains(new Int2((int)(v.X / Grid.CellMeters), (int)(v.Z / Grid.CellMeters))));
        var left = s.Traffic.Count + s.Traffic.PendingCount;
        Assert.True(onRamps > 0);
        s.Roads.RemoveInterchange(Centre);
        s.Changed();
        Assert.InRange(s.Results.Count(r => r.Outcome == TripOutcome.RoadGone), onRamps - 4, onRamps + 4);
        s.RunUntil(() => s.Results.Count == left);
        Assert.All(s.Results, r => Assert.True(r.Outcome is TripOutcome.Arrived or TripOutcome.RoadGone));
    }

    [Theory]
    [InlineData(InterchangeKind.Trumpet, false, false)]
    [InlineData(InterchangeKind.Trumpet, false, true)]
    [InlineData(InterchangeKind.Cloverleaf, true, false)]
    [InlineData(InterchangeKind.Cloverleaf, true, true)]
    [InlineData(InterchangeKind.Cloverleaf, false, false)]
    [InlineData(InterchangeKind.Cloverleaf, false, true)]
    public void EveryWayThroughTheOtherKindsIsOpen(InterchangeKind kind, bool through, bool leap)
    {
        foreach (var lanes in new byte[] { 2, 4, 6 })
        {
            var s = Crossing(signals: true, kind, through, lanes);
            if (leap) s.Traffic.BeginLeap(s.Now);
            var id = 0;
            foreach (var from in Ends(through))
            foreach (var to in Ends(through))
                if (from != to) s.Go(from, to, id++);
            s.RunUntil(() => s.Results.Count == id);
            Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        }
    }

    /// <summary>Every way at once, lorries among them: they get on and off, change lanes between the ramps, and nobody drives into anybody.</summary>
    [Theory]
    [InlineData(InterchangeKind.Trumpet, false, 2)]
    [InlineData(InterchangeKind.Trumpet, false, 4)]
    [InlineData(InterchangeKind.Trumpet, false, 6)]
    [InlineData(InterchangeKind.Cloverleaf, true, 2)]
    [InlineData(InterchangeKind.Cloverleaf, true, 4)]
    [InlineData(InterchangeKind.Cloverleaf, true, 6)]
    [InlineData(InterchangeKind.Cloverleaf, false, 4)]
    public void InDenseTraffic_AllGetThroughWithoutTouching(InterchangeKind kind, bool through, byte lanes)
    {
        var s = Crossing(signals: true, kind, through, lanes);
        var ends = Ends(through);
        int id = 0, bumps = 0;
        for (var i = 0; i < 3000; i++)
        {
            if (i % 6 == 0) s.Go(ends[id % ends.Length], ends[(id + 1 + id / ends.Length % (ends.Length - 1)) % ends.Length], id++, id % 7 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            s.Run(1);
            bumps += s.Traffic.Overlaps(0.1f);
        }
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        Assert.Equal(0, bumps);
    }

    /// <summary>The street ends in the loop, so there is nothing to keep a lane free for.</summary>
    [Fact]
    public void IntoTheLoopOfATrumpet_TheyTurnByBothLanes()
    {
        var s = Crossing(signals: true, InterchangeKind.Trumpet, through: false);
        const int cars = 50;
        int[] by = [0, 0];
        for (var i = 0; i < cars; i++) s.Go(Right, South, i);
        s.RunUntil(() =>
        {
            foreach (var v in s.Views())
            {
                int x = (int)(v.X / Grid.CellMeters), y = (int)(v.Z / Grid.CellMeters);
                // the last cell of the street, whose outer lane is the northern one
                if ((x, y) == (X - 2, Y)) by[v.Z < (y + 0.5f) * Grid.CellMeters - RoadNetwork.LaneWidth ? 1 : 0]++;
            }
            return s.Results.Count == cars;
        });
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        Assert.True(by.Min() * 2 > by.Max(), $"{by[0]} on the left, {by[1]} on the right, {s.Now:0} s");
    }

    /// <summary>Those who come off a ramp by its inner lane cross the outer lane of the street, where others drive straight on.</summary>
    [Fact]
    public void WhereARampJoinsABusyStreet_TheyMergeWithoutTouching()
    {
        var s = Crossing(signals: true, InterchangeKind.Cloverleaf);
        int id = 0, bumps = 0;
        for (var i = 0; i < 3000; i++)
        {
            if (i % 5 == 0) s.Go(Left, Right, id++, id % 5 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            if (i % 5 == 2) s.Go(South, Right, id++, id % 4 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            if (i % 9 == 4) s.Go(North, Right, id++);
            s.Run(1);
            bumps += s.Traffic.Overlaps(0.1f);
        }
        Assert.Equal(0, bumps);
        // more than the street can take, but it goes on taking them
        Assert.True(s.Results.Count > id / 5, $"{s.Results.Count} of {id}");
    }

    /// <summary>A cloverleaf at the end of a street: whoever missed the loop would come to where the street stops.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    public void WhereTheStreetStopsBeyondTheLoop_NobodyIsStranded(byte lanes)
    {
        var s = Crossing(signals: true, InterchangeKind.Cloverleaf, through: false, lanes);
        var id = 0;
        for (var i = 0; i < 1500; i++)
        {
            if (i % 3 == 0) s.Go(Right, South, id++, id % 5 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            s.Run(1);
        }
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        Assert.Equal(0, s.Traffic.Count);
    }

    /// <summary>Two streets of a town cross at an interchange, whichever of them is lifted: cars really drive every way through it, many at a time.</summary>
    [Theory]
    [InlineData(InterchangeKind.Diamond, false, false)]
    [InlineData(InterchangeKind.Diamond, true, false)]
    [InlineData(InterchangeKind.Cloverleaf, false, false)]
    [InlineData(InterchangeKind.Cloverleaf, true, false)]
    [InlineData(InterchangeKind.Cloverleaf, true, true)]
    [InlineData(InterchangeKind.Trumpet, true, false)]
    [InlineData(InterchangeKind.Roundabout, false, false)]
    [InlineData(InterchangeKind.Roundabout, true, false)]
    [InlineData(InterchangeKind.Roundabout, true, true)]
    public void BetweenTwoStreets_EveryWayIsDriven(InterchangeKind kind, bool across, bool leap)
    {
        var s = new Streets();
        var it = new Interchange(new(40, 40), kind, Across: across);
        for (var k = -25; k <= 25; k++)
        {
            s.Roads.Set(Grid.Index(it.OnAbove(k)), 4);
            if (Math.Abs(k) > (it.Hollow > 0 ? 3 : 0) && (kind != InterchangeKind.Trumpet || k > 0)) s.Roads.Set(Grid.Index(it.OnBelow(k)), 2);
        }
        // a street right beside the outer ramps, as in a town
        for (var k = -12; k <= 12; k++) s.Roads.Set(Grid.Index(it.At((it.High.X - it.Centre.X + it.High.Y - it.Centre.Y > 12 ? 6 : 4, k))), 2);
        s.Roads.AddInterchange(it);
        s.Changed();
        if (leap) s.Traffic.BeginLeap(s.Now);
        List<int> ends = [Grid.Index(it.OnAbove(-25)), Grid.Index(it.OnAbove(25)), Grid.Index(it.OnBelow(25))];
        if (kind != InterchangeKind.Trumpet) ends.Add(Grid.Index(it.OnBelow(-25)));
        var id = 0;
        for (var round = 0; round < 4; round++)
        {
            foreach (var from in ends)
            foreach (var to in ends)
                if (from != to) s.Go(from, to, id++);
            s.Run(100);
        }
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

}
