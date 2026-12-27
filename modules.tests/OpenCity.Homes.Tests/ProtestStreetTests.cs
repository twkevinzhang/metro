namespace OpenCity.Sim.Tests.Homes;

public class ProtestStreetTests
{
    private const int Y = 20;

    private static int At(int x, int y = Y) => Grid.Index(x, y);
    private static int[] Cells(int x0, int x1) => [.. Enumerable.Range(x0, x1 - x0 + 1).Select(x => At(x))];

    /// <summary>One street in from the gate at 10, with a way round between 20 and 40.</summary>
    private static RoadNetwork Block(bool wayRound = true)
    {
        var roads = new RoadNetwork();
        for (var x = 10; x <= 45; x++) roads.Set(At(x), 2);
        foreach (var x in new[] { 20, 30, 40 })
            for (var y = Y + 1; y <= Y + 8; y++) roads.Set(At(x, y), 2);
        if (wayRound)
            for (var x = 20; x <= 40; x++) roads.Set(At(x, Y + 8), 2);
        return roads;
    }

    private static int[]? Pick(RoadNetwork roads, bool[]? water, params (int Door, long Tax)[] buildings) =>
        ProtestStreet.Pick(roads, [At(10)], water ?? new bool[Grid.CellCount], [.. buildings.Select(b => (new Doorway[] { new(b.Door, 1, true) }, b.Tax))]);

    [Fact]
    public void TheOneThatPaysMostInAll() => Assert.Equal(Cells(21, 29), Pick(Block(), null, (At(25), 60), (At(26), 60), (At(35), 100)));

    [Fact]
    public void ATie_GoesToTheLowestCell() => Assert.Equal(Cells(21, 29), Pick(Block(), null, (At(35), 100), (At(25), 100)));

    [Fact]
    public void NotOne_ThatCutsOthersOff() => Assert.Equal(Cells(31, 39), Pick(Block(), null, (At(15), 1_000), (At(35), 10)));

    [Fact]
    public void WhereEachCutsSomebodyOff_TheOneThatCutsOffFewest() =>
        Assert.Equal(Cells(31, 39), Pick(Block(wayRound: false), null, (At(15), 1_000), (At(35), 10), (At(42), 0), (At(43), 0)));

    [Fact]
    public void WhoeverHasADoorOnAnotherStreet_IsNotCutOff()
    {
        var roads = Block(wayRound: false);
        (Doorway[], long)[] buildings = [([new(At(15), 1, true)], 1_000), ([new(At(35), 1, true)], 10), ([new(At(42), 1, true), new(At(20, Y + 3), 1, true)], 0)];
        Assert.Equal(Cells(31, 39), ProtestStreet.Pick(roads, [At(10)], new bool[Grid.CellCount], buildings));
    }

    [Fact]
    public void NoBridge()
    {
        var water = new bool[Grid.CellCount];
        water[At(27)] = true;
        Assert.Equal(Cells(31, 39), Pick(Block(), water, (At(25), 100), (At(35), 10)));
    }

    [Fact]
    public void WhereNobodyPays_TheOneWithTheMostBuildings()
    {
        Assert.Equal(Cells(31, 39), Pick(Block(), null, (At(25), 0), (At(35), 0), (At(36), 0)));
        Assert.Null(Pick(Block(), null));
    }
}
