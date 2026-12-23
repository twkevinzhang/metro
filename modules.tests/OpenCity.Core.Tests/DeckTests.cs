namespace OpenCity.Sim.Tests;

/// <summary>A street along row 40 with an elevated road right above part of it, and the ramps between the two.</summary>
public class DeckTests
{
    private const int Y = 40, West = 20, East = 60, From = 30, To = 50;

    private static int At(int x, int y = Y) => Grid.Index(x, y);
    private static int Up(int x, int y = Y) => RoadNetwork.Deck(At(x, y));
    private static int L(int node, Dir4 d) => RoadNetwork.LinkId(node, (int)d);

    private static RoadNetwork Stacked(byte deck = 4, byte street = 4)
    {
        var roads = new RoadNetwork();
        for (var x = West; x <= East; x++) roads.Set(At(x), street);
        for (var x = From; x <= To; x++) roads.Set(Up(x), deck);
        return roads;
    }

    private static readonly Ramp UpEast = new(new(33, Y), Dir4.E, Down: false, Side: true), DownEast = new(new(43, Y), Dir4.E, Down: true, Side: true);

    /// <summary>On to the deck and off it again, both ways, where it lies over the street.</summary>
    private static RoadNetwork Boulevard(byte deck = 4, byte street = 4)
    {
        var roads = Stacked(deck, street);
        roads.AddRamp(UpEast);
        roads.AddRamp(DownEast);
        roads.AddRamp(new Ramp(new(46, Y), Dir4.W, Down: false, Side: true));
        roads.AddRamp(new Ramp(new(36, Y), Dir4.W, Down: true, Side: true));
        return roads;
    }

    /// <summary>The links of a ramp, or of a road beside it: from its first cell to its last.</summary>
    private static int[] Along(RoadNetwork roads, Ramp r, bool? deck = null)
    {
        int d = (int)r.Way, right = (d + 1) & 3, from = Grid.Index(r.Start);
        if (deck is { } up) return [.. Enumerable.Range(0, 3).Select(k => RoadNetwork.LinkId((up ? RoadNetwork.Deck(from) : from) + k * (d == 0 ? 1 : -1), d))];
        var first = RoadNetwork.LinkId(r.From, right);
        return [first, roads.Onward(first), roads.Onward(roads.Onward(first))];
    }

    /// <summary>Metres right of the middle of the road at which the lanes of a link begin, and end.</summary>
    private static (float[] From, float[] To) Lanes(RoadNetwork roads, int link)
    {
        var n = Enumerable.Range(0, roads.LanesForward(link)).ToArray();
        return ([.. n.Select(l => roads.Lateral(link, l, 0))], [.. n.Select(l => roads.Lateral(link, l, RoadNetwork.LinkLength))]);
    }

    private static List<int> Way(RoadNetwork roads, int from, int to)
    {
        var paths = new Pathfinder(roads, roads.SpeedLimit);
        List<int> nodes = [from];
        var link = paths.NextLink(from, to);
        while (link >= 0 && nodes.Count < 300)
        {
            nodes.Add(roads.LinkTo(link));
            if (nodes[^1] == to) return nodes;
            link = paths.NextAfter(link, to);
        }
        return [];
    }

    [Fact]
    public void ADeckAndTheStreetBelow_HaveNothingToDoWithEachOther()
    {
        var roads = Stacked();
        for (var y = Y - 5; y <= Y + 5; y++) roads.Set(At(40, y), 2);
        Assert.True(roads.IsIntersection(At(40)));
        Assert.False(roads.IsIntersection(Up(40)));
        Assert.Equal(Up(41), roads.LinkTo(L(Up(40), Dir4.E)));
        Assert.Empty(Way(roads, At(West), Up(40)));
        var parts = new RoadComponents(roads);
        parts.Recompute();
        Assert.NotEqual(parts.Of(At(40)), parts.Of(Up(40)));
    }

    [Fact]
    public void DecksThatCross_MeetAtLights()
    {
        var roads = Stacked();
        for (var y = Y - 5; y <= Y + 5; y++) roads.Set(Up(40, y), 2);
        Assert.True(roads.HasLights(Up(40)));
        Assert.False(roads.HasLights(At(40)));
    }

    [Fact]
    public void ALongDrive_TakesTheDeck_AndNeverTurnsBack()
    {
        var roads = Boulevard();
        foreach (var (a, b) in new[] { (West, East), (East, West) })
        {
            var way = Way(roads, At(a), At(b));
            Assert.Contains(Up(40), way);
            Assert.DoesNotContain(At(40), way);
            Assert.Equal(way.Count, way.Distinct().Count());
        }
    }

    [Fact]
    public void ARampAtTheEndOfADeck_GoesBothWays_WithAllItsLanes()
    {
        var roads = new RoadNetwork();
        for (var x = 10; x <= 20; x++) roads.Set(Up(x), 4);
        for (var x = 25; x <= 35; x++) roads.Set(At(x), 4);
        roads.AddRamp(new Ramp(new(20, Y), Dir4.E, Down: true, Side: false, Lanes: 4));
        Assert.Equal(26, Way(roads, Up(10), At(35)).Count);
        Assert.Equal(26, Way(roads, At(35), Up(10)).Count);
        Assert.Equal(2, roads.LanesForward(L(Up(22), Dir4.E)));
        Assert.Equal(2, roads.LanesForward(L(Up(22), Dir4.W)));
        Assert.DoesNotContain(Enumerable.Range(0, RoadNetwork.NodeCount), roads.IsIntersection);
    }

    [Fact]
    public void TheDeckIsFasterThanAnyStreet()
    {
        var roads = Stacked(2);
        for (var x = West; x <= East; x++) roads.Set(At(x), 6);
        var deck = roads.SpeedLimit(L(Up(40), Dir4.E));
        Assert.True(deck > roads.SpeedLimit(L(At(40), Dir4.E)));
        Assert.InRange(deck * 3.6f, 69, 71);
        Assert.Equal(RoadNetwork.RampSpeed, Boulevard() is var b ? b.SpeedLimit(Along(b, UpEast)[1]) : 0);
    }

    [Fact]
    public void ARampTakesNoRoomBesideTheRoad()
    {
        var roads = Boulevard();
        foreach (var r in roads.Ramps)
        {
            var links = Along(roads, r);
            Assert.All(links, l => Assert.True(roads.LinkExists(l)));
            Assert.Equal(r.To, roads.LinkTo(links[2]));
            Assert.All(links, l => Assert.Equal((int)r.Way, roads.Way(l)));
            foreach (var l in links)
                for (var pos = 0; pos <= 24; pos += 4)
                {
                    roads.Place(l, pos, roads.Lateral(l, 0, pos), out _, out var z, out var heading);
                    Assert.Equal((int)r.Way * MathF.PI / 2, heading, 3);
                    // with half a lane beyond it still in its own row
                    Assert.InRange(Math.Abs(z - (Y + 0.5f) * Grid.CellMeters) + RoadNetwork.LaneWidth / 2, 0, Grid.CellMeters / 2);
                }
        }
    }

    /// <summary>Up from the innermost lane of the street to the outermost of the deck; the street's other lane goes round it.</summary>
    [Fact]
    public void FourLanesBelow_TheInnerGoesUp_AndTheOuterPassesIt()
    {
        var roads = Boulevard();
        var up = Along(roads, UpEast).Select(l => Lanes(roads, l)).ToArray();
        Assert.Equal(new[] { 1.75f }, up[0].From);
        Assert.Equal(new[] { 5.25f }, up[0].To);
        Assert.Equal(new[] { 5.25f }, up[1].To);
        Assert.Equal(new[] { 5.25f }, up[2].To);
        var street = Along(roads, UpEast, false).Select(l => Lanes(roads, l)).ToArray();
        Assert.Equal(new[] { 5.25f }, street[0].From);
        Assert.Equal(new[] { 8.75f }, street[0].To);
        Assert.Equal(new[] { 8.75f }, street[1].To);
        Assert.Equal(new[] { 5.25f }, street[2].To);
        var deck = Along(roads, UpEast, true).Select(l => Lanes(roads, l)).ToArray();
        Assert.All(deck, d => Assert.Equal(new[] { 1.75f }, d.To));

        // and down from the outermost to the innermost
        var down = Along(roads, DownEast).Select(l => Lanes(roads, l)).ToArray();
        Assert.Equal(new[] { 5.25f }, down[0].From);
        Assert.Equal(new[] { 5.25f }, down[1].To);
        Assert.Equal(new[] { 1.75f }, down[2].To);
        street = Along(roads, DownEast, false).Select(l => Lanes(roads, l)).ToArray();
        Assert.Equal(new[] { 8.75f }, street[1].To);
        Assert.Equal(new[] { 5.25f }, street[2].To);
        // past it there are two again
        Assert.Equal(2, roads.LanesForward(L(At(47), Dir4.E)));
    }

    [Fact]
    public void TwoLanesBelow_TheOnlyOneGoesStraightOn_UnderTheDeck()
    {
        var roads = Boulevard(street: 2);
        Assert.All(Along(roads, UpEast, false).Concat(Along(roads, DownEast, false)), l =>
        {
            Assert.Equal(new[] { 1.75f }, Lanes(roads, l).From);
            Assert.Equal(new[] { 1.75f }, Lanes(roads, l).To);
        });
        var up = Along(roads, UpEast).Select(l => Lanes(roads, l)).ToArray();
        Assert.Equal((1.75f, 5.25f), (up[0].From[0], up[0].To[0]));
        // down again beside the lane it then has to join
        var down = Along(roads, DownEast).Select(l => Lanes(roads, l)).ToArray();
        Assert.Equal((5.25f, 5.25f), (down[2].From[0], down[2].To[0]));
    }

    [Fact]
    public void SixLanesBelow_TheMiddleOneGoesUp_AndNoneMoves()
    {
        var roads = Boulevard(street: 6);
        foreach (var l in Along(roads, UpEast, false).Concat(Along(roads, DownEast, false)))
        {
            Assert.Equal(new[] { 1.75f, 8.75f }, Lanes(roads, l).From);
            Assert.Equal(new[] { 1.75f, 8.75f }, Lanes(roads, l).To);
        }
        Assert.All(Along(roads, UpEast), l => Assert.Equal(new[] { 5.25f }, Lanes(roads, l).From));
    }

    /// <summary>Its outermost lane is the ramp and the two others go on; below, the outer lane is the one it leads to, and none has to move.</summary>
    [Theory]
    [InlineData(2), InlineData(4), InlineData(6)]
    public void SixLanesAbove_TheOuterGoesDown_AndTheOthersGoOn(byte street)
    {
        var roads = Boulevard(6, street);
        foreach (var r in new[] { UpEast, DownEast })
        {
            Assert.All(Along(roads, r, true), l => Assert.Equal(new[] { 1.75f, 5.25f }, Lanes(roads, l).To));
            var stays = street == 6 ? new[] { 1.75f, 5.25f } : [1.75f];
            Assert.All(Along(roads, r, false), l =>
            {
                Assert.Equal(stays, Lanes(roads, l).From);
                Assert.Equal(stays, Lanes(roads, l).To);
            });
            Assert.Equal(new[] { 8.75f }, Lanes(roads, Along(roads, r)[1]).To);
        }
        Assert.Equal(new[] { 8.75f }, Lanes(roads, Along(roads, DownEast)[0]).From);
        Assert.Equal(new[] { 8.75f }, Lanes(roads, Along(roads, UpEast)[2]).To);
        // beside the only lane there is it comes down next to that
        Assert.Equal(new[] { street == 6 ? 8.75f : 5.25f }, Lanes(roads, Along(roads, DownEast)[2]).To);
        Assert.Equal(new[] { street / 2 * 3.5f - 1.75f }, Lanes(roads, Along(roads, UpEast)[0]).From);
    }

    /// <summary>Where the deck begins there is none beside the ramp: it leads straight up the middle, and what stays below passes on the right.</summary>
    [Theory]
    [InlineData(2, 5.25f), InlineData(4, 5.25f)]
    public void WhereTheDeckBegins_ItGoesUpTheMiddle(byte street, float beside)
    {
        var roads = Stacked(street: street);
        var up = new Ramp(new(From - 3, Y), Dir4.E, Down: false, Side: true);
        roads.AddRamp(up);
        roads.AddRamp(new Ramp(new(From, Y), Dir4.W, Down: true, Side: true));
        Assert.All(Along(roads, up), l => Assert.Equal((1.75f, 1.75f), (Lanes(roads, l).From[0], Lanes(roads, l).To[0])));
        Assert.Equal(new[] { beside }, Lanes(roads, Along(roads, up, false)[1]).To);
        // the deck is carried on over it: now it has to go beside
        for (var x = From - 6; x < From; x++) roads.Set(Up(x), 4);
        Assert.Equal(5.25f, Lanes(roads, Along(roads, up)[1]).To[0]);
    }

    /// <summary>Whatever goes by at once keeps a lane's width from the others, on whichever level.</summary>
    [Fact]
    public void NoLaneRunsIntoAnother()
    {
        foreach (byte street in new byte[] { 2, 4, 6 })
        foreach (byte deck in new byte[] { 2, 4, 6 })
        foreach (var r in new[] { UpEast, DownEast })
        {
            var roads = Boulevard(deck, street);
            int[] ramp = Along(roads, r), below = Along(roads, r, false), above = Along(roads, r, true);
            for (var k = 0; k < 3; k++)
                foreach (var other in new[] { below[k], above[k] })
                {
                    if ((roads.Planes(ramp[k]) & roads.Planes(other)) == 0) continue;
                    // at its ends it comes out of the road, or into it
                    for (var pos = k == 0 ? 24 : 0; pos <= (k == 2 ? 0 : 24); pos += 6)
                    for (var lane = 0; lane < roads.LanesForward(other); lane++)
                        Assert.True(Math.Abs(roads.Lateral(ramp[k], 0, pos) - roads.Lateral(other, lane, pos)) >= 3.49f, $"{street} below, {deck} above, {r}, link {k} at {pos}");
                }
        }
    }

    [Fact]
    public void TheyPartAndMeetWithoutLights_AndNobodyTurnsBack()
    {
        var roads = Boulevard();
        Assert.DoesNotContain(Enumerable.Range(0, RoadNetwork.NodeCount), roads.HasLights);
        foreach (var r in roads.Ramps)
            foreach (var x in new[] { r.Start.X, r.End.X })
            {
                Assert.True(roads.IsMerge(At(x)) && roads.IsIntersection(At(x)));
                Assert.True(roads.IsMerge(Up(x)) && roads.IsIntersection(Up(x)));
            }
        var last = Along(roads, UpEast)[2];
        Assert.True(roads.GoesOn(last, L(UpEast.To, Dir4.E)));
        Assert.False(roads.GoesOn(last, L(UpEast.To, Dir4.W)));
        // those who come the other way see nothing of it
        Assert.False(roads.GoesOn(L(At(37), Dir4.W), Along(roads, UpEast)[0]));
    }

    [Fact]
    public void WhatIsBuiltBesideIt_DoesNotOpenOntoIt()
    {
        var roads = Boulevard();
        for (var x = 33; x <= 36; x++) roads.Set(At(x, Y + 1), 2);
        for (var x = 33; x <= 36; x++) Assert.False(roads.LinkExists(L(At(x, Y + 1), Dir4.N)));
        Assert.Equal(2, roads.NeighborCount(At(34)));
    }

    [Fact]
    public void TheRoadIsAsHighAsWhatItRunsOn()
    {
        var roads = Boulevard();
        float Height(int link, float x) => roads.Height(link, (x + 0.5f) * Grid.CellMeters, (Y + 0.5f) * Grid.CellMeters);
        const float top = Interchange.DeckHeight;
        Assert.Equal(0, Height(L(At(45), Dir4.E), 45));
        Assert.Equal(top, Height(L(Up(45), Dir4.E), 45));
        var ramp = Along(roads, DownEast);
        var down = Enumerable.Range(0, 13).Select(k => Height(ramp[Math.Min(2, k / 4)], 43 + k / 4f)).ToArray();
        Assert.Equal(down.OrderDescending(), down);
        Assert.Equal(top, down[0], 3);
        Assert.Equal(0, down[12], 3);
        Assert.InRange(down[6], top * 0.4f, top * 0.6f);
        // no steeper than a car park, though it is level where it parts and joins
        for (var k = 1; k < down.Length; k++) Assert.InRange((down[k - 1] - down[k]) / (Grid.CellMeters / 4), 0, 0.17f);
        // beside the deck once it is too high to drive below it
        Assert.All(Enumerable.Range(0, 73), m =>
        {
            var link = Along(roads, UpEast)[Math.Min(2, m / 24)];
            var high = Height(link, 33 + m / 24f);
            if (high is > 3 and < 5.5f) Assert.True(roads.Lateral(link, 0, m - Math.Min(2, m / 24) * 24) > 5);
        });
    }

    [Fact]
    public void OnlyWhatIsOnTheSameLevelCanTouch()
    {
        var roads = Boulevard();
        int street = roads.Planes(L(At(40), Dir4.E)), deck = roads.Planes(L(Up(40), Dir4.E));
        Assert.Equal(0, street & deck);
        var ramp = Along(roads, DownEast).Select(roads.Planes).ToArray();
        Assert.Equal(deck, ramp[0]);
        Assert.NotEqual(0, ramp[1] & deck);
        Assert.NotEqual(0, ramp[1] & street);
        Assert.Equal(street, ramp[2]);
    }

    [Fact]
    public void ARampTakenAway_LeavesNoTrace()
    {
        var roads = Boulevard();
        var bare = Stacked();
        foreach (var r in roads.Ramps.ToArray()) roads.RemoveRamp(r);
        Assert.Empty(roads.Ramps);
        for (var link = 0; link < RoadNetwork.LinkCount; link++)
        {
            Assert.Equal(bare.LinkTo(link), roads.LinkTo(link));
            Assert.Equal(bare.LinkExists(link), roads.LinkExists(link));
            if (bare.LinkExists(link)) Assert.Equal(bare.LanesForward(link), roads.LanesForward(link));
        }
        Assert.False(roads.IsMerge(Up(43)));
    }

    /// <summary>What is drawn along a way over a ramp lies on it, not on the roads it passes.</summary>
    [Fact]
    public void AWayOverARamp_RisesAndMovesOverWithIt()
    {
        var roads = Boulevard();
        var ramp = Along(roads, UpEast);
        int[] nodes = [RoadNetwork.LinkFrom(ramp[0]), .. ramp.Select(roads.LinkTo)];
        var up = nodes.Select(roads.HeightOf).ToArray();
        Assert.Equal(0, up[0]);
        Assert.InRange(up[1], 0.5f, up[2]);
        Assert.Equal(Interchange.DeckHeight, up[^1], 0.01f);
        Assert.Equal([0, 5.25f, 5.25f, 0], nodes.Select(roads.AsideBy));
    }
}
