namespace OpenCity.Sim.Tests;

/// <summary>Streets with priority at their lights: what drivers make of them when they pick their way.</summary>
public class ArterialTests
{
    private const int EastWest = 0, NorthSouth = 1;
    private static int At(int x, int y) => Grid.Index(x, y);
    private static int Link(int x, int y, Dir4 way) => RoadNetwork.LinkId(At(x, y), (int)way);

    private static void Lay(RoadNetwork roads, int x0, int y0, int x1, int y1)
    {
        for (var x = x0; x <= x1; x++)
        for (var y = y0; y <= y1; y++) roads.Set(At(x, y), 2);
    }

    /// <summary>Two ways round a block from (20, 20) to (40, 30), as long as each other and with as many lights.</summary>
    private static RoadNetwork Block()
    {
        var roads = new RoadNetwork();
        foreach (var y in new[] { 20, 30 }) Lay(roads, 20, y, 40, y);
        foreach (var x in new[] { 20, 40 }) Lay(roads, x, 20, x, 30);
        foreach (var x in new[] { 26, 32 })
        {
            Lay(roads, x, 17, x, 20);
            Lay(roads, x, 30, x, 33);
        }
        return roads;
    }

    [Theory]
    [InlineData(20)]
    [InlineData(30)]
    public void AnArterialIsChosenOverAStreetOfTheSameLength(int along)
    {
        var roads = Block();
        var paths = new Pathfinder(roads, roads.SpeedLimit);
        var before = paths.TravelSeconds(At(20, 20), At(40, 30));
        foreach (var x in new[] { 26, 32 }) Assert.True(roads.SetArterial(At(x, along), EastWest, true));
        List<int> way = [];
        paths.Way(At(20, 20), At(40, 30), way);
        Assert.Contains(At(30, along), way);
        Assert.Equal(before - 2 * (Pathfinder.SignalPenaltySeconds - Pathfinder.ArterialPenaltySeconds), paths.TravelSeconds(At(20, 20), At(40, 30)), 0.01f);

        roads.SetArterialsCount(false);
        Assert.Equal(before, paths.TravelSeconds(At(20, 20), At(40, 30)), 0.01f);
        foreach (var x in new[] { 25, 31 }) Assert.Equal(paths.LinkCost(Link(x, 20, Dir4.E)), paths.LinkCost(Link(x, 30, Dir4.E)));
        roads.SetArterialsCount(true);
        Assert.True(paths.TravelSeconds(At(20, 20), At(40, 30)) < before);
    }

    [Fact]
    public void TheStreetAcrossCostsMore()
    {
        var roads = Block();
        var paths = new Pathfinder(roads, roads.SpeedLimit);
        float along = paths.LinkCost(Link(25, 20, Dir4.E)), across = paths.LinkCost(Link(26, 19, Dir4.S));
        roads.SetArterial(At(26, 20), EastWest, true);
        Assert.Equal(along - 2, paths.LinkCost(Link(25, 20, Dir4.E)), 0.01f);
        Assert.Equal(along - 2, paths.LinkCost(Link(27, 20, Dir4.W)), 0.01f);
        Assert.Equal(across + 2, paths.LinkCost(Link(26, 19, Dir4.S)), 0.01f);
        roads.SetArterial(At(26, 20), NorthSouth, true);
        Assert.Equal(along, paths.LinkCost(Link(25, 20, Dir4.E)), 0.01f);
        Assert.Equal(across, paths.LinkCost(Link(26, 19, Dir4.S)), 0.01f);
    }

    [Fact]
    public void AnArterialGoesWithItsJunction()
    {
        var roads = Block();
        foreach (var x in new[] { 26, 32 }) roads.SetArterial(At(x, 20), EastWest, true);
        Assert.False(roads.ForgetArterials());
        // the cell itself goes, and the side street of the other
        roads.Set(At(26, 20), 0);
        Assert.Equal(0, roads.Arterial[At(26, 20)]);
        roads.Set(At(32, 19), 0);
        Assert.True(roads.ForgetArterials());
        Assert.All(roads.Arterial, a => Assert.Equal(0, a));
        roads.Set(At(32, 19), 2);
        Assert.True(roads.HasLights(At(32, 20)));
        Assert.Equal(0, roads.Arterial[At(32, 20)]);
    }

    [Fact]
    public void WhetherTheyCountIsNoChangeWhereThereAreNone()
    {
        var roads = Block();
        var version = roads.Version;
        roads.SetArterialsCount(false);
        roads.SetArterialsCount(true);
        Assert.Equal(version, roads.Version);
    }
}
