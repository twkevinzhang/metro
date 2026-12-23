namespace OpenCity.Sim.Tests;

public class HomeTaxTests
{
    private sealed class LoadedDice(double always) : Random
    {
        public int Rolls;

        public override double NextDouble()
        {
            Rolls++;
            return always;
        }
    }

    [Theory]
    [InlineData(3, 12, 0.0, false, 0)]
    [InlineData(1, 20, 0.0, false, 0)]
    [InlineData(2, 13, 0.009, true, 1)]
    [InlineData(2, 13, 0.01, false, 1)]
    [InlineData(3, 20, 0.079, true, 1)]
    [InlineData(3, 20, 0.081, false, 1)]
    public void EachPointAboveTwelve_DrivesOutOneMoreInAHundred(int level, int tax, double roll, bool shrinks, int rolls)
    {
        var dice = new LoadedDice(roll);
        Assert.Equal(shrinks, HomeTax.Shrinks(level, tax, dice));
        Assert.Equal(rolls, dice.Rolls);
    }
}
