namespace OpenCity.Sim.Tests;

public class ShopTimesTests
{
    /// <summary>The middle row of its blocks, so the doors are on it.</summary>
    private const int Street = 82;
    private static readonly RideQuote NoRide = new(float.PositiveInfinity, default, float.PositiveInfinity, default, float.PositiveInfinity, default);

    private readonly RoadNetwork _roads = new();
    private readonly ShopTimes _times;

    public ShopTimesTests() => _times = new ShopTimes(_roads);

    private static int Block(int x) => ShopTimes.BlockOf(Grid.Index(x, Street));

    private void Pave(int from, int to)
    {
        for (var x = from; x <= to; x++) _roads.Set(Grid.Index(x, Street), 2);
    }

    private void Fill(int block, float drive = 300) => _times.Fill(block, _times.RoadBlocks.Select(_ => new TripQuote(drive, NoRide)).ToArray());

    /// <summary>One city step: fills in whatever is due and says what that was.</summary>
    private int[] Step(int metro = 0, int bus = 0)
    {
        int[] due = [.. _times.DueNow(metro, bus)];
        foreach (var b in due) Fill(b);
        return due;
    }

    [Fact] public void NewStreets_AreAllFilledInAtOnce()
    {
        Pave(20, 119);
        Assert.Equal(20, Step().Length);
        Assert.Empty(Step());
    }

    [Fact] public void TheDoor_IsTheStreetNearestTheMiddle()
    {
        Pave(20, 24);
        _times.DueNow(0, 0);
        Assert.Equal(Grid.Index(22, Street), _times.DoorOf(Block(20)));
        Assert.Equal(-1, _times.DoorOf(Block(40)));
        Assert.Equal([Block(20)], _times.RoadBlocks);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public void NewLines_MakeEveryRowStale_EightAreRedonePerStep(int metro, int bus)
    {
        Pave(20, 119);
        Step();
        int[][] steps = [Step(metro, bus), Step(metro, bus), Step(metro, bus), Step(metro, bus)];
        Assert.Equal([8, 8, 4, 0], steps.Select(s => s.Length));
        Assert.Equal(_times.RoadBlocks, steps.SelectMany(s => s));
    }

    [Fact] public void ARowNotKnownYet_DoesNotWaitItsTurn()
    {
        Pave(20, 119);
        Step();
        Pave(120, 124);
        Assert.Equal(9, Step().Length);
        Assert.True(_times.Known(Block(120)));
    }

    [Fact] public void ARowOutOfDate_IsStillGoodUntilRedone()
    {
        Pave(20, 119);
        Step();
        Step(metro: 1);
        Assert.True(_times.Known(Block(115)));
        Assert.True(float.IsFinite(_times.Minutes(Block(20), Block(115), false)));
    }

    [Fact] public void ABlockWhoseDoorMoves_IsForgotten()
    {
        Pave(20, 24);
        Step();
        _roads.Set(Grid.Index(22, Street), 0);
        _times.DueNow(0, 0);
        Assert.False(_times.Known(Block(20)));
    }

    [Fact] public void Minutes_AreDoorToDoorWithParkingNearTheShops()
    {
        Pave(20, 29);
        _times.DueNow(0, 0);
        _times.Fill(Block(25), [new(300, NoRide with { Metro = 700 }), new(0, NoRide)]);

        static float InMinutes(float seconds) => seconds * (float)SimClock.CalendarPerPhysics / 60;
        Assert.Equal(InMinutes(300 + TripChooser.ShopParkingSeconds), _times.Minutes(Block(20), Block(25), carFree: false));
        Assert.Equal(InMinutes(700), _times.Minutes(Block(20), Block(25), carFree: true));
        Assert.Equal(InMinutes(TripChooser.ShopParkingSeconds), _times.Minutes(Block(25), Block(25), carFree: false));
    }

    [Fact] public void OutOfReachOrNotKnown_IsEndless()
    {
        Pave(20, 29);
        _times.DueNow(0, 0);
        Assert.Equal(float.PositiveInfinity, _times.Minutes(Block(20), Block(25), false));
        Fill(Block(25), float.PositiveInfinity);
        Assert.Equal(float.PositiveInfinity, _times.Minutes(Block(20), Block(25), false));
        Assert.Equal(float.PositiveInfinity, _times.Minutes(Block(60), Block(25), false));
    }

    [Fact] public void EveryRow_IsMeasuredOnceWhileTheShopsAreOpen()
    {
        Pave(20, 119);
        Step();
        List<int> measured = [];
        for (var m = 0; m < 1440; m++)
        {
            var due = _times.DueAt(m);
            if (m is < Shared.ShopFromMinute or >= Shared.ShopToMinute) Assert.Empty(due);
            measured.AddRange(due);
        }
        Assert.Equal(_times.RoadBlocks, measured);
    }
}
