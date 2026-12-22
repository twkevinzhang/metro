namespace OpenCity.Sim.Tests;

public class HomeDemandTests
{
    private static float Demand(int vacant = 0, int external = 0, int outside = 0, int unemployed = 0, int population = 0, float taxPressure = 0) =>
        HomeDemand.Of(new JobMarket(vacant, external, outside, unemployed, population), taxPressure);

    [Fact]
    public void JobsForNobody_DrawPeople_ToTheTop()
    {
        Assert.Equal(1f, Demand(vacant: 100));
        Assert.Equal(0.5f, Demand(vacant: 30));
        Assert.Equal(0f, Demand());
    }

    [Fact]
    public void CommutersFromOutside_AndJobsBeyondTheMap_CountAsMuch()
    {
        Assert.Equal(Demand(vacant: 30), Demand(external: 30));
        Assert.Equal(Demand(vacant: 30), Demand(outside: 30));
        Assert.Equal(Demand(vacant: 30), Demand(vacant: 10, external: 10, outside: 20, unemployed: 10));
    }

    [Fact]
    public void PeopleWithoutWork_KeepOthersAway()
    {
        Assert.Equal(-0.5f, Demand(unemployed: 30));
        Assert.Equal(-1f, Demand(unemployed: 1000));
    }

    [Fact]
    public void ALargeCity_TakesMoreJobsToImpress() => Assert.Equal(30 / (60 + 400 * 0.15f), Demand(vacant: 30, population: 400));

    [Fact]
    public void Taxes_ComeOffAfterwards_SoEvenTheKeenestCityFeelsThem()
    {
        Assert.Equal(1f - 0.2f, Demand(vacant: 1000, taxPressure: 0.2f));
        Assert.Equal(1f + 0.2f, Demand(vacant: 1000, taxPressure: -0.2f));
    }
}
