using static OpenCity.Sim.Tests.Streets;

namespace OpenCity.Sim.Tests;

/// <summary>A road on the ground and an elevated one that passes over it, with ramps from the one to the other.</summary>
public class ElevatedInterchangeTests
{
    private const int Far = 26;
    private static readonly Int2 Centre = new(40, 40);

    /// <summary>Every way the two shapes can lie: a trumpet to either side, each road along the longer side, both ways round.</summary>
    public static TheoryData<InterchangeKind, Aloft, bool, bool> Shapes()
    {
        var all = new TheoryData<InterchangeKind, Aloft, bool, bool>();
        foreach (var aloft in new[] { Aloft.Long, Aloft.Short })
        foreach (var across in new[] { false, true })
        {
            all.Add(InterchangeKind.Trumpet, aloft, across, false);
            all.Add(InterchangeKind.Trumpet, aloft, across, true);
            all.Add(InterchangeKind.Cloverleaf, aloft, across, false);
        }
        return all;
    }

    private static (Streets Streets, Interchange It, int[] Ends) Crossing(InterchangeKind kind, Aloft aloft, bool across, bool turned, byte lanes = 4)
    {
        var s = new Streets();
        var it = new Interchange(Centre, kind, turned, Across: across, Aloft: aloft);
        var highway = aloft == Aloft.Short;
        for (var k = -Far; k <= Far; k++)
        {
            s.Roads.Set(it.AboveNode(it.OnAbove(k)), highway ? (byte)6 : lanes);
            if (highway) s.Roads.Highway[it.AboveNode(it.OnAbove(k))] = true;
        }
        var (west, east) = kind == InterchangeKind.Trumpet ? turned ? (-Far, it.Street.East) : (it.Street.West, Far) : (-Far, Far);
        for (var k = west; k <= east; k++) s.Roads.Set(it.BelowNode(it.OnBelow(k)), lanes);
        s.Roads.AddInterchange(it);
        List<int> ends = [it.AboveNode(it.OnAbove(-Far)), it.AboveNode(it.OnAbove(Far))];
        if (west == -Far) ends.Add(it.BelowNode(it.OnBelow(-Far)));
        if (east == Far) ends.Add(it.BelowNode(it.OnBelow(Far)));
        return (s.Changed(), it, [.. ends]);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void EveryWayThroughIsOpen_WithoutLightsOnTheWay(InterchangeKind kind, Aloft aloft, bool across, bool turned)
    {
        foreach (var lanes in new byte[] { 2, 4, 6 })
        foreach (var leap in new[] { false, true })
        {
            var (s, _, ends) = Crossing(kind, aloft, across, turned, lanes);
            Assert.DoesNotContain(Enumerable.Range(0, RoadNetwork.NodeCount), s.Roads.HasLights);
            if (leap) s.Traffic.BeginLeap(s.Now);
            var id = 0;
            foreach (var from in ends)
            foreach (var to in ends)
                if (from != to) s.Go(from, to, id++);
            s.RunUntil(() => s.Results.Count == id);
            Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
        }
    }

    /// <summary>The ramps are level with the roads they meet, and nowhere on the way is there a step.</summary>
    [Theory]
    [MemberData(nameof(Shapes))]
    public void TheRampsClimbWithoutAStep(InterchangeKind kind, Aloft aloft, bool across, bool turned)
    {
        var (s, it, _) = Crossing(kind, aloft, across, turned);
        var r = s.Roads;
        foreach (var path in it.Paths())
        {
            int first = it.JointNode(path[0]), last = it.JointNode(path[^1]);
            Assert.NotEqual(RoadNetwork.IsDeck(first), RoadNetwork.IsDeck(last));
            int[] nodes = [first, .. path[1..^1].Select(it.RampNode), last];
            float Level(int node) => RoadNetwork.IsDeck(node) ? Interchange.DeckHeight : 0;
            var before = Level(first);
            for (var k = 1; k < nodes.Length; k++)
            {
                var link = RoadNetwork.LinkId(nodes[k - 1], (int)Interchange.Toward(path[k - 1], path[k]));
                Assert.Equal(nodes[k], r.LinkTo(link));
                Assert.True(r.LinkExists(link));
                Assert.True(r.Rises(link));
                foreach (var lateral in new[] { -RoadNetwork.LaneWidth, 0, RoadNetwork.LaneWidth })
                {
                    float? there = null;
                    for (var pos = 0f; pos <= RoadNetwork.LinkLength; pos += 0.5f)
                    {
                        r.Place(link, pos, lateral, out var x, out var z, out _);
                        var y = r.Height(link, x, z);
                        if (there is { } was) Assert.InRange(MathF.Abs(y - was), 0, 0.12f);
                        there = y;
                    }
                }
                var end = r.Height(link, (path[k].X + 0.5f) * Grid.CellMeters, (path[k].Y + 0.5f) * Grid.CellMeters);
                Assert.True(RoadNetwork.IsDeck(last) ? end >= before - 0.01f : end <= before + 0.01f);
                before = end;
            }
            Assert.Equal(Level(last), before, 0.01f);
        }
    }

    [Fact]
    public void WhatPassesBelow_AndOnTheRamps_DoesNotHoldUpTheOthers()
    {
        List<float> Along(bool busy)
        {
            var (s, _, ends) = Crossing(InterchangeKind.Cloverleaf, Aloft.Short, false, false);
            var id = 100;
            for (var i = 0; i < 1500; i++)
            {
                if (i % 300 == 0) s.Go(ends[0], ends[1], i / 300);
                if (busy && i % 15 == 0)
                {
                    s.Go(ends[2], ends[3], id++);
                    s.Go(ends[3], ends[2], id++);
                }
                s.Run(1);
            }
            s.RunUntil(() => s.Results.Count(r => r.Owner.Id < 100) == 5);
            return s.Results.Where(r => r.Owner.Id < 100).Select(r => r.Seconds).ToList();
        }
        var (alone, busy) = (Along(false), Along(true));
        for (var i = 0; i < alone.Count; i++) Assert.Equal(alone[i], busy[i], 0.5f);
    }

    [Theory]
    [InlineData(InterchangeKind.Trumpet, Aloft.Short)]
    [InlineData(InterchangeKind.Trumpet, Aloft.Long)]
    [InlineData(InterchangeKind.Cloverleaf, Aloft.Short)]
    [InlineData(InterchangeKind.Cloverleaf, Aloft.Long)]
    public void InDenseTraffic_AllGetThrough(InterchangeKind kind, Aloft aloft)
    {
        var (s, _, ends) = Crossing(kind, aloft, false, false);
        var id = 0;
        for (var i = 0; i < 2000; i++)
        {
            if (i % 6 == 0) s.Go(ends[id % ends.Length], ends[(id + 1 + id / ends.Length % (ends.Length - 1)) % ends.Length], id++, id % 7 == 0 ? VehicleKinds.Truck : VehicleKinds.Car);
            s.Run(1);
        }
        s.RunUntil(() => s.Results.Count == id);
        Assert.All(s.Results, r => Assert.Equal(TripOutcome.Arrived, r.Outcome));
    }

    [Fact]
    public void TakenAway_TheTwoPassEachOtherAgain()
    {
        var (s, it, _) = Crossing(InterchangeKind.Cloverleaf, Aloft.Short, false, false);
        s.Roads.RemoveInterchange(Grid.Index(Centre));
        s.Changed();
        Assert.All(it.Ramps(), r => Assert.Equal(0, s.Roads.Lanes[it.RampNode(r.Cell)]));
        Assert.All(Enumerable.Range(0, RoadNetwork.NodeCount), n => Assert.Null(s.Roads.SlopeAt(n)));
        for (var k = -Far + 1; k < Far; k++)
        {
            Assert.Equal(2, s.Roads.NeighborCount(it.AboveNode(it.OnAbove(k))));
            Assert.Equal(2, s.Roads.NeighborCount(it.BelowNode(it.OnBelow(k))));
        }
        Assert.NotEqual(s.Components.Of(it.AboveNode(Centre)), s.Components.Of(it.BelowNode(Centre)));
    }
}
