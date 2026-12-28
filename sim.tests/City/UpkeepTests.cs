namespace OpenCity.Sim.Tests.City;

public class UpkeepTests
{
    /// <summary>What the coming midnight costs the city once something has been done to it.</summary>
    private static long Spent(SaveGame.Data save, Action<SimWorld> change)
    {
        var w = SimWorld.Restore(save);
        change(w);
        w.Clock.Tick = SimClock.TicksPerDay * 5 - 1;
        w.Step();
        return w.Budget.LastExpense;
    }

    [Fact]
    public void ALargerCity_PaysMoreForEverything_ButMetroStations()
    {
        var town = MallTown.Create(homes: 32, factories: 8);
        var save = SaveGame.Capture(town);
        // the fifth day ends
        var factor = (1 + town.Population / 5_000.0) * 1.05;
        Assert.Equal(1 + town.Population / 5_000.0, town.UpkeepBySize);
        Assert.True(town.UpkeepBySize > 1.1, $"{town.Population} people");

        var usual = Spent(save, _ => { });
        Int2 plot = new(110, MallTown.Y + 1);
        Assert.Equal(usual + (long)Math.Round(Specs.PowerPlantUpkeep * factor), Spent(save, w => Assert.True(w.PlaceUtility(plot, BuildingKind.PowerPlant))));
        Assert.Equal(usual + MetroNetwork.StationUpkeep, Spent(save, w => Assert.True(w.PlaceStation(plot))));
        // a hundred cells of industry at 15 each
        Assert.Equal(usual + 1_500 * factor, Spent(save, w => w.PaintIndustry(new(105, 100), new(114, 109), IndustryKind.Headquarters)), 1.0);
    }
}
