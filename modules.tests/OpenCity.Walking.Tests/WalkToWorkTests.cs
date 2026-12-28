namespace OpenCity.Sim.Tests;

/// <summary>Who has work near enough to walk there, and that they get there when they said.</summary>
public class WalkToWorkTests
{
    private const float Cell = Grid.CellMeters / WalkingDistance.Speed;
    private readonly RoadNetwork _roads = new();
    private readonly WalkingDistance _walk;

    private readonly Crossings _crossings;
    private readonly List<(int Cell, double Across)> _crossed = [];
    private int _laid = -1;

    public WalkToWorkTests()
    {
        _crossings = new(_roads);
        _walk = new(_roads, Laid, new(_roads, _crossings, (_, _) => 3f), (cell, across) => _crossed.Add((cell, across)));
    }

    private Crossings Laid()
    {
        if (_laid != _roads.Version) _crossings.Lay([]);
        _laid = _roads.Version;
        return _crossings;
    }

    private static int At(int x, int y) => Grid.Index(x, y);

    private void Street(int x0, int y0, int x1, int y1, byte lanes = 2)
    {
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++) _roads.Set(At(x, y), lanes);
    }

    [Theory]
    [InlineData(0, 1)] // the same stretch of street counts as one cell
    [InlineData(1, 1)]
    [InlineData(8, 8)]
    public void NearEnough_TakesAsLongAsTheCellsBetween(int apart, int cells)
    {
        Street(10, 10, 30, 10);
        Assert.Equal(cells * Cell, _walk.AllTheWay(At(12, 10), At(12 + apart, 10)), 4f);
        Assert.Equal(cells * Cell, _walk.AllTheWay(At(12 + apart, 10), At(12, 10)), 4f);
    }

    [Fact]
    public void NineCells_IsTooFar()
    {
        Street(10, 10, 30, 10);
        Assert.Equal(float.PositiveInfinity, _walk.AllTheWay(At(12, 10), At(21, 10)));
        Assert.Equal(float.PositiveInfinity, _walk.AllTheWay(-1, At(21, 10)));
        // to a station, whose door may be a cell farther than the station itself, whoever asks has seen to that
        Assert.True(float.IsFinite(_walk.Seconds(At(12, 10), At(21, 10))));
    }

    [Fact]
    public void AGapInTheStreet_IsNoWay_UntilItIsClosed()
    {
        Street(10, 10, 14, 10);
        Street(16, 10, 20, 10);
        Assert.Equal(float.PositiveInfinity, _walk.AllTheWay(At(12, 10), At(18, 10)));
        Street(15, 10, 15, 10);
        Assert.Equal(6 * Cell, _walk.AllTheWay(At(12, 10), At(18, 10)), 4f);
        _roads.Set(At(15, 10), 0);
        Assert.Equal(float.PositiveInfinity, _walk.AllTheWay(At(12, 10), At(18, 10)));
    }

    [Theory]
    [InlineData(11, true)] // 4 cells apart: 2 steps up and 2 down make 8 in all
    [InlineData(12, false)]
    public void MoreThanTwiceAsFarRound_IsNotWorthIt(int below, bool walks)
    {
        Street(10, 10, 10, below + 1);
        Street(14, 10, 14, below + 1);
        Street(10, below + 1, 14, below + 1);
        Assert.Equal(walks, float.IsFinite(_walk.AllTheWay(At(10, 10), At(14, 10))));
    }

    [Fact]
    public void OneWayStreets_AreWalkedEitherWay()
    {
        Street(10, 10, 20, 10);
        for (var x = 10; x <= 20; x++) _roads.SetOneWay(At(x, 10), 0);
        Assert.True(float.IsFinite(_walk.AllTheWay(At(18, 10), At(12, 10))));
    }

    [Fact]
    public void TheHighway_IsNotCrossedOnTheGround_ButPassedUnderneath()
    {
        Street(10, 10, 20, 10);
        _roads.Highway[At(15, 10)] = true;
        _roads.Set(At(15, 10), 4);
        Assert.Equal(float.PositiveInfinity, _walk.AllTheWay(At(12, 10), At(18, 10)));
        _roads.Highway[At(15, 10)] = false;
        _roads.Set(At(15, 10), 2);
        for (var y = 5; y <= 15; y++) _roads.Set(RoadNetwork.Deck(At(15, y)), 4);
        Assert.True(float.IsFinite(_walk.AllTheWay(At(12, 10), At(18, 10))));
    }

    /// <summary>The street under a ramp at the side is still a street: people pass, and work there, but do not get across.</summary>
    [Fact]
    public void BesideARamp_OneWalksAlong_ButNotAcross()
    {
        Street(10, 10, 30, 10);
        for (var x = 10; x <= 30; x++) _roads.Set(RoadNetwork.Deck(At(x, 10)), 4);
        _roads.AddRamp(new Ramp(new(18, 10), Dir4.E, Down: false, Side: true));
        var beside = Enumerable.Range(10, 21).Where(x => _roads.IsBeside(At(x, 10))).ToArray();
        Assert.NotEmpty(beside);
        Assert.True(float.IsFinite(_walk.AllTheWay(At(beside[0] - 1, 10), At(beside[^1] + 1, 10))));
        Assert.True(float.IsFinite(_walk.AllTheWay(At(beside[1], 10), At(beside[2], 10))));
        Street(beside[1], 11, beside[1], 13);
        Assert.Equal(float.PositiveInfinity, _walk.AllTheWay(At(beside[1], 10), At(beside[1], 12)));
    }

    private const int N = (int)Dir4.N, S = (int)Dir4.S;

    [Fact]
    public void AcrossTheStreet_ItIsAsFarAsTheNextCrosswalk()
    {
        Street(10, 10, 40, 10);
        for (var x = 10; x <= 40; x++) Laid().Leave(At(x, 10));
        Lay();
        Assert.Equal(float.PositiveInfinity, _walk.AllTheWay(new(At(20, 10), N), new(At(24, 10), S)));
        _crossings.Place(At(26, 10));
        Lay();
        var far = _walk.AllTheWay(new(At(20, 10), N), new(At(24, 10), S));
        _crossings.Place(At(21, 10));
        Lay();
        var near = _walk.AllTheWay(new(At(20, 10), N), new(At(24, 10), S));
        Assert.InRange(far - near, 3 * Cell, 5 * Cell);
        Assert.Equal(near, _walk.AllTheWay(new(At(24, 10), S), new(At(20, 10), N)));
        // on the same side nobody has to cross
        Assert.Equal(_walk.AllTheWay(new(At(20, 10), N), new(At(24, 10), N)), _walk.AllTheWay(new(At(20, 10), S), new(At(24, 10), S)), 0.01f);

        void Lay() => _crossings.Lay([]);
    }

    [Fact]
    public void WhoSetsOut_IsToldOfAtTheCrosswalk_AndArrivesInAnyCase()
    {
        Street(10, 10, 40, 10);
        for (var x = 10; x <= 40; x++) Laid().Leave(At(x, 10));
        _crossings.Place(At(21, 10));
        _crossings.Lay([]);
        var seconds = _walk.SetOut(new(At(20, 10), N), new(At(24, 10), S), now: 100);
        Assert.Equal(_walk.AllTheWay(new(At(20, 10), N), new(At(24, 10), S)), seconds, 0.01f);
        _walk.Step(100);
        Assert.Empty(_crossed);
        _walk.Step(100 + seconds);
        var (cell, across) = Assert.Single(_crossed);
        Assert.Equal(At(21, 10), cell);
        Assert.InRange(across, 100, 100 + seconds);
        // gone while somebody is out: they get there all the same
        _crossings.Take(At(21, 10), []);
        _crossings.Take(At(21, 10), []);
        _crossings.Lay([]);
        Assert.True(float.IsFinite(_walk.SetOut(new(At(20, 10), N), new(At(24, 10), S), now: 100)));
    }

    [Fact]
    public void TheyGetThereInTime_EachOnce()
    {
        var there = new List<(int, float)>();
        var foot = new FootCommute((token, seconds) => there.Add((token, seconds)));
        foot.SetOut(1, 5, 6, 100, now: 10);
        foot.SetOut(2, 6, 5, 20, now: 10);
        foot.Step(29);
        Assert.Empty(there);
        foot.Step(30);
        Assert.Equal([(2, 20f)], there);
        var walkers = new List<OnFoot>();
        foot.Walkers(walkers);
        Assert.Equal([new OnFoot(1, new(WalkEndKind.Door, 5), new(WalkEndKind.Door, 6), 10, 110)], walkers);
        foot.Step(500);
        foot.Step(501);
        Assert.Equal([(2, 20f), (1, 100f)], there);
        Assert.Equal(0, foot.Count);
    }

    [Fact]
    public void OfSeveralDoors_TheNearestTwoAreTaken()
    {
        Street(10, 10, 40, 10);
        Street(10, 12, 40, 12);
        Street(10, 10, 10, 12);
        Doorway[] home = [new(At(30, 10), S, true), new(At(20, 12), N, true)], shop = [new(At(30, 12), N, true), new(At(24, 12), N, true)];
        Assert.Equal(_walk.AllTheWay(home[1].Foot, shop[1].Foot), _walk.AllTheWay(home, shop));
        Assert.Equal((home[1].Foot, shop[1].Foot), _walk.Nearest(home, shop));
        var seconds = _walk.SetOut(home, shop, 0, out var left, out var reached);
        Assert.Equal((home[1].Foot, shop[1].Foot, _walk.AllTheWay(home, shop)), (left, reached, seconds));
        // each pair is measured by itself: one within eight cells is enough
        Assert.Equal(float.PositiveInfinity, _walk.AllTheWay(home[0].Foot, shop[1].Foot));
        Assert.Equal(float.PositiveInfinity, _walk.AllTheWay(Array.Empty<Doorway>(), shop));
    }
}
