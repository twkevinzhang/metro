using OpenCity.Sim;

namespace OpenCity.Sim.Tests.City;

public class SaveGameTests
{
    [Fact]
    public void SaveLoad_RoundTripsCity()
    {
        var w = DemoCity.Create(5, size: 20);
        for (var i = 0; i < 72000 + 30000; i++) w.Step(); // into day 2, mid-commute
        var ms = new MemoryStream();
        SaveGame.Save(w, ms);
        ms.Position = 0;
        var l = SaveGame.Load(ms);
        Assert.Equal(w.Clock.Tick, l.Clock.Tick);
        Assert.Equal(w.Budget.Money, l.Budget.Money);
        Assert.Equal(w.People.AliveCount, l.People.AliveCount);
        Assert.Equal(w.Roads.RoadCellCount, l.Roads.RoadCellCount);
        Assert.Equal(w.Buildings.Count(b => b is not null), l.Buildings.Count(b => b is not null));
        for (var k = 0; k < l.Buildings.Count; k++)
            if (l.Buildings[k] is { } b) Assert.Equal(w.Buildings[k]!.Occupants, b.Occupants);
        // the loaded city keeps running and people keep commuting
        for (var i = 0; i < 72000; i++) l.Step();
        Assert.True(l.Population > 0);
        Assert.True(l.Budget.DailyHistory.Count > w.Budget.DailyHistory.Count);
    }

    [Fact]
    public void Load_RejectsGarbage()
    {
        Assert.ThrowsAny<Exception>(() => SaveGame.Load(new MemoryStream("{\"Version\":99}"u8.ToArray())));
    }

    [Fact]
    public void OldSave_WithoutIndustry_LoadsAsManufacturing()
    {
        var w = SimWorld.CreateNew(3);
        w.PaintZone(new(40, 40), new(41, 40), ZoneType.Industrial);
        var d = SaveGame.Capture(w); d.Industry = null;
        var r = SimWorld.Restore(d);
        Assert.Equal(IndustryKind.Manufacturing, r.Industry[Grid.Index(40, 40)]);
    }

    [Fact]
    public void Industry_RoundTrips()
    {
        var w = SimWorld.CreateNew(3); w.Budget.Money = 1_000_000;
        w.PaintIndustry(new(40, 40), new(41, 40), IndustryKind.Headquarters);
        var r = SimWorld.Restore(SaveGame.Capture(w));
        Assert.Equal(IndustryKind.Headquarters, r.Industry[Grid.Index(41, 40)]);
    }

    [Fact]
    public void IndustryTaxes_RoundTrip_AndOldSaveCopiesTaxI()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.SetIndustryTax(IndustryKind.Logistics, 5);
        Assert.Equal(5, SimWorld.Restore(SaveGame.Capture(w)).Budget.Tax(IndustryKind.Logistics));
        var d = SaveGame.Capture(w); d.IndustryTaxes = null; d.Taxes = [9, 9, 13];
        Assert.Equal(13, SimWorld.Restore(d).Budget.Tax(IndustryKind.Headquarters));
    }

    [Fact]
    public void Bonds_RoundTrip_AndTheirLimitDoesNotVanishOnLoad()
    {
        var w = SimWorld.CreateNew(3);
        w.Budget.LastIncome = 100_000;
        Assert.True(w.Budget.IssueBond(600_000));
        var r = SimWorld.Restore(SaveGame.Capture(w)).Budget;
        Assert.Equal((w.Budget.BondDaily, w.Budget.BondOutstanding, w.Budget.BondRoom), (r.BondDaily, r.BondOutstanding, r.BondRoom));
        var d = SaveGame.Capture(w);
        d.Bonds = null;
        Assert.Empty(SimWorld.Restore(d).Budget.Bonds);
    }
}
