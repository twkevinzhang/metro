namespace OpenCity.Sim.Tests;

public class StretchTests
{
    private static int At(int x, int y) => Grid.Index(x, y);

    private static RoadNetwork Lay(params (int X0, int Y0, int X1, int Y1)[] roads)
    {
        var net = new RoadNetwork();
        foreach (var (x0, y0, x1, y1) in roads)
            for (var x = x0; x <= x1; x++)
            for (var y = y0; y <= y1; y++) net.Set(At(x, y), 2);
        return net;
    }

    [Fact]
    public void ACrossing_IsFourStretches_WithoutItsMiddle()
    {
        var all = Stretches.Of(Lay((10, 20, 30, 20), (20, 10, 20, 30)));
        Assert.Equal(4, all.Count);
        Assert.All(all, s => Assert.Equal(10, s.Length));
        Assert.DoesNotContain(At(20, 20), all.SelectMany(s => s));
    }

    [Fact]
    public void ARoadWithoutJunctions_IsOneStretch_FromEndToEnd_RoundItsBends()
    {
        var s = Assert.Single(Stretches.Of(Lay((10, 20, 15, 20), (15, 20, 15, 24))));
        Assert.Equal([.. Enumerable.Range(10, 6).Select(x => At(x, 20)), .. Enumerable.Range(21, 4).Select(y => At(15, y))], s);
    }

    [Fact]
    public void ARing_IsOneStretch()
    {
        var s = Assert.Single(Stretches.Of(Lay((10, 10, 14, 10), (10, 14, 14, 14), (10, 10, 10, 14), (14, 10, 14, 14))));
        Assert.Equal((16, 16), (s.Length, s.Distinct().Count()));
    }

    [Fact]
    public void HighwaysAndDecks_AreNone()
    {
        var net = Lay((10, 20, 30, 20));
        for (var x = 10; x <= 30; x++) net.Set(RoadNetwork.Deck(At(x, 25)), 2);
        for (var x = 10; x <= 30; x++) net.Highway[At(x, 20)] = x < 20;
        Assert.Equal(Enumerable.Range(20, 11).Select(x => At(x, 20)), Assert.Single(Stretches.Of(net)));
    }

    [Fact]
    public void Reached_StopsAtWhatIsShut_InBothDirections()
    {
        var net = Lay((10, 20, 30, 20), (20, 20, 20, 25));
        bool[] none = new bool[RoadNetwork.NodeCount], shut = new bool[RoadNetwork.NodeCount];
        for (var x = 21; x <= 25; x++) shut[At(x, 20)] = true;
        foreach (var back in new[] { false, true })
        {
            var free = Stretches.Reached(net, [At(10, 20)], none, back);
            var held = Stretches.Reached(net, [At(10, 20)], shut, back);
            Assert.True(free[At(30, 20)] && free[At(20, 25)]);
            Assert.True(held[At(20, 25)] && held[At(10, 20)]);
            // whoever is on it may leave, but nobody comes through from beyond
            Assert.Equal((back, false), (held[At(23, 20)], held[At(30, 20)]));
        }
    }

    [Fact]
    public void Reached_GoesByOneWayStreets()
    {
        var net = Lay((10, 20, 14, 20));
        net.SetOneWay(At(12, 20), (sbyte)Dir4.E);
        var none = new bool[RoadNetwork.NodeCount];
        Assert.True(Stretches.Reached(net, [At(10, 20)], none, false)[At(14, 20)]);
        Assert.False(Stretches.Reached(net, [At(10, 20)], none, true)[At(14, 20)]);
    }
}
