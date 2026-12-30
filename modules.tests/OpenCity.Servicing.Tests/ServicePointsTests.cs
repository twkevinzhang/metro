namespace OpenCity.Sim.Tests;

public class ServicePointsTests
{
    private const int Y = 80;

    [Fact]
    public void AHandcart_GoesTwelveCellsAlongTheWalkway_AndNoFurther()
    {
        var steps = ServicePoints.Steps([Grid.Index(20, Y)], c => c / Grid.Size == Y && c % Grid.Size is >= 20 and < 60);
        Assert.Equal(12, steps[Grid.Index(32, Y)]);
        Assert.DoesNotContain(Grid.Index(33, Y), steps.Keys);
        Assert.Equal(13, steps.Count);
    }

    [Fact]
    public void NothingStarts_WhereThereIsNoWalkway() =>
        Assert.Empty(ServicePoints.Steps([Grid.Index(20, Y)], _ => false));
}
