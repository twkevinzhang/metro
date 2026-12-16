namespace OpenCity.Sim.Tests;

internal static class Streets
{
    /// <summary>What one such scrap costs a day.</summary>
    public const int Upkeep = 2 * Specs.RoadUpkeepPer2Lanes;

    /// <summary>A scrap of street just south of a cell, free of charge: buildings must open onto one.</summary>
    public static SimWorld StreetBy(this SimWorld w, params Int2[] cells)
    {
        var money = w.Budget.Money;
        w.Budget.Money = 1_000_000;
        foreach (var c in cells) Assert.True(w.PlaceRoad(c + new Int2(0, 1), c + new Int2(1, 1), 2));
        w.Budget.Money = money;
        return w;
    }
}
