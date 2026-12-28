using OpenCity.Sim;

namespace OpenCity.Transit.Tests;

public class StopOrderTests
{
    private static int At(int x, int y = 40) => Grid.Index(x, y);
    private static readonly (bool, bool) Open = (true, true);
    private static readonly int[] Line = [At(10), At(20), At(30)];

    [Fact]
    public void GoesOnFromTheNearerEnd()
    {
        Assert.Equal([.. Line, At(38)], StopOrder.With(Line, false, At(38), -1, Open)!.Value.Stops);
        Assert.Equal([At(4), .. Line], StopOrder.With(Line, false, At(4), -1, Open)!.Value.Stops);
    }

    [Fact]
    public void OnTheWay_GoesInBetween() =>
        Assert.Equal([At(10), At(20), At(26), At(30)], StopOrder.With(Line, false, At(26), 1, Open)!.Value.Stops);

    [Fact]
    public void AnEndThatLeavesTheMap_IsNotDrawnOn()
    {
        Assert.Equal([At(4), .. Line], StopOrder.With(Line, false, At(4), -1, (true, false))!.Value.Stops);
        Assert.Equal([At(38), .. Line], StopOrder.With(Line, false, At(38), -1, (true, false))!.Value.Stops);
        // neither end: in between, where it is least out of the way
        Assert.Equal([At(10), At(20), At(26, 42), At(30)], StopOrder.With(Line, false, At(26, 42), -1, (false, false))!.Value.Stops);
    }

    [Fact]
    public void ALoop_TakesItInWhereItIsLeastOutOfTheWay()
    {
        int[] ring = [At(10), At(30), At(30, 60), At(10, 60)];
        var with = StopOrder.With(ring, true, At(8, 50), -1, Open)!.Value;
        Assert.True(with.Loop);
        Assert.Equal([.. ring, At(8, 50)], with.Stops);
    }

    [Fact]
    public void AnEnd_ClosesTheLoop_OfThreeStopsOrMore()
    {
        foreach (var end in new[] { Line[0], Line[2] })
        {
            var closed = StopOrder.With(Line, false, end, -1, Open)!.Value;
            Assert.True(closed.Loop);
            Assert.Equal(Line, closed.Stops);
        }
        Assert.Null(StopOrder.With(Line[..2], false, Line[0], -1, Open));
        Assert.Null(StopOrder.With(Line, false, Line[1], -1, Open));
        Assert.Null(StopOrder.With(Line, true, Line[0], -1, Open));
        Assert.Null(StopOrder.With(Line, false, Line[0], -1, (true, false)));
    }
}
