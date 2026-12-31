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
    [InlineData(1)]
    [InlineData(2)]
    public void Beside_IsTheSameAsCovers_ForASmallLot(int size)
    {
        for (var i = 0; i < Grid.CellCount; i++) Assert.Equal(Reach.Covers(new(40, 40), size, Grid.FromIndex(i), 3), Reach.Beside(new(40, 40), size, Grid.FromIndex(i), 3));
    }

    [Theory]
    [InlineData(37, 40, true)]
    [InlineData(37, 49, true)]
    [InlineData(52, 45, true)]
    [InlineData(36, 45, false)]
    [InlineData(37, 37, false)]
    public void Beside_ReachesAsFarFromEveryPartOfALargeLot(int x, int y, bool near) => Assert.Equal(near, Reach.Beside(new(40, 40), 10, new(x, y), 3));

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
