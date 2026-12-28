namespace OpenCity.Sim.Tests.Homes;

public class HappinessTests
{
    [Theory]
    [InlineData(15, 1f, 1f, 1f, 1f)]
    [InlineData(0, 1f, 1f, 1f, 1f)] // nobody commutes
    [InlineData(30, 1f, 1f, 1f, 0.8f)]
    [InlineData(15, 1f, 1f, 0.75f, 0.9f)] // a quarter out of work
    [InlineData(15, 1f, 1f, 0.5f, 0.8f)]
    [InlineData(45, 0.6f, 0.5f, 1f, 0.425f)]
    [InlineData(60, 0f, 0f, 0f, 0f)]
    public void Weighs(float commute, float health, float leisure, float atWork, float expected) =>
        Assert.Equal(expected, Happiness.Of(new(commute, health, leisure, atWork)), 3);

    [Theory]
    [InlineData(20, 10, 0, 20)]
    [InlineData(15, 10, 10, 30)]
    [InlineData(0, 0, 10, 45)]
    public void AFirmThatStoodStill_CountsAsNotGettingThere(float minutes, int commutes, int idle, float felt) =>
        Assert.Equal(felt, Happiness.FeltCommute(minutes, commutes, idle));

    [Fact]
    public void Better_KeepsWhatWasGood_AndCountsWhatImproved() =>
        Assert.Equal(new Wellbeing(20, 0.9f, 0.8f, 0.9f), Happiness.Better(new(20, 0.6f, 0.8f, 0.9f), new(40, 0.9f, 0.3f, 0.4f)));
}
