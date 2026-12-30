namespace OpenCity.Sim.Tests;

public class HomeSpecsTests
{
    [Fact]
    public void Capacity_PerLevel() => Assert.Equal((8, 40, 160), (HomeSpecs.Capacity(1), HomeSpecs.Capacity(2), HomeSpecs.Capacity(3)));
}
