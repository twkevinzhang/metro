namespace OpenCity.Sim.Tests.Homes;

/// <summary>When the people take to the streets and go home again.</summary>
public class CityMoodTests
{
    private const int Angry = 5_000, Y = 20;
    private static readonly Wellbeing Fine = new(10, 1, 1, 1), Bad = new(45, 0.4f, 0.4f, 0.75f);

    private static int[] Cells(int x0, int x1) => [.. Enumerable.Range(x0, x1 - x0 + 1).Select(x => Grid.Index(x, Y))];

    /// <summary>One street from 10 to 30 with a crossing at 20.</summary>
    private static RoadNetwork Street()
    {
        var roads = new RoadNetwork();
        for (var x = 10; x <= 30; x++) roads.Set(Grid.Index(x, Y), 2);
        for (var y = Y - 5; y <= Y + 5; y++) roads.Set(Grid.Index(20, y), 2);
        return roads;
    }

    private static ProtestTurn After(CityMood mood, float happiness, int population = Angry)
    {
        mood.Now = happiness;
        mood.Decide(population, []);
        return mood.Morning(Street());
    }

    private static CityMood Protesting()
    {
        var mood = new CityMood();
        Assert.Equal(ProtestTurn.Gathers, After(mood, 0.3f));
        mood.Hold(Cells(10, 19), 7, []);
        return mood;
    }

    [Theory]
    [InlineData(0.59f, 2_000, ProtestTurn.Gathers)]
    [InlineData(0.59f, 1_999, ProtestTurn.Stays)]
    [InlineData(0.6f, 5_000, ProtestTurn.Stays)]
    public void Begins_BelowTheMark_InATownBigEnough(float happiness, int population, ProtestTurn turn) =>
        Assert.Equal(turn, After(new(), happiness, population));

    [Theory]
    [InlineData(0.69f, ProtestTurn.Stays)]
    [InlineData(0.7f, ProtestTurn.Ends)]
    public void Ends_OnlyOnceItIsWellAboveTheMark(float happiness, ProtestTurn turn) => Assert.Equal(turn, After(Protesting(), happiness));

    [Theory]
    [InlineData(0.34f, 2_000, ProtestTurn.Gathers)]
    [InlineData(0.34f, 1_999, ProtestTurn.Stays)]
    [InlineData(0.33f, 5_000, ProtestTurn.Stays)]
    public void Begins_InAHappyTown_WhenAThirdHasNoPowerOrWater(float cut, int population, ProtestTurn turn) =>
        Assert.Equal(turn, After(new() { Cut = cut }, 0.9f, population));

    [Fact]
    public void DoesNotEnd_BeforePowerAndWaterAreBack()
    {
        var mood = new CityMood { Cut = 0.5f };
        Assert.Equal(ProtestTurn.Gathers, After(mood, 0.9f));
        mood.Hold(Cells(10, 19), 7, []);
        Assert.Equal(ProtestTurn.Stays, After(mood, 0.9f));
        var again = new CityMood();
        again.Restore(mood.Capture()!.Value);
        Assert.True(again.TooManyCut);
        mood.Cut = 0.2f;
        Assert.Equal(ProtestTurn.Ends, After(mood, 0.9f));
    }

    [Fact]
    public void AMorning_TurnsOnce()
    {
        var mood = new CityMood();
        Assert.Equal(ProtestTurn.Gathers, After(mood, 0.3f));
        Assert.Equal(ProtestTurn.Stays, mood.Morning(Street()));
    }

    [Fact]
    public void TheAverage_GoesByPeople_AndSkipsEmptyHomes()
    {
        var mood = new CityMood { Now = 0.7f };
        HappinessState full = new(), small = new(), empty = new();
        mood.Count(full, Fine, 30);
        mood.Count(small, Bad, 10);
        mood.Count(empty, Bad, 0);
        mood.CloseDay();
        Assert.Equal((30 * Happiness.Of(Fine) + 10 * Happiness.Of(Bad)) / 40, mood.Now!.Value, 4);
        Assert.Equal((0.7f, -1f), (mood.Before, empty.Value));
        Assert.Equal((0.75f, 0.85f, 0.85f, 0.875f), mood.Parts);
        // nothing of it is left the next day
        mood.CloseDay();
        Assert.Null(mood.Now);
    }

    [Fact]
    public void DuringAProtest_ADayWorseThanBefore_DoesNotCount_ButABetterOneDoes()
    {
        HappinessState home = new(), later = new();
        var mood = new CityMood();
        Wellbeing before = new(30, 0.5f, 0.5f, 0.8f);
        mood.Count(home, before, 10);
        mood.Now = 0.3f;
        mood.Decide(Angry, [(home, 10)]);
        mood.Hold(Cells(10, 19), 7, [(home, 10)]);
        mood.Count(home, before with { Commute = 60 }, 10);
        Assert.Equal(Happiness.Of(before), home.Value);
        mood.Count(home, before with { Commute = 20 }, 10);
        Assert.Equal(Happiness.Of(before with { Commute = 20 }), home.Value);
        // a home that is newer goes by how the others lived
        mood.Count(later, before with { Commute = 60 }, 10);
        Assert.Equal(before, later.Before);
        mood.Hold(null, 9, [(home, 10), (later, 10)]);
        Assert.Equal((null, null, null), (mood.Protest, home.Before, later.Before));
    }

    [Fact]
    public void WithNoStreetToTake_TheDayBeforeIsForgotten()
    {
        var home = new HappinessState();
        var mood = new CityMood();
        mood.Count(home, Bad, 10);
        mood.Now = 0.3f;
        mood.Decide(Angry, [(home, 10)]);
        Assert.NotNull(home.Before);
        mood.Hold(null, 7, [(home, 10)]);
        Assert.Equal((null, null), (mood.Protest, home.Before));
    }

    [Fact]
    public void AStreetTornUp_IsLeftAtOnce_AndTheProtestMoves_AsTheSameOne()
    {
        var mood = Protesting();
        var roads = Street();
        var stood = mood.Protest;
        Assert.Empty(mood.LeaveLostRoads(roads));
        Assert.Equal(ProtestTurn.Stays, mood.Morning(roads));
        Assert.Same(stood, mood.Protest);
        roads.Set(Grid.Index(15, Y), 0);
        Assert.Equal([Grid.Index(15, Y)], mood.LeaveLostRoads(roads));
        Assert.Equal(9, mood.Protest!.Cells.Length);
        Assert.Equal(ProtestTurn.Gathers, mood.Morning(roads));
        mood.Hold(Cells(21, 30), 12, []);
        Assert.Equal(7, mood.Protest.SinceDay);
    }

    [Fact]
    public void Kept_ItGoesOnAsItWas()
    {
        Assert.Null(new CityMood().Capture());
        var mood = Protesting();
        mood.Now = 0.8f;
        mood.Decide(Angry, []);
        var again = new CityMood();
        again.Restore(mood.Capture()!.Value);
        Assert.Equal((mood.Protest!.Cells, 7, 0.8f), (again.Protest!.Cells, again.Protest.SinceDay, again.Now));
        Assert.Equal(ProtestTurn.Ends, again.Morning(Street()));
    }
}
