namespace OpenCity.Sim.Tests.Homes;

public class HappinessTests
{
    [Theory]
    [InlineData(15, 1f, 1f, true, 1f)]
    [InlineData(0, 1f, 1f, true, 1f)] // nobody commutes
    [InlineData(30, 1f, 1f, true, 0.75f)]
    [InlineData(45, 0.6f, 0.5f, true, 0.325f)]
    [InlineData(60, 0f, 0f, false, 0f)]
    public void Weighs(float commute, float health, float leisure, bool utilities, float expected) =>
        Assert.Equal(expected, Happiness.Of(new(commute, health, leisure, utilities)), 3);

    [Fact]
    public void Better_KeepsWhatWasGood_AndCountsWhatImproved() =>
        Assert.Equal(new Wellbeing(20, 0.9f, 0.8f, false), Happiness.Better(new(20, 0.6f, 0.8f, true), new(40, 0.9f, 0.3f, false)));
}
