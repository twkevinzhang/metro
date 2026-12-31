using OpenCity.Sim;
using Xunit;

namespace OpenCity.Sim.Tests;

/// <summary>Buildings of a block share an age and a main colour.</summary>
public class LookTests
{
    /// <summary>Two blocks of 4×4 side by side, streets all round.</summary>
    private static SimWorld TwoBlocks()
    {
        var w = SimWorld.CreateEmpty(1);
        for (var x = 40; x <= 50; x += 5) w.PlaceRoad(new(x, 40), new(x, 45), 2);
        for (var y = 40; y <= 45; y += 5) w.PlaceRoad(new(40, y), new(50, y), 2);
        return w;
    }

    /// <param name="stage">How many milestones the city has reached by then.</param>
    private static Building Home(SimWorld w, int x, int y, int stage)
    {
        for (var i = 0; i < stage; i++) w.Milestones.Reached[i] = 1;
        w.PaintZone(new(x, y), new(x, y), ZoneType.Residential);
        return w.BuildingOn(new(x, y)) ?? w.Build(new(x, y));
    }

    [Fact]
    public void ABlock_LooksLikeItsFirstBuilding()
    {
        var w = TwoBlocks();
        var first = Home(w, 41, 41, 0);
        var later = Home(w, 44, 44, 4);
        var across = Home(w, 46, 41, 4);
        Assert.Equal(0, Looks.Age(first.Look));
        Assert.Equal(first.Look, later.Look);
        Assert.Equal(Looks.Ages - 1, Looks.Age(across.Look));
    }

    [Fact]
    public void ABlock_KeepsItsLook_UntilNothingIsLeftOfIt()
    {
        var w = TwoBlocks();
        var first = Home(w, 41, 41, 0);
        var second = Home(w, 42, 41, 0);
        w.Demolish(first.Id);
        Assert.Equal(second.Look, Home(w, 41, 41, 4).Look);
        w.Demolish(w.BuildingOn(new(41, 41))!.Id);
        w.Demolish(second.Id);
        Assert.Equal(Looks.Ages - 1, Looks.Age(Home(w, 41, 41, 4).Look));
    }

    [Fact]
    public void OpenLand_GoesBySquares()
    {
        var w = SimWorld.CreateEmpty(1);
        w.PlaceRoad(new(36, 50), new(70, 50), 2);
        var block = w.BlockAt(Grid.Index(new Int2(40, 51)));
        Assert.All(block, i => Assert.Equal((3, 4), (Grid.FromIndex(i).X / 12, Grid.FromIndex(i).Y / 12)));
        Assert.DoesNotContain(Grid.Index(new Int2(40, 49)), block);
        Assert.Contains(Grid.Index(new Int2(47, 59)), block);
    }

    [Fact]
    public void ALook_SurvivesASave()
    {
        var w = TwoBlocks();
        var home = Home(w, 41, 41, 2);
        using var file = new MemoryStream();
        SaveGame.Save(w, file);
        file.Position = 0;
        Assert.Equal(home.Look, SaveGame.Load(file).BuildingOn(home.Cell)!.Look);
    }

    [Theory]
    [InlineData(DemoSize.Small)]
    [InlineData(DemoSize.Roads)]
    [InlineData(DemoSize.Transit)]
    public void OldSaves_AreOfTheFirstAge_InMoreThanOneColour(DemoSize size)
    {
        var zoned = DemoSave.Load(size).Buildings.Where(b => b is { Kind: BuildingKind.Zoned }).ToList();
        Assert.All(zoned, b => Assert.True(b!.Look >= 0 && Looks.Age(b.Look) == 0));
        Assert.True(zoned.Select(b => b!.Look).Distinct().Count() > 1);
    }

    [Fact]
    public void AnAge_BeginsWithEachMilestone_AndTheLastOneStays()
    {
        int[] reached = [12, 12, 30, 41];
        Assert.Equal([0, 2, 3, 3], new[] { 11, 12, 30, 50 }.Select(day => Looks.AgeOn(reached, day)));
    }
}
