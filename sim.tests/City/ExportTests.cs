namespace OpenCity.Sim.Tests.City;

public class ExportTests
{
    [Fact]
    public void LoadsThatLeaveTown_ArePaidForAtMidnight()
    {
        var w = MallTown.Create();
        var park = MallTown.GrowIndustry(w, new(60, MallTown.Y + 1), IndustryKind.Logistics, 2);
        Assert.True(w.RunUntil(() => park.ExportsToday > 0, 2 * MallTown.Day));

        var kept = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal((w.ExportsToday, park.ExportsToday), (kept.ExportsToday, kept.Buildings[park.Id]!.ExportsToday));

        var day = w.Clock.Day;
        w.RunTo(day + 1, 0);
        Assert.True(park.ExportsYesterday > 0);
        Assert.Equal((long)park.ExportsYesterday * FirmSpecs.ExportPay, w.Budget.LastExports);
        Assert.True(w.Budget.LastIncome >= w.Budget.LastExports);

        kept = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal((w.Budget.LastExports, park.ExportsYesterday), (kept.Budget.LastExports, kept.Buildings[park.Id]!.ExportsYesterday));
    }

    [Fact]
    public void WithoutAPark_NothingIsExported()
    {
        var w = MallTown.Create(homes: 8, factories: 8);
        w.RunTo(w.Clock.Day + 1, 0);
        Assert.Equal((0, 0L), (w.ExportsToday, w.Budget.LastExports));
    }
}
