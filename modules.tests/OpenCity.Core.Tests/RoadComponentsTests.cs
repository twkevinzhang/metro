namespace OpenCity.Sim.Tests;

public class RoadComponentsTests
{
    [Fact]
    public void RoadsThatDoNotMeet_AreApart_UntilTheyAreJoined()
    {
        var roads = new RoadNetwork();
        for (var x = 10; x <= 12; x++) roads.Set(Grid.Index(x, 10), 2);
        for (var x = 14; x <= 16; x++) roads.Set(Grid.Index(x, 10), 2);
        var parts = new RoadComponents(roads);
        parts.Recompute();
        int west = Grid.Index(10, 10), gap = Grid.Index(13, 10), east = Grid.Index(16, 10);
        Assert.Equal(parts.Of(west), parts.Of(Grid.Index(12, 10)));
        Assert.NotEqual(parts.Of(west), parts.Of(east));
        Assert.Equal(-1, parts.Of(gap));
        Assert.Equal(-1, parts.Of(-1));

        roads.Set(gap, 2);
        parts.Recompute();
        Assert.Equal(parts.Of(west), parts.Of(east));
    }
}
