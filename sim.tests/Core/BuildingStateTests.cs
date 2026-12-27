namespace OpenCity.Sim.Tests.Core;

public class BuildingStateTests
{
    private static readonly Int2 Here = new(20, 20);

    private static SimWorld Town()
    {
        var w = SimWorld.CreateEmpty(1).StreetBy(Here);
        w.PaintZone(Here, Here, ZoneType.Residential, false);
        return w;
    }

    [Fact]
    public void ABuildingOfNoCity_HoldsItsOwnFigures()
    {
        var b = new Building { Level = 2, Powered = true, Occupants = 5 };
        Assert.Equal((2, true, 5), (b.Level, b.Powered, b.Occupants));
        Assert.False(b.HasUtilities);
        b.Watered = true;
        Assert.True(b.HasUtilities);
        // and what it was not given starts as in any new building
        Assert.Equal((0.7f, 0.7f, 1f, 1f), (b.LandValue, b.OwnValue, b.Attendance, b.Health));
        Assert.Equal((1f, 1f, CommerceSpecs.GraceDays, -1), (b.FreightRatio, b.LastDeliveryRatio, b.Grace, b.AccessCell));
        Assert.Equal((4, 4), (b.ArrivedBy.Length, b.ArrivedByYesterday.Length));
    }

    [Fact]
    public void ANewBuildingUnderAnOldNumber_StartsAfresh()
    {
        var w = Town();
        var old = w.Build(Here);
        old.CrimeHeat = 0.3f;
        w.Demolish(old.Id);
        var b = w.Build(Here);
        Assert.Equal(old.Id, b.Id);
        Assert.Equal(0, b.CrimeHeat);
    }

    [Fact]
    public void TheView_ShowsBuildingsAsTheyAreNow()
    {
        var w = Town();
        var b = w.Build(Here);
        var view = w.View;
        Assert.True(view.Exists(b.Id));
        Assert.Equal(new Lot(b.Id, b.Seed, Here, 1, BuildingKind.Zoned, ZoneType.Residential, IndustryKind.None, false, b.AccessCell, b.Doors), view.Lot(b.Id));
        Assert.True(view.HasUtilities(b.Id));
        (b.Occupants, b.Level, b.Abandoned, b.AccessCell) = (3, 2, true, -1);
        Assert.Equal((3, 2, true, -1), (view.Occupants(b.Id), view.Level(b.Id), view.Abandoned(b.Id), view.Lot(b.Id).AccessCell));
        Assert.Equal(b.Capacity, view.Capacity(b.Id));
        w.Demolish(b.Id);
        Assert.Equal((1, false, false, false), (view.Count, view.Exists(b.Id), view.Exists(-1), view.Exists(1)));
    }
}
