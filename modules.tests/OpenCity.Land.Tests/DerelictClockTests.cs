namespace OpenCity.Sim.Tests;

public class DerelictClockTests
{
    /// <summary>Always throws the same, and counts how often it was asked.</summary>
    private sealed class LoadedDice(double always) : Random
    {
        public int Rolls;

        public override double NextDouble()
        {
            Rolls++;
            return always;
        }
    }

    [Fact]
    public void BadDays_CountOnlyInARow()
    {
        var s = new LandState();
        DerelictClock.CloseDay(s, bad: true);
        DerelictClock.CloseDay(s, bad: true);
        Assert.Equal(2, s.BadDays);
        DerelictClock.CloseDay(s, bad: false);
        Assert.Equal(0, s.BadDays);
    }

    [Theory]
    [InlineData(ExitReason.None, 10, 0.29f, true)]
    [InlineData(ExitReason.None, 10, 0.3f, false)]
    [InlineData(ExitReason.None, 0, 0f, false)]   // nobody works there yet
    [InlineData(ExitReason.Freight, 10, 1f, true)]
    public void Workplace_HasABadDay(ExitReason exit, int occupants, float attendance, bool bad) =>
        Assert.Equal(bad, DerelictClock.BadDayAtWork(new LandState { Exit = exit, Attendance = attendance }, occupants));

    [Theory]
    [InlineData(false, ExitReason.None)]
    [InlineData(false, ExitReason.Utilities)]
    [InlineData(true, ExitReason.Tax)]
    public void WithoutPower_OrOvertaxed_TheyGoOnTheFourthDay_WithoutADice(bool hasUtilities, ExitReason exit)
    {
        var dice = new LoadedDice(0.99);
        Assert.False(DerelictClock.GivesUp(new LandState { BadDays = 3, Exit = exit }, hasUtilities, dice));
        Assert.True(DerelictClock.GivesUp(new LandState { BadDays = 4, Exit = exit }, hasUtilities, dice));
        Assert.Equal(0, dice.Rolls);
    }

    [Theory]
    [InlineData(3, 0.0, false, 0)]
    [InlineData(4, 0.09, true, 1)]
    [InlineData(4, 0.1, false, 1)]
    [InlineData(9, 0.5, false, 1)]
    public void Traffic_DrivesThemOutByChance_OneRollEach(int badDays, double roll, bool goes, int rolls)
    {
        var dice = new LoadedDice(roll);
        Assert.Equal(goes, DerelictClock.GivesUp(new LandState { BadDays = badDays, Exit = ExitReason.Attendance }, hasUtilities: true, dice));
        Assert.Equal(rolls, dice.Rolls);
    }

    [Fact]
    public void Derelict_ComesDownOnTheThirdDay()
    {
        var s = new LandState { AbandonedDays = 7 };
        DerelictClock.Abandon(s);
        Assert.True(s.Abandoned);
        Assert.False(DerelictClock.Decay(s));
        Assert.False(DerelictClock.Decay(s));
        Assert.True(DerelictClock.Decay(s));
    }
}
