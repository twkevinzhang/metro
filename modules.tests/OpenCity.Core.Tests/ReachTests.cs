namespace OpenCity.Sim.Tests;

public class ReachTests
{
    [Fact]
    public void Covers_CountsFromTheEdgeOfTheLot()
    {
        Assert.True(Reach.Covers(new(10, 10), 2, new(14, 10), 3));
        Assert.False(Reach.Covers(new(10, 10), 2, new(15, 10), 3));
    }

    [Theory]
    [InlineData(10, 10, 2, 3)]
    [InlineData(40, 40, 1, 5)]
    [InlineData(40, 40, 3, 10)]
    [InlineData(0, 0, 2, 4)] // hangs over the edge of the map
    public void Mark_ReachesTheCellsThatCoversNames(int x, int y, int size, int radius)
    {
        var near = new bool[Grid.CellCount];
        Reach.Mark(new(x, y), size, radius, near);
        for (var i = 0; i < near.Length; i++) Assert.Equal(Reach.Covers(new(x, y), size, Grid.FromIndex(i), radius), near[i]);
        Assert.Contains(true, near);
    }
}
